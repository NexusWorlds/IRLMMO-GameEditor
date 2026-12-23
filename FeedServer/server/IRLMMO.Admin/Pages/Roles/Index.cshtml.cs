using System.ComponentModel.DataAnnotations;
using IRLMMO.Admin.Services;
using IRLMMO.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IRLMMO.Admin.Pages.Roles;

[Authorize(Policy = "Administrator")]
public sealed class IndexModel(AdminApiSession apiSession) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? RoleKey { get; set; }
    [BindProperty] public RoleForm Input { get; set; } = new();

    public StaffRoleCatalogResponse? Catalog { get; private set; }
    public StaffRoleCatalogItem? Selected { get; private set; }
    public string? ErrorMessage { get; private set; }
    public bool CanEdit => Selected?.CanEdit ?? string.IsNullOrEmpty(RoleKey);

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        var result = await apiSession.GetRoleCatalogAsync(HttpContext, cancellationToken);
        if (result.StatusCode == StatusCodes.Status401Unauthorized) return RedirectToPage("/Account/Login");
        if (!result.Success || result.Value is null)
        {
            ErrorMessage = result.ErrorMessage ?? "The role list is unavailable.";
            return Page();
        }

        Catalog = result.Value;
        Selected = Catalog.Roles.FirstOrDefault(item => item.Role.Key == RoleKey);
        if (Selected is null && !string.IsNullOrEmpty(RoleKey))
            ErrorMessage = "The selected role is unavailable.";
        Input = Selected is { } entry ? RoleForm.FromRole(entry.Role) :
            new RoleForm { Rank = Math.Min(Catalog.MaximumCustomRank, 150) };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || Input.Permissions.Any(permission =>
            !StaffPortalPermissions.Options.Any(option => option.Permission == permission)))
        {
            TempData["ErrorMessage"] = "Choose the permissions shown in the role editor.";
            return RedirectToPage(new { roleKey = Input.RoleKey });
        }

        var permissions = Input.Permissions.Aggregate(StaffGamePermission.None, (mask, permission) => mask | permission);
        var request = new SaveStaffRoleRequest(Input.RoleKey, Input.DisplayName, Input.Rank, permissions, Input.Revision)
        {
            PublishPacks = Input.EditPacks ? Input.PublishPacks : null,
            PublishWorld = Input.EditWorld ? Input.PublishWorld : null,
            ConcurrentPortal = Input.EditConcurrentPortal ? Input.ConcurrentPortal : null,
            DungeonTesting = Input.EditDungeonAccess ? Input.TestDungeons : null,
            ManageDungeonReleases = Input.EditDungeonAccess ? Input.ManageDungeonReleases : null
        };
        var result = await apiSession.SaveRoleAsync(HttpContext, request, cancellationToken);
        if (result.StatusCode == StatusCodes.Status401Unauthorized) return RedirectToPage("/Account/Login");
        if (result.StatusCode == StatusCodes.Status403Forbidden && result.ErrorCode == "fresh_mfa_required")
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "Verify MFA before editing roles.";
            return RedirectToPage("/Account/StepUp", new { returnUrl = Url.Page("/Roles/Index", new { roleKey = Input.RoleKey }) });
        }

        if (!result.Success || result.Value is null)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "The role could not be saved.";
            return RedirectToPage(new { roleKey = Input.RoleKey });
        }

        TempData["StatusMessage"] = "Role saved.";
        return RedirectToPage(new { roleKey = result.Value.Key });
    }

    public sealed class RoleForm
    {
        public string? RoleKey { get; set; }
        public bool EditWorld { get; set; }
        public bool EditPacks { get; set; }
        public bool PublishPacks { get; set; }
        public bool PublishWorld { get; set; }
        public bool ConcurrentPortal { get; set; }
        public bool EditConcurrentPortal { get; set; }
        public bool EditDungeonAccess { get; set; }
        public bool TestDungeons { get; set; }
        public bool ManageDungeonReleases { get; set; }
        public long Revision { get; set; }
        [Display(Name = "Role name")] public string DisplayName { get; set; } = string.Empty;
        public int Rank { get; set; }
        public List<StaffGamePermission> Permissions { get; set; } = [];

        public static RoleForm FromRole(StaffRoleDefinition role) => new()
        {
            RoleKey = role.Key,
            DisplayName = role.DisplayName,
            Rank = role.Rank,
            Revision = role.Revision,
            Permissions = StaffPortalPermissions.Options.Where(option => role.Permissions.HasFlag(option.Permission))
                .Select(option => option.Permission).ToList()
        };
    }
}
