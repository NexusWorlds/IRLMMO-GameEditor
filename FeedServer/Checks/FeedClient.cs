using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace IRLMMO.GameEditor;

internal sealed record FeedResult(string Message, long Offset=0, string Ticket="", string Android="",
    string Windows="", long Revision=0, string Hash="");

internal sealed class FeedClient : IDisposable
{
    private const int Block=4*1024*1024;
    private readonly Uri portal;
    private readonly HttpClient client;

    public FeedClient(Uri portal, string code, HttpMessageHandler? handler=null)
    {
        if(!ServerSnapshotClient.IsConnectionKey(code))
            throw new InvalidDataException("Paste the 64-character pack code from Editor snapshot. World and dungeon codes cannot publish packs.");
        this.portal=portal;
        client=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false},handler==null)
        {
            MaxResponseContentBufferSize=128*1024,Timeout=TimeSpan.FromMinutes(10)
        };
        client.DefaultRequestHeaders.Add("X-Pack-Key",code);
    }

    public void Dispose()=>client.Dispose();

    private async Task<FeedResult> Send(string action,string hash,long offset,string ticket,
        CancellationToken ct,byte[]? chunk=null)
    {
        using var msg=new HttpRequestMessage(HttpMethod.Post,new Uri(portal,"editor/feed/"+action));
        msg.Content=new ByteArrayContent(chunk??JsonSerializer.SerializeToUtf8Bytes(new {hash,bytes=offset,ticket}));
        msg.Content.Headers.ContentType=new MediaTypeHeaderValue(chunk==null?"application/json":"application/octet-stream");
        if(chunk!=null)
        {
            msg.Headers.Add("X-Feed-Hash",hash);
            msg.Headers.Add("X-Offset",offset.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        using var response=await client.SendAsync(msg,ct).ConfigureAwait(false);
        var bytes=await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        if(!response.IsSuccessStatusCode)
        {
            string reason=(int)response.StatusCode switch
            {
                401 or 403=>"Get a fresh pack code in Editor snapshot and check Publish client packs under Roles.",
                404=>"Install the Client Pack Publishing patch and deploy API and Admin.",
                413=>"The Staff Portal rejected a 4 MiB block. Check its upload limit.",
                _=>"Portal returned HTTP "+(int)response.StatusCode+". Check live status before retrying."
            };
            try
            {
                using var doc=JsonDocument.Parse(bytes);
                if(doc.RootElement.TryGetProperty("message",out var val))reason=val.GetString()??reason;
            }
            catch(JsonException) { }
            throw new InvalidDataException(reason);
        }
        if(response.Content.Headers.ContentType?.MediaType!="application/json")
            throw new InvalidDataException("Expected a pack response. Check your Staff Portal address.");
        return JsonSerializer.Deserialize<FeedResult>(bytes,JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Empty feed response.");
    }

    public Task<FeedResult> Check(string action,CancellationToken ct)=>
        action is "status" or "verify" or "discard" ? Send(action,"",0,"",ct) : throw new ArgumentException(nameof(action));

    public async Task<FeedResult> Stage(string file,IProgress<string> progress,CancellationToken ct)
    {
        using var source=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        if(source.Length is <1 or >1100L*1024*1024)
            throw new InvalidDataException("The combined transfer ZIP must be at most 1,100 MiB.");
        using(var zip=new ZipArchive(source,ZipArchiveMode.Read,true))
        {
            if(zip.GetEntry("windows.json")==null || zip.GetEntry("android.json")==null ||
                zip.Entries.Any(x=>x.FullName is not ("windows.json" or "android.json") &&
                    !(x.FullName.StartsWith("packs/",StringComparison.Ordinal) && x.FullName.Length==77 &&
                    x.FullName.EndsWith(".irlpak",StringComparison.Ordinal) && x.FullName.Substring(6,64).All(char.IsAsciiHexDigitUpper))))
                throw new InvalidDataException("Choose the combined ZIP in Feed. App installers, loose layouts and world exports cannot be uploaded here.");
        }
        progress.Report("Checking the local ZIP…");
        source.Position=0;
        string hash=Convert.ToHexString(await SHA256.HashDataAsync(source,ct).ConfigureAwait(false));
        var ready=await Send("begin",hash,source.Length,"",ct).ConfigureAwait(false);
        if(ready.Offset<0 || ready.Offset>source.Length)throw new InvalidDataException("Invalid upload position.");
        source.Position=ready.Offset;
        int retries=0;
        while(source.Position<source.Length)
        {
            var start=source.Position;
            progress.Report($"Uploading   {start/1e6:N1} of {source.Length/1e6:N1} MB   ·   {start*100/source.Length}%");
            var block=new byte[(int)Math.Min(Block,source.Length-start)];
            await source.ReadExactlyAsync(block,ct).ConfigureAwait(false);
            FeedResult receipt;
            try{receipt=await Send("chunk",hash,start,"",ct,block).ConfigureAwait(false);}
            catch(Exception ex) when(!ct.IsCancellationRequested && retries<2 && ex is HttpRequestException or TaskCanceledException)
            {
                // The server may have accepted the block before the response was lost.
                progress.Report("Connection interrupted. Checking the saved upload position…");
                await Task.Delay(500 * ++retries,ct).ConfigureAwait(false);
                var resume=await Send("begin",hash,source.Length,"",ct).ConfigureAwait(false);
                if(resume.Offset!=start && resume.Offset!=source.Position)
                    throw new InvalidDataException("Unexpected saved upload position. Retry the same ZIP to resume.");
                source.Position=resume.Offset;
                continue;
            }
            if(receipt.Offset!=source.Position)throw new InvalidDataException("The upload position changed. Retry the same ZIP to resume.");
        }
        progress.Report("Upload complete. Checking signatures, versions, pieces and complete packs…");
        var review=await Send("validate",hash,0,"",ct).ConfigureAwait(false);
        if(review.Hash!=hash || string.IsNullOrEmpty(review.Ticket) || review.Revision<=0 ||
            string.IsNullOrEmpty(review.Android) || string.IsNullOrEmpty(review.Windows))
            throw new InvalidDataException("The server review does not match the selected ZIP.");
        return review;
    }

    public async Task<FeedResult> Publish(FeedResult review,CancellationToken ct)
    {
        var reply=await Send("publish",review.Hash,0,review.Ticket,ct).ConfigureAwait(false);
        if(reply.Hash!=review.Hash || reply.Revision!=review.Revision || reply.Windows!=review.Windows || reply.Android!=review.Android)
            throw new InvalidDataException("Unexpected publication receipt. Check live status.");
        return reply;
    }
}
