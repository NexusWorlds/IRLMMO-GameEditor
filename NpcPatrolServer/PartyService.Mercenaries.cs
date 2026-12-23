using System.Data;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Party;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Housing;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Party;

public sealed record MercenaryLine(Guid Id, int Periods, int Paid);
public sealed record MercenaryRequest(Guid ActionId, Guid CharacterId, string Action, string? Role,
    MercenaryLine[]? Lines, long Cost, bool Tavern);

public sealed partial class PartyService
{
    public async Task<object> MercenariesAsync(AuthenticatedCharacterContext context, MercenaryRequest request, CancellationToken ct)
    {
        static object Error(string message) => new { error = message };
        var owner = context.Character.Id;
        if (request.CharacterId != owner || request.ActionId == Guid.Empty ||
            request.Action is not ("sync" or "hire" or "dismiss" or "renew"))
            return Error("Refresh your character and try again.");
        var rules = MercenaryRules.Current;
        var hire = request.Action == "hire";
        var offer = rules.Roster.FirstOrDefault(x => x.Role == request.Role);
        var store = db.Set<MercenaryContractEntity>();
        if (hire && (offer == null || !await TavernAuthority.InsideAsync(db, context, ct)))
            return Error("Visit this mercenary in the tavern to hire them.");
        if (!hire && request.Action == "sync" && !request.Tavern && !await store.AnyAsync(x => x.CharacterId == owner, ct))
            return new { contracts = Array.Empty<object>() };

        using var gate = await DungeonFinderPartyInvites.LockAsync(ct);
        if (hire && request.Cost != rules.HireGold) return Error("The hire price changed. Check the new price.");
        if (hire && !await db.CharacterCurrencyBalances.AnyAsync(x => x.CharacterId == owner
            && x.CurrencyType == EconomyPolicy.GoldCurrencyType && x.Balance >= rules.HireGold, ct))
            return Error("You don't have enough gold for this hire.");
        if ((hire || request.Action == "sync" && await store.AnyAsync(x => x.CharacterId == owner && x.Remaining > 0, ct))
            && await ActiveMembershipAsync(owner, ct) == null)
        {
            var created = await CreateAsync(context, request.ActionId, ct);
            if (!created.Success) return Error("A party could not be formed right now.");
        }
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var now = timeProvider.GetUtcNow();
        var party = await (from p in db.Parties join m in db.PartyMembers on p.Id equals m.PartyId
                           where m.CharacterId == owner && p.Status == PartyStatus.Active select p).SingleOrDefaultAsync(ct);
        var leader = party?.LeaderCharacterId == owner;
        var contracts = await store.Where(x => x.CharacterId == owner).OrderBy(x => x.StartedAt).ThenBy(x => x.Id).ToListAsync(ct);
        var partyId = party?.Id ?? Guid.Empty;
        var seats = await db.PartyAssistants.Where(x => x.PartyId == partyId).ToListAsync(ct);
        var humans = await db.PartyMembers.CountAsync(x => x.PartyId == partyId, ct);
        var fighting = await MercenaryClock.FightingAsync(db, owner, ct);
        var assigned = await MercenaryClock.AssignedAsync(db, owner, ct);
        var changed = false;
        var lines = request.Lines ?? [];
        var selected = new List<(MercenaryContractEntity Contract, int Periods)>();
        long cost = 0;
        if (hire)
        {
            if (!leader) return Error("Only the party leader can hire mercenaries.");
            if (fighting || assigned != null || !await TavernAuthority.InsideAsync(db, context, ct))
                return Error("Finish the encounter and return to the tavern first.");
            if (contracts.Any(x => x.Role == offer!.Role) ||
                seats.Any(x => x.Origin == MercenaryRules.Origin && x.AssistantRoleKey == offer!.Role))
                return Error("This mercenary is already under contract.");
            if (humans + seats.Count >= PartyPolicy.MaximumMembers) return Error("Your party is full.");
            cost = rules.HireGold;
            var contract = new MercenaryContractEntity
            {
                Id = Guid.NewGuid(), CharacterId = owner, Role = offer!.Role, StartedAt = now,
                PeriodSeconds = rules.Minutes * 60, Remaining = rules.Minutes * 60, Limit = rules.MaxPeriods
            };
            contracts.Insert(0, contract);
        }
        if (request.Action is "dismiss" or "renew")
        {
            if (fighting) return Error("Finish the fight first.");
            if (lines.Length is < 1 or > 4 || lines.Any(x => x == null) || lines.Select(x => x.Id).Distinct().Count() != lines.Length)
                return Error("Choose one or more contracts.");
            foreach (var line in lines)
            {
                var contract = contracts.SingleOrDefault(x => x.Id == line.Id);
                if (contract == null || contract.Paid != line.Paid)
                    return Error("A contract changed. Check the list again.");
                selected.Add((contract, line.Periods));
                if (request.Action == "dismiss") continue;
                if (!contract.CanExtend(line.Periods, line.Paid)) return Error("That contract cannot be extended again.");
                cost += (long)rules.RenewGold * line.Periods;
            }
        }
        if (request.Cost != cost) return Error("The quote changed. Review your contracts again.");
        if (cost > 0)
        {
            var payment = await new GoldTransactionAuthority(db).DebitAsync(owner, cost,
                "mercenary_" + request.Action, request.ActionId.ToString("N"), request.ActionId,
                new { request.Role, lines }, now, ct);
            if (!payment.Success) return Error(payment.Message);
            if (payment.ResultCode == "gold_mutation_replayed") return Error("Already processed. Refresh your contracts.");
        }

        if (hire) store.Add(contracts[0]);
        // Change the group only after every line and the single payment have succeeded.
        foreach (var (contract, periods) in selected)
        {
            if (request.Action == "renew") contract.Extend(periods);
            else { store.Remove(contract); contracts.Remove(contract); }
        }

        // Run the zero-time transition immediately when the player leaves combat.
        foreach (var c in contracts.ToArray())
            if (c.Tick(0, false, fighting)) { store.Remove(c); contracts.Remove(c); }

        foreach (var seat in seats.Where(x => x.SummonerCharacterId == owner && x.Origin == MercenaryRules.Origin).ToArray())
        {
            var contract = contracts.FirstOrDefault(x => x.Id == seat.Id);
            if (contract != null && contract.FinalSeconds < 0 && (assigned == null || assigned.Contains(seat.Id))) continue;
            db.Remove(seat);
            seats.Remove(seat);
            changed = true;
        }
        var profile = request.Tavern || contracts.Any(x => x.Remaining > 0 && seats.All(y => y.Id != x.Id))
            ? await profileResolver.ResolveAsync(owner, ct) : null;
        var level = Math.Clamp(profile?.Level ?? 1, 1, 50);
        if (leader && !fighting)
        {
            foreach (var c in contracts.Where(x => x.Remaining > 0))
            {
                if (humans + seats.Count >= PartyPolicy.MaximumMembers) break;
                if (assigned != null && !assigned.Contains(c.Id)) continue;
                if (seats.Any(x => x.Origin == MercenaryRules.Origin && x.AssistantRoleKey == c.Role)) continue;
                var definition = rules.Roster.Single(x => x.Role == c.Role);
                var seat = MercenarySeat(c.Id, definition, level, partyId, context, now);
                db.PartyAssistants.Add(seat);
                seats.Add(seat);
                changed = true;
            }
        }
        if (changed && party != null)
        {
            party.Revision++;
            party.UpdatedAt = now;
            AddAudit(partyId, hire ? "party_assistant_summoned" : "mercenary_seats_changed",
                context, context.UserId, owner, new { request.ActionId, request.Action, cost });
        }
        await db.SaveChangesAsync(ct);
        var gold = await db.CharacterCurrencyBalances.Where(x => x.CharacterId == owner && x.CurrencyType == EconomyPolicy.GoldCurrencyType)
            .Select(x => x.Balance).SingleOrDefaultAsync(ct);
        await transaction.CommitAsync(ct);
        if (changed && party != null) await NotifyPartyAsync(partyId, "party_assistants_changed", ct);

        var roster = new List<object>();
        foreach (var def in rules.Roster)
        {
            var avatar = request.Tavern ? await assistantAppearanceResolver.ResolveAsync(
                MercenarySeat(def.AvatarId, def, level, partyId, context, now), ct) : null;
            roster.Add(new { def.Role, def.Name, def.Definition.ClassId, def.Definition.DisplayRole,
                lines = request.Tavern ? def.Lines : Array.Empty<string>(), appearance = avatar });
        }
        var bartenderAppearance = request.Tavern
            ? EditorNpcAvatar.ForTavern(await db.NpcDefinitions.AsNoTracking()
                .Where(n => n.Id == "merrick_copperkeg" && n.IsEnabled)
                .Select(n => n.AppearanceJson).SingleOrDefaultAsync(ct))
            : null;
        return new
        {
            gold, fighting, roster, bartenderAppearance, rules.BartenderLines, rules.HireGold, rules.RenewGold, rules.Minutes, rules.MaxPeriods, rules.WarningMinutes,
            contracts = contracts.Select(c => new { c.Id, c.Role, c.Paid, c.Limit, c.PeriodSeconds, c.Remaining, c.FinalSeconds,
                paused = c.Remaining > 0 && seats.All(s => s.Id != c.Id) }).ToArray()
        };
    }

    private static PartyAssistantEntity MercenarySeat(Guid id, MercenaryOffer def, int level,
        Guid partyId, AuthenticatedCharacterContext context, DateTimeOffset now) => new()
    {
        Id = id, PartyId = partyId, SummonerCharacterId = context.Character.Id, SummonerUserId = context.UserId,
        ClientActionId = id, Origin = MercenaryRules.Origin, DisplayName = "[ai] " + def.Name,
        AssistantRoleKey = def.Role, ClassId = def.Definition.ClassId, Level = level, RoleOrdinal = 1,
        JoinedAt = now, StateVersion = 1, RowVersion = 1
    };
}
