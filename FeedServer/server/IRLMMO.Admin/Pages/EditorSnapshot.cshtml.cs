using System.Net;
using IRLMMO.Admin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace IRLMMO.Admin.Pages;

[Authorize(Policy = "Administrator")]
public sealed class EditorSnapshotModel(AdminApiSession api, EditorSnapshotTickets tickets) : PageModel
{
    public string? ErrorMessage { get; private set; }
    public string? PublishingCode { get; private set; }

    public async Task<IActionResult> OnPostPublishCodeAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await api.WorldCodeAsync(HttpContext, ct);
        if (result.StatusCode == 401) return RedirectToPage("/Account/Login");
        if (result.ErrorCode == "fresh_mfa_required")
        {
            TempData["WorldNotice"] = "After verifying MFA, select Create publishing code again.";
            return RedirectToPage("/Account/StepUp", new { returnUrl=Url.Page("/EditorSnapshot") });
        }
        if (result.Success) PublishingCode = result.Value?.Key;
        else ErrorMessage = result.ErrorMessage ?? "Check Publish world content in Roles.";
        return Page();
    }

    public string? PackCode { get; private set; }

    public async Task<IActionResult> OnPostPackCodeAsync(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await api.PackCodeAsync(HttpContext, ct);
        if (result.StatusCode == 401) return RedirectToPage("/Account/Login");
        if (result.ErrorCode == "fresh_mfa_required")
        {
            TempData["WorldNotice"] = "After verifying MFA, select Create pack code again.";
            return RedirectToPage("/Account/StepUp", new { returnUrl=Url.Page("/EditorSnapshot") });
        }
        if (result.Success) PackCode = result.Value?.Key;
        else ErrorMessage = result.ErrorMessage ?? "Check Publish client packs in Roles.";
        return Page();
    }

    public string? ConnectionKey { get; private set; }

    public Task<IActionResult> OnGetDownloadAsync(CancellationToken ct) => GetSnapshotAsync(false, ct);
    public Task<IActionResult> OnPostConnectAsync(CancellationToken ct) => GetSnapshotAsync(true, ct);

    private async Task<IActionResult> GetSnapshotAsync(bool pair, CancellationToken ct)
    {
        using var response = await api.GetEditorSnapshotAsync(HttpContext, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            return RedirectToPage("/Account/Login", new { returnUrl = Request.Path.ToString() });
        if (response.StatusCode == HttpStatusCode.Forbidden)
            return RedirectToPage("/Account/StepUp", new { returnUrl = Request.Path.ToString() });
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "application/json")
        {
            ErrorMessage = "The GameServer could not supply content. Check that the API is running the matching build.";
            return Page();
        }

        Response.Headers.CacheControl = "no-store";
        var snapshot = await response.Content.ReadAsByteArrayAsync(ct);
        if (!pair)
            return File(snapshot, "application/json", "IRLMMO-content-snapshot.json");

        ConnectionKey = tickets.Issue(snapshot, DateTimeOffset.UtcNow);
        if (ConnectionKey is null)
            ErrorMessage = "A connection key could not be issued. Download the snapshot or retry after earlier keys expire.";
        return Page();
    }
}
