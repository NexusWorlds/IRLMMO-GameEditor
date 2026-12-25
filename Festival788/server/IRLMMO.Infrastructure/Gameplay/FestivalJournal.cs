using IRLMMO.Authoring;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Gameplay;

// Activity receipts are committed on the same connection as the authoritative action.
// One edition spans Test, Pre-Release and Published, just like real first-clear rewards.
public static class FestivalJournal
{
    public sealed record Season(string Edition,Frostlight.Calendar Calendar,string? Entry,
        FestivalQuest[] Quests,string Forest,string Factory);
    public static volatile Season? Current;
    public static volatile bool Ready;
    public static Season? Open(DateTimeOffset at)=>Current is {} s&&s.Calendar.Open(at)?s:null;
    public static void Schema(IrlmmoDbContext db){
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS festival_receipts(
              player uuid NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
              edition text NOT NULL, kind text NOT NULL, source text NOT NULL, at_utc timestamptz NOT NULL,
              PRIMARY KEY(player,edition,kind,source));
            CREATE INDEX IF NOT EXISTS festival_activity_time ON festival_receipts(player,edition,at_utc);
            CREATE TABLE IF NOT EXISTS festival_claims(
              player uuid NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
              edition text NOT NULL, cadence text NOT NULL, period_start timestamptz NOT NULL,
              quest text NOT NULL, tokens integer NOT NULL CHECK(tokens>0), paid_at timestamptz NOT NULL,
              PRIMARY KEY(player,edition,cadence,period_start));
            CREATE TABLE IF NOT EXISTS festival_titles(
              player uuid NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
              achievement text NOT NULL, title text NOT NULL, PRIMARY KEY(player,achievement));
            CREATE TABLE IF NOT EXISTS festival_title_selection(
              player uuid PRIMARY KEY REFERENCES characters(id) ON DELETE CASCADE, title text NOT NULL);
            """);
        foreach(var (kind,name) in FestivalRules.Labels){
            var key=FestivalRules.Stat(kind);
            db.Database.ExecuteSqlInterpolated($"""
                INSERT INTO lifetime_statistic_definitions
                (statistic_key,definition_version,name,description,category,unit,scope,display_order,is_enabled)
                VALUES({key},1,{name},{name},'Frostlight','count','character',500,false)
                ON CONFLICT DO NOTHING
                """);
        }
        Ready=true;
    }
    public static async Task Record(IrlmmoDbContext db,Guid player,string kind,string source,DateTimeOffset at,CancellationToken ct){
        if(Open(at) is not {} season||!db.Database.IsRelational())return;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO festival_receipts(player,edition,kind,source,at_utc)
            VALUES({player},{season.Edition},{kind},{source},{at}) ON CONFLICT DO NOTHING
            """,ct);
    }
    public sealed class CountRow{
        public string Kind {get;set;}="";
        public long Total {get;set;}
        public string Edition {get;set;}="";
    }
    public static async Task<Dictionary<string,long>> Counts(IrlmmoDbContext db,Guid player,CancellationToken ct){
        var rows=await db.Database.SqlQuery<CountRow>($"""
            SELECT kind AS "Kind",count(*) AS "Total",edition AS "Edition"
            FROM festival_receipts WHERE player={player} GROUP BY kind,edition
            """).ToListAsync(ct);
        var counts=rows.GroupBy(r=>r.Kind).ToDictionary(g=>FestivalRules.Stat(g.Key),g=>g.Sum(r=>r.Total));
        if(counts.ContainsKey(FestivalRules.Stat("builder_history")))
            counts[FestivalRules.Stat("build")]=Math.Max(1,counts.GetValueOrDefault(FestivalRules.Stat("build")));
        foreach(var past in rows.Select(r=>r.Edition).Distinct())counts["edition:"+past]=1;
        if(await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM character_companions WHERE character_id={player}
            AND companion_definition_id='buttons'
            """).AnyAsync(ct))counts[FestivalRules.Stat("buttons")]=1;
        return counts;
    }

    // Replay only unambiguous receipts. A wallet payout for playing a match does not prove a win.
    public static void Recover(IrlmmoDbContext db,Season s){
        if(s.Calendar.Start is not {} start||s.Calendar.End is not {} end)return;
        db.Database.ExecuteSqlInterpolated($"""
            INSERT INTO festival_receipts(player,edition,kind,source,at_utc)
            SELECT character_id,{s.Edition},'factory',run_id::text,awarded_at FROM dungeon_token_clears
              WHERE map_id={s.Factory} AND awarded_at>={start} AND awarded_at<{end}
            UNION ALL
            SELECT character_id,{s.Edition},'factory','first',awarded_at FROM dungeon_first_clears f
              WHERE f.map_id={s.Factory} AND f.item_id='world_boss_pet_cage_buttons'
              AND f.awarded_at>={start} AND f.awarded_at<{end}
              AND NOT EXISTS(SELECT 1 FROM dungeon_token_clears t WHERE t.character_id=f.character_id
                  AND t.map_id=f.map_id AND t.awarded_at>={start} AND t.awarded_at<{end})
            UNION ALL
            SELECT character_id,{s.Edition},'boss',client_action_id::text,created_at FROM currency_ledger
              WHERE currency_type='frostlight' AND source_type='frostlight_victory' AND amount>0
              AND created_at>={start} AND created_at<{end}
            UNION ALL
            SELECT player,{s.Edition},'tree',receipt,at_utc FROM season_project_entries
              WHERE split_part(edition,':',1)='frostlight' AND split_part(edition,':',3)={s.Edition}
              AND receipt LIKE 'donate:%' AND spirit>0 AND at_utc>={start} AND at_utc<{end}
            ON CONFLICT DO NOTHING
            """);
        // The durable builder roster has no delivery timestamps. It can prove participation
        // but must never manufacture progress in a current daily or weekly claim.
        db.Database.ExecuteSqlInterpolated($"""
            INSERT INTO festival_receipts(player,edition,kind,source,at_utc)
            SELECT c.id,{s.Edition},'builder_history','roster',{start}
            FROM guild_season_sites site
            CROSS JOIN LATERAL jsonb_each_text(site.data::jsonb->'Builders') b
            JOIN characters c ON c.id::text=b.key
            WHERE split_part(site.edition,':',1)='frostlight' AND split_part(site.edition,':',3)={s.Edition}
            AND b.value::bigint>0 ON CONFLICT DO NOTHING
            """);
    }
    public static async Task<string> SelectTitle(IrlmmoDbContext db,Guid id,string input,CancellationToken ct){
        var titles=await db.Database.SqlQuery<string>($"""
            SELECT DISTINCT title AS "Value" FROM festival_titles WHERE player={id} ORDER BY title
            """).ToListAsync(ct);
        if(input.Equals("off",StringComparison.OrdinalIgnoreCase)){
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM festival_title_selection WHERE player={id}",ct);
            return "Chat title hidden.";
        }
        var name=titles.FirstOrDefault(t=>t.Equals(input,StringComparison.OrdinalIgnoreCase));
        if(name==null)return titles.Count==0?"No titles yet. Open character achievements to check progress.":
            "Use !title followed by an earned title or off. "+string.Join(", ",titles);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO festival_title_selection(player,title) VALUES({id},{name})
            ON CONFLICT(player) DO UPDATE SET title=excluded.title
            """,ct);
        return "Chat title equipped · "+name;
    }
}
