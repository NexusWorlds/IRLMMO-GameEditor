using System.Security.Claims;
using IRLMMO.Core.Security;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

public static partial class ModerationAdminEndpoints
{
    private static async Task<IResult> GetRoleCatalogAsync(
        ClaimsPrincipal principal, IrlmmoDbContext db, CancellationToken cancellationToken)
    {
        if (ResolveAdminUserId(principal) is not Guid actorId) return Results.Unauthorized();
        var roles = await StaffRolePolicyStore.GetAccountRoleKeysAsync(db, actorId, cancellationToken);
        var catalog = await StaffRolePolicyStore.LoadAsync(db, cancellationToken);
        var maximumRank = catalog.MaximumCustomRank(roles);
        if (maximumRank == 0) return RoleCatalogForbidden();

        var grants = await (from role in db.Roles.AsNoTracking()
                            join claim in db.RoleClaims.AsNoTracking() on role.Id equals claim.RoleId
                            where (claim.ClaimType == PackAccess.Claim || claim.ClaimType == WorldPublishing.Claim || claim.ClaimType == DungeonReleases.Claim || claim.ClaimType == ConcurrentPortalAccess.Claim) && role.Name != null
                            select new { Key = role.Name!, Type = claim.ClaimType, Mode = claim.ClaimValue }).ToListAsync(cancellationToken);
        var items = catalog.Roles.Select(role =>
        {
            var mode = role.Key == AccountRoleNames.Owner ? "manage" :
                grants.FirstOrDefault(row => row.Key == role.Key && row.Type == DungeonReleases.Claim)?.Mode;
            return new StaffRoleCatalogItem(role, catalog.CanEditRole(roles, role))
            {
                PublishWorld = role.Key == AccountRoleNames.Owner ||
                    grants.Any(g => g.Key == role.Key && g.Type == WorldPublishing.Claim && g.Mode == "publish"),
                PublishPacks = role.Key == AccountRoleNames.Owner ||
                    grants.Any(g => g.Key == role.Key && g.Type == PackAccess.Claim && g.Mode == "publish"),
                ConcurrentPortal = ConcurrentPortalAccess.Enabled(role.Key,
                    grants.FirstOrDefault(row => row.Key == role.Key && row.Type == ConcurrentPortalAccess.Claim)?.Mode),
                DungeonTesting = mode is "test" or "manage",
                ManageDungeonReleases = mode == "manage"
            };
        }).ToArray();
        return Results.Ok(new StaffRoleCatalogResponse(items, maximumRank, catalog.DelegablePermissions(roles))
        {
            CanSetDungeonAccess = roles.Contains(AccountRoleNames.Owner)
        });
    }

    private static async Task<IResult> SaveRoleCatalogEntryAsync(
        SaveStaffRoleRequest request, ClaimsPrincipal principal, IrlmmoDbContext db,
        RoleManager<IdentityRoleEntity> roleManager, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        if (ResolveAdminUserId(principal) is not Guid actorId) return Results.Unauthorized();
        var name = request.DisplayName?.Trim() ?? string.Empty;
        if (name.Length is < 2 or > 48 || name.Any(char.IsControl)
            || (request.Permissions & ~StaffGamePermission.All) != StaffGamePermission.None)
            return Results.BadRequest(new { error = "invalid_staff_role", message = "Enter a role name of 2–48 characters and choose available permissions." });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await StaffRoleInvitations.LockRoleChangesAsync(db, cancellationToken);
        if (!await HasFreshMfaAsync(principal, db, timeProvider, cancellationToken))
            return Results.Json(new { error = "fresh_mfa_required", message = "Verify MFA before editing roles." },
                statusCode: StatusCodes.Status403Forbidden);

        var actorRoles = await StaffRolePolicyStore.GetAccountRoleKeysAsync(db, actorId, cancellationToken);
        var catalog = await StaffRolePolicyStore.LoadAsync(db, cancellationToken);
        if (catalog.MaximumCustomRank(actorRoles) == 0) return RoleCatalogForbidden();

        var current = catalog.Find(request.RoleKey?.Trim());
        if (!string.IsNullOrWhiteSpace(request.RoleKey) && current is null)
            return Results.NotFound(new { error = "staff_role_not_found", message = "The role is unavailable. Reload the role list." });
        if (current is not null)
        {
            if (!catalog.CanEditRole(actorRoles, current)) return RoleCatalogForbidden();
            if (request.Revision != current.Revision)
                return Results.Conflict(new { error = "staff_role_revision_conflict", message = "Someone edited this role. Reload it before saving." });
            if (current.BuiltIn && (name != current.DisplayName || request.Rank != current.Rank))
                return Results.Conflict(new { error = "built_in_role_protected", message = "Built-in names and ranks are fixed." });
        }

        if (!catalog.CanDelegate(actorRoles, request.Permissions)
            || (current?.BuiltIn != true && !catalog.CanSetCustomRole(actorRoles, request.Rank, request.Permissions)))
            return RoleCatalogForbidden();
        if (catalog.Roles.Any(role => role.Key != current?.Key
            && string.Equals(role.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
            return Results.Conflict(new { error = "staff_role_name_in_use", message = "Choose a unique role name." });

        if ((request.PublishWorld.HasValue || request.PublishPacks.HasValue) && (!actorRoles.Contains(AccountRoleNames.Owner)
            || current?.Key != AccountRoleNames.Administrator)) return RoleCatalogForbidden();
        if (request.ConcurrentPortal.HasValue && (!actorRoles.Contains(AccountRoleNames.Owner)
            || current?.Key is AccountRoleNames.Owner or AccountRoleNames.Player))
            return RoleCatalogForbidden();

        var changeDungeonAccess = request.DungeonTesting.HasValue || request.ManageDungeonReleases.HasValue;
        if (changeDungeonAccess && (!actorRoles.Contains(AccountRoleNames.Owner)
            || current?.Key is AccountRoleNames.Owner or AccountRoleNames.Player
            || !request.DungeonTesting.HasValue || !request.ManageDungeonReleases.HasValue))
            return RoleCatalogForbidden();

        IdentityRoleEntity entity;
        if (current is null)
        {
            var id = Guid.NewGuid();
            entity = new IdentityRoleEntity { Id = id, Name = $"{AccountRoleNames.CustomStaffPrefix}{id:N}" };
            var created = await roleManager.CreateAsync(entity);
            if (!created.Succeeded) return IdentityFailure("staff_role_create_failed", created);
        }
        else
        {
            var existing = await roleManager.FindByNameAsync(current.Key);
            if (existing is null) return Results.NotFound();
            entity = existing;
        }

        var updated = new StaffRoleDefinition(entity.Name!, name, request.Rank, request.Permissions,
            (current?.Revision ?? 0) + 1, current?.BuiltIn ?? false);
        await StaffRolePolicyStore.StoreAsync(db, entity.Id, updated, cancellationToken);

        var details = current is null
            ? $"{updated.DisplayName}, rank {updated.Rank}, permissions {updated.Permissions}."
            : $"{current.DisplayName}, rank {current.Rank}, permissions {current.Permissions} → " +
              $"{updated.DisplayName}, rank {updated.Rank}, permissions {updated.Permissions}.";
        if (request.PublishWorld is bool publishWorld)
        {
            var worldGrants = await db.RoleClaims.Where(row => row.RoleId == entity.Id
                && row.ClaimType == WorldPublishing.Claim).ToListAsync(cancellationToken);
            details += $" Publish world content {worldGrants.Count != 0} to {publishWorld}.";
            db.RoleClaims.RemoveRange(worldGrants);
            if (publishWorld)
                db.RoleClaims.Add(new() { RoleId = entity.Id, ClaimType = WorldPublishing.Claim, ClaimValue = "publish" });
        }
        if (request.PublishPacks is bool publishPacks)
        {
            var grants = await db.RoleClaims.Where(row => row.RoleId == entity.Id
                && row.ClaimType == PackAccess.Claim).ToListAsync(cancellationToken);
            details += $" Publish client packs {grants.Count != 0} to {publishPacks}.";
            db.RoleClaims.RemoveRange(grants);
            if (publishPacks)
                db.RoleClaims.Add(new() { RoleId = entity.Id, ClaimType = PackAccess.Claim, ClaimValue = "publish" });
        }
        if (request.ConcurrentPortal is bool allow)
        {
            var settings = await db.RoleClaims.Where(row => row.RoleId == entity.Id
                && row.ClaimType == ConcurrentPortalAccess.Claim).ToListAsync(cancellationToken);
            var before = ConcurrentPortalAccess.Enabled(updated.Key, settings.FirstOrDefault()?.ClaimValue);
            if (before != allow)
            {
                details += $" Concurrent portal access {before} to {allow}.";
                db.RoleClaims.RemoveRange(settings);
                db.RoleClaims.Add(new() { RoleId = entity.Id, ClaimType = ConcurrentPortalAccess.Claim,
                    ClaimValue = allow ? "allow" : "deny" });
                if (!allow)
                {
                    await db.SaveChangesAsync(cancellationToken);
                    var affected = await db.AuthSessions.Where(s => s.PortalOnly && s.RevokedAt == null &&
                        db.UserRoles.Any(u => u.UserId == s.UserId && u.RoleId == entity.Id) &&
                        db.AuthSessions.Any(g => g.UserId == s.UserId && !g.PortalOnly && g.RevokedAt == null))
                        .ToListAsync(cancellationToken);
                    foreach (var portal in affected)
                    {
                        if (await ConcurrentPortalAccess.AllowedAsync(db, portal.UserId, cancellationToken)) continue;
                        portal.RevokedAt = timeProvider.GetUtcNow();
                        portal.RevokedReason = "concurrent_portal_access_removed";
                    }
                }
            }
        }
        if (changeDungeonAccess)
        {
            var previous = await db.RoleClaims.Where(row => row.RoleId == entity.Id
                && row.ClaimType == DungeonReleases.Claim).ToListAsync(cancellationToken);
            string? next = request.ManageDungeonReleases == true ? "manage"
                : request.DungeonTesting == true ? "test" : null;
            details += $" Dungeon access {previous.FirstOrDefault()?.ClaimValue ?? "none"} → {next ?? "none"}.";
            db.RoleClaims.RemoveRange(previous);
            if (next != null)
                db.RoleClaims.Add(new() { RoleId = entity.Id, ClaimType = DungeonReleases.Claim, ClaimValue = next });
        }
        db.AdminActions.Add(NewAudit(principal, current is null ? "staff_role_created" : "staff_role_edited",
            "staff_role", updated.Key, details, timeProvider.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.Ok(updated);
    }

    private static IResult RoleCatalogForbidden() =>
        Results.Json(new { error = "staff_role_scope_required", message = "Your role cannot manage this rank or permission set." },
            statusCode: StatusCodes.Status403Forbidden);
}
