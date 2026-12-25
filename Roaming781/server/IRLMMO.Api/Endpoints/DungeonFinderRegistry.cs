using System.Text.Json;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Party;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Party;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal sealed record DungeonFinderCharacter(string Name, string Appearance);

internal sealed class DungeonFinderInstance(PublishedDungeon dungeon, IReadOnlyDictionary<Guid, DungeonFinderCharacter> roster,
    Guid? runId = null, DungeonFinderAssistant[]? assistants = null)
{
    private readonly AuthoredDungeonProgress progress = new(dungeon.Layout, runId);
    public PublishedDungeon Dungeon { get; } = dungeon;
    public Dictionary<Guid, DungeonFinderCharacter> Roster { get; } = new(roster);
    public Guid Id => progress.Id;
    internal DungeonClaims Claims {get=>progress.Claims;set=>progress.Claims=value;}
    public List<DungeonFinderAssistant> Assistants { get; } = [.. assistants ?? []];
    public Dictionary<Guid,GroupFinderCandidate> Humans { get; } = [];
    public HashSet<Guid> Late { get; } = [];
    public Guid Leader {get;set;}
    public bool Closed { get; set; }
    public HashSet<Guid> PremadeAssistants { get; } = [];
    internal string MapToken {get;set;} = Guid.NewGuid().ToString("N");
    internal bool Linked => Dungeon.Layout.Map.Zone!=null || Dungeon.Layout.Markers.Values.Any(o=>o.Passage?.ToMap!=null);
    internal Dictionary<string,DungeonFinderInstance> Visits {get;set;} = [];
    internal Dictionary<string,DungeonClaims> SavedClaims {get;set;} = [];
    public bool Listed => !Linked && !Closed && Dungeon.Layout.Map.PartyPolicy is {AllowLateJoin:true} policy
        && Humans.Count>0 && Humans.Count<policy.Maximum && Arrived.Count>0
        && !Arrived.Values.Any(r=>r.Completed) && progress.CombatEncounterId==null;
    public string Progress => Dungeon.Layout.Map.Objects.Any(o=>o.Objective)?$"{Dungeon.Layout.Map.Objects.Count(o=>o.Objective&&Claims.Done.Contains(o.Id))}/{Dungeon.Layout.Map.Objects.Count(o=>o.Objective)} objectives":$"{progress.Defeated.Count}/{Dungeon.Layout.Map.Objects.Count(o=>o.IsHostileEnemy)} enemies defeated";
    public bool CanLand(int count)
    {
        var placed=Arrived.Values.ToList();
        for(int i=0;i<count+Late.Count;i++)
        {
            var next=new TestDungeonRun(Dungeon.Layout,progress);
            if(!next.SafeArrival(placed))return false;
            placed.Add(next);
        }
        return true;
    }
    public void Depart(Guid id)
    {
        if(Linked)
        {
            AdventureTravel.Remove(this,id);
            foreach(var prior in Visits.Values.Where(v=>v!=this))
            {
                prior.Arrived.Remove(id);
                prior.Humans.Remove(id);
                prior.Roster.Remove(id);
                prior.Assistants.RemoveAll(a=>a.SummonerCharacterId==id);
            }
            if(id==Leader)Leader=Roster.Keys.FirstOrDefault(other=>other!=id);
        }
        if(Arrived.Remove(id,out var run)&&run.Completed)Closed=true;
        Humans.Remove(id); Roster.Remove(id); Late.Remove(id);
        Assistants.RemoveAll(a=>a.SummonerCharacterId==id);
    }

    public DungeonFinderAssistant[] PresentAssistants() => Assistants
        .Where(assistant => Arrived.TryGetValue(assistant.SummonerCharacterId, out var owner) && !owner.Completed).ToArray();
    public Dictionary<Guid, TestDungeonRun> Arrived { get; } = [];

    public TestDungeonRun? Enter(Guid id)
    {
        if (!Arrived.TryGetValue(id, out var run))
        {
            run = new TestDungeonRun(Dungeon.Layout,progress);
            if(Late.Contains(id))
            {
                if(progress.CombatEncounterId!=null || !run.SafeArrival(Arrived.Values))return null;
                Late.Remove(id);
            }
            else if(Dungeon.Layout.Map.ExplorationEnabled && !run.Formation(Roster.Keys.OrderByDescending(key=>key==Leader).ToList().IndexOf(id),Arrived.Values))return null;
            Arrived.Add(id,run);
        }
        return run;
    }
}

// One authority serializes queue handoffs with the indoor run's admission,
// movement and encounter creation. Ready checks also track polling liveness.
internal static class DungeonFinderRegistry
{
    public static SemaphoreSlim Gate => DungeonFinderPartyInvites.Gate;
    public static List<DungeonFinderTicket> Tickets { get; } = [];
    // The registered service is part of the saved queue, independent of the current room.
    internal static Dictionary<Guid,DungeonClaims.Registration> Services {get;} = [];
    public static Dictionary<Guid, DungeonFinderInstance> Assigned { get; } = [];
    public static Dictionary<Guid, DateTimeOffset> Seen { get; } = [];
    public static Dictionary<Guid, GroupFinderRole> PreferredRoles { get; } = [];
    public static DateTimeOffset NextMatchAt { get; set; }
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static bool loaded;

    internal static void ReloadRequired()=>loaded=false;
    public static async Task LoadAsync(IrlmmoDbContext db, CancellationToken ct)
    {
        if (loaded) return;
        var state = await db.Set<DungeonFinderStateEntity>().AsNoTracking().SingleAsync(row => row.Id == 1, ct);
        var saved = JsonSerializer.Deserialize<FinderState>(state.StateJson, Json);
        Tickets.Clear();
        Tickets.AddRange(saved?.Tickets ?? []);
        Services.Clear();
        foreach(var pair in saved?.Services ?? []) Services[pair.Key]=pair.Value;
        Assigned.Clear();
        AdventureTravel.Reset();
        Seen.Clear();
        DungeonFinderEndpoints.ResetPolling();
        PreferredRoles.Clear();
        foreach (var role in saved?.PreferredRoles ?? []) PreferredRoles.Add(role.Key, role.Value);
        foreach (var run in saved?.Runs ?? [])
        {
            var dungeon = PublishedDungeonCatalog.All.FirstOrDefault(row => row.Id == run.DungeonId);
            if (dungeon is null) continue;
            var instance = new DungeonFinderInstance(dungeon, run.Roster, run.Id, run.Assistants);
            instance.Claims=run.Claims??new();
            instance.SavedClaims=run.OtherMaps??new();
            // One-way migration from 780. Never revive a cancelled or superseded ticket.
            foreach (var claims in instance.SavedClaims.Values.Append(instance.Claims))
            {
                foreach (var pair in claims.ServiceQueues)
                    if (Tickets.Any(t=>t.OwnerId==pair.Key && DungeonFinderEndpoints.MatchesRegistration(t,pair.Value))) Services.TryAdd(pair.Key,pair.Value);
                claims.ServiceQueues.Clear();
            }
            instance.PremadeAssistants.UnionWith(run.PremadeAssistants ?? instance.Assistants.Select(a => a.Id).ToArray());
            foreach(var candidate in run.Humans??[])instance.Humans[candidate.CharacterId]=candidate;
            instance.Late.UnionWith(run.Late??[]);
            instance.Leader=run.Leader;instance.Closed=run.Closed;
            foreach (var id in run.Roster.Keys) Assigned.Add(id, instance);
        }
        loaded = true;
    }

    public static async Task SaveAsync(IrlmmoDbContext db, CancellationToken ct)
    {
        var runs = Assigned.Values.Distinct().Select(instance => new FoundRun(instance.Id, instance.Dungeon.Id,
            Assigned.Where(member => member.Value == instance)
                .ToDictionary(member => member.Key, member => instance.Roster[member.Key]),
            instance.Assistants.Where(assistant => Assigned.GetValueOrDefault(assistant.SummonerCharacterId) == instance)
                .ToArray(),instance.Humans.Values.ToArray(),instance.Late.ToArray(),instance.Closed,instance.Leader,instance.Claims,instance.PremadeAssistants.ToArray(),
                instance.SavedClaims.Count==0?null:instance.SavedClaims)).ToArray();
        var activeServices=Tickets.Where(t=>Services.TryGetValue(t.OwnerId,out var s) &&
            DungeonFinderEndpoints.MatchesRegistration(t,s))
            .ToDictionary(t=>t.OwnerId,t=>Services[t.OwnerId]);
        var json = JsonSerializer.Serialize(new FinderState(Tickets.ToArray(), runs, PreferredRoles,activeServices), Json);
        try
        {
            if (!db.Database.IsRelational())
            {
                var state = await db.Set<DungeonFinderStateEntity>().SingleAsync(row => row.Id == 1, ct);
                state.StateJson = json;
                await db.SaveChangesAsync(ct);
                return;
            }
            if(await db.Set<DungeonFinderStateEntity>().Where(row => row.Id == 1)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.StateJson, json), ct)!=1)throw new InvalidOperationException("Missing dungeon finder state.");
        }
        catch
        {
            loaded = false;
            throw;
        }
    }

    private sealed record FinderState(DungeonFinderTicket[]? Tickets, FoundRun[]? Runs,
        Dictionary<Guid, GroupFinderRole>? PreferredRoles, Dictionary<Guid,DungeonClaims.Registration>? Services=null);
    private sealed record FoundRun(Guid Id, string DungeonId, Dictionary<Guid, DungeonFinderCharacter> Roster,
        DungeonFinderAssistant[]? Assistants = null, GroupFinderCandidate[]? Humans=null, Guid[]? Late=null, bool Closed=false, Guid Leader=default,DungeonClaims? Claims=null, Guid[]? PremadeAssistants=null, Dictionary<string,DungeonClaims>? OtherMaps=null);

    public static DungeonFinderTicket? Ticket(Guid id) =>
        Tickets.FirstOrDefault(ticket => ticket.Members.Any(member => member.CharacterId == id));
}
