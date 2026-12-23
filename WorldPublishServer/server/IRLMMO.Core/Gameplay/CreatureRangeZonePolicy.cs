using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using IRLMMO.Core.Entities;

namespace IRLMMO.Core.Gameplay;

public sealed record CreatureRangeZoneProjection(
    string DifficultyProfileId,
    bool UsesHomeDistanceRangeZones,
    int ActiveClassLevel,
    int FrontierZoneIndex,
    int AppliedZoneIndex,
    int ZoneMinimumLevel,
    int ZoneMaximumLevel,
    int ProjectedCreatureLevel,
    double? HomeDistanceMeters,
    bool FrontierClamped);

/// <summary>
/// Viewer-relative pre-engagement level projection for ordinary shared world creatures.
/// The shared creature actor remains one persisted spawn; only prospective difficulty is
/// resolved per character until the encounter locks. Distance never advances beyond the
/// active class's currently unlocked frontier zone.
/// </summary>
public static class CreatureRangeZonePolicy
{
    public const string HomeDistanceRangeProfileId = "home_distance_range_v1";
    public const string AuthoredFixedProfileId = "authored_fixed";

    // Read the same effective settings for map previews, encounter locks and editor snapshots.
    // Distance is measured from Home to the spawn anchor, including the protected village.
    public const string FirstBandSetting = "IRLMMO_FIRST_LEVEL_BAND_METERS";
    public const string OuterBandSetting = "IRLMMO_OUTER_LEVEL_BAND_METERS";
    public const int DefaultFirstBandRadiusMeters = 400;
    public const int DefaultOuterBandWidthMeters = 150;
    public const int MaxBandMeters = 100_000;
    private static readonly int OriginalFirstBandRadiusMeters = ReadMeters(FirstBandSetting, DefaultFirstBandRadiusMeters);
    public static int FirstBandRadiusMeters => (int)PublishedWorld.Value("first_level_band_meters", OriginalFirstBandRadiusMeters);
    private static readonly int OriginalOuterBandWidthMeters = ReadMeters(OuterBandSetting, DefaultOuterBandWidthMeters);
    public static int OuterBandWidthMeters => (int)PublishedWorld.Value("outer_level_band_meters", OriginalOuterBandWidthMeters);

    private static int ReadMeters(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var value) && value is >= 1 and <= MaxBandMeters
            ? value
            : fallback;

    public static int ResolveDistanceZoneIndex(double distanceMeters)
    {
        if (!double.IsFinite(distanceMeters) || distanceMeters < FirstBandRadiusMeters)
            return 0;

        return 1 + (int)Math.Floor((distanceMeters - FirstBandRadiusMeters) / OuterBandWidthMeters);
    }

    public static bool UsesHomeDistanceRangeZones(CreatureDefinitionEntity definition) =>
        definition is not null
        && string.Equals(
            definition.DifficultyProfileId?.Trim(),
            HomeDistanceRangeProfileId,
            StringComparison.OrdinalIgnoreCase);

    public static CreatureRangeZoneProjection Resolve(
        CreatureDefinitionEntity definition,
        Guid creatureSpawnId,
        int activeClassLevel,
        double? homeLatitude,
        double? homeLongitude,
        double creatureLatitude,
        double creatureLongitude)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var normalizedClassLevel = Math.Max(1, activeClassLevel);
        var authoredLevel = Math.Clamp(
            Math.Max(1, definition.Level),
            Math.Max(1, definition.MinimumEncounterLevel),
            Math.Max(Math.Max(1, definition.MinimumEncounterLevel), definition.MaximumEncounterLevel));

        if (!UsesHomeDistanceRangeZones(definition))
        {
            return new CreatureRangeZoneProjection(
                string.IsNullOrWhiteSpace(definition.DifficultyProfileId)
                    ? AuthoredFixedProfileId
                    : definition.DifficultyProfileId.Trim(),
                false,
                normalizedClassLevel,
                ResolveFrontierZoneIndex(normalizedClassLevel),
                -1,
                authoredLevel,
                authoredLevel,
                authoredLevel,
                null,
                false);
        }

        var frontierZoneIndex = ResolveFrontierZoneIndex(normalizedClassLevel);
        double? homeDistanceMeters = null;
        int requestedZoneIndex;
        if (homeLatitude.HasValue && homeLongitude.HasValue)
        {
            homeDistanceMeters = GeoMovement.DistanceMeters(
                homeLatitude.Value,
                homeLongitude.Value,
                creatureLatitude,
                creatureLongitude);
            requestedZoneIndex = ResolveDistanceZoneIndex(homeDistanceMeters.Value);
        }
        else
        {
            // Missing/unplaced Home must not make the outdoor world unusable. Until an
            // authoritative Home anchor exists, project the current frontier everywhere.
            requestedZoneIndex = frontierZoneIndex;
        }

        var appliedZoneIndex = Math.Min(requestedZoneIndex, frontierZoneIndex);
        var (zoneMinimum, zoneMaximum) = ResolveZoneRange(appliedZoneIndex);
        var definitionMinimum = Math.Max(1, definition.MinimumEncounterLevel);
        var definitionMaximum = Math.Max(definitionMinimum, definition.MaximumEncounterLevel);
        var effectiveMinimum = Math.Max(zoneMinimum, definitionMinimum);
        var effectiveMaximum = Math.Min(zoneMaximum, definitionMaximum);

        if (effectiveMinimum > effectiveMaximum)
        {
            effectiveMinimum = authoredLevel;
            effectiveMaximum = authoredLevel;
        }

        var projectedLevel = MapStablePercentileToRange(
            creatureSpawnId,
            effectiveMinimum,
            effectiveMaximum);

        return new CreatureRangeZoneProjection(
            HomeDistanceRangeProfileId,
            true,
            normalizedClassLevel,
            frontierZoneIndex,
            appliedZoneIndex,
            effectiveMinimum,
            effectiveMaximum,
            projectedLevel,
            homeDistanceMeters,
            requestedZoneIndex > frontierZoneIndex);
    }

    public static int ResolveFrontierZoneIndex(int activeClassLevel)
    {
        var level = Math.Max(1, activeClassLevel);
        if (level < 6) return 0;      // 1-5
        if (level < 11) return 1;     // 6-10
        if (level < 15) return 2;     // 11-15
        if (level < 21) return 3;     // 15-20 (owner-selected overlap at 15)
        return 4 + ((level - 21) / 5); // 21-25, 26-30, 31-35, ...
    }

    public static (int MinimumLevel, int MaximumLevel) ResolveZoneRange(int zoneIndex)
    {
        var index = Math.Max(0, zoneIndex);
        return index switch
        {
            0 => (1, 5),
            1 => (6, 10),
            2 => (11, 15),
            3 => (15, 20),
            _ => (21 + ((index - 4) * 5), 25 + ((index - 4) * 5))
        };
    }

    private static int MapStablePercentileToRange(Guid creatureSpawnId, int minimumLevel, int maximumLevel)
    {
        if (maximumLevel <= minimumLevel) return minimumLevel;

        var payload = Encoding.UTF8.GetBytes($"{creatureSpawnId:D}|range-zone-percentile-v1");
        var hash = SHA256.HashData(payload);
        var raw = BinaryPrimitives.ReadUInt64LittleEndian(hash.AsSpan(0, sizeof(ulong)));
        var unit = raw / (double)ulong.MaxValue;
        var count = checked(maximumLevel - minimumLevel + 1);
        var offset = Math.Min(count - 1, (int)Math.Floor(unit * count));
        return minimumLevel + offset;
    }
}
