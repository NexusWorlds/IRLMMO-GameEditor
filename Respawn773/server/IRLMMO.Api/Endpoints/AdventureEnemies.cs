using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

// All access is serialized by DungeonFinderRegistry.Gate. Share tags only inside one map room.
// Neither individual viewer levels nor character data belong in the map package.
internal sealed partial class AdventureEnemies
{
    internal sealed record Tag(TestDungeonFight Fight, Dictionary<string,int> Levels);
    private readonly Dictionary<string,Tag> active=new(StringComparer.Ordinal);
    private DateTimeOffset nextSweep;
    internal Tag? At(string placement)=>active.GetValueOrDefault(placement);
    internal Dictionary<string,int> Locks()=>active.ToDictionary(p=>p.Key,p=>p.Value.Levels[p.Key]);

    internal void Track(TestDungeonFight fight,Dictionary<string,int> levels)
    {
        var tag=new Tag(fight,levels);
        foreach(var key in levels.Keys)active[key]=tag;
    }
    internal void Clear(Guid encounter)
    {
        foreach(var key in active.Where(p=>p.Value.Fight.EncounterId==encounter).Select(p=>p.Key).ToArray())
            active.Remove(key);
    }
    // Npgsql cannot translate the IReadOnlySet behind CombatSessionStatus.Live in a query.
    // Keep both filters in SQL, including the room's bounded list of encounter IDs.
    internal static IQueryable<Guid> LiveEncounterIds(IrlmmoDbContext db,Guid[] encounters) =>
        db.CombatSessions.AsNoTracking()
            .Where(s=>encounters.Contains(s.EncounterId) &&
                (s.Status==CombatSessionStatus.Preparing || s.Status==CombatSessionStatus.Active))
            .Select(s=>s.EncounterId);

    internal async Task Sweep(IrlmmoDbContext db,DateTimeOffset now,CancellationToken ct, TestDungeonLayout? map=null)
    {
        if(active.Count==0 || now<nextSweep)return;
        var encounters=active.Values.Select(t=>t.Fight.EncounterId).Distinct().ToArray();
        if (map?.RespawnDelays == null)
        {
            var live=await LiveEncounterIds(db,encounters).ToArrayAsync(ct);
            foreach(var id in encounters.Where(id=>!live.Contains(id)))Clear(id);
        }
        else
        {
            // Any observer can settle a finished fight, even if the original party left.
            var rows = await db.CombatSessions.AsNoTracking()
                .Where(s => encounters.Contains(s.EncounterId))
                .Select(s => new { s.EncounterId, s.Status, s.ClosedAt }).ToArrayAsync(ct);
            foreach (var id in encounters)
            {
                var row = rows.FirstOrDefault(s => s.EncounterId == id);
                if (row != null && CombatSessionStatus.Live.Contains(row.Status)) continue;
                if (row?.Status == CombatSessionStatus.Victory)
                    Victory(map, id, row.ClosedAt ?? now);
                Clear(id);
            }
        }
        nextSweep=now.AddSeconds(1);
    }

    // Resolve the same definition and stable percentile as overworld spawns. An indoor zone
    // has no geographic home distance, so the policy uses the current active-class frontier.
    internal static int Project(CreatureDefinitionEntity definition,string map,string placement,int level)
    {
        var bytes=SHA256.HashData(Encoding.UTF8.GetBytes($"adventure/{map.Length}:{map}/{placement}"));
        return CreatureRangeZonePolicy.Resolve(definition,new Guid(bytes.AsSpan(0,16)),level,null,null,0,0).ProjectedCreatureLevel;
    }
    private sealed class Catalog
    {
        internal DateTimeOffset Refresh;
        internal Dictionary<string,CreatureDefinitionEntity> Definitions=new();
        internal readonly Dictionary<int,Dictionary<string,int>> ByLevel=[];
    }
    private static readonly ConditionalWeakTable<TestDungeonLayout,Catalog> catalogues=new();
    internal static async Task<Dictionary<string,int>> Levels(IrlmmoDbContext db,TestDungeonLayout layout,
        int level,DateTimeOffset now,CancellationToken ct)
    {
        var cache=catalogues.GetValue(layout,_=>new Catalog());
        var enemies=layout.Map.Objects.Where(o=>o.IsHostileEnemy);
        if(!layout.Map.EventMap){
            level=Math.Max(1,level);
            if(!cache.ByLevel.TryGetValue(level,out var scaled))
                cache.ByLevel[level]=scaled=enemies.ToDictionary(o=>o.Id,_=>level);
            return scaled;
        }
        string Key(TestDungeonLayout.Placement obj)=>layout.Content[obj.ContentId!].GetProperty("creatureDefinitionId").GetString()!;
        if(now>=cache.Refresh){
            var keys=enemies.Select(Key).Distinct().ToArray();
            cache.Definitions=keys.Length==0?new():await db.CreatureDefinitions.AsNoTracking()
                .Where(d=>keys.Contains(d.Id)&&d.IsEnabled).ToDictionaryAsync(d=>d.Id,ct);
            cache.ByLevel.Clear();
            cache.Refresh=now.AddMinutes(1);
        }
        if(!cache.ByLevel.TryGetValue(level,out var result)){
            result=enemies.ToDictionary(o=>o.Id,o=>cache.Definitions.TryGetValue(Key(o),out var def)
                ?Project(def,layout.Map.Id,o.Id,level):Math.Max(1,level));
            cache.ByLevel[level]=result;
        }
        return result;
    }
}

internal sealed partial class TestDungeonRun
{
    internal AdventureEnemies? RoomEnemies;
    internal int AdventureViewerLevel;
    private int sentLevel;
    private DateTimeOffset nextLevels;
    internal Dictionary<string,int>? AdventureLevels;
    internal async Task ProjectEnemies(IrlmmoDbContext db,AdventureEnemies enemies,
        DateTimeOffset now,bool entering,CancellationToken ct)
    {
        RoomEnemies=enemies;
        await enemies.Sweep(db,now,ct,layout);
        enemies.ReturnDue(layout, now);
        AdventureLevels=null;
        if(entering || sentLevel!=AdventureViewerLevel || now>=nextLevels){
            AdventureLevels=await AdventureEnemies.Levels(db,layout,AdventureViewerLevel,now,ct);
            sentLevel=AdventureViewerLevel;
            nextLevels=now.AddSeconds(4);
        }
    }
    internal async Task<string?> AssistAdventure(CombatSessionService combat,
        AdventureEnemies.Tag tag,Guid characterId,DateTimeOffset now,CancellationToken ct)
    {
        var fight=tag.Fight;
        if(layout.Map.Zone==null || RoomEnemies==null || CombatEncounterId!=null ||
            tag.Levels.Keys.Any(EnemyGone) || !ReferenceEquals(RoomEnemies.At(tag.Levels.Keys.First()),tag))
            return "That fight is no longer available.";
        var result=await combat.JoinAdventureAsync(characterId,fight.EncounterId,fight.SpawnId,now,ct);
        if(!result.Success || result.Session?.CombatSessionId!=fight.CombatSessionId)return result.Message;
        CombatEncounterId=fight.EncounterId;
        CombatPlacements=tag.Levels.Keys.ToArray();
        return null;
    }
}
