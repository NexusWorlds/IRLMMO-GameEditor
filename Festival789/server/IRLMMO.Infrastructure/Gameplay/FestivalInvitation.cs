using System.Text.Json.Nodes;
using IRLMMO.Authoring;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Gameplay;

public static class FestivalInvitation
{
    public static string? Edition(DateTimeOffset now) =>
        FestivalJournal.Open(now) is { Entry: { Length: > 0 }, Calendar.StaffOnly: false } season
            ? season.Edition : null;

    // Keep the edition with the quest row even while active. A changed start date
    // or a temporary shutdown must never reset this quest or issue a second reward.
    public static string Stamp(string snapshot, string edition, int? tokens = null)
    {
        var data = JsonNode.Parse(snapshot)!.AsObject();
        data["festivalEdition"] = edition;
        data["festivalTokens"] = tokens ?? WorldObjectiveCatalog.InvitationTokens;
        return data.ToJsonString();
    }

    public static bool Current(string snapshot, DateTimeOffset now) =>
        Edition(now) is { } edition && JsonNode.Parse(snapshot)?["festivalEdition"]?.ToString() == edition;

    public static FestivalQuest? Route(string key, DateTimeOffset now) =>
        FestivalJournal.Open(now)?.Quests.FirstOrDefault(q => key == "festival." + q.Id);

    public static bool CurrentRoute(CharacterObjectiveEntity row, DateTimeOffset now)
    {
        if (FestivalJournal.Open(now) is not {} season || Route(row.ObjectiveDefinitionKey, now) is not {} q) return false;
        return row.CreatedAt >= FestivalRules.Start(now, q.Cadence=="Weekly")
            && JsonNode.Parse(row.ClaimResultSnapshot)?["festivalEdition"]?.ToString() == season.Edition;
    }

    // A claim from 788 also uses this receipt. Never reopen a paid period on upgrade.
    internal static async Task<bool> CanOffer(IrlmmoDbContext db, Guid id, WorldObjectiveDefinition definition,
        DateTimeOffset now, CancellationToken ct)
    {
        if (FestivalJournal.Open(now) is not {} season || Route(definition.Key, now) is not {} q) return false;
        var start=FestivalRules.Start(now,q.Cadence=="Weekly");
        if (await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM festival_claims WHERE player={id} AND edition={season.Edition}
            AND cadence={q.Cadence} AND period_start={start}
            """).AnyAsync(ct)) return false;
        var keys=season.Quests.Where(r=>r.Cadence==q.Cadence).Select(r=>"festival."+r.Id).ToArray();
        var rows=await db.CharacterObjectives.AsNoTracking().Where(o=>o.CharacterId==id && o.CreatedAt>=start
            && keys.Contains(o.ObjectiveDefinitionKey)).ToListAsync(ct);
        return !rows.Any(row=>CurrentRoute(row,now));
    }

    // Read only the character's accepted objective windows. Use the existing activity receipts
    // so reconnects and repeated submissions cannot inflate quest progress.
    internal static async Task Synchronize(IrlmmoDbContext db, Guid id, IEnumerable<CharacterObjectiveEntity> rows,
        DateTimeOffset now, CancellationToken ct)
    {
        if (FestivalJournal.Open(now) is not {} season) return;
        foreach (var row in rows.Where(o=>o.Status=="active" && o.ObjectiveDefinitionKey.StartsWith("festival.",StringComparison.Ordinal)))
        {
            if (Route(row.ObjectiveDefinitionKey,now) is not {} q || !CurrentRoute(row,now)) continue;
            var count=await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM festival_receipts
                WHERE player={id} AND edition={season.Edition} AND kind={q.Activity} AND at_utc>={row.CreatedAt} AND at_utc<={now}
                """).SingleAsync(ct);
            var value=Math.Min(row.ProgressRequired,count);
            if(value<=row.ProgressCurrent)continue;
            row.ProgressCurrent=value;
            row.UpdatedAt=now;
            if(value>=row.ProgressRequired){row.Status="completed";row.CompletedAt=now;}
        }
    }

    internal static Task<bool> Paid(IrlmmoDbContext db, Guid id, string edition, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM festival_claims WHERE player={id} AND edition={edition}
            AND cadence='Invitation' AND period_start={DateTimeOffset.UnixEpoch}
            """).AnyAsync(ct);

    // Called inside the normal serializable objective claim transaction.
    internal static async Task<bool> Credit(IrlmmoDbContext db, Guid id, string edition, DateTimeOffset now, CancellationToken ct,
        FestivalQuest? route = null)
    {
        if ((route == null ? Edition(now) : FestivalJournal.Open(now)?.Edition) != edition) return false;
        var key = route == null ? WorldObjectiveCatalog.FestivalInvitationKey : "festival."+route.Id;
        if (route != null && Route(key,now) != route) return false;
        var amount = route?.Tokens ?? WorldObjectiveCatalog.InvitationTokens;
        var cadence = route?.Cadence ?? "Invitation";
        var start = route == null ? DateTimeOffset.UnixEpoch : FestivalRules.Start(now, cadence=="Weekly");
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO festival_claims(player,edition,cadence,period_start,quest,tokens,paid_at)
            VALUES({id},{edition},{cadence},{start},{key},{amount},{now})
            ON CONFLICT DO NOTHING
            """,ct);
        if (inserted != 1) return false;
        var wallet = await db.CharacterCurrencyBalances.SingleOrDefaultAsync(
            x => x.CharacterId == id && x.CurrencyType == Frostlight.Currency, ct);
        if (wallet == null)
        {
            wallet = new CharacterCurrencyBalanceEntity { CharacterId = id, CurrencyType = Frostlight.Currency };
            db.CharacterCurrencyBalances.Add(wallet);
        }
        FrostlightWallet.Stage(db, wallet, amount, Guid.NewGuid(), "festival_quest", key, now);
        return true;
    }
}
