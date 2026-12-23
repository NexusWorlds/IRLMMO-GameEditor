using System.Security.Claims;
using IRLMMO.Api.Startup;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Security;
using IRLMMO.Core.Social;
using IRLMMO.Infrastructure.Chat;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Identity;
using IRLMMO.Infrastructure.Party;
using IRLMMO.Infrastructure.Social;
using IRLMMO.Infrastructure.Trade;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

public static partial class ModerationAdminEndpoints
{
    private static readonly TimeSpan FreshPrivilegedMfaWindow = TimeSpan.FromMinutes(10);

    public static IEndpointRouteBuilder MapModerationAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/internal/character-roster", CharacterRosterEndpoint.ReadAsync)
            .ExcludeFromDescription();
        var group = endpoints.MapGroup("/admin/moderation");
        group.MapGet("/access", GetPortalAccessAsync).RequireAuthorization();
        group.MapGet("/capabilities", GetCapabilitiesAsync).RequireAuthorization();
        group.MapGet("/reports", ListReportsAsync).RequireStaffPermission(StaffPortalPermissions.Reports);
        group.MapGet("/reports/pending-count", GetPendingReportCountAsync).RequireStaffPermission(StaffGamePermission.UpdateReportStatus);
        group.MapGet("/reports/{reportId:guid}", GetReportAsync).RequireStaffPermission(StaffPortalPermissions.Reports);
        group.MapPut("/reports/{reportId:guid}/status", UpdateStatusAsync).RequireStaffPermission(StaffGamePermission.UpdateReportStatus);
        group.MapPost("/enforcements", ApplyEnforcementAsync).RequireStaffPermission(StaffPortalPermissions.ApplyEnforcement);
        group.MapPost("/enforcements/{enforcementId:guid}/revoke", RevokeEnforcementAsync).RequireStaffPermission(StaffPortalPermissions.LiftEnforcement);
        group.MapPost("/chat/messages/{messageId:guid}/remove", RemoveChatMessageAsync).RequireStaffPermission(StaffGamePermission.RemoveChatMessages);
        group.MapPost("/chat/announcements", CreateAnnouncementAsync).RequireStaffPermission(StaffGamePermission.PublishAnnouncements);
        group.MapGet("/audit", ListAdminActionsAsync).RequireStaffPermission(StaffGamePermission.ViewAuditLog);
        group.MapPost("/users/{userId:guid}/sessions/invalidate", InvalidateUserSessionsAsync).RequireStaffPermission(StaffGamePermission.ForceSignOut);
        group.MapGet("/players", SearchStaffAccountsAsync).RequireStaffPermission(StaffGamePermission.LookupPlayers);
        group.MapGet("/players/{userId:guid}", GetPlayerOverviewAsync)
            .RequireStaffPermission(StaffGamePermission.LookupPlayers | StaffPortalPermissions.LiftEnforcement);
        group.MapGet("/staff/accounts", SearchStaffAccountsAsync).RequireAuthorization("AdministratorMfa");
        group.MapGet("/staff/role-catalog", GetRoleCatalogAsync).RequireAuthorization("AdministratorMfa");
        group.MapPost("/staff/role-catalog", SaveRoleCatalogEntryAsync).RequireAuthorization("AdministratorMfa");
        group.MapGet("/staff/accounts/{userId:guid}", GetStaffAccountDetailsAsync).RequireAuthorization("AdministratorMfa");
        group.MapPost("/staff/users/{userId:guid}/invite", CreateStaffInvitationAsync).RequireAuthorization("AdministratorMfa");
        group.MapDelete("/staff/users/{userId:guid}/invite/{invitationId:guid}", CancelStaffInvitationAsync).RequireAuthorization("AdministratorMfa");
        group.MapGet("/staff/users/{userId:guid}/roles", GetStaffRolesAsync).RequireAuthorization("AdministratorMfa");
        group.MapPut("/staff/users/{userId:guid}/roles/{roleName}", GrantStaffRoleAsync).RequireAuthorization("AdministratorMfa");
        group.MapPost("/staff/users/{userId:guid}/roles/{roleName}/remove", RemoveStaffRoleAsync).RequireAuthorization("AdministratorMfa");
        return endpoints;
    }

    private static async Task<IResult> GetCapabilitiesAsync(
        ClaimsPrincipal principal,
        IrlmmoDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var access = await ResolveVerifiedStaffAsync(principal, db, cancellationToken);
        if (access is null) return Results.Forbid();
        var roles = access.RoleKeys;
        var capabilities = ModerationCapabilityPolicy.Resolve(access.Permissions, roles);
        await AuditAsync(
            db,
            principal,
            "moderation_capabilities_viewed",
            "moderation_capabilities",
            null,
            null,
            timeProvider,
            cancellationToken);
        return Results.Ok(new
        {
            phase = IRLMMO.Core.Constants.PhaseInfo.Phase,
            roles = roles.OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToArray(),
            capabilities,
            serverTimeUtc = timeProvider.GetUtcNow()
        });
    }

    private static async Task<IResult> GetPortalAccessAsync(
        ClaimsPrincipal principal, IrlmmoDbContext db, CancellationToken cancellationToken)
    {
        var access = await ResolveVerifiedStaffAsync(principal, db, cancellationToken);
        if (access is null) return Results.Forbid();

        var roleLabels = access.RoleKeys.Where(AccountRoleNames.IsStaffRole)
            .Select(access.Catalog.DisplayName).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        return Results.Ok(new StaffPortalAccess(access.Permissions,
            access.Catalog.MaximumCustomRank(access.RoleKeys) > 0, roleLabels)
        {
            CanTestDungeons = ResolveAdminUserId(principal) is Guid id &&
                await DungeonReleases.For(db, id, cancellationToken) != DungeonReleases.Access.None
        });
    }

    private static Task<StaffRoleAccess?> ResolveVerifiedStaffAsync(
        ClaimsPrincipal principal, IrlmmoDbContext db, CancellationToken cancellationToken) =>
        string.Equals(principal.FindFirstValue("mfa"), "true", StringComparison.OrdinalIgnoreCase)
        && ResolveAdminUserId(principal) is { } userId
            ? StaffRolePolicyStore.GetAccessAsync(db, userId, cancellationToken)
            : Task.FromResult<StaffRoleAccess?>(null);

    private static Guid? ResolveAdminUserId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;

    private static IReadOnlyCollection<string> ResolveRoles(ClaimsPrincipal principal) =>
        principal.FindAll(ClaimTypes.Role).Select(item => item.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    private static string CleanReason(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var cleaned = value.Trim();
        return cleaned[..Math.Min(cleaned.Length, 500)];
    }
}
