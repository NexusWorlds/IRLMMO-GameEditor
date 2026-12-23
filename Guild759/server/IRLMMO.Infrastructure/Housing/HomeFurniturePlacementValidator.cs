using IRLMMO.Core.Entities;
using IRLMMO.Core.Housing;

namespace IRLMMO.Infrastructure.Housing;

public sealed record HomeFurniturePlacementAssessment(
    bool Allowed,
    string ErrorCode,
    string Message,
    int SnappedXCm,
    int SnappedYCm,
    int SnappedRotationDegrees,
    HomeBounds? Bounds)
{
    public HomeFurnitureAdjustment Adjustment { get; init; } = new();

    public static HomeFurniturePlacementAssessment Accepted(int x, int y, int rotation, HomeBounds bounds) =>
        new(true, string.Empty, string.Empty, x, y, rotation, bounds);

    public static HomeFurniturePlacementAssessment Rejected(
        string errorCode,
        string message,
        int x,
        int y,
        int rotation,
        HomeBounds? bounds = null) =>
        new(false, errorCode, message, x, y, rotation, bounds);
}

public sealed class HomeFurniturePlacementValidator
{
    public HomeFurniturePlacementAssessment Assess(
        HomeFloorPlanDefinition plan,
        HomeFurnitureDefinition furnishing,
        string floorId,
        string roomId,
        int requestedXCm,
        int requestedYCm,
        int requestedRotationDegrees,
        IReadOnlyList<(HomeFurniturePlacementEntity Placement, HomeFurnitureDefinition Definition)> existing,
        Guid? excludedPlacementId = null) =>
        Assess(
            plan,
            furnishing,
            HomeZoneKey.Interior,
            floorId,
            roomId,
            requestedXCm,
            requestedYCm,
            requestedRotationDegrees,
            existing,
            excludedPlacementId);

    public HomeFurniturePlacementAssessment Assess(
        HomeFloorPlanDefinition plan,
        HomeFurnitureDefinition furnishing,
        string zoneKey,
        string floorId,
        string roomId,
        int requestedXCm,
        int requestedYCm,
        int requestedRotationDegrees,
        IReadOnlyList<(HomeFurniturePlacementEntity Placement, HomeFurnitureDefinition Definition)> existing,
        Guid? excludedPlacementId = null,
        HomeFurnitureAdjustment? adjustment = null,
        int? previousRotation = null)
    {
        var rules = furnishing.Positioning;
        var rotation = HomePolicy.SnapFurnitureRotation(requestedRotationDegrees);
        if (!rules.CanRotate)
        {
            rotation = previousRotation ?? 0;
            if (requestedRotationDegrees != rotation)
                return HomeFurniturePlacementAssessment.Rejected("home_rotation_disabled",
                    "This furnishing cannot be rotated.", requestedXCm, requestedYCm, rotation);
        }
        if (!HomeFurnitureAdjustments.TryNormalize(rules, adjustment ?? new(), requestedXCm, requestedYCm,
                out var x, out var y, out var fine))
            return HomeFurniturePlacementAssessment.Rejected("home_adjustment_invalid",
                "The adjustment is outside this furnishing's placement limits.", x, y, rotation);
        var normalizedZoneKey = HomeZoneCatalog.Normalize(zoneKey);
        var zone = HomeZoneCatalog.Find(plan.DefinitionKey, normalizedZoneKey);
        var floor = zone?.Geometry;
        if (zone is null || floor is null
            || !string.Equals(floor.FloorId, floorId, StringComparison.Ordinal)
            || !string.Equals(floor.RoomId, roomId, StringComparison.Ordinal))
        {
            return HomeFurniturePlacementAssessment.Rejected(
                "home_zone_floor_or_room_invalid",
                "The selected zone, floor, or room is not part of the active floor plan.",
                x,
                y,
                rotation);
        }

        if (furnishing.GuildOnly && plan.DefinitionKey != GuildHallPlan.Key)
        {
            return HomeFurniturePlacementAssessment.Rejected("home_placement_guild_only",
                "This furnishing can only be placed in a guild hall.", x, y, rotation);
        }

        if (!HomePlacementEligibility.Allows(furnishing.PlacementEligibility, zone.Environment))
        {
            return HomeFurniturePlacementAssessment.Rejected(
                "home_placement_zone_ineligible",
                zone.Environment == HomeZoneEnvironment.Outdoor
                    ? "This furnishing is indoor-only and cannot be placed in the Front Yard."
                    : "This furnishing is outdoor-only and cannot be placed inside the house.",
                x,
                y,
                rotation);
        }

        if (!string.Equals(furnishing.SurfaceType, HomePlacementSurface.Floor, StringComparison.Ordinal))
        {
            return HomeFurniturePlacementAssessment.Rejected(
                "home_placement_surface_unsupported",
                "This foundation release supports floor furnishings only.",
                x,
                y,
                rotation);
        }

        if (HomeWallPlacement.IsWallItem(furnishing.ItemDefinitionId))
        {
            // Reject off-grid or non-cardinal requests before normal furniture snapping can correct them.
            var run = HomeWallPlacement.FindRun(zone.AssetKey, requestedXCm, requestedYCm,
                requestedRotationDegrees, furnishing.WallWidthCm);
            if (run == null)
                return HomeFurniturePlacementAssessment.Rejected("home_wall_position_invalid",
                    "Choose a clear wall section that fits the entire hanging.", x, y, rotation);

            foreach (var (placement, other) in existing)
            {
                if (!placement.IsMaterialized || placement.Id == excludedPlacementId ||
                    placement.FloorId != floorId || HomeZoneCatalog.Normalize(placement.ZoneKey) != normalizedZoneKey ||
                    !HomeWallPlacement.IsWallItem(other.ItemDefinitionId) ||
                    !run.Value.OnSpan(placement.PositionXCm, placement.PositionYCm, placement.RotationDegrees)) continue;

                if (run.Value.TooClose(x, y, furnishing.WallWidthCm,
                        placement.PositionXCm, placement.PositionYCm, other.WallWidthCm))
                    return HomeFurniturePlacementAssessment.Rejected("home_wall_overlap",
                        "Leave at least 6 cm between wall hangings.", x, y, rotation);
            }
        }

        var bounds = CalculateBounds(x, y, rotation, furnishing.FootprintWidthCm, furnishing.FootprintDepthCm);
        var shifted = HomeWallPlacement.IsWallItem(furnishing.ItemDefinitionId) || (fine.X == 0 && fine.Y == 0)
            ? bounds
            : CalculateBounds(x + fine.X, y + fine.Y, rotation, furnishing.FootprintWidthCm, furnishing.FootprintDepthCm);
        if (CheckRegion(bounds) is { } invalid) return invalid;
        if (shifted != bounds && CheckRegion(shifted) is { } invalidOffset) return invalidOffset;

        if (!rules.Overlap)
        {
            foreach (var entry in existing)
            {
                if (entry.Placement.Id == excludedPlacementId || !entry.Placement.IsMaterialized) continue;
                if (entry.Definition.Positioning.Overlap) continue;
                if (!string.Equals(HomeZoneCatalog.Normalize(entry.Placement.ZoneKey), normalizedZoneKey, StringComparison.Ordinal)) continue;
                if (!string.Equals(entry.Placement.FloorId, floorId, StringComparison.Ordinal)) continue;
                var otherBounds = CalculateBounds(
                    entry.Placement.PositionXCm,
                    entry.Placement.PositionYCm,
                    entry.Placement.RotationDegrees,
                    entry.Definition.FootprintWidthCm,
                    entry.Definition.FootprintDepthCm);
                var other = entry.Placement;
                var otherShifted = HomeWallPlacement.IsWallItem(entry.Definition.ItemDefinitionId)
                    ? otherBounds
                    : CalculateBounds(other.PositionXCm + other.OffsetXCm, other.PositionYCm + other.OffsetYCm,
                        other.RotationDegrees, entry.Definition.FootprintWidthCm, entry.Definition.FootprintDepthCm);
                if (!bounds.Intersects(otherBounds) && !shifted.Intersects(otherShifted)) continue;
                return HomeFurniturePlacementAssessment.Rejected(
                    "home_placement_overlap",
                    "The furnishing would overlap another placed furnishing in this Home zone.",
                    x,
                    y,
                    rotation,
                    bounds);
            }
        }

        return HomeFurniturePlacementAssessment.Accepted(x, y, rotation, bounds) with { Adjustment = fine };

        HomeFurniturePlacementAssessment? CheckRegion(HomeBounds bounds)
        {
            if(plan.DefinitionKey==GuildHallPlan.Key && normalizedZoneKey==GuildHallPlan.Yard){
                var dx=Math.Clamp(0,bounds.MinX,bounds.MaxX);
                var dy=Math.Clamp(85,bounds.MinY,bounds.MaxY)-85;
                if((long)dx*dx+(long)dy*dy<535*535)
                    return HomeFurniturePlacementAssessment.Rejected("guild_event_space","Keep the courtyard star clear for events.",x,y,rotation,bounds);
            }
            var placementBounds = zone.PlacementBounds;
            if (!placementBounds.Contains(bounds.MinX, bounds.MinY, bounds.MaxX, bounds.MaxY))
            {
                return HomeFurniturePlacementAssessment.Rejected(
                    "home_placement_out_of_bounds",
                    "The furnishing does not fit inside the authored placement bounds for this Home zone.",
                    x,
                    y,
                    rotation,
                    bounds);
            }

            IReadOnlyList<HomeBounds> walkableRegions = floor.WalkableRegions.Count > 0
                ? floor.WalkableRegions
                : new[] { floor.WalkableBounds };
            if (!walkableRegions.Any(region => region.Contains(bounds.MinX, bounds.MinY, bounds.MaxX, bounds.MaxY)))
            {
                return HomeFurniturePlacementAssessment.Rejected(
                    "home_placement_outside_walkable_region",
                    "The furnishing does not fit inside an authored walkable region for this Home zone.",
                    x,
                    y,
                    rotation,
                    bounds);
            }

            var protectedZone = floor.ProtectedZones.FirstOrDefault(value =>
                value.Bounds.Intersects(bounds) && !FixtureMayUseProtectedZone(furnishing, value.Key));
            if (protectedZone is not null)
            {
                return HomeFurniturePlacementAssessment.Rejected(
                    "home_placement_protected_clearance",
                    $"The furnishing would block the protected {protectedZone.Key} clearance.",
                    x,
                    y,
                    rotation,
                    bounds);
            }

            return null;
        }
    }

    private static bool FixtureMayUseProtectedZone(HomeFurnitureDefinition furnishing, string zoneKey) =>
        (string.Equals(furnishing.ItemDefinitionId, HomeFurnitureCatalog.MailboxFixture, StringComparison.Ordinal)
            && string.Equals(zoneKey, "mailbox", StringComparison.Ordinal))
        || (string.Equals(furnishing.ItemDefinitionId, HomeFurnitureCatalog.SharedStorageChestFixture, StringComparison.Ordinal)
            && string.Equals(zoneKey, "storage", StringComparison.Ordinal));

    public static HomeBounds CalculateBounds(int xCm, int yCm, int rotationDegrees, int widthCm, int depthCm)
    {
        var radians = rotationDegrees * Math.PI / 180.0;
        var halfWidth = widthCm / 2.0;
        var halfDepth = depthCm / 2.0;
        var extentX = Math.Abs(Math.Cos(radians)) * halfWidth + Math.Abs(Math.Sin(radians)) * halfDepth;
        var extentY = Math.Abs(Math.Sin(radians)) * halfWidth + Math.Abs(Math.Cos(radians)) * halfDepth;
        return new HomeBounds(
            (int)Math.Floor(xCm - extentX),
            (int)Math.Floor(yCm - extentY),
            (int)Math.Ceiling(xCm + extentX),
            (int)Math.Ceiling(yCm + extentY));
    }
}
