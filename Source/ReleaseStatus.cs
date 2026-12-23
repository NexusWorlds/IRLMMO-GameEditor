using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;

namespace IRLMMO.GameEditor;

internal static class PackSet
{
    internal static bool Valid(string platform,IEnumerable<KeyValuePair<string,string>> files)
    {
        var names=new HashSet<string>("avatar combat-vfx crafting enemies interface interiors inventory music pets sounds world".Split(' ').Select(n=>n+".irlpak"),StringComparer.Ordinal)
        {"media.index",platform=="Android"?"documents.irlpak":"layouts.irlpak"};
        foreach(var (name,hash) in files)
            if(!names.Remove(name) || hash==null || !Regex.IsMatch(hash,@"\A[0-9A-Fa-f]{64}\z"))return false;
        return names.Count==0;
    }

    internal static Dictionary<string,string>? Read(string platform,string path,string? documents=null)
    {
        try
        {
            if(!File.Exists(path) || new FileInfo(path).Length>32768)return null;
            using var data=JsonDocument.Parse(File.ReadAllBytes(path));
            var files=data.RootElement.EnumerateObject().ToDictionary(x=>x.Name,x=>x.Value.GetString()!);
            if(!Valid(platform,files))return null;
            if(documents!=null)
            {
                using var stream=File.OpenRead(documents);
                if(stream.Length>8*1048576 || !Convert.ToHexString(SHA256.HashData(stream)).Equals(files["documents.irlpak"],StringComparison.OrdinalIgnoreCase))return null;
            }
            return files;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException){return null;}
    }

    internal static string Preview(ReleaseProjects p)=>Path.Combine(p.Desktop,"artifacts","windows-"+p.Windows+"-preview.json");
}

// A diagnostic hint only. Never authorize signing or changing the active feed from this file.
internal record LocalPackSelection(string Build,long Revision,DateTimeOffset At)
{
    internal static LocalPackSelection? Read(string? path=null)
    {
        path??=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "IRLMMO","Desktop","content","last-selection.json");
        try
        {
            if(!File.Exists(path) || new FileInfo(path).Length>1024)return null;
            var row=JsonSerializer.Deserialize<LocalPackSelection>(File.ReadAllText(path));
            return row!=null && Version.TryParse(row.Build,out _) && row.Revision>=0 && row.At!=default &&
                row.At<=DateTimeOffset.UtcNow.AddMinutes(5)?row:null;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){return null;}
    }

    internal (string Label,bool Warning) Compare(ReleaseObservation? feed)
    {
        if(feed is not {State:"Downloads verified",Revision:>0})return ("Verify downloads to compare",true);
        if(Build!=feed.Windows)return ("Different Windows build. Check the launcher update.",true);
        if(Revision==0)return ("Bundled packs. Sign in again to check for updates.",true);
        if(Revision<feed.Revision)return ("Earlier packs. Sign in again to check for updates.",true);
        if(Revision>feed.Revision)return ("Newer than the last check. Verify downloads again.",true);
        return ("Build and revision match the last verified feed",false);
    }
}

internal record ReleaseObservation(string Portal,DateTimeOffset At,long Revision,string Android,string Windows,string State)
{
    static string FileName(string kind)=>Path.Combine(AppContext.BaseDirectory,"cache","release-"+kind+".json");
    static string Site(Uri portal)=>portal.GetComponents(UriComponents.SchemeAndServer|UriComponents.Path,UriFormat.UriEscaped).TrimEnd('/');
    internal static void Remember(Uri portal,string state,FeedResult feed)=>Save("feed",new(Site(portal),DateTimeOffset.UtcNow,feed.Revision,feed.Android,feed.Windows,state));
    internal static void World(Uri portal,long revision)=>Save("world",new(Site(portal),DateTimeOffset.UtcNow,revision,"","","Published"));
    static void Save(string kind,ReleaseObservation row)
    {
        try
        {
            var path=FileName(kind);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp=path+"."+Guid.NewGuid().ToString("N");
            File.WriteAllText(temp,JsonSerializer.Serialize(row));
            File.Move(temp,path,true);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){System.Diagnostics.Trace.WriteLine(ex.Message);}
    }
    internal static ReleaseObservation? Last(string kind,string address)
    {
        try
        {
            var path=FileName(kind);
            if(!File.Exists(path)||new FileInfo(path).Length>8192)return null;
            var row=JsonSerializer.Deserialize<ReleaseObservation>(File.ReadAllText(path));
            return row!=null && row.Portal==Site(ServerSnapshotClient.PortalAddress(address))?row:null;
        }
        catch(Exception){return null;}
    }
}

public partial class MainWindow
{
    sealed partial class ReleaseCentre
    {
        void SyncStatus(int direct,int manual,bool connected)
        {
            var meta=owner.baseline.AdditionalFields;
            string release=connected?meta!["worldRelease"].ToString():"unknown";
            var world=ReleaseObservation.Last("world",owner.editorPortalAddress);
            string saved=world==null?"":$"   ·   Last published here #{world.Revision} on {VancouverClock.Local(world.At):g} Vancouver";
            var server=connected?$"World #{release}   ·   {owner.baseline.Revision}":"No publishing snapshot. Refresh in Publish world.";
            Callout("Server snapshot   /   "+direct+" direct groups   ·   "+manual+" manual",server+saved,!connected || world!=null && long.TryParse(release,out var rev) && rev<world.Revision);
            try
            {
                var p=ReleaseProjects.Open(owner.androidDirectory);
                string Build(string platform,string path,string? docs=null)
                {
                    if(PackSet.Read(platform,path,docs)!=null)return "13 packs recorded";
                    if(File.Exists(path))return "invalid baseline or archive";
                    if(platform=="Windows" && PackSet.Read(platform,PackSet.Preview(p))!=null)return "13 local packs checked · release needed";
                    return "baseline needed";
                }
                var android=Build("Android",p.AndroidBase,p.Documents);
                var windows=Build("Windows",p.WindowsBase);
                var last=ReleaseObservation.Last("feed",owner.editorPortalAddress);
                bool mismatch=last!=null && last.Revision>0 && (last.Android!=p.Android || last.Windows!=p.Windows);
                string feed=last==null?"No feed check recorded for this portal. Use Transfer & verify → Verify downloads.":
                    last.Revision<=0?$"{last.State} {VancouverClock.Local(last.At):g} Vancouver · No confirmed feed revision. Check live status before publishing.":
                    $"{last.State} {VancouverClock.Local(last.At):g} Vancouver  ·  Feed #{last.Revision}  ·  Android {last.Android} / Windows {last.Windows}"+(mismatch?"  ·  Targets differ from local builds":"");
                string preview=job?.Preview is {} run && run.Android==p.Android && run.Windows==p.Windows?
                    "\n"+run.Summary("Android")+"     /     "+run.Summary("Windows"):"\nPrepare a preview to compare pending pack changes.";
                Callout($"Android {p.Android}  ·  {android}     /     Windows {p.Windows}  ·  {windows}",feed+preview,
                    mismatch || !android.EndsWith("recorded") || !windows.EndsWith("recorded") || last?.State!="Downloads verified");
                var local=LocalPackSelection.Read();
                var comparison=local?.Compare(last);
                string title=local==null?"Windows on this PC   ·   No launch recorded":
                    $"Windows {local.Build} on this PC   ·   "+(local.Revision==0?"Bundled game packs":$"Pack revision {local.Revision}")+
                    $"   ·   {VancouverClock.Local(local.At):g} Vancouver";
                string androidGuide=last is {State:"Downloads verified",Revision:>0} ?
                    $"Android → Patch Notes. Look for build {last.Android} and pack revision {last.Revision}." :
                    "Android → Patch Notes shows the active build and packs. Verify downloads for the target.";
                Callout(title,(comparison?.Label??"Launch Desktop 0.0.114 or later, then reopen this overview.")+"\n"+androidGuide,
                    comparison?.Warning??true);
            }
            catch(Exception ex){Callout("Client builds unavailable",ex.Message,true);}
            Bar(ActionButton("Build setup","Check the original files for both builds. A local preview cannot authorize signing.",()=>Select(1)),
                ActionButton("Transfer & verify","Check the active feed on the portal. This checks the download service. The launch shown here is local to this PC. Check Patch Notes on the device for the current selection. No device details are uploaded.",()=>Select(2)));
        }
    }
}
