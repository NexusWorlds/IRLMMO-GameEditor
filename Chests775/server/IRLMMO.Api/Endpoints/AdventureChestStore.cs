using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

// Timed chests follow the character even when a party splits or the zone room closes.
// One row per character and placement. The reward transaction also owns this write.
internal static class AdventureChestStore
{
    internal static void Schema(IrlmmoDbContext db) => db.Database.ExecuteSqlRaw("""
        CREATE TABLE IF NOT EXISTS adventure_chest_timers (
            character_id uuid NOT NULL, map_id text NOT NULL, placement_id text NOT NULL,
            opened_ms bigint NOT NULL, ready_ms bigint NOT NULL,
            PRIMARY KEY (character_id,map_id,placement_id))
        """);

    internal sealed class TimerRow
    {
        public string Placement { get; set; } = "";
        public long Opened { get; set; }
        public long Ready { get; set; }
    }

    internal static Task<List<TimerRow>> Load(IrlmmoDbContext db, Guid viewer, string map,
        DateTimeOffset now, CancellationToken ct) => db.Database.SqlQuery<TimerRow>($"""
        SELECT placement_id AS "Placement", opened_ms AS "Opened", ready_ms AS "Ready"
        FROM adventure_chest_timers
        WHERE character_id={viewer} AND map_id={map} AND ready_ms>{now.ToUnixTimeMilliseconds()}
        """).ToListAsync(ct);

    internal static async Task<bool> Reserve(IrlmmoDbContext db, Guid viewer, string map, string marker,
        DateTimeOffset now, int seconds, CancellationToken ct)
    {
        var opened=now.ToUnixTimeMilliseconds();
        var ready=opened+seconds*1000L;
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO adventure_chest_timers(character_id,map_id,placement_id,opened_ms,ready_ms)
            VALUES({viewer},{map},{marker},{opened},{ready})
            ON CONFLICT(character_id,map_id,placement_id) DO UPDATE
            SET opened_ms=EXCLUDED.opened_ms, ready_ms=EXCLUDED.ready_ms
            WHERE adventure_chest_timers.ready_ms<=EXCLUDED.opened_ms
            """,ct)==1;
    }
}

internal sealed partial class TestDungeonRun
{
    private Guid? loadedChestViewer;
    internal async Task LoadChestTimersAsync(IrlmmoDbContext db, DateTimeOffset now, bool entering, CancellationToken ct)
    {
        if (!layout.HasTimedChests || (!entering && loadedChestViewer == Viewer)) return;
        var rows=await AdventureChestStore.Load(db,Viewer,layout.Map.Id,now,ct);
        foreach (var row in rows)
        {
            if (!layout.Markers.TryGetValue(row.Placement,out var marker) ||
                !PersonalChest(marker) || marker.Prize!.ChestDelay<=0) continue;
            var key=ClaimKey(marker);
            var previous=progress.Claims.Uses.GetValueOrDefault(key);
            if (previous==null || previous.Next<row.Ready)
                progress.Claims.Uses[key]=new(previous?.Count??1,row.Opened,row.Ready);
        }
        loadedChestViewer=Viewer;
    }
}
