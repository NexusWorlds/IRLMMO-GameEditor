using System.Security.Claims;
using IRLMMO.Core.Guilds;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Housing;

namespace IRLMMO.Api.Endpoints;

public static partial class HomeEndpoints
{
    private static async Task<IResult> EnterGuildHallAsync(ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver, HomeAuthorityService service, IRLMMO.Infrastructure.Data.IrlmmoDbContext db, CancellationToken ct)
    {
        var resolved = await ResolveAsync(principal, resolver, ct);
        if (resolved.Error is not null) return resolved.Error;
        var guest = GuildSite.Temporary && await SeasonPublication.Visible(principal,db,resolved.Context!.UserId,DateTimeOffset.UtcNow,ct);
        var result = await service.EnterGuildHallAsync(resolved.Context!, ct,guest);
        return result.Success ? Results.Ok(new { instance = result.Value }) : Error(result);
    }

    private static async Task<IResult> GetGuildHallAccessAsync(Guid instanceId, ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver, HomeAuthorityService service, CancellationToken ct)
    {
        var resolved = await ResolveAsync(principal, resolver, ct);
        if (resolved.Error is not null) return resolved.Error;
        var access = await service.GuildAccessAsync(resolved.Context!, instanceId, ct);
        return access is null
            ? Results.Json(new { error = "guild_hall_forbidden", message = "Enter your guild's hall first." }, statusCode: 403)
            : Results.Ok(access);
    }

    private static async Task<IResult> GetGuildVaultAsync(Guid instanceId, ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver, HomeStorageService service, CancellationToken ct)
    {
        var resolved = await ResolveAsync(principal, resolver, ct);
        if (resolved.Error is not null) return resolved.Error;
        var result = await service.GetGuildVaultAsync(resolved.Context!, instanceId, ct);
        return result.Success ? Results.Ok(result.Value) : Error(result);
    }

    private static async Task<IResult> GetGuildVaultLogAsync(Guid instanceId, long? beforeId,
        ClaimsPrincipal principal, AuthenticatedCharacterContextResolver resolver, HomeStorageService service,
        HttpResponse response, CancellationToken ct)
    {
        response.Headers.CacheControl = "private, no-store";
        var resolved = await ResolveAsync(principal, resolver, ct);
        if (resolved.Error is not null) return resolved.Error;
        var result = await service.GetGuildVaultLogAsync(resolved.Context!, instanceId, beforeId, ct);
        return result.Success ? Results.Ok(result.Value) : Error(result);
    }

    private static async Task<IResult> ChangeGuildVaultAsync(Guid instanceId, GuildVaultCommand command,
        ClaimsPrincipal principal, AuthenticatedCharacterContextResolver resolver, HomeStorageService service, CancellationToken ct)
    {
        var resolved = await ResolveAsync(principal, resolver, ct);
        if (resolved.Error is not null) return resolved.Error;
        var result = await service.ChangeGuildVaultAsync(resolved.Context!, instanceId, command, ct);
        return result.Success ? Results.Ok(result.Value) : Error(result);
    }

    private static async Task<IResult> SetGuildHallAccessAsync(Guid instanceId, GuildBankRules rules,
        ClaimsPrincipal principal, AuthenticatedCharacterContextResolver resolver,
        HomeAuthorityService service, CancellationToken ct)
    {
        var resolved = await ResolveAsync(principal, resolver, ct);
        if (resolved.Error is not null) return resolved.Error;
        var result = await service.SetGuildBankAccessAsync(resolved.Context!, instanceId, rules, ct);
        return result.Success ? Results.Ok(result.Value) : Error(result);
    }
}
