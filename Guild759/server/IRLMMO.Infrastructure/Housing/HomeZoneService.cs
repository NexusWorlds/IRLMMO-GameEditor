using IRLMMO.Core.Entities;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Housing;

public sealed class HomeZoneService(
    IrlmmoDbContext db,
    SerializableHomeExecutor executor,
    HomeRowLockService rowLocks,
    IHomeRealtimeNotifier realtimeNotifier,
    TimeProvider timeProvider)
{
    public async Task<HomeOperationResult<HomeZoneSnapshotView>> GetSnapshotAsync(
        AuthenticatedCharacterContext context,
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        var instance = await db.HomeInstances.AsNoTracking().FirstOrDefaultAsync(item =>
            item.Id == instanceId && HomeInstanceStatus.OpenStates.Contains(item.State), cancellationToken);
        if (instance is null)
        {
            return HomeOperationResult<HomeZoneSnapshotView>.Rejected(
                "home_instance_not_found", "The home instance is not open.", StatusCodes.Status404NotFound);
        }

        var occupant = await db.HomeOccupants.AsNoTracking().FirstOrDefaultAsync(item =>
            item.InstanceId == instanceId
            && item.UserId == context.UserId
            && item.CharacterId == context.Character.Id
            && item.SessionId == context.SessionId
            && item.LeftAt == null,
            cancellationToken);
        if (occupant is null || !await GuildHallAuthority.MayStayAsync(db, instance, occupant, cancellationToken))
        {
            return HomeOperationResult<HomeZoneSnapshotView>.Rejected(
                "home_occupant_not_authorized",
                "The selected character is not an active occupant of this Home instance.",
                StatusCodes.Status403Forbidden);
        }

        return HomeOperationResult<HomeZoneSnapshotView>.Accepted(ToSnapshot(instance, occupant, timeProvider.GetUtcNow()));
    }

    public async Task<HomeOperationResult<HomeZoneTransitionResultView>> TransitionAsync(
        AuthenticatedCharacterContext context,
        HomeZoneTransitionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.InstanceId == Guid.Empty || string.IsNullOrWhiteSpace(command.TransitionKey))
        {
            return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                "home_zone_transition_invalid",
                "The Home instance and transition identity are required.",
                StatusCodes.Status400BadRequest);
        }

        var now = timeProvider.GetUtcNow();
        var result = await executor.ExecuteAsync("transition_home_zone", async ct =>
        {
            var instance = await db.HomeInstances.FirstOrDefaultAsync(item => item.Id == command.InstanceId, ct);
            if (instance is null || instance.State != HomeInstanceStatus.Open)
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_instance_not_found", "The Home instance is not open.", StatusCodes.Status404NotFound);
            }

            if (instance.ActiveFloorPlanDefinitionKey == GuildHallPlan.Key)
            {
                await rowLocks.LockCharacterOccupantAsync(context.Character.Id, ct);
            }
            else
            {
                await rowLocks.LockHomeAsync(instance.HomeId, ct);
                await rowLocks.LockOpenInstanceAsync(instance.HomeId, ct);
                await rowLocks.LockOccupantsAsync(instance.Id, ct);
            }
            instance = await db.HomeInstances.FirstAsync(item => item.Id == command.InstanceId, ct);

            var occupant = await db.HomeOccupants.FirstOrDefaultAsync(item =>
                item.InstanceId == instance.Id
                && item.UserId == context.UserId
                && item.CharacterId == context.Character.Id
                && item.SessionId == context.SessionId
                && item.LeftAt == null,
                ct);
            if (occupant is null || !await GuildHallAuthority.MayStayAsync(db, instance, occupant, ct))
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_occupant_not_authorized",
                    "The selected character is not an active occupant of this Home instance.",
                    StatusCodes.Status403Forbidden);
            }
            if (occupant.ConnectionState != HomeOccupantConnectionState.Connected)
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_zone_transition_state_blocked",
                    "Zone transitions are unavailable while the occupant is loading or reconnecting.",
                    StatusCodes.Status409Conflict);
            }

            if(instance.ActiveFloorPlanDefinitionKey==GuildHallPlan.Key &&
                !await db.Guilds.AnyAsync(g=>g.Id==instance.HomeId && g.Level>=IRLMMO.Core.Guilds.GuildProgressionPolicy.GuildHousingUnlockLevel,ct))
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected("festival_only","Only the Festival Courtyard is open to this guild.",403);
            var currentZoneKey = HomeZoneCatalog.Normalize(occupant.ZoneKey);
            if (!string.IsNullOrWhiteSpace(command.ExpectedZoneKey)
                && !string.Equals(HomeZoneCatalog.Normalize(command.ExpectedZoneKey), currentZoneKey, StringComparison.Ordinal))
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_zone_changed",
                    "The authoritative Home zone changed. Refresh the zone snapshot before transitioning.",
                    StatusCodes.Status409Conflict);
            }
            if (command.ExpectedZoneRevision.HasValue && command.ExpectedZoneRevision.Value != occupant.ZoneRevision)
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_zone_revision_mismatch",
                    "The authoritative Home zone revision changed. Refresh before transitioning.",
                    StatusCodes.Status409Conflict);
            }
            var stateVersion = Math.Max(instance.StateVersion, occupant.StateVersion);
            if (instance.ActiveFloorPlanDefinitionKey != GuildHallPlan.Key && command.ExpectedStateVersion > 0 && command.ExpectedStateVersion != stateVersion)
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_state_version_mismatch",
                    "The authoritative Home state changed. Refresh before transitioning.",
                    StatusCodes.Status409Conflict);
            }

            var editing = await db.HomeEditorLeases.AsNoTracking().AnyAsync(item =>
                item.InstanceId == instance.Id
                && item.CharacterId == occupant.CharacterId
                && item.State == HomeEditorLeaseState.Active
                && item.ExpiresAt > now,
                ct);
            if (editing)
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_zone_transition_blocked_while_editing",
                    "End Edit Mode before changing Home zones.",
                    StatusCodes.Status409Conflict);
            }

            var source = HomeZoneCatalog.Find(instance.ActiveFloorPlanDefinitionKey, currentZoneKey);
            var transition = source?.Transitions.FirstOrDefault(item =>
                string.Equals(item.TransitionKey, command.TransitionKey, StringComparison.Ordinal));
            if (source is null || transition is null)
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_zone_transition_not_found",
                    "That transition is not authored for the current Home zone.",
                    StatusCodes.Status404NotFound);
            }
            if (transition.TransitionKind == HomeZoneTransitionKind.ExitHome)
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_front_gate_requires_leave",
                    "Use the Home leave authority at the Front Gate to return to the saved GPS position.",
                    StatusCodes.Status409Conflict);
            }

            var distanceSquared = Math.Pow(occupant.PositionXCm - transition.AnchorXCm, 2)
                + Math.Pow(occupant.PositionYCm - transition.AnchorYCm, 2);
            if (distanceSquared > Math.Pow(transition.InteractionRadiusCm, 2))
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_zone_transition_out_of_range",
                    "Move closer to the door before changing Home zones.",
                    StatusCodes.Status409Conflict);
            }

            var target = HomeZoneCatalog.Find(instance.ActiveFloorPlanDefinitionKey, transition.TargetZoneKey ?? string.Empty);
            if (target is null)
            {
                return HomeOperationResult<HomeZoneTransitionResultView>.Rejected(
                    "home_zone_definition_missing",
                    "The target Home zone definition is unavailable.",
                    StatusCodes.Status409Conflict);
            }

            var previousZoneKey = currentZoneKey;
            var targetSpawn = target.OwnerEntrySpawn;
            occupant.ZoneKey = target.ZoneKey;
            occupant.ZoneRevision = checked(occupant.ZoneRevision + 1);
            occupant.FloorId = transition.TargetFloorId ?? target.Geometry.FloorId;
            occupant.PositionXCm = transition.TargetXCm ?? targetSpawn.PositionXCm;
            occupant.PositionYCm = transition.TargetYCm ?? targetSpawn.PositionYCm;
            occupant.FacingDegrees = transition.TargetFacingDegrees ?? targetSpawn.FacingDegrees;
            occupant.LastMovementAt = null;
            occupant.StateVersion = checked(occupant.StateVersion + 1);
            occupant.RowVersion = checked(occupant.RowVersion + 1);
            if (instance.ActiveFloorPlanDefinitionKey != GuildHallPlan.Key)
            {
                instance.StateVersion = checked(instance.StateVersion + 1);
                instance.RowVersion = checked(instance.RowVersion + 1);
                instance.LastHeartbeatAt = now;
            }

            return HomeOperationResult<HomeZoneTransitionResultView>.Accepted(new HomeZoneTransitionResultView(
                instance.HomeId,
                instance.Id,
                occupant.CharacterId,
                transition.TransitionKey,
                previousZoneKey,
                occupant.ZoneKey,
                occupant.ZoneRevision,
                occupant.FloorId,
                transition.TargetRoomId ?? target.Geometry.RoomId,
                occupant.PositionXCm,
                occupant.PositionYCm,
                occupant.FacingDegrees,
                Math.Max(instance.StateVersion, occupant.StateVersion),
                "home_zone_transitioned",
                now));
        }, cancellationToken);

        if (result.Success && result.Value is not null)
        {
            await realtimeNotifier.NotifyZoneTransitionAsync(command.InstanceId, result.Value, cancellationToken);
        }
        return result;
    }

    private static HomeZoneSnapshotView ToSnapshot(HomeInstanceEntity instance, HomeOccupantEntity occupant, DateTimeOffset now)
    {
        var current = HomeZoneCatalog.Find(instance.ActiveFloorPlanDefinitionKey, occupant.ZoneKey)
            ?? HomeZoneCatalog.Find(instance.ActiveFloorPlanDefinitionKey, HomeZoneKey.Interior)!;
        var zones = HomeZoneCatalog.ForPlan(instance.ActiveFloorPlanDefinitionKey)
            .Select(zone => new HomeZoneDefinitionView(
                zone.FloorPlanDefinitionKey,
                zone.ZoneKey,
                zone.DefinitionVersion,
                zone.DisplayName,
                zone.Environment,
                zone.AssetKey,
                zone.AssetContentHash,
                zone.ArtWidthPixels,
                zone.ArtHeightPixels,
                zone.CameraPixelsPerCm,
                zone.GeometryJson,
                zone.ContentHash,
                zone.Transitions.Select(transition => new HomeZoneTransitionView(
                    transition.TransitionKey,
                    transition.TransitionKind,
                    transition.AnchorXCm,
                    transition.AnchorYCm,
                    transition.InteractionRadiusCm,
                    transition.TargetZoneKey)).ToList()))
            .ToList();
        return new HomeZoneSnapshotView(
            instance.HomeId,
            instance.Id,
            current.ZoneKey,
            occupant.ZoneRevision,
            occupant.FloorId,
            current.Geometry.RoomId,
            occupant.PositionXCm,
            occupant.PositionYCm,
            zones,
            now);
    }
}
