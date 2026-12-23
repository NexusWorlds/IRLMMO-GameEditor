using VancouverClock = IRLMMO.Authoring.VancouverClock;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using IRLMMO.Activities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Entities;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Stores;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

// Reads on the dungeon polling path only touch the immutable projection.
internal sealed partial class ProjectService(IServiceScopeFactory scopes,ILogger<ProjectService> log):BackgroundService
{
    internal sealed record Season(string Id,ProjectRules Rules,DateTimeOffset Start,DateTimeOffset End,string Revision);
    sealed record Display(string Id,long Goal,long Total,Dictionary<Guid,int> Seen,Dictionary<Guid,string> Parcels);
    static volatile Season? current;
    static Display? display;
    public sealed class Watch {public Guid Id {get;set;} public int Stage {get;set;}}
    internal static void Configure(SeasonPublication.Published value){
        var r=value.Project;
        current=value.Info.Enabled&&r!=null&&value.Info.StartsUtc is {} start&&value.Info.EndsUtc is {} end
            ?new($"{value.Info.Id}:{r.Key}:{r.Edition}:"+(value.Info.StaffOnly?"staff":"live"),r,start,end,
                Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{r,start,end,value.Info.StaffOnly})))[..16])
            :null;
    }
    internal static Season? Open(DateTimeOffset t)=>current is {} s&&t>=s.Start&&t<s.End?s:null;
    internal static bool Active(ProjectSite site,DateTimeOffset now)=>Open(now)?.Rules.Key==site.Key;
    internal static object? View(TestDungeonLayout layout,Guid id){
        var now=DateTimeOffset.UtcNow;
        if(!SeasonPublication.TreeLocation(layout.Map.Id)||layout.Map.ProjectSite is not {} site||
            Open(now) is not {} s||site.Key!=s.Rules.Key)return null;
        var row=display;
        bool ready=row?.Id==s.Id;
        int stage=ready?s.Rules.Stage(row!.Total,row.Goal,now):0;
        var previous=ready?row!.Seen.GetValueOrDefault(id):0;
        object? present=null;
        if(ready&&stage==100&&row!.Parcels.TryGetValue(id,out var owner)){
            var f=s.Rules.Festival;
            present=new{s.Revision,tag=f.GiftTag.Replace("{name}",owner),f.Parcel,f.GiftScale,f.GiftOffset,f.Sparkles,f.Gold,f.Ribbon};
        }
        return new{site,stage,previous,edition=s.Id+"/"+stage,watch=ready&&stage>previous,present};
    }
    internal static void Schema(IrlmmoDbContext db){
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS season_projects(
              edition text PRIMARY KEY, goal bigint NOT NULL CHECK(goal>0), config text NOT NULL,
              closes timestamptz NOT NULL, synced timestamptz NOT NULL, settled boolean NOT NULL DEFAULT false);
            CREATE TABLE IF NOT EXISTS season_project_entries(
              edition text NOT NULL, player uuid NOT NULL, receipt text NOT NULL, at_utc timestamptz NOT NULL,
              spirit bigint NOT NULL DEFAULT 0, tokens integer NOT NULL DEFAULT 0,
              guild uuid, PRIMARY KEY(edition,player,receipt));
            ALTER TABLE season_project_entries ADD COLUMN IF NOT EXISTS decorations text;
            CREATE INDEX IF NOT EXISTS season_project_time ON season_project_entries(edition,at_utc);
            CREATE INDEX IF NOT EXISTS season_project_journal ON season_project_entries(player,edition)
            """);
    }
    public sealed class ParcelRow {
        public Guid Player {get;set;}
        public long Points {get;set;}
        public int Mask {get;set;}
        public bool Daily {get;set;}
    }
    // One grouped read per refresh during the celebration. The map poll stays memory only.
    static async Task<Dictionary<Guid,string>> Parcels(IrlmmoDbContext db,Season s,long total,long goal,DateTimeOffset now,CancellationToken ct){
        var r=s.Rules;
        if(now<r.CelebrationUtc||now>=s.End)return new();
        var rows=await db.Database.SqlQuery<ParcelRow>($"""
            WITH contributions AS (
              SELECT player, sum(spirit)::bigint AS points,
                bit_or(CASE WHEN receipt ~ '^gift:[0-4]$' THEN 1 << right(receipt,1)::integer ELSE 0 END) AS mask
              FROM season_project_entries WHERE edition={s.Id} GROUP BY player HAVING sum(spirit)>0
            ), days AS (
              SELECT player,to_char(CASE WHEN at_utc >= TIMESTAMPTZ '2026-03-08 10:00:00+00'
                  THEN (at_utc AT TIME ZONE 'UTC') - interval '7 hours'
                  ELSE at_utc AT TIME ZONE 'America/Vancouver' END,'YYYYMMDD') AS day_key
              FROM season_project_entries WHERE edition={s.Id} AND at_utc>={r.CelebrationUtc} AND at_utc<{s.End}
              GROUP BY player,day_key HAVING sum(spirit)>={r.DailySpirit}
            )
            SELECT c.player AS "Player", c.points AS "Points", c.mask AS "Mask",
              EXISTS (SELECT 1 FROM days d WHERE d.player=c.player AND NOT EXISTS(
                SELECT 1 FROM season_project_entries e WHERE e.edition={s.Id} AND e.player=d.player
                  AND e.receipt=('daily:' || d.day_key))) AS "Daily"
            FROM contributions c
            """).ToListAsync(ct);
        var ids=rows.Where(x=>x.Daily&&r.DailyGift>0||Enumerable.Range(0,5).Any(i=>
            (x.Mask&(1<<i))==0&&r.Earned(i,x.Points,total,goal))).Select(x=>x.Player).ToArray();
        if(ids.Length==0)return new();
        return await db.Characters.AsNoTracking().Where(x=>ids.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,x=>x.Name,ct);
    }
    static void Opened(Season s,Guid id){
        while(display is {} d&&d.Id==s.Id&&d.Parcels.ContainsKey(id)){
            var copy=new Dictionary<Guid,string>(d.Parcels);
            copy.Remove(id);
            if(ReferenceEquals(Interlocked.CompareExchange(ref display,d with{Parcels=copy},d),d))break;
        }
    }
    static async Task<long> Ensure(IrlmmoDbContext db,Season s,DateTimeOffset now,CancellationToken ct){
        var existing=await db.Database.SqlQuery<long>($"SELECT goal AS \"Value\" FROM season_projects WHERE edition={s.Id}").SingleOrDefaultAsync(ct);
        if(existing>0)return existing;
        var since=now.AddDays(-s.Rules.ActiveDays);
        int n=s.Rules.FixedGoal>0?0:await db.AuthSessions.AsNoTracking().Where(a=>a.LastUsedAt>=since&&db.Characters.Any(c=>c.UserId==a.UserId&&c.Status=="active"))
            .Select(a=>a.UserId).Distinct().CountAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO season_projects(edition,goal,config,closes,synced) VALUES({s.Id},{s.Rules.Goal(n)},{JsonSerializer.Serialize(s)},{s.End},{now})
            ON CONFLICT DO NOTHING
            """,ct);
        return await db.Database.SqlQuery<long>($"SELECT goal AS \"Value\" FROM season_projects WHERE edition={s.Id}").SingleAsync(ct);
    }
    static async Task<int> Record(IrlmmoDbContext db,Season s,Guid player,string key,DateTimeOffset when,long spirit,int tokens,CancellationToken ct,string? decorations=null){
        Guid? guild=spirit==0?null:await db.GuildMembers.AsNoTracking().Where(m=>m.CharacterId==player&&m.JoinedAt<=when)
            .Select(m=>(Guid?)m.GuildId).FirstOrDefaultAsync(ct);
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO season_project_entries(edition,player,receipt,at_utc,spirit,tokens,guild,decorations)
            VALUES({s.Id},{player},{key},{when},{spirit},{tokens},{guild},{decorations}) ON CONFLICT DO NOTHING
            """,ct);
    }
    internal static async Task Match(IrlmmoDbContext db,Guid player,Guid game,bool win,DateTimeOffset time,CancellationToken ct){
        if(Open(time) is {} s)await Record(db,s,player,"match:"+game,time,
            (s.Rules.Match+(win?s.Rules.Win:0))*s.Rules.Rate(time),0,ct);
    }
    internal static async Task Seen(IrlmmoDbContext db,Guid player,string? edition,DateTimeOffset now,CancellationToken ct){
        if(Open(now) is not {} s||display is not {} live||s.Id!=live.Id)return;
        int latest=s.Rules.Stage(live.Total,live.Goal,now);
        int n=ProjectRules.Stages.FirstOrDefault(x=>s.Id+"/"+x==edition&&x<=latest);
        if(n==0)return;
        await Record(db,s,player,"seen:"+n,now,0,0,ct);
        var next=new Dictionary<Guid,int>(live.Seen){[player]=Math.Max(n,live.Seen.GetValueOrDefault(player))};
        Interlocked.CompareExchange(ref display,live with{Seen=next},live);
    }
    static Task<long> Total(IrlmmoDbContext db,string edition,CancellationToken ct)=>
        db.Database.SqlQuery<long>($"SELECT coalesce(sum(spirit),0)::bigint AS \"Value\" FROM season_project_entries WHERE edition={edition}").SingleAsync(ct);
    async Task Refresh(IrlmmoDbContext db,Season s,DateTimeOffset now,CancellationToken ct){
        long goal=await Ensure(db,s,now,ct);
        var last=await db.Database.SqlQuery<DateTimeOffset>($"SELECT synced AS \"Value\" FROM season_projects WHERE edition={s.Id}").SingleAsync(ct);
        var from=last.AddMinutes(-2)<s.Start?s.Start:last.AddMinutes(-2);
        // Recover committed activity even if a client closed before receiving its victory or quest response.
        var bosses=await db.CurrencyLedgerEntries.AsNoTracking().Where(x=>x.SourceType==Frostlight.Victory&&x.CurrencyType==Frostlight.Currency
            &&x.CreatedAt>=from&&x.CreatedAt<s.End&&x.CreatedAt<=now).Select(x=>new{x.CharacterId,x.ClientActionId,x.CreatedAt}).ToListAsync(ct);
        foreach(var v in bosses)await Record(db,s,v.CharacterId,"boss:"+v.ClientActionId,v.CreatedAt,s.Rules.Boss*s.Rules.Rate(v.CreatedAt),0,ct);
        var quests=await db.CharacterObjectives.AsNoTracking().Where(x=>x.ObjectiveDefinitionKey=="adventure.frostlight_bellrunner.heart_of_frostlight"
            &&x.ClaimedAt>=from&&x.ClaimedAt<s.End&&x.ClaimedAt<=now).Select(x=>new{x.CharacterId,x.ClaimedAt}).ToListAsync(ct);
        foreach(var q in quests){
            var t=q.ClaimedAt!.Value;
            await Record(db,s,q.CharacterId,"quest:"+VancouverClock.Day(t),t,s.Rules.Quest*s.Rules.Rate(t),0,ct);
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE season_projects SET synced={now},config={JsonSerializer.Serialize(s)},closes={s.End},settled=false WHERE edition={s.Id}",ct);
        var seen=await db.Database.SqlQuery<Watch>($"""
            SELECT player AS "Id",max(split_part(receipt,':',2)::integer) AS "Stage"
            FROM season_project_entries WHERE edition={s.Id} AND receipt LIKE 'seen:%' GROUP BY player
            """).ToListAsync(ct);
        var total=await Total(db,s.Id,ct);
        var old=display;
        var stages=seen.ToDictionary(x=>x.Id,x=>x.Stage);
        if(old?.Id==s.Id){
            total=Math.Max(total,old.Total);
            foreach(var entry in old.Seen)stages[entry.Key]=Math.Max(entry.Value,stages.GetValueOrDefault(entry.Key));
        }
        Interlocked.CompareExchange(ref display,new Display(s.Id,goal,total,stages,await Parcels(db,s,total,goal,now,ct)),old);
    }
    protected override async Task ExecuteAsync(CancellationToken ct){
        bool initialized=false,seeded=false;
        DateTimeOffset seedRetry=DateTimeOffset.MinValue;
        while(!ct.IsCancellationRequested){
            try{
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<IrlmmoDbContext>();
                if(!db.Database.IsRelational())return;
                if(!initialized){ GuildSite.Schema(db);Schema(db);initialized=true; }
                var now=DateTimeOffset.UtcNow;
                if(!seeded&&now>=seedRetry){
                    seedRetry=now.AddMinutes(1);
                    try{
                        await using var seeding=scopes.CreateAsyncScope();
                        await ProjectWorkshop.Seed(seeding.ServiceProvider.GetRequiredService<IrlmmoDbContext>(),ct);
                        seeded=true;
                        log.LogInformation("Festival workshop recipe catalogue ready");
                    }catch(Exception e)when(!ct.IsCancellationRequested){
                        log.LogError(e,"Festival workshop seed failed. Retrying in one minute.");
                    }
                }
                await GuildSite.Settle(db,now,ct);
                if(Open(now) is {} s)await Refresh(db,s,now,ct);
                else Interlocked.Exchange(ref display,null);
                if(now>=nextClose){
                    nextClose=now.AddMinutes(1);
                    var due=await db.Database.SqlQuery<string>($"SELECT config AS \"Value\" FROM season_projects WHERE NOT settled AND closes<={now}").ToListAsync(ct);
                    foreach(var json in due){
                        var past=JsonSerializer.Deserialize<Season>(json)!;
                        if(current?.Id==past.Id)await Refresh(db,past,now,ct);
                        var players=await db.Database.SqlQuery<Guid>($"SELECT DISTINCT player AS \"Value\" FROM season_project_entries WHERE edition={past.Id} AND spirit>0").ToListAsync(ct);
                        foreach(var player in players){
                            await using var payout=scopes.CreateAsyncScope();
                            await Collect(payout.ServiceProvider,past,player,now,true,ct);
                        }
                        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE season_projects SET settled=true WHERE edition={past.Id}",ct);
                    }
                }
            }catch(Exception e)when(!ct.IsCancellationRequested){log.LogError(e,"Community project update failed, retrying");}
            await Task.Delay(TimeSpan.FromSeconds(8),ct);
        }
    }
    DateTimeOffset nextClose;
}
