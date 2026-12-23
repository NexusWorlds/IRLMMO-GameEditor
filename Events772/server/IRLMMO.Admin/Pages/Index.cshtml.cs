using IRLMMO.Admin.Models;
using IRLMMO.Admin.Services;
using IRLMMO.Core.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IRLMMO.Admin.Pages;

public sealed class IndexModel(AdminApiSession apiSession) : PageModel
{
    public StaffPortalAccess Access { get; private set; } = StaffPortalAccess.Empty;
    public IReadOnlyList<ModerationReportSummary> Reports { get; private set; } = Array.Empty<ModerationReportSummary>();
    public string? ServerBuild { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        var accessResult = await apiSession.GetPortalAccessAsync(HttpContext);
        if (!accessResult.Success || accessResult.Value is null)
        {
            if (accessResult.StatusCode == StatusCodes.Status401Unauthorized) return RedirectToPage("/Account/Login");
            if (accessResult.StatusCode == StatusCodes.Status403Forbidden) return RedirectToPage("/Account/AccessDenied");
            ErrorMessage = accessResult.ErrorMessage ?? "The staff dashboard could not load.";
            return Page();
        }

        Access = accessResult.Value;
        if (!string.IsNullOrWhiteSpace(Request.Query["findTool"])) return Page();
        ServerBuild = await apiSession.GetServerBuildAsync(HttpContext, cancellationToken);
        if (!Access.AllowsAny(StaffPortalPermissions.Reports)) return Page();

        var reportsResult = await apiSession.GetReportsAsync(HttpContext, "open", null, null, "newest", 20, cancellationToken);
        if (!reportsResult.Success)
        {
            ErrorMessage = reportsResult.ErrorMessage;
            return Page();
        }

        Reports = reportsResult.Value!.Reports;
        return Page();
    }

}
