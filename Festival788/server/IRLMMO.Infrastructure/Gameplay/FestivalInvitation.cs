using System.Text.Json.Nodes;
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
    public static string Stamp(string snapshot, string edition)
    {
        var data = JsonNode.Parse(snapshot)!.AsObject();
        data["festivalEdition"] = edition;
        data["festivalTokens"] = WorldObjectiveCatalog.InvitationTokens;
        return data.ToJsonString();
    }

    public static bool Current(string snapshot, DateTimeOffset now) =>
        Edition(now) is { } edition && JsonNode.Parse(snapshot)?["festivalEdition"]?.ToString() == edition;

    internal static Task<bool> Paid(IrlmmoDbContext db, Guid id, string edition, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM festival_claims WHERE player={id} AND edition={edition}
            AND cadence='Invitation' AND period_start={DateTimeOffset.UnixEpoch}
            """).AnyAsync(ct);

    // Called inside the normal serializable objective claim transaction.
    internal static async Task<bool> Credit(IrlmmoDbContext db, Guid id, string edition, DateTimeOffset now, CancellationToken ct)
    {
        const string key = WorldObjectiveCatalog.FestivalInvitationKey;
        const int amount = WorldObjectiveCatalog.InvitationTokens;
        if (Edition(now) != edition) return false;
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO festival_claims(player,edition,cadence,period_start,quest,tokens,paid_at)
            VALUES({id},{edition},'Invitation',{DateTimeOffset.UnixEpoch},{key},{amount},{now})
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
