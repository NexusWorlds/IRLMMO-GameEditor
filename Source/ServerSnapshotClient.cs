using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace IRLMMO.GameEditor;

internal static class ServerSnapshotClient
{
    internal const string DefaultPortal = "http://192.168.1.72:5081/";
    private const int MaxSnapshotBytes = 32 * 1024 * 1024;

    internal static Uri PortalAddress(string input)
    {
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out var baseAddress) ||
            baseAddress.Scheme is not ("http" or "https") || baseAddress.UserInfo.Length > 0 ||
            baseAddress.Query.Length > 0 || baseAddress.Fragment.Length > 0)
            throw new ArgumentException("Enter the base HTTP or HTTPS address of the Staff Portal.");

        return new Uri(baseAddress.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/");
    }

    internal static bool IsConnectionKey(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    internal static async Task<(ContentSnapshot Snapshot, byte[] Payload)> DownloadAsync(
        Uri portal, string key, HttpMessageHandler? transport = null)
    {
        if (!IsConnectionKey(key))
            throw new ArgumentException("Paste the 64-character key from the Staff Portal.");

        using var client = new HttpClient(transport ?? new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        }, disposeHandler: transport is null)
        {
            Timeout = TimeSpan.FromSeconds(25),
            MaxResponseContentBufferSize = MaxSnapshotBytes
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(portal, "editor/snapshot/pull"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await client.SendAsync(request);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidDataException("The connection key is invalid, expired, or already used. Create a new one in the portal.");
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidDataException("This Staff Portal does not have the Game Editor connection endpoint.");
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "application/json")
            throw new InvalidDataException("This portal did not return a content snapshot. Check the portal address and build.");

        var payload = await response.Content.ReadAsByteArrayAsync();
        using var input = new MemoryStream(payload, writable: false);
        return (ContentFiles.OpenSnapshot(input), payload);
    }
}

