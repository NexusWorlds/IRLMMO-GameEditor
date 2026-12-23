using System.Globalization;
using System.Text.Json;

namespace IRLMMO.Admin.Services;

public sealed partial class AdminApiSession
{
    internal async Task<string?> GetServerBuildAsync(HttpContext context, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            using var response = await SendAuthenticatedRawAsync(context, HttpMethod.Get, "/admin/server-build", null, timeout.Token);
            if (!response.IsSuccessStatusCode) return null;
            using var payload = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(timeout.Token), cancellationToken: timeout.Token);
            var root = payload.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("build", out var build)
                && build.ValueKind == JsonValueKind.Number && build.TryGetInt32(out var number) && number > 0)
                return number.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
            ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            // A partial deployment or temporary outage must not prevent dashboard access.
        }
        return null;
    }
}
