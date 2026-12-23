using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using IRLMMO.Admin.Options;
using IRLMMO.Admin.Services.Feed;
using Microsoft.Extensions.Options;

namespace IRLMMO.Admin.Services;

internal static class FeedUpload
{
    internal const int Block = 4 * 1024 * 1024;
    private const long MaxSize = 1100L * 1024 * 1024;
    private const string Root = "/srv/irlmmo-desktop";
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly Dictionary<Guid, Stage> Pending = new();
    private static readonly HttpClient Api = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromMinutes(5) };

    private sealed record Grant(Guid User, DateTimeOffset Until);
    internal sealed record Request(string Hash = "", long Bytes = 0, string Ticket = "");
    internal sealed record Reply(string Message, long Offset = 0, string Ticket = "",
        string Android = "", string Windows = "", long Revision = 0, string Hash = "");

    private sealed class Stage(string path, string hash, long bytes)
    {
        internal readonly string Path = path;
        internal readonly string Hash = hash;
        internal readonly long Bytes = bytes;
        internal string Ticket = "";
        internal ContentReview? Review;
        internal DateTimeOffset Touch = DateTimeOffset.UtcNow;
    }

    internal static async Task<IResult> Handle(string action, HttpContext context,
        IOptions<AdminApiOptions> options, ILoggerFactory logs, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        string code = context.Request.Headers["X-Pack-Key"].ToString();
        if (code.Length != 64 || !code.All(Uri.IsHexDigit)) return Results.Unauthorized();
        var origin = new Uri(options.Value.BaseUrl);
        async Task<Grant?> Authorize()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, "/api/editor/pack-access"));
            request.Headers.Add("X-Pack-Key", code);
            using var result = await Api.SendAsync(request, ct);
            if (result.StatusCode != HttpStatusCode.OK) return null;
            return await result.Content.ReadFromJsonAsync<Grant>(ct);
        }

        try
        {
            var grant = await Authorize();
            if (grant == null || grant.Until <= DateTimeOffset.UtcNow) return Results.Unauthorized();
            if (!await Gate.WaitAsync(TimeSpan.FromSeconds(5), ct))
                return Results.Conflict(new { message="Another content operation is running. Retry shortly." });
            try
            {
                var req = context.Request;
                bool chunk = action == "chunk";
                if (req.ContentLength is not (>0 and <=Block) || (!chunk && (!req.HasJsonContentType() || req.ContentLength > 2048)))
                    return Results.BadRequest(new { message="Invalid upload size or request format." });
                Request input;
                if (chunk)
                {
                    if (!long.TryParse(req.Headers["X-Offset"].ToString(), out var offset))
                        return Results.BadRequest(new { message="Missing upload offset." });
                    input = new(req.Headers["X-Feed-Hash"].ToString(), offset);
                }
                else input = await req.ReadFromJsonAsync<Request>(ct) ?? throw new InvalidDataException("Missing upload request.");

                var response = await Execute(Root, Api, origin, grant.User, action, input,
                    req.Body, req.ContentLength.Value, async () =>
                    {
                        var fresh = await Authorize();
                        return fresh != null && fresh.User == grant.User && fresh.Until > DateTimeOffset.UtcNow;
                    }, ct);
                if (action == "publish")
                    logs.CreateLogger("ClientPacks").LogInformation("Staff {Actor} activated pack revision {Revision} ZIP {Hash}",
                        grant.User, response.Revision, response.Hash);
                return Results.Ok(response);
            }
            finally { Gate.Release(); }
        }
        catch (InvalidDataException e) { return Results.Conflict(new { message=e.Message }); }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException or KeyNotFoundException)
        {
            return Results.BadRequest(new { message="Invalid content format, signature or public key. Check both pinned keys and the original Feed ZIP." });
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logs.CreateLogger("ClientPacks").LogError(e, "Client pack operation failed");
            return Results.Conflict(new { message="Check the Admin log, feed mount and available space. Check live status before retrying publication." });
        }
    }

    private static void Remove(Guid user)
    {
        if (Pending.Remove(user, out var old)) File.Delete(old.Path);
    }

    private static void CheckRoot(string root)
    {
        foreach (var name in new[] { "windows-public.pem", "android-content-public.pem", "manifest.json" })
            if (!File.Exists(Path.Combine(root, name)))
                throw new InvalidDataException($"Feed missing {name}. Check the Admin mount, trusted public keys and signed Windows app in Release Manager.");
    }

    private static Reply Describe(ContentReview review, string state, string ticket, string hash)
    {
        var mobile = review.Catalog!;
        var desktop = review.Windows!;
        return new(state + "\n\n" + review.Summary, Ticket:ticket, Android:mobile.Build.ToString(),
            Windows:desktop.Build, Revision:mobile.Revision, Hash:hash);
    }

    internal static async Task<Reply> Execute(string root, HttpClient http, Uri api, Guid actor,
        string action, Request input, Stream body, long length, Func<Task<bool>> stillAllowed, CancellationToken ct)
    {
        foreach (var user in Pending.Where(x => x.Value.Touch < DateTimeOffset.UtcNow.AddMinutes(-45))
            .Select(x => x.Key).ToArray()) Remove(user);
        if (action == "discard")
        {
            Remove(actor);
            return new("Your staged upload was cleared. Live content is unchanged.");
        }
        CheckRoot(root);
        if (action is "status" or "verify") return await InspectActive(root, http, api, action == "verify");
        Pending.TryGetValue(actor, out var stage);
        if (action == "begin")
        {
            if (input.Bytes is <1 or >MaxSize || input.Hash is not { Length:64 } || !input.Hash.All(char.IsAsciiHexDigitUpper))
                throw new InvalidDataException("Invalid Feed ZIP size or digest.");
            if (stage == null || stage.Hash != input.Hash || stage.Bytes != input.Bytes)
            {
                Remove(actor);
                if (Pending.Count >= 4) throw new InvalidDataException("The staging area is busy. Finish an earlier upload first.");
                var path = Path.GetTempFileName();
                Pending[actor] = stage = new(path, input.Hash, input.Bytes);
            }
            stage.Touch = DateTimeOffset.UtcNow;
            stage.Review = null;
            return new("Ready", new FileInfo(stage.Path).Length);
        }
        if (stage == null || input.Hash != stage.Hash)
            throw new InvalidDataException("No matching staged file. Upload the same ZIP to resume.");
        stage.Touch = DateTimeOffset.UtcNow;
        if (action == "chunk")
        {
            using var file = new FileStream(stage.Path, FileMode.Open, FileAccess.Write, FileShare.None);
            if (length is <1 or >Block || input.Bytes != file.Length || file.Length + length > stage.Bytes)
                throw new InvalidDataException("Unexpected upload position. Choose Upload & validate again to resume.");
            byte[] data = new byte[(int)length];
            await body.ReadExactlyAsync(data, ct);
            file.Position = file.Length;
            await file.WriteAsync(data, ct);
            return new("Received", file.Length);
        }

        if (action is not ("validate" or "publish")) throw new InvalidDataException("Unknown feed action.");
        using (var source = File.OpenRead(stage.Path))
        {
            if (source.Length != stage.Bytes) throw new InvalidDataException("Incomplete upload. Resume with the same file.");
            if (Convert.ToHexString(await SHA256.HashDataAsync(source, ct)) != stage.Hash)
            {
                source.Close();
                Remove(actor);
                throw new InvalidDataException("Upload checksum failed. The damaged copy was discarded. Upload again.");
            }
        }
        if (action == "validate")
        {
            stage.Review = null;
            var review = AndroidPublishing.Inspect(root, stage.Path);
            stage.Ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            stage.Review = review;
            return Describe(review, "Validated on the server. Both active catalogues will be replaced.", stage.Ticket, stage.Hash);
        }
        if (stage.Review == null || input.Ticket != stage.Ticket || !await stillAllowed())
            throw new InvalidDataException("Validation or permission expired. Review this file again.");
        var approved = stage.Review;
        stage.Review = null;
        ct.ThrowIfCancellationRequested();
        var result = AndroidPublishing.Inspect(root, stage.Path, approved);
        var reply = Describe(result, "Published. Check the client download routes next.", "", stage.Hash);
        Remove(actor);
        return reply;
    }

    private static async Task<Reply> InspectActive(string root, HttpClient http, Uri api, bool verify)
    {
        var path = Path.Combine(root, "manifest.json");
        var winBytes = File.ReadAllBytes(path);
        var app = Publishing.Inspect(path, Path.Combine(root, "windows-public.pem"));
        var win = AndroidPublishing.Desktop(root);
        var mobile = AndroidPublishing.Current(root);
        string text = (mobile?.Summary ?? "Android is using bundled content.") + "\n" +
            (AndroidPublishing.Describe(win) ?? $"Windows {app.Release.Version} is using bundled content.");
        if (verify)
        {
            if (win == null || mobile == null || win.Revision != mobile.Revision)
                throw new InvalidDataException("No matching combined revision is live. Check live status.");
            var mobileBytes = File.ReadAllBytes(AndroidPublishing.Active(root));
            var a = await AndroidPublishing.Test(http, api, mobileBytes, mobile);
            var w = await AndroidPublishing.Test(http, api, winBytes, win.Files, true);
            if (a != "OK" || w != "OK")
                throw new InvalidDataException($"Published content needs attention. Android {a}. Windows {w}. Check the API mount and retry verification.");
            if (!File.ReadAllBytes(path).SequenceEqual(winBytes) || !File.ReadAllBytes(AndroidPublishing.Active(root)).SequenceEqual(mobileBytes))
                throw new InvalidDataException("Live content changed during verification. Run the check again.");
            text = "Verified both API manifests and every referenced download piece.\n\n" + text;
        }
        return new(text, Android:mobile?.Build.ToString() ?? "", Windows:app.Release.Version,
            Revision:win != null && win.Revision == mobile?.Revision ? win.Revision : 0);
    }
}
