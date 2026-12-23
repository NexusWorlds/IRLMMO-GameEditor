using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using IRLMMO.Infrastructure.Data;

namespace IRLMMO.Api.Endpoints;

internal static class PackAccess
{
    internal const string Claim = "irlmmo:pack-publish";
    private sealed record Grant(Guid User, DateTimeOffset Until);
    private static readonly ConcurrentDictionary<string, Grant> Codes = new();
    private static readonly object Sync = new();

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/admin/editor/pack-key", Issue).RequireAuthorization("AdministratorMfa");
        endpoints.MapPost("/api/editor/pack-access", Check).AllowAnonymous();
    }

    private static async Task<IResult> Issue(HttpContext context, IrlmmoDbContext db,
        TimeProvider clock, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var user)
            || !await WorldPublishing.Allowed(db, user, ct, Claim))
            return Results.Json(new { error="pack_access_required", message="Check Publish client packs in Roles." }, statusCode:403);
        if (!await ModerationAdminEndpoints.VerifyDungeonAdmin(context.User, db, clock, ct))
            return Results.Json(new { error="fresh_mfa_required", message="Verify MFA before issuing a code." }, statusCode:403);
        lock (Sync)
        {
            var now = clock.GetUtcNow();
            foreach (var item in Codes)
                if (item.Value.User == user || item.Value.Until <= now) Codes.TryRemove(item.Key, out _);
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            Codes[key] = new(user, now.AddMinutes(15));
            return Results.Ok(new { key });
        }
    }

    private static async Task<IResult> Check(HttpContext context, IrlmmoDbContext db,
        TimeProvider clock, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var key = context.Request.Headers["X-Pack-Key"].ToString();
        if (key.Length != 64 || !Codes.TryGetValue(key, out var grant) || grant.Until <= clock.GetUtcNow()
            || !await WorldPublishing.Allowed(db, grant.User, ct, Claim) || !Codes.ContainsKey(key))
            return Results.Unauthorized();
        return Results.Ok(new { grant.User, grant.Until });
    }
}
