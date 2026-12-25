using VancouverClock = IRLMMO.Authoring.VancouverClock;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

// Personal nodes have one durable row per character/map/placement, independent of finder runs.
// Day boundaries affect the quota only. The exact cooldown deadline always wins.
internal static class AdventureHarvestStore
{
    internal sealed class StaleClaim : Exception { }

    internal static void Schema(IrlmmoDbContext db) => db.Database.ExecuteSqlRaw("""
        CREATE TABLE IF NOT EXISTS adventure_harvest_timers (
            character_id uuid NOT NULL, map_id text NOT NULL, placement_id text NOT NULL,
            harvested_ms bigint NOT NULL, ready_ms bigint NOT NULL, day_count int NOT NULL,
            PRIMARY KEY (character_id,map_id,placement_id))
        """);

    internal sealed class TimerRow
    {
        public string Placement {get;set;}="";
        public long Harvested {get;set;}
        public long Ready {get;set;}
        public int DayCount {get;set;}
    }

    internal static Task<List<TimerRow>> Load(IrlmmoDbContext db,Guid viewer,string map,
        DateTimeOffset now,CancellationToken ct)
    {
        long midnight=VancouverClock.Midnight(now).ToUnixTimeMilliseconds();
        return db.Database.SqlQuery<TimerRow>($"""
            SELECT placement_id AS "Placement", harvested_ms AS "Harvested",
                   ready_ms AS "Ready", day_count AS "DayCount"
            FROM adventure_harvest_timers
            WHERE character_id={viewer} AND map_id={map}
              AND (ready_ms>{now.ToUnixTimeMilliseconds()} OR harvested_ms>={midnight})
            """).ToListAsync(ct);
    }

    internal static async Task<bool> Reserve(IrlmmoDbContext db,Guid viewer,string map,string placement,
        DateTimeOffset now,int seconds,int used,int limit,CancellationToken ct)
    {
        if (used<0 || (limit>0 && used>=limit)) return false;
        var at=now.ToUnixTimeMilliseconds();
        long ready=at+seconds*1000L;
        long midnight=VancouverClock.Boundary(at);
        // A stale room may know an older count. Never overwrite a newer claim or grant
        // twice, even if the other room's cooldown has already elapsed.
        var reserved=await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO adventure_harvest_timers
                (character_id,map_id,placement_id,harvested_ms,ready_ms,day_count)
            VALUES({viewer},{map},{placement},{at},{ready},{used+1})
            ON CONFLICT(character_id,map_id,placement_id) DO UPDATE
            SET harvested_ms=EXCLUDED.harvested_ms, ready_ms=EXCLUDED.ready_ms, day_count=EXCLUDED.day_count
            WHERE adventure_harvest_timers.ready_ms<=EXCLUDED.harvested_ms
              AND EXCLUDED.day_count = CASE
                  WHEN adventure_harvest_timers.harvested_ms>={midnight}
                  THEN adventure_harvest_timers.day_count+1 ELSE 1 END
            """,ct)==1;
        if(reserved&&FestivalJournal.Open(now)?.Forest==map)
            await FestivalJournal.Record(db,viewer,"gather",placement+":"+at,now,ct);
        return reserved;
    }
}

internal sealed partial class TestDungeonRun
{
    private Guid? loadedHarvestViewer;

    internal async Task LoadHarvestTimersAsync(IrlmmoDbContext db,DateTimeOffset now,bool entering,CancellationToken ct)
    {
        if (!layout.HasPersonalHarvests || (!entering && loadedHarvestViewer==Viewer)) return;
        var rows=await AdventureHarvestStore.Load(db,Viewer,layout.Map.Id,now,ct);
        foreach(var row in rows) RestoreHarvestTimer(row);
        loadedHarvestViewer=Viewer;
    }

    internal void RestoreHarvestTimer(AdventureHarvestStore.TimerRow row)
    {
        if (!layout.Markers.TryGetValue(row.Placement,out var node) || !layout.IsPersonalHarvest(node)) return;
        string key=ClaimKey(node);
        var previous=progress.Claims.Uses.GetValueOrDefault(key);
        if(previous!=null && previous.At>row.Harvested) return;
        // Keep this run's spawn index, including when another room supplied the timer.
        progress.Claims.Uses[key]=new(previous?.Count??0,row.Harvested,row.Ready){DayCount=row.DayCount};
    }
}
