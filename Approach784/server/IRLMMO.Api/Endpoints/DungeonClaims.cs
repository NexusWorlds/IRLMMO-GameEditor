using VancouverClock = IRLMMO.Authoring.VancouverClock;
using System.Security.Cryptography;
using System.Text;
using IRLMMO.Core.Combat;
using IRLMMO.Authoring;
using static IRLMMO.Api.Endpoints.TestDungeonLayout;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class TestDungeonLayout
{
    internal readonly Dictionary<string,Placement[]> Pools=[];
    internal Placement[] Objectives {get;private set;}=[];
    internal bool HasPrizes {get;private set;}
    internal bool IsZoneChest(Placement marker) => Map.Zone != null && !Map.EventMap && marker.Kind == 9;
    internal bool HasTimedChests {get;private set;}
    internal bool HasPersonalHarvests {get;private set;}
    internal bool IsPersonalHarvest(Placement o) => Map.Zone != null && !Map.EventMap &&
        o.Kind==10 && o.Prize is { Personal:true, Profession:"mining" or "herbalism" };
    private void ValidatePrizes()
    {
        HasPrizes=true;
        HasPersonalHarvests=Map.Objects.Any(IsPersonalHarvest);
        HasTimedChests=Map.Objects.Any(IsZoneChest);
        Objectives=Map.Objects.Where(o=>o.Objective).ToArray();
        if(!Map.ExplorationEnabled||Objectives.Any(o=>o.Kind is not (6 or 9 or 10 or 11)))
            throw new InvalidDataException("Invalid dungeon objective.");
        foreach(var o in Map.Objects)
        {
            if(o.Kind is <0 or >11 || (o.Kind is 9 or 10)!=(o.Prize!=null) || o.Prize?.Error(o.Kind==10)!=null)
                throw new InvalidDataException("Invalid treasure or resource "+o.Name);
            if(o.Kind<9)continue;
            if(!o.Interactable||o.StartsOpen||o.Passage?.CloseSeconds>0||o.Cell==Map.Exit||
                o.Footprint().Any(c=>!Floors.ContainsKey(c))||
                Map.Rules.Any(r=>r.TargetId==o.Id||r.SourceId==o.Id&&r.Trigger!=0))
                throw new InvalidDataException("Invalid reward trigger "+o.Name);
        }
        foreach(var g in Map.Objects.Where(o=>o.Prize?.Pool.Length>0).GroupBy(o=>o.Prize!.Pool)){
            var rows=g.ToArray();
            if(rows.Any(o=>o.Prize!.Active!=rows[0].Prize!.Active||o.Prize.Active>rows.Length||
                o.BlocksMovement||o.Objective||Map.Rules.Any(r=>r.SourceId==o.Id)))
                throw new InvalidDataException("Invalid random group "+g.Key);
            Pools.Add(g.Key,rows);
        }
    }
}

// Saved with the finder roster, in the same database transaction as the actual grants.
internal sealed class DungeonClaims
{
    // Count is the run's monotonic interaction index. It must never reset at midnight.
    public sealed record Claim(int Count,long At,long Next)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public int? DayCount {get;init;}
    }
    public sealed record Message(Guid Id,string Text);
    public Dictionary<string,Claim> Uses {get;init;}=[];
    public Dictionary<Guid,QuestTally> Journals {get;init;}=[];
    public HashSet<string> Events {get;init;}=[];
    // These follow the same persisted run as the journal and loot. Never use a client-supplied return map.
    public sealed record Registration(DateTimeOffset QueuedAt, string MapId, string Placement, string Destination, Guid[] Members);
    public Dictionary<Guid,Registration> ServiceQueues {get;init;}=[];
    public sealed record Origin(Guid RunId, string MapId, Guid Group, Guid Leader);
    public Dictionary<Guid,Origin> ReturnRoutes {get;init;}=[];
    public Guid? ReturnGroup {get;set;}
    public Guid? ArrivedFrom {get;set;}
    public HashSet<string> Done {get;init;}=[];
    public List<GroupLootOffer> Offers {get;init;}=[];
    // Written in the same serializable transaction as the character wallets.
    public Dictionary<Guid,string> ClearReceipts {get;init;}=[];
    public Dictionary<Guid,Message> Notices {get;init;}=[];
    public void Tell(Guid viewer,string text)=>Notices[viewer]=new(Guid.NewGuid(),text);

    internal void Enqueue(GroupLootOffer offer,DateTimeOffset now)=>
        Offers.Add(Offers.Count==0?offer.OpenAt(now):offer);
    internal bool Answer(Guid viewer,string? id,bool roll,DateTimeOffset now)
    {
        if(Offers.Count==0||!Guid.TryParse(id,out var key)||Offers[0].Id!=key)return false;
        var updated=Offers[0].Answer(viewer,roll,now);
        if(ReferenceEquals(updated,Offers[0]))return false;
        Offers[0]=updated;return true;
    }
    internal GroupLootOffer? Resolve(DateTimeOffset now)
    {
        if(Offers.Count==0||now<Offers[0].ReadyAt)return null;
        var top=Offers[0];Offers.RemoveAt(0);
        if(Offers.Count>0)Offers[0]=Offers[0].OpenAt(now);
        return top;
    }
}

internal sealed partial class TestDungeonRun
{
    internal Guid Viewer {get;set;}=Guid.NewGuid();
    private HashSet<string>? sampled;
    internal bool Included(Placement o)
    {
        if(o.Prize?.Pool.Length is not >0)return true;
        // Stable subset on rejoin and restart, independent of roster and request order.
        sampled??=layout.Pools.Values.SelectMany(pool=>pool.OrderBy(p=>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Id:N}/{p.Id}"))),StringComparer.Ordinal)
            .Take(pool[0].Prize!.Active)).Select(p=>p.Id).ToHashSet();
        return sampled.Contains(o.Id);
    }
    internal bool PersonalChest(Placement o)=>layout.IsZoneChest(o);
    private string ClaimKey(Placement o)=>PersonalChest(o)
        ? $"timed:{Viewer:N}:{o.Id}"
        : o.Prize?.Personal==true?$"{Viewer:N}:{o.Id}":"shared:"+o.Id;
    private bool RenewableZone(Placement node) => node.Kind == 10 && layout.Map.Zone != null &&
        !layout.Map.EventMap && node.Prize?.Profession is "mining" or "herbalism";
    internal int HarvestedToday(Placement node)
    {
        var use=progress.Claims.Uses.GetValueOrDefault(ClaimKey(node));
        return use!=null && use.At>=VancouverClock.Boundary(tick) ? use.DayCount??use.Count : 0;
    }
    internal bool AllowsHarvest(Placement node, int index) => index>=0 &&
        node.Prize!.AllowsHarvest(layout.IsPersonalHarvest(node) ? HarvestedToday(node) : index, RenewableZone(node));
    internal int HarvestDelay(Placement node) => node.Prize!.HarvestDelay(RenewableZone(node));
    private bool Available(Placement o)=>!progress.Claims.Uses.TryGetValue(ClaimKey(o),out var use)||
        tick>=use.Next && (o.Kind switch {
            9 => PersonalChest(o),
            10 => AllowsHarvest(o,use.Count),
            11 => o.Passage?.RespawnSeconds>0,
            _ => false
        });
    private AuthoredDungeonProgress.Motion? ClaimMotion(Placement o)
    {
        if(!progress.Claims.Uses.TryGetValue(ClaimKey(o),out var use)||Available(o))return null;
        int duration=Number(o,"transition")==0?0:Math.Clamp(Number(o,"durationMilliseconds"),0,10000);
        // The first rescue editor exported 500 ms. Apply the new preset to those packages on read.
        if (o.Kind == 11 && Number(o,"transition") == 6 && duration == 500) duration = 3000;
        return new(true,use.At,duration,0,0);
    }
    internal string? ClearIssue {get;set;}
    internal string? ClearNotice=>progress.Claims.ClearReceipts.GetValueOrDefault(Viewer)??ClearIssue;
    internal bool ClearReady=>DungeonClearPolicy.Ready(Completed,ObjectivesMet,
        layout.Objectives.Length!=0||(layout.Map.Encounters??[]).Any(e=>e.Required));
    internal bool ObjectivesMet=>(layout.Map.Encounters??[]).All(e=>!e.Required||Won(e.Id))&&layout.Objectives.All(o=>progress.Claims.Done.Contains(o.Id));
    internal void Notice(string text)=>progress.Claims.Tell(Viewer,text);
    internal bool MayClaim(Placement o)=>o.Kind>=9&&!Completed&&CombatEncounterId==null&&Usable(o)&&Ready(o);
    // Admission and mutation both run under the shared finder gate. Recheck inside
    // the ledger to keep the same once-only invariant even for concurrent callers.
    internal bool Claim(Placement o)
    {
        lock(progress.Claims){
            if(!MayClaim(o))return false;
            var key=ClaimKey(o);
            var count=progress.Claims.Uses.GetValueOrDefault(key)?.Count??0;
            long next=PersonalChest(o) ? o.Prize!.ChestReadyAt(tick) :
                tick + (o.Kind==10 ? HarvestDelay(o) : o.Passage?.RespawnSeconds??0)*1000L;
            progress.Claims.Uses[key]=new(count+1,tick,next){
                DayCount=layout.IsPersonalHarvest(o) ? HarvestedToday(o)+1 : null
            };
            if(o.Kind is 9 or 11)Record(o.Id,o.Kind==11&&o.Passage?.RespawnSeconds>0);
            if(o.Objective)progress.Claims.Done.Add(o.Id);
            // Shared puzzle switches should not toggle back when another player loots.
            if(progress.Activated.Add(o.Id) || !PersonalChest(o)) ApplyRules(0,o.Id);
            return true;
        }
    }
    private object? RewardView()
    {
        if(!layout.HasPrizes)return null;
        var book=progress.Claims;
        var top=book.Offers.FirstOrDefault();
        var choice=top?.Choices.FirstOrDefault(c=>c.CharacterId==Viewer);
        return new {
            done=layout.Objectives.Count(o=>book.Done.Contains(o.Id)),total=layout.Objectives.Length,
            next=layout.Objectives.FirstOrDefault(o=>!book.Done.Contains(o.Id)&&Visible(o))?.Name,
            notice=book.Notices.GetValueOrDefault(Viewer),
            offer=top!=null&&choice is {RespondedAt:null}&&tick<top.Deadline.ToUnixTimeMilliseconds()
                ?new {top.Id,top.ItemName,top.Quantity,seconds=(int)Math.Ceiling((top.Deadline.ToUnixTimeMilliseconds()-tick)/1000d)}:null
        };
    }
}
