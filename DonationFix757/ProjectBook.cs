using IRLMMO.Activities;
using IRLMMO.Core.Entities;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Stores;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class ProjectService
{
    public sealed class Score{
        public Guid Id {get;set;}
        public long Points {get;set;}
        public long Donated {get;set;}
    }
    public sealed class Journal{
        public string Edition {get;set;}="";
        public long Points {get;set;}
        public long Gifts {get;set;}
        public long Goal {get;set;}
        public long Total {get;set;}
    }
    internal static async Task<object> Visit(IrlmmoDbContext db,IServiceProvider services,CharacterEntity character,Guid sessionId,
        string? command,Guid? action,DateTimeOffset now,CancellationToken ct){
        var s=Open(now)??throw new InvalidDataException("The project has closed.");
        var id=character.Id;
        var r=s.Rules;
        var goal=await Ensure(db,s,now,ct);
        var notice="";int tab=0;
        if(command!="open"){
            if(command==null||command.Length>128||!command.StartsWith(s.Revision+"|",StringComparison.Ordinal))
                throw new InvalidDataException("The project changed. Reopen the tree.");
            var op=command[(s.Revision.Length+1)..];
            if(op=="claim"){notice=await Collect(services,s,id,now,false,ct);tab=2;}
            else if(op.StartsWith("donate:")&&action is {} nonce)notice=await Donate(services,s,new EconomyActor(character.UserId,sessionId,id),op[7..],nonce,now,ct);
            else throw new InvalidDataException("Unknown project action.");
        }
        var history=await History(db,s,id,ct);
        var total=await Total(db,s.Id,ct);
        if(display is {} live&&live.Id==s.Id)display=live with{Total=Math.Max(total,live.Total)};
        var personal=history.Sum(e=>e.Spirit);
        var percent=r.Percent(total,goal);
        var remaining=r.Paid(int.MaxValue,Spent(history,now),now);
        var offers=new List<object>();
        var inventory=services.GetRequiredService<InventoryItemMutationAuthority>();
        foreach(var o in r.Offers){
            int qty=await inventory.GetAvailableDefinitionQuantityAsync(id,o.Material,now,ct);
            int spirit=o.Spirit*r.Rate(now);
            var itemName=TreeRecipe.ItemName(o.Material);
            var source=TreeRecipe.Find(o.Material)?.StationName??itemName;
            offers.Add(new{o.Label,o.Material,itemName,o.Count,o.Tokens,spirit,available=qty/o.Count,
                detail=$"{qty}/{o.Count} in bag • {source} • {spirit} Spirit • {o.Tokens} tokens"});
        }
        object Row(string label,string detail)=>new{label,detail};
        object Page(string subtitle,IEnumerable<object> rows)=>new{notice=subtitle,rows=rows.ToArray()};
        var ranks=await db.Database.SqlQuery<Score>($"""
            SELECT player AS "Id",sum(spirit)::bigint AS "Points",
             coalesce(sum(spirit) FILTER(WHERE receipt LIKE 'donate:%'),0)::bigint AS "Donated"
            FROM season_project_entries WHERE edition={s.Id} GROUP BY player HAVING sum(spirit)>0
            ORDER BY "Points" DESC,player
            """).ToListAsync(ct);
        var ids=ranks.Take(100).Select(x=>x.Id).ToArray();
        var names=await db.Characters.AsNoTracking().Where(x=>ids.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,x=>x.Name,ct);
        var teams=await db.Database.SqlQuery<Score>($"""
            SELECT guild AS "Id",sum(spirit)::bigint AS "Points",count(DISTINCT player) AS "Donated"
            FROM season_project_entries WHERE edition={s.Id} AND guild IS NOT NULL GROUP BY guild
            ORDER BY "Points" DESC,guild LIMIT 100
            """).ToListAsync(ct);
        var gids=teams.Select(x=>x.Id).ToArray();
        var guilds=await db.Guilds.AsNoTracking().Where(x=>gids.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,x=>x.Name,ct);
        var archive=await db.Database.SqlQuery<Journal>($"""
            SELECT e.edition AS "Edition", sum(e.spirit)::bigint AS "Points", p.goal AS "Goal",
              count(*) FILTER(WHERE e.receipt LIKE 'gift:%' OR e.receipt LIKE 'daily:%') AS "Gifts",
              (SELECT sum(t.spirit)::bigint FROM season_project_entries t WHERE t.edition=e.edition) AS "Total"
            FROM season_project_entries e JOIN season_projects p ON p.edition=e.edition
            WHERE e.player={id} AND right(e.edition,5)=right({s.Id},5)
            GROUP BY e.edition,p.goal,p.closes ORDER BY p.closes DESC
            """).ToListAsync(ct);
        var lit=now>=r.CelebrationUtc;
        var date=r.CelebrationUtc.ToString("MMM d, HH:mm 'UTC'");
        bool claim=false;
        var gifts=new List<object>();
        for(int i=0;i<5;i++){
            var got=history.Any(e=>e.Receipt=="gift:"+i);
            var eligible=r.Earned(i,personal,total,goal);
            var state=got?"Collected":!eligible?"In progress":lit?"Ready":"Reserved";
            claim|=lit&&!got&&eligible;
            var bonus=Furniture[i] is {} item?" + "+item:"";
            gifts.Add(Row($"{state}  •  {r.Gifts[i]} tokens{bonus}",$"{r.Personal[i]} personal Spirit"+(i==0?" • guaranteed":" • tree at "+ProjectRules.Stages[i+1]+"%")));
        }
        if(r.DailyGift>0){
            var days=history.Where(e=>e.At>=r.CelebrationUtc).GroupBy(e=>Day(e.At)).Count(day=>day.Sum(e=>e.Spirit)>=r.DailySpirit&&!day.Any(e=>e.Receipt=="daily:"+day.Key));
            var today=history.Where(e=>e.At>=r.CelebrationUtc&&Day(e.At)==Day(now)).Sum(x=>x.Spirit);
            gifts.Add(Row($"Celebration presents • {days} ready",$"{today}/{r.DailySpirit} Spirit today • {r.DailyGift} tokens per UTC day"));
            claim|=lit&&days>0;
        }
        int rank=ranks.FindIndex(x=>x.Id==id)+1;
        string title=personal switch{>=2000=>"Keeper of the light",>=500=>"Bell keeper",>=25=>"Tree tender",_=>"Visitor"};
        var delivered=new Dictionary<string,long>();
        foreach(var entry in history.Where(h=>h.Decorations!=null))
            foreach(var pair in System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,int>>(entry.Decorations!)!)
                delivered[pair.Key]=delivered.GetValueOrDefault(pair.Key)+pair.Value;
        var workshop=TreeRecipe.All.Where(x=>r.Offers.Any(o=>o.Material==x.Product)).ToList();
        var contributions=delivered.OrderBy(x=>x.Key).Select(x=>Row(TreeRecipe.ItemName(x.Key),$"{x.Value:N0} delivered to the tree this season"));
        var pages=new object[]{
            Page(notice!=""&&tab==0?notice:lit?"The star shines for everyone. Keep earning gifts through "+s.End.ToString("MMM d, HH:mm 'UTC'")+".":"Kragthorn broke the bells. Restore their magic by bringing supplies and celebrating together.",new object[]{
                Row(lit?"Frostlight Celebration":percent==100?"Ready for the lighting":"Lighting ceremony",lit?$"{r.CatchUp}× Spirit • {percent}% of the community goal earned":date+" • even if the tree is unfinished"),
                Row("Help decorate the tree",workshop.Count==0?"Choose Donate to see which supplies are needed.":"Craft at home, then bring the decorations in your bag and choose Donate."),
                Row("The Heart of Frostlight",$"Santa's quest +{r.Quest*r.Rate(now)} • Kragthorn victory +{r.Boss*r.Rate(now)} Spirit"),
                Row("Snowgrounds",$"Eligible round +{r.Match*r.Rate(now)} • win bonus +{r.Win*r.Rate(now)} Spirit"),
                Row(title,$"{ranks.Count} contributors • {history.Where(x=>x.Receipt.StartsWith("donate:")).Sum(x=>x.Spirit):N0} Spirit donated by you")}.Concat(workshop.Select(x=>Row(x.Name,$"{x.StationName} • {delivered.GetValueOrDefault(x.Product)} delivered by you")))),
            Page("",[]),
            Page(notice!=""&&tab==2?notice:lit?"Collect your gifts. Later milestones remain available until closing.":"Reserved until "+date+". Donation tokens are immediate.",gifts),
            Page(rank==0?"Top contributors • Join in to earn your rank.":$"Your rank {rank:N0} of {ranks.Count:N0} • Top 100",ranks.Take(100).Select((x,i)=>Row($"{i+1}   {names.GetValueOrDefault(x.Id,"Adventurer")}",$"{x.Points:N0} Spirit • {x.Donated:N0} donations • {x.Points-x.Donated:N0} activities"))),
            Page(teams.Count==0?"No guild contributions yet. Solo players earn every gift.":"Guild standings • Credit stays with the guild you helped.",teams.Select((x,i)=>Row($"{i+1}   {guilds.GetValueOrDefault(x.Id,"Guild")}",$"{x.Points:N0} Spirit • {x.Donated:N0} contributors"))),
            Page("Event Journal • "+title,contributions.Concat(archive.Select(a=>Row(a.Edition.Replace(':',' ').Replace('_',' '),$"{a.Points:N0} Spirit • {a.Gifts} gifts • community {r.Percent(a.Total,a.Goal)}%"))))
        };
        return new{r.Title,tab,s.Revision,percent,score=$"{total:N0} / {goal:N0} Spirit  •  {percent}%  •  You {personal:N0}",
            remaining,limit=$"{remaining} donation tokens left today • Max again clears",offers,pages,claim};
    }
}
