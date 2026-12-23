using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Housing;
using IRLMMO.Core.Villages;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Stores;
using IRLMMO.Infrastructure.Villages;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IRLMMO.Infrastructure.Housing;

public sealed partial class HomeAuthorityService
{
    public async Task<HomeOperationResult<HomeInstanceView>> JoinRealtimeAsync(
        AuthenticatedCharacterContext context,
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        return await executor.ExecuteAsync("join_home_realtime", async ct =>
        {
            var instance = await db.HomeInstances.FirstOrDefaultAsync(item => item.Id == instanceId, ct);
            if (instance is null || !HomeInstanceStatus.OpenStates.Contains(instance.State))
            {
                return HomeOperationResult<HomeInstanceView>.Rejected(
                    "home_instance_not_found",
                    "The home instance is not open.",
                    StatusCodes.Status404NotFound);
            }
            await rowLocks.LockHomeAsync(instance.HomeId, ct);
            await rowLocks.LockOpenInstanceAsync(instance.HomeId, ct);
            await rowLocks.LockWorldStateAsync(context.Character.Id, ct);
            await rowLocks.LockOccupantsAsync(instance.Id, ct);
            instance = await db.HomeInstances.FirstAsync(item => item.Id == instanceId, ct);

            var occupant = await db.HomeOccupants.FirstOrDefaultAsync(item =>
                item.InstanceId == instance.Id
                && item.UserId == context.UserId
                && item.CharacterId == context.Character.Id
                && item.LeftAt == null,
                ct);
            if ((instance.ActiveFloorPlanDefinitionKey is GuildHallPlan.Key or TavernPlan.Key) &&
                (occupant is null || !await GuildHallAuthority.MayStayAsync(db, instance, occupant, ct)))
                return HomeOperationResult<HomeInstanceView>.Rejected("home_access_revoked",
                    "This indoor session has ended. Return to the map.", 403);
            if (occupant is null)
            {
                return HomeOperationResult<HomeInstanceView>.Rejected(
                    "home_occupant_not_authorized",
                    "The selected character is not an occupant of this home instance.",
                    StatusCodes.Status403Forbidden);
            }

            var world = await EnsureWorldStateAsync(context.Character.Id, now, ct);
            var fightingInHall=instance.ActiveFloorPlanDefinitionKey==GuildHallPlan.Key &&
                world.WorldState==CharacterWorldState.InCombat && world.ActiveEncounterId.HasValue;
            if (occupant.Role == HomeOccupantRole.Owner)
            {
                if (instance.OwnerUserId != context.UserId || instance.OwnerCharacterId != context.Character.Id)
                {
                    return HomeOperationResult<HomeInstanceView>.Rejected(
                        "home_owner_mismatch",
                        "The selected character is not the owner occupant.",
                        StatusCodes.Status403Forbidden);
                }
                if (instance.State == HomeInstanceStatus.OwnerReconnect
                    && instance.OwnerReconnectExpiresAt.HasValue
                    && instance.OwnerReconnectExpiresAt < now)
                {
                    await CloseInstanceCoreAsync(instance, "owner_reconnect_expired", now, ct);
                    return HomeOperationResult<HomeInstanceView>.Rejected(
                        "home_reconnect_expired",
                        "The owner reconnect window expired. Enter the home again from its GPS location.",
                        StatusCodes.Status409Conflict);
                }
                return HomeOperationResult<HomeInstanceView>.Accepted(
                    await ResumeOwnerCoreAsync(instance, context, world, now, ct));
            }

            if (occupant.Role != HomeOccupantRole.Guest || instance.State != HomeInstanceStatus.Open)
            {
                return HomeOperationResult<HomeInstanceView>.Rejected(
                    "home_guest_reconnect_unavailable",
                    "Guest access is unavailable while the owner is disconnected or the home is closing.",
                    StatusCodes.Status409Conflict);
            }
            if (occupant.ConnectionState == HomeOccupantConnectionState.Reconnecting
                && occupant.ReconnectExpiresAt.HasValue
                && occupant.ReconnectExpiresAt < now)
            {
                occupant.ConnectionState = HomeOccupantConnectionState.Ejected;
                occupant.LeftAt = now;
                occupant.LeaveReason = "guest_reconnect_expired";
                await GuildHallAuthority.DepartedAsync(db, instance, occupant, now, ct);
                occupant.ReconnectExpiresAt = null;
                occupant.StateVersion = checked(occupant.StateVersion + 1);
                occupant.RowVersion = checked(occupant.RowVersion + 1);
                if (!fightingInHall)
                {
                    world.WorldState = CharacterWorldState.Exploring;
                    world.ActiveHomeInstanceId = null;
                    world.HomeRole = null;
                    world.StateVersion = checked(world.StateVersion + 1);
                    world.RowVersion = checked(world.RowVersion + 1);
                    world.UpdatedAt = now;
                }
                return HomeOperationResult<HomeInstanceView>.Rejected(
                    "home_guest_reconnect_expired",
                    "The guest reconnect window expired. Return to the GPS entrance to visit again.",
                    StatusCodes.Status409Conflict);
            }

            occupant.SessionId = context.SessionId;
            occupant.ConnectionState = HomeOccupantConnectionState.Connected;
            occupant.LastConnectedAt = now;
            occupant.DisconnectedAt = null;
            occupant.ReconnectExpiresAt = null;
            occupant.StateVersion = checked(occupant.StateVersion + 1);
            occupant.RowVersion = checked(occupant.RowVersion + 1);
            instance.LastHeartbeatAt = now;
            instance.StateVersion = checked(instance.StateVersion + 1);
            instance.RowVersion = checked(instance.RowVersion + 1);
            // A reconnect may restore the room transport during a guardian fight.
            // Keep the active encounter until the combat service authorizes return.
            if (fightingInHall)
                return HomeOperationResult<HomeInstanceView>.Accepted(ToInstanceView(instance, occupant));
            world.WorldState = CharacterWorldState.InHome;
            world.ActiveHomeInstanceId = instance.Id;
            world.HomeRole = HomeOccupantRole.Guest;
            world.ActiveEncounterId = null;
            world.StateVersion = checked(world.StateVersion + 1);
            world.RowVersion = checked(world.RowVersion + 1);
            world.UpdatedAt = now;
            return HomeOperationResult<HomeInstanceView>.Accepted(ToInstanceView(instance, occupant));
        }, cancellationToken);
    }

    public async Task MarkRealtimeDisconnectedAsync(
        Guid instanceId,
        Guid userId,
        Guid characterId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        await executor.ExecuteAsync("disconnect_home_realtime", async ct =>
        {
            var instance = await db.HomeInstances.FirstOrDefaultAsync(item => item.Id == instanceId, ct);
            if (instance is null || !HomeInstanceStatus.OpenStates.Contains(instance.State)) return false;
            await rowLocks.LockHomeAsync(instance.HomeId, ct);
            await rowLocks.LockOpenInstanceAsync(instance.HomeId, ct);
            await rowLocks.LockOccupantsAsync(instance.Id, ct);
            instance = await db.HomeInstances.FirstAsync(item => item.Id == instanceId, ct);
            var occupant = await db.HomeOccupants.FirstOrDefaultAsync(item =>
                item.InstanceId == instanceId
                && item.UserId == userId
                && item.CharacterId == characterId
                && item.SessionId == sessionId
                && item.LeftAt == null,
                ct);
            if (occupant is null) return false;

            var graceSeconds = occupant.Role == HomeOccupantRole.Owner
                ? HomePolicy.OwnerReconnectGraceSeconds
                : HomePolicy.GuestReconnectGraceSeconds;
            var expiresAt = now + TimeSpan.FromSeconds(graceSeconds);
            occupant.ConnectionState = HomeOccupantConnectionState.Reconnecting;
            occupant.DisconnectedAt = now;
            occupant.ReconnectExpiresAt = expiresAt;
            occupant.StateVersion = checked(occupant.StateVersion + 1);
            occupant.RowVersion = checked(occupant.RowVersion + 1);

            if (occupant.Role == HomeOccupantRole.Owner)
            {
                await ReleaseEditorLeasesAsync(instance.Id, "owner_disconnected", now, ct);
                instance.State = HomeInstanceStatus.OwnerReconnect;
                instance.OwnerReconnectExpiresAt = expiresAt;
            }
            instance.LastHeartbeatAt = now;
            instance.StateVersion = checked(instance.StateVersion + 1);
            instance.RowVersion = checked(instance.RowVersion + 1);
            return true;
        }, cancellationToken);
    }

    public async Task<HomeOperationResult<HomeInstanceView>> HeartbeatAsync(
        AuthenticatedCharacterContext context,
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        return await executor.ExecuteAsync("heartbeat_home_instance", async ct =>
        {
            var instance = await db.HomeInstances.FirstOrDefaultAsync(item => item.Id == instanceId, ct);
            var occupant = await db.HomeOccupants.FirstOrDefaultAsync(item =>
                item.InstanceId == instanceId
                && item.UserId == context.UserId
                && item.CharacterId == context.Character.Id
                && item.SessionId == context.SessionId
                && item.LeftAt == null,
                ct);
            if (instance is null || occupant is null || !await GuildHallAuthority.MayStayAsync(db, instance, occupant, ct) || !HomeInstanceStatus.OpenStates.Contains(instance.State))
            {
                return HomeOperationResult<HomeInstanceView>.Rejected(
                    "home_instance_not_found",
                    "The home instance heartbeat was rejected.",
                    StatusCodes.Status404NotFound);
            }
            if (instance.ActiveFloorPlanDefinitionKey is not (GuildHallPlan.Key or TavernPlan.Key))
            {
                instance.LastHeartbeatAt = now;
                instance.RowVersion = checked(instance.RowVersion + 1);
            }
            occupant.LastConnectedAt = now;
            occupant.RowVersion = checked(occupant.RowVersion + 1);
            return HomeOperationResult<HomeInstanceView>.Accepted(ToInstanceView(instance, occupant));
        }, cancellationToken);
    }

    public async Task<int> CloseExpiredOwnerReconnectsAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var expiredIds = await db.HomeInstances.AsNoTracking()
            .Where(item => item.State == HomeInstanceStatus.OwnerReconnect
                && item.OwnerReconnectExpiresAt.HasValue
                && item.OwnerReconnectExpiresAt < now)
            .Select(item => item.Id)
            .Take(100)
            .ToListAsync(cancellationToken);
        var closed = 0;
        foreach (var instanceId in expiredIds)
        {
            var result = await executor.ExecuteAsync("expire_home_owner_reconnect", async ct =>
            {
                var instance = await db.HomeInstances.FirstOrDefaultAsync(item => item.Id == instanceId, ct);
                if (instance is null
                    || instance.State != HomeInstanceStatus.OwnerReconnect
                    || !instance.OwnerReconnectExpiresAt.HasValue
                    || instance.OwnerReconnectExpiresAt >= now)
                {
                    return false;
                }
                await rowLocks.LockHomeAsync(instance.HomeId, ct);
                await rowLocks.LockOpenInstanceAsync(instance.HomeId, ct);
                instance = await db.HomeInstances.FirstAsync(item => item.Id == instanceId, ct);
                await CloseInstanceCoreAsync(instance, "owner_reconnect_expired", now, ct);
                return true;
            }, cancellationToken);
            if (!result) continue;
            closed++;
            await realtimeNotifier.NotifyInstanceClosedAsync(instanceId, "owner_reconnect_expired", cancellationToken);
        }
        return closed;
    }

    private async Task<HomeInstanceView> ResumeOwnerCoreAsync(
        HomeInstanceEntity instance,
        AuthenticatedCharacterContext context,
        CharacterWorldStateEntity world,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var occupant = await db.HomeOccupants.FirstAsync(item =>
            item.InstanceId == instance.Id
            && item.UserId == context.UserId
            && item.CharacterId == context.Character.Id
            && item.Role == HomeOccupantRole.Owner
            && item.LeftAt == null,
            cancellationToken);
        instance.OwnerSessionId = context.SessionId;
        instance.State = HomeInstanceStatus.Open;
        instance.OwnerReconnectExpiresAt = null;
        instance.LastHeartbeatAt = now;
        instance.StateVersion = checked(instance.StateVersion + 1);
        instance.RowVersion = checked(instance.RowVersion + 1);
        occupant.SessionId = context.SessionId;
        occupant.ConnectionState = HomeOccupantConnectionState.Connected;
        occupant.LastConnectedAt = now;
        occupant.DisconnectedAt = null;
        occupant.ReconnectExpiresAt = null;
        occupant.StateVersion = checked(occupant.StateVersion + 1);
        occupant.RowVersion = checked(occupant.RowVersion + 1);
        world.WorldState = CharacterWorldState.InHome;
        world.ActiveHomeInstanceId = instance.Id;
        world.HomeRole = HomeOccupantRole.Owner;
        world.ActiveEncounterId = null;
        world.StateVersion = checked(world.StateVersion + 1);
        world.RowVersion = checked(world.RowVersion + 1);
        world.UpdatedAt = now;
        return ToInstanceView(instance, occupant);
    }

    private async Task CloseInstanceCoreAsync(
        HomeInstanceEntity instance,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await ReleaseEditorLeasesAsync(instance.Id, reason, now, cancellationToken);
        var occupants = await db.HomeOccupants.Where(item => item.InstanceId == instance.Id && item.LeftAt == null).ToListAsync(cancellationToken);
        foreach (var occupant in occupants)
        {
            occupant.ConnectionState = reason == "owner_left" ? HomeOccupantConnectionState.Left : HomeOccupantConnectionState.Ejected;
            occupant.LeftAt = now;
            occupant.LeaveReason = reason;
            occupant.ReconnectExpiresAt = null;
            occupant.StateVersion = checked(occupant.StateVersion + 1);
            occupant.RowVersion = checked(occupant.RowVersion + 1);

            var world = await db.CharacterWorldStates.FirstOrDefaultAsync(item => item.CharacterId == occupant.CharacterId, cancellationToken);
            if (world is not null && world.ActiveHomeInstanceId == instance.Id)
            {
                world.WorldState = CharacterWorldState.Exploring;
                world.ActiveHomeInstanceId = null;
                world.HomeRole = null;
                world.StateVersion = checked(world.StateVersion + 1);
                world.RowVersion = checked(world.RowVersion + 1);
                world.UpdatedAt = now;
            }
        }
        instance.State = HomeInstanceStatus.Closed;
        instance.ClosedAt = now;
        instance.CloseReason = reason;
        instance.OwnerReconnectExpiresAt = null;
        instance.LastHeartbeatAt = now;
        instance.StateVersion = checked(instance.StateVersion + 1);
        instance.RowVersion = checked(instance.RowVersion + 1);
    }

    private async Task ReleaseEditorLeasesAsync(
        Guid instanceId,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var leases = await db.HomeEditorLeases
            .Where(item => item.InstanceId == instanceId && item.State == HomeEditorLeaseState.Active)
            .ToListAsync(cancellationToken);
        foreach (var lease in leases)
        {
            lease.State = HomeEditorLeaseState.Released;
            lease.ReleasedAt = now;
            lease.ReleaseReason = reason;
            lease.RowVersion = checked(lease.RowVersion + 1);
        }
    }
}
