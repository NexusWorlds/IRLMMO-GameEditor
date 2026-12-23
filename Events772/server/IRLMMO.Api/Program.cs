using IRLMMO.Api.Startup;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using System.Text.Json;
using IRLMMO.Api.Contracts;
using IRLMMO.Api.Endpoints;
using IRLMMO.Api.Security;
using IRLMMO.Api.Services;
using IRLMMO.Core.Constants;
using IRLMMO.Core.Auction;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Crafting;
using IRLMMO.Core.Dungeons;
using IRLMMO.Core.Chat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Guilds;
using IRLMMO.Core.Housing;
using IRLMMO.Core.Mail;
using IRLMMO.Core.Social;
using IRLMMO.Core.Security;
using IRLMMO.Core.Trade;
using IRLMMO.Core.Villages;
using IRLMMO.Infrastructure.Crafting;
using IRLMMO.Infrastructure.Auction;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Data.Migrations;
using IRLMMO.Infrastructure.Dungeons;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Infrastructure.Progression;
using IRLMMO.Infrastructure.Housing;
using IRLMMO.Infrastructure.Mail;
using IRLMMO.Infrastructure.Identity;
using IRLMMO.Infrastructure.Stores;
using IRLMMO.Infrastructure.Social;
using IRLMMO.Infrastructure.Party;
using IRLMMO.Infrastructure.Chat;
using IRLMMO.Infrastructure.Trade;
using IRLMMO.Infrastructure.Villages;
using IRLMMO.Realtime.Hubs;
using IRLMMO.Realtime.Guilds;
using IRLMMO.Realtime.Housing;
using IRLMMO.Realtime.Combat;
using IRLMMO.Realtime.Dungeons;
using IRLMMO.Realtime.Presence;
using IRLMMO.Realtime.Social;
using IRLMMO.Realtime.Party;
using IRLMMO.Realtime.Chat;
using IRLMMO.Realtime.Trade;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using NetTopologySuite.Geometries;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var databaseUrl = GetRequiredConfig(builder.Configuration, "IRLMMO_DATABASE_URL");
if (args.Contains("--audit-dungeon-routes", StringComparer.Ordinal))
{
    // Exit before migrations, seeding, Redis connections and hosted services.
    var auditOptions = new DbContextOptionsBuilder<IrlmmoDbContext>()
        .UseNpgsql(databaseUrl, npgsql => npgsql.UseNetTopologySuite()).Options;
    await using var auditDb = new IrlmmoDbContext(auditOptions);
    Environment.ExitCode = await DungeonRouteAudit.RunAsync(auditDb, Console.Out);
    return;
}

var redisUrl = GetRequiredConfig(builder.Configuration, "IRLMMO_REDIS_URL");
var authOptions = AuthOptions.FromConfiguration(builder.Configuration, builder.Environment.IsDevelopment());
var accountEmailOptions = AccountEmailOptions.FromConfiguration(builder.Configuration, builder.Environment.IsDevelopment());
const double WorldCellSizeDegrees = WorldCellGridPolicy.CellSizeDegrees;

builder.Services.AddDbContext<IrlmmoDbContext>(options =>
{
    options.UseNpgsql(databaseUrl, npgsql => npgsql.UseNetTopologySuite());
});

builder.AddApiIdentity(authOptions, accountEmailOptions);

builder.AddGameServices(redisUrl);

builder.AddApiTransport();

builder.Services.AddSingleton<IRLMMO.Api.Performance.MonitorService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<IRLMMO.Api.Performance.MonitorService>());
IRLMMO.Api.Performance.SqlHubFilter.Register(builder.Services);
IRLMMO.Api.GameResponseCompression.Register(builder.Services);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRLMMO.Infrastructure.Crafting.ISeasonalRecipeSource,IRLMMO.Api.Endpoints.ProjectWorkshop>();
builder.Services.AddHostedService<IRLMMO.Api.Endpoints.ProjectService>();
builder.Services.AddSingleton<IRLMMO.Api.Endpoints.ArenaService>();
builder.Services.AddHostedService(sp=>sp.GetRequiredService<IRLMMO.Api.Endpoints.ArenaService>());
var app = builder.Build();

await ApplyPhase05SchemaAsync(app.Services);
await ApplyPhase111MigrationsAsync(app.Services);
await SeedIdentityRolesAsync(app.Services);

app.UseForwardedHeaders();
app.UseMiddleware<IRLMMO.Api.Performance.RequestTimer>();
app.UseMiddleware<PublicAccessReliabilityMiddleware>();

app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        SecurityResponsePolicy.Apply(context);
        return Task.CompletedTask;
    });
    await next();
});

app.UseCors("ConfiguredPortalCors");
app.UseClientVersions();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseWhen(IRLMMO.Api.GameResponseCompression.Eligible, branch => branch.UseResponseCompression());

app.MapAuthEndpoints();
app.MapCharacterManagementEndpoints();
app.MapCharacterSheetEndpoints();
app.MapTalentAbilityEndpoints();
app.MapNearbyPlayerVisualEndpoints();
app.MapAuthenticatedGameWorldEndpoints();
app.MapObjectiveEndpoints();
app.MapHomeSeedQuestEndpoints();
app.MapWarlockUnlockQuestEndpoints();
app.MapDarkKnightUnlockQuestEndpoints();
app.MapProfessionEndpoints();
app.MapNpcEndpoints();
app.MapCreatureEndpoints();
app.MapWorldEventEndpoints();
app.MapWorldBossLobbyEndpoints();
app.MapWorldBehaviourEndpoints();
app.MapCombatEndpoints();
app.MapVeilkeeperEndpoints();
app.MapWorldRevivalEndpoints();
app.MapSocialEndpoints();
app.MapTradeEndpoints();
app.MapMailEndpoints();
app.MapAuctionHouseEndpoints();
app.MapHomeEndpoints();
app.MapPlayerVillageEndpoints();
app.MapPlayerVillageStoryEndpoints();
app.MapPlayerVillageFurnitureMerchantEndpoints();
app.MapPlayerVillagePetMerchantEndpoints();
app.MapPartyEndpoints();
app.MapGuildEndpoints();
app.MapLifetimeProgressionEndpoints();
app.MapChatEndpoints();
app.MapModerationAdminEndpoints();
app.MapServerBuild();
app.MapRaidCombatReports();
app.MapCharacterArchiveAdminEndpoints();
app.MapClassTestingAdminEndpoints();
app.MapTestCharacterLevelEndpoints();
app.MapPartyAssistantAdminEndpoints();
app.MapWorldBuffEndpoints();
app.MapWorldEventTestingAdminEndpoints();
app.MapDungeonAdministratorVersionEndpoints();
app.MapDungeonAdministratorCatalogEndpoints();
app.MapDungeonAdministratorTargetVersionEndpoints();
app.MapDungeonAdministratorHistoricalGeometryRepairPreviewEndpoints();
app.MapDungeonAdministratorHistoricalCorridorRepairPublishEndpoints();
app.MapEconomyDiagnosticsEndpoints();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    project = PhaseInfo.Project,
    phase = PhaseInfo.Phase,
    serverTimeUtc = DateTimeOffset.UtcNow
}));

app.MapGet("/health/ready", async (
    PublicAccessReadinessService readiness,
    CancellationToken cancellationToken) =>
{
    var snapshot = await readiness.CheckAsync(cancellationToken);
    return Results.Json(
        snapshot,
        statusCode: string.Equals(snapshot.Status, "ready", StringComparison.Ordinal)
            ? StatusCodes.Status200OK
            : StatusCodes.Status503ServiceUnavailable);
});

app.MapVersionEndpoints(builder.Configuration, accountEmailOptions);

app.MapGet("/health/database", async (IrlmmoDbContext db, CancellationToken cancellationToken) =>
{
    await db.Database.OpenConnectionAsync(cancellationToken);

    await using var command = db.Database.GetDbConnection().CreateCommand();
    command.CommandText = "SELECT postgis_version()";
    var postgisVersion = await command.ExecuteScalarAsync(cancellationToken);

    return Results.Ok(new
    {
        status = "ok",
        database = "postgres",
        extension = "postgis",
        postgisVersion,
        message = "Postgres/PostGIS reachable. Durable geography belongs here; live character_presence does not."
    });
}).RequireAuthorization("PrivilegedMfa");

app.MapGet("/health/redis", async (ICharacterPresenceStore presenceStore, CancellationToken cancellationToken) =>
{
    var pong = await presenceStore.PingAsync(cancellationToken);
    return Results.Ok(new
    {
        status = "ok",
        redis = pong,
        message = "Redis reachable. Indexed live presence, nearby-player interest cells, roster state, and stale cleanup are available."
    });
}).RequireAuthorization("PrivilegedMfa");

app.MapGet("/health/authentication", async (
    IrlmmoDbContext db,
    RoleManager<IdentityRoleEntity> roleManager,
    AccountEmailOptions emailOptions,
    CancellationToken cancellationToken) =>
{
    _ = await db.Set<IdentityAccountEntity>().AsNoTracking()
        .Select(item => item.Id)
        .Take(1)
        .ToListAsync(cancellationToken);
    var roles = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    foreach (var roleName in AccountRoleNames.All)
    {
        roles[roleName] = await roleManager.RoleExistsAsync(roleName);
    }

    return Results.Ok(new
    {
        status = "ok",
        phase = PhaseInfo.Phase,
        identityStore = "reachable",
        roles,
        emailDelivery = new
        {
            provider = emailOptions.UsesSmtp ? "smtp" : "development",
            configured = emailOptions.UsesSmtp
        },
        passkeys = "deferred_until_permanent_domain"
    });
}).RequireAuthorization("PrivilegedMfa");

app.MapGet("/api/world/cells/preview", (double latitude, double longitude, double? radiusMeters) =>
{
    if (!IsValidLatitudeLongitude(latitude, longitude))
    {
        IResult badRequestResult = Results.BadRequest(new
        {
            error = "invalid_location",
            message = "latitude must be -90..90 and longitude must be -180..180."
        });
        return badRequestResult;
    }

    var radius = ClampMapPreviewRadius(radiusMeters);
    var worldCellKey = BuildWorldCellKey(latitude, longitude);

    IResult okResult = Results.Ok(new WorldCellPreviewResponse(
        PhaseInfo.Project,
        PhaseInfo.Phase,
        worldCellKey,
        "world_cells_preview_only",
        latitude,
        longitude,
        Math.Round(latitude, 5),
        Math.Round(longitude, 5),
        radius,
        WorldCellSizeDegrees,
        "approximate_display_only",
        "not_safety_validated",
        "World-cell preview only. This does not write live movement. Resolve the cell, then use its Phase 1.1.4 resource endpoint to materialize deterministic markers.",
        new[]
        {
            "selected character location display",
            "foreground-only location",
            "canonical world_cells key preview",
            "safe placeholder map shell"
        },
        new[]
        {
            "combat",
            "inventory",
            "crafting",
            "quests",
            "creature combat",
            "resources",
            "dungeons",
            "economy",
            "fantasy map generation"
        }));
    return okResult;
}).RequireAuthorization();

app.MapGet("/api/world/cells/resolve", async (double latitude, double longitude, double? radiusMeters, IrlmmoDbContext db, CancellationToken cancellationToken) =>
{
    if (!IsValidLatitudeLongitude(latitude, longitude))
    {
        IResult badRequestResult = Results.BadRequest(new
        {
            error = "invalid_location",
            message = "latitude must be -90..90 and longitude must be -180..180."
        });
        return badRequestResult;
    }

    var radius = ClampMapPreviewRadius(radiusMeters);
    var coordinates = BuildWorldCellCoordinates(latitude, longitude);
    var now = DateTimeOffset.UtcNow;
    var wasCreated = false;

    var cell = await db.WorldCells.FirstOrDefaultAsync(x => x.CellKey == coordinates.CellKey, cancellationToken);
    if (cell is null)
    {
        wasCreated = true;
        cell = new WorldCellEntity
        {
            Id = Guid.NewGuid(),
            CellKey = coordinates.CellKey,
            Bounds = BuildWorldCellPolygon(coordinates),
            SourceRevision = "phase-0.5-resolve-v1",
            FantasyTheme = "ungenerated",
            GeneratedData = JsonSerializer.Serialize(new
            {
                phase = PhaseInfo.Phase,
                status = "resolved_placeholder",
                fantasyGeneration = false,
                gameplaySpawns = false,
                safetyValidated = false,
                cellSizeDegrees = WorldCellSizeDegrees
            }),
            GeneratedAt = now,
            ExpiresAt = null
        };

        db.WorldCells.Add(cell);
        await db.SaveChangesAsync(cancellationToken);
    }

    IResult okResult = Results.Ok(new WorldCellResolveResponse(
        PhaseInfo.Project,
        PhaseInfo.Phase,
        cell.CellKey,
        cell.Id,
        wasCreated,
        "postgres_postgis:world_cells",
        cell.SourceRevision,
        cell.FantasyTheme,
        latitude,
        longitude,
        Math.Round(coordinates.CenterLatitude, 5),
        Math.Round(coordinates.CenterLongitude, 5),
        radius,
        WorldCellSizeDegrees,
        ToBoundsDto(coordinates),
        "approximate_display_only",
        "not_safety_validated",
        cell.GeneratedAt,
        cell.ExpiresAt,
        wasCreated
            ? "World cell footprint persisted. Resource markers are materialized separately through the Phase 1.1.4 resource query endpoint."
            : "Existing world cell footprint returned. Resource markers can now be queried without using Postgres as the live movement pipe.",
        new[]
        {
            "canonical world_cells row",
            "PostGIS polygon bounds",
            "safe map shell display",
            "admin world cell lookup",
            "deterministic resource query"
        },
        new[]
        {
            "combat",
            "crafting",
            "quests",
            "creature combat",
            "dungeons",
            "economy",
            "fantasy map generation"
        }));
    return okResult;
}).RequireAuthorization();

var adminGroup = app.MapGroup("/admin").RequireAuthorization("AdministratorMfa");
adminGroup.MapGet("/performance", IRLMMO.Api.Performance.MonitorService.Read);

adminGroup.MapGet("/status", () => Results.Ok(new
{
    admin = "moderation_foundation",
    project = PhaseInfo.Project,
    phase = PhaseInfo.Phase,
    status = "online",
    message = "Phase 4.5B provides the separate browser moderation dashboard over the privacy-scoped, role-separated moderation API."
}));

// Phase 4.5 preserves the retirement of legacy broad user, alternate-character, and raw-presence
// diagnostic routes. Privileged moderation clients must use the scoped, audited
// /admin/moderation contracts and never receive exact location or unrelated account data.

adminGroup.MapGet("/world-cells", async (int? limit, IrlmmoDbContext db, CancellationToken cancellationToken) =>
{
    var take = Math.Clamp(limit.GetValueOrDefault(50), 1, 200);
    var cells = await db.WorldCells
        .AsNoTracking()
        .OrderByDescending(x => x.GeneratedAt)
        .Take(take)
        .Select(x => new WorldCellSummaryDto(
            x.Id,
            x.CellKey,
            x.SourceRevision,
            x.FantasyTheme,
            x.GeneratedAt,
            x.ExpiresAt))
        .ToListAsync(cancellationToken);

    return Results.Ok(new
    {
        phase = PhaseInfo.Phase,
        storageLane = "postgres_postgis:world_cells",
        count = cells.Count,
        cells
    });
});

adminGroup.MapGet("/world-cells/{cellKey}", async (string cellKey, IrlmmoDbContext db, CancellationToken cancellationToken) =>
{
    var normalizedCellKey = Uri.UnescapeDataString(cellKey).Trim();
    var cell = await db.WorldCells.AsNoTracking().FirstOrDefaultAsync(x => x.CellKey == normalizedCellKey, cancellationToken);
    if (cell is null)
    {
        return Results.NotFound(new { error = "world_cell_not_found", message = "World cell was not found." });
    }

    return Results.Ok(new
    {
        phase = PhaseInfo.Phase,
        storageLane = "postgres_postgis:world_cells",
        worldCell = new WorldCellSummaryDto(
            cell.Id,
            cell.CellKey,
            cell.SourceRevision,
            cell.FantasyTheme,
            cell.GeneratedAt,
            cell.ExpiresAt),
        message = "World cell lookup. Deterministic resource markers are materialized by the Phase 1.1.2 character resource query endpoint."
    });
});

app.MapHub<PresenceHub>("/realtime/presence");

app.MapHub<CombatHub>("/realtime/combat").RequireAuthorization();
app.MapHub<SocialHub>("/realtime/social").RequireAuthorization();
app.MapHub<ChatHub>("/realtime/chat").RequireAuthorization();
app.MapHub<HomeHub>("/realtime/home").RequireAuthorization();
app.MapHub<IRLMMO.Api.Endpoints.ArenaHub>("/realtime/arena").RequireAuthorization();

IRLMMO.Api.Endpoints.EditorSnapshotEndpoints.MapEditorSnapshotEndpoints(app);
app.Run();

static bool IsValidLatitudeLongitude(double latitude, double longitude) =>
    !double.IsNaN(latitude)
    && !double.IsNaN(longitude)
    && latitude is >= -90 and <= 90
    && longitude is >= -180 and <= 180;

static double ClampMapPreviewRadius(double? requestedRadiusMeters)
{
    var radius = requestedRadiusMeters.GetValueOrDefault(250);
    return Math.Clamp(radius, 25, 1000);
}

static string BuildWorldCellKey(double latitude, double longitude) =>
    BuildWorldCellCoordinates(latitude, longitude).CellKey;

static WorldCellCoordinates BuildWorldCellCoordinates(double latitude, double longitude)
{
    var resolved = WorldCellGridPolicy.Resolve(latitude, longitude);
    return new WorldCellCoordinates(
        resolved.CellKey,
        resolved.MinLatitude,
        resolved.MinLongitude,
        resolved.MaxLatitude,
        resolved.MaxLongitude);
}

static Polygon BuildWorldCellPolygon(WorldCellCoordinates coordinates) =>
    WorldCellGridPolicy.TryParse(coordinates.CellKey, out var resolved)
        ? WorldCellGridPolicy.BuildPolygon(resolved)
        : throw new InvalidOperationException("A canonical world-cell key is required to build its polygon.");

static WorldCellBoundsDto ToBoundsDto(WorldCellCoordinates coordinates) => new(
    Math.Round(coordinates.MinLatitude, 5),
    Math.Round(coordinates.MinLongitude, 5),
    Math.Round(coordinates.MaxLatitude, 5),
    Math.Round(coordinates.MaxLongitude, 5),
    Math.Round(coordinates.CenterLatitude, 5),
    Math.Round(coordinates.CenterLongitude, 5));

static string GetRequiredConfig(IConfiguration configuration, string key)
{
    var value = configuration[key];
    if (string.IsNullOrWhiteSpace(value))
    {
        throw new InvalidOperationException($"Missing required configuration value: {key}");
    }

    return value;
}

static async Task ApplyPhase05SchemaAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<IrlmmoDbContext>();

    const string sql = """
        CREATE EXTENSION IF NOT EXISTS postgis;
        CREATE EXTENSION IF NOT EXISTS pgcrypto;

        ALTER TABLE users
            ADD COLUMN IF NOT EXISTS selected_character_id uuid NULL;

        CREATE INDEX IF NOT EXISTS idx_users_selected_character_id
            ON users(selected_character_id);

        DO $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1
                FROM pg_constraint
                WHERE conname = 'users_selected_character_fk'
            ) THEN
                ALTER TABLE users
                    ADD CONSTRAINT users_selected_character_fk
                    FOREIGN KEY (selected_character_id)
                    REFERENCES characters(id)
                    ON DELETE SET NULL;
            END IF;
        END $$;

        CREATE TABLE IF NOT EXISTS world_cells (
            id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
            cell_key text NOT NULL UNIQUE,
            bounds geometry(Polygon, 4326) NOT NULL,
            source_revision text NOT NULL DEFAULT 'phase-0.5-resolve-v1',
            fantasy_theme text NOT NULL DEFAULT 'ungenerated',
            generated_data jsonb NOT NULL DEFAULT '{{}}'::jsonb,
            generated_at timestamptz NOT NULL DEFAULT now(),
            expires_at timestamptz NULL
        );

        ALTER TABLE world_cells
            ALTER COLUMN source_revision SET DEFAULT 'phase-0.5-resolve-v1';

        ALTER TABLE world_cells
            ALTER COLUMN fantasy_theme SET DEFAULT 'ungenerated';

        CREATE INDEX IF NOT EXISTS idx_world_cells_bounds_gist
            ON world_cells USING gist(bounds);
        """;

    await db.Database.ExecuteSqlRawAsync(sql);
}

static async Task ApplyPhase111MigrationsAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();
    var migrationRunner = scope.ServiceProvider.GetRequiredService<DatabaseMigrationRunner>();
    await migrationRunner.ApplyPendingAsync();
}

static async Task SeedIdentityRolesAsync(IServiceProvider services)
{
    using var scope = services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<IdentityRoleSeeder>();
    await seeder.SeedAsync();
}

readonly record struct WorldCellCoordinates(
    string CellKey,
    double MinLatitude,
    double MinLongitude,
    double MaxLatitude,
    double MaxLongitude)
{
    public double CenterLatitude => (MinLatitude + MaxLatitude) / 2.0;
    public double CenterLongitude => (MinLongitude + MaxLongitude) / 2.0;
}
