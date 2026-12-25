using System.Globalization;
using IRLMMO.Core.Party;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Party;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static partial class DungeonFinderEndpoints
{
    internal static bool ReadyEnabled { get; set; }
    private static ILogger? finderLog;
    private const string UpdateRequired = "Everyone must update to Android build 718 or Windows 0.0.127 or newer to confirm.";
    private sealed record Notice(DateTimeOffset QueuedAt, int PartySize, string Reason, DateTimeOffset Until);
    private static readonly Dictionary<Guid, Notice> Notices = [];
    private static readonly Dictionary<Guid, string> Blockers = [];
    private static readonly HashSet<Guid> Unsupported = [];
    private static readonly Dictionary<Guid, DateTimeOffset> Expected = [];

    internal static bool Compatible(string platform, string version) => platform switch
    {
        "android" => int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out int build) && build >= 718,
        "windows" => Version.TryParse(version, out var v) && v.Revision < 0 && v >= new Version(0, 0, 127),
        _ => false
    };

    internal static void ResetPolling()
    {
        Starts.Clear();
        Offers.Clear();
        Expected.Clear();
        Unsupported.Clear();
        Blockers.Clear();
        Notices.Clear();
        DungeonFinderRegistry.NextMatchAt = default;
    }

    private static void Notify(DungeonFinderTicket ticket, string reason)
    {
        var notice = new Notice(ticket.QueuedAt, ticket.Members.Count, reason, DateTimeOffset.UtcNow.AddMinutes(10));
        foreach (var id in ticket.HumanIds()) Notices[id] = notice;
        ClearTicket(ticket);
        finderLog?.LogInformation("Dungeon finder stopped {Dungeon} for {Count} humans. {Reason}",
            ticket.SelectedDungeonId, ticket.HumanIds().Count(), reason);
    }

    private static void ClearTicket(DungeonFinderTicket ticket)
    {
        if (RegistrationFor(ticket) != null)
            DungeonFinderRegistry.Services.Remove(ticket.OwnerId);
        Offers.Remove(ticket.OwnerId);
        Starts.Remove(ticket.OwnerId);
        Blockers.Remove(ticket.OwnerId);
        foreach (var member in ticket.HumanIds()) Expected.Remove(member);
    }

    internal static bool Expired(DungeonFinderTicket ticket, DateTimeOffset now)
    {
        return ticket.ReadyCheck != null && ticket.HumanIds().Any(id=>Stale(id,ticket.QueuedAt,now));
    }

    private static bool Stale(Guid id, DateTimeOffset queuedAt, DateTimeOffset now)
    {
        Expected.TryAdd(id, queuedAt);
        var last = DungeonFinderRegistry.Seen.GetValueOrDefault(id);
        if (last < Expected[id]) last = Expected[id];
        return now - last >= TimeSpan.FromSeconds(90);
    }

    // Combat can temporarily suspend Finder polling. Extend the disconnect grace
    // for that player only. A real, recent poll is still required for matching.
    private static async Task<bool> PlayingAsync(IrlmmoDbContext db, WorldBossLobbyPlayers players,
        Guid id, DateTimeOffset now, CancellationToken ct)
    {
        if (!await AllActiveAsync(db,[id],now,ct)) return false;
        if (ArenaService.Active?.Busy(id)==true ||
            await players.ReadyBlockerAsync(id,ct) is "world_boss_ready_combat" or "world_boss_ready_trade") return true;
        var recent=now.AddSeconds(-60);
        return await (from p in db.CombatParticipants.AsNoTracking()
                      join s in db.CombatSessions.AsNoTracking() on p.CombatSessionId equals s.Id
                      where p.CharacterId==id && s.ClosedAt>recent
                      select s.Id).AnyAsync(ct);
    }

    // Expire before recording a reconnect, even when no other players have been polling.
    private static async Task<bool> PulseAsync(IrlmmoDbContext db, Guid id, HttpRequest request,
        WorldBossLobbyPlayers players, DateTimeOffset now, CancellationToken ct)
    {
        foreach (var idToRemove in Notices.Where(pair => pair.Value.Until <= now).Select(pair => pair.Key).ToArray())
            Notices.Remove(idToRemove);
        var expired = DungeonFinderRegistry.Tickets.Where(t => Expired(t, now)).ToArray();
        bool removed=false;
        foreach (var ticket in expired)
        {
            foreach (var member in ticket.HumanIds().Where(m=>Stale(m,ticket.QueuedAt,now)))
                if (await PlayingAsync(db,players,member,now,ct)) Expected[member]=now;
            if (!Expired(ticket,now)) continue;
            removed=true;
            Notify(ticket, "Queue expired because a player disconnected. Regroup and queue again.");
            DungeonFinderRegistry.Tickets.Remove(ticket);
        }
        if (removed) await DungeonFinderRegistry.SaveAsync(db, ct);
        var compatible = Compatible(request.Headers["X-IRLMMO-Platform"].ToString(),
            request.Headers["X-IRLMMO-Version"].ToString());
        if (DungeonFinderRegistry.Ticket(id) != null)
        {
            DungeonFinderRegistry.Seen[id] = now;
            if (compatible ? Unsupported.Remove(id) : Unsupported.Add(id))
                DungeonFinderRegistry.NextMatchAt = default;
        }
        return compatible;
    }

    private static DungeonFinderTicket WithConsent(DungeonFinderTicket? previous, DungeonFinderTicket ticket,
        PlayerSet party, DateTimeOffset now)
    {
        // Shared adventures travel as one party even when legacy dungeon queues use instant admission.
        var adventure = ticket.SelectedDungeonId is { } id &&
            PublishedDungeonCatalog.All.Any(d => d.Id == id && d.Layout.Map.Zone != null);
        if (!ReadyEnabled && !adventure && RegistrationFor(ticket)==null)
            return ticket.ReadyCheck == null ? ticket : ticket with { ReadyCheck = null };
        var check = DungeonReadyCheck.Refresh(previous, ticket, party.Players.Select(p =>
            new DungeonReadyPlayer(p.CharacterId, p.ClassId, p.Roles.ToArray(), null)), previous == null);
        if (ReferenceEquals(check, ticket.ReadyCheck)) return ticket;
        if (previous != null)
            foreach (var departed in previous.HumanIds().Except(ticket.HumanIds())) Expected.Remove(departed);
        foreach (var player in check.Players)
        {
            Notices.Remove(player.Id);
            if (previous == null || !previous.HumanIds().Contains(player.Id))
            {
                Expected[player.Id] = now;
                DungeonFinderRegistry.Seen.Remove(player.Id);
                Unsupported.Remove(player.Id);
            }
        }
        return ticket with { ReadyCheck = check };
    }

    internal static object? ReadyView(DungeonFinderTicket ticket, Guid id)
    {
        var check = ticket.ReadyCheck;
        if (check == null || check.Players.SingleOrDefault(p => p.Id == id) is not { } caller) return null;
        return new
        {
            check.Id,
            leader = ticket.OwnerId == id,
            confirmed = caller.Selection.HasValue,
            roles = caller.Roles.Select(GroupFinderLobby.RoleKey),
            role = GroupFinderLobby.RoleKey(caller.Selection ?? ticket.Members.Single(m => m.CharacterId == id).PreferredRole),
            ready = check.Players.Count(p => p.Selection.HasValue),
            total = check.Players.Length
        };
    }

    private static async Task<IResult> ReadyAsync(Input input, AuthenticatedCharacterContext context,
        IrlmmoDbContext db, PartyService parties, WorldBossLobbyPlayers players, DateTimeOffset now, CancellationToken ct)
    {
        var id = context.Character.Id;
        if (await RefreshTicketsAsync(db, now, ct)) await DungeonFinderRegistry.SaveAsync(db, ct);
        var ticket = DungeonFinderRegistry.Ticket(id);
        if (ticket?.ReadyCheck is not { } check || input.ReadyCheckId != check.Id ||
            !check.Players.Any(p => p.Id == id) || (DungeonFinderRegistry.Assigned.ContainsKey(id) && RegistrationFor(ticket)==null) ||
            OfferView(ticket, id) != null)
            return Error("ready_expired", "That ready check has ended or changed. Refresh the finder.");
        if (input.Action == "declineReady")
        {
            if (ticket.OwnerId == id || ticket.PartyId == null)
                return Error("leader", "The leader can cancel the queue instead.");
            var result = await parties.LeaveAsync(context, ct);
            if (!result.Success) return Error(result.ErrorCode!, result.Message!, result.StatusCode);
        }
        else
        {
            var confirmed = check.Confirm(id, check.Id, input.Role);
            if (confirmed == null) return Error("dungeon_role_unavailable", "Choose an available role.", 400);
            if (!ReferenceEquals(check, confirmed))
                finderLog?.LogInformation("Finder {Dungeon} confirmed {Count}/{Total} humans, selected role {Role}",
                    ticket.SelectedDungeonId, confirmed.Players.Count(p => p.Selection.HasValue),
                    confirmed.Players.Length, input.Role);
            DungeonFinderRegistry.PreferredRoles[id] = confirmed.Players.Single(p => p.Id == id).Selection!.Value;
            DungeonFinderRegistry.Tickets[DungeonFinderRegistry.Tickets.IndexOf(ticket)] =
                ticket with { ReadyCheck = confirmed };
        }
        await MatchAsync(db, players, now, true, ct);
        await DungeonFinderRegistry.SaveAsync(db, ct);
        return Results.Ok(View(id));
    }

    internal static async Task<bool> AllActiveAsync(IrlmmoDbContext db, Guid[] ids, DateTimeOffset now, CancellationToken ct)
    {
        // A recent heartbeat can outlive a logout or a character switch.
        var active = await (from user in db.DomainUsers.AsNoTracking()
            join session in db.AuthSessions.AsNoTracking() on user.Id equals session.UserId
            where user.AccountStatus == "active" && user.SelectedCharacterId.HasValue
                && ids.Contains(user.SelectedCharacterId.Value) && !session.PortalOnly
                && !session.RevokedAt.HasValue && session.ExpiresAt > now
            select user.SelectedCharacterId).Distinct().CountAsync(ct);
        return active == ids.Length;
    }

    private static async Task<string?> BlockerAsync(IrlmmoDbContext db, DungeonFinderTicket ticket, WorldBossLobbyPlayers players,
        DateTimeOffset now, CancellationToken ct)
    {
        if (ticket.WaitingReason != null) return ticket.WaitingReason;
        var ids = ticket.HumanIds().ToArray();
        if (ticket.ReadyCheck != null && ids.Any(Unsupported.Contains)) return UpdateRequired;
        if ((ticket.ReadyCheck != null || ticket.Members.Count < DungeonFinderMatcher.PartySize)
            && ids.Any(id => DungeonFinderRegistry.Seen.GetValueOrDefault(id) < now.AddSeconds(-15)))
            return "Waiting for all players to connect to the dungeon finder.";
        if (ticket.ReadyCheck?.Complete == false) return "Waiting for all players to confirm participation and role.";
        if (ticket.ReadyCheck != null && !await AllActiveAsync(db, ids, now, ct))
            return "A party member must reconnect with their queued character.";
        foreach (var id in ids)
        {
            if (ArenaService.Active?.Busy(id)==true) return "Waiting for a player to finish an arena.";
            if (DungeonFinderRegistry.Assigned.TryGetValue(id,out var location))
            {
                if (location.Dungeon.Layout.Map.Zone==null || RegistrationFor(ticket)==null)
                    return "Waiting for a player to finish a dungeon.";
                if (!location.Arrived.TryGetValue(id,out var actor) || actor.Completed)
                    return "Waiting for a player to finish travelling.";
                if (actor.CombatEncounterId!=null) return "A party member must finish combat.";
            }
            var blocker = await players.ReadyBlockerAsync(id, ct);
            if (blocker == null) continue;
            return blocker switch
            {
                "world_boss_ready_combat" => "A party member must finish combat.",
                "world_boss_ready_trade" => "A party member must finish trading.",
                "world_boss_ready_ghost" => "A party member must return to life.",
                _ => "A party member is unavailable."
            };
        }
        return null;
    }

    private static void SetBlocker(DungeonFinderTicket ticket, string? reason)
    {
        if (Blockers.GetValueOrDefault(ticket.OwnerId) == reason) return;
        if (reason == null) Blockers.Remove(ticket.OwnerId);
        else Blockers[ticket.OwnerId] = reason;
        finderLog?.LogInformation("Dungeon finder {Dungeon} seats {Seats}, humans {Humans}, confirmed {Ready}. {Reason}",
            ticket.SelectedDungeonId, ticket.Members.Count, ticket.HumanIds().Count(),
            ticket.ReadyCheck?.Players.Count(p => p.Selection.HasValue), reason ?? "Ready for matching");
    }
}
