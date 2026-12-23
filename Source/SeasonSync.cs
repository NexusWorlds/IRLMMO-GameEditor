using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

internal sealed record SeasonStatus(string Id,bool Published,string? Revision,bool Enabled,bool StaffOnly,
    string? ProjectKey,string? Edition,string? Title,long Total,long Goal,long Contributors,int Stage,DateTimeOffset AsOfUtc)
{
    public bool ChangesJournal(SeasonDefinition draft)=>Published&&ProjectKey!=null&&
        (draft.Project?.Key!=ProjectKey||draft.Project.Edition!=Edition||draft.StaffOnly!=StaffOnly);
}
internal sealed record SeasonRead(SeasonStatus Info,SeasonDefinition? Event);
internal static class SeasonSync
{
    internal static async Task<SeasonRead> Read(Uri portal,string key,string id,bool full,HttpMessageHandler? handler=null){
        if(!ServerSnapshotClient.IsConnectionKey(key))throw new UnauthorizedAccessException("Use a current Dungeon testing code.");
        // The same local staff portal used by the catalogue and dungeon editors.
        // Do not expand this exception to arbitrary private hosts or ports.
        var localPortal=portal.AbsoluteUri==ServerSnapshotClient.DefaultPortal;
        if(portal.Scheme!=Uri.UriSchemeHttps&&!(portal.Scheme==Uri.UriSchemeHttp&&(portal.IsLoopback||localPortal)))
            throw new InvalidOperationException("Use the configured local staff portal or an HTTPS address.");
        using var client=new HttpClient(handler??new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false,UseProxy=!localPortal},handler==null){
            Timeout=TimeSpan.FromSeconds(90),MaxResponseContentBufferSize=40*1024*1024};
        async Task<byte[]> Fetch(string? revision){
            var path="SeasonDownload?id="+Uri.EscapeDataString(id)+(revision==null?"":"&revision="+revision);
            using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(portal,path));
            request.Headers.Add("X-Dungeon-Key",key);
            using var response=await client.SendAsync(request).ConfigureAwait(false);
            if((int)response.StatusCode is 401 or 403)throw new UnauthorizedAccessException("Renew your Dungeon testing code with Manage dungeon releases.");
            if((int)response.StatusCode==409)throw new InvalidOperationException("Publication changed during download. Sync again.");
            if(!response.IsSuccessStatusCode||response.Content.Headers.ContentType?.MediaType!=(revision==null?"application/json":"application/zip"))
                throw new InvalidDataException($"Cannot read the published event (HTTP {(int)response.StatusCode}). Check the portal and server sync patch.");
            return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }
        var bytes=await Fetch(null).ConfigureAwait(false);
        using var json=JsonDocument.Parse(bytes);
        var s=json.Deserialize<SeasonStatus>(JsonSerializerOptions.Web)??throw new InvalidDataException();
        if(s.Id!=id||!json.RootElement.TryGetProperty("published",out _)||
           (s.Published&&(s.Revision?.Length!=64||!s.Revision.All(Uri.IsHexDigit)||s.Goal<0||s.Total<0||s.Contributors<0)))
            throw new InvalidDataException("Invalid publication status.");
        if(!full||!s.Published)return new(s,null);
        var archive=await Fetch(s.Revision).ConfigureAwait(false);
        return new(s,Decode(archive,s));
    }

    internal static SeasonDefinition Decode(byte[] archive,SeasonStatus s){
        if(Convert.ToHexStringLower(SHA256.HashData(archive))!=s.Revision)throw new InvalidDataException("Publication checksum mismatch.");
        static byte[] Read(ZipArchiveEntry? entry,long limit){
            if(entry==null||entry.Length<=0||entry.Length>limit)throw new InvalidDataException("Missing or oversized event data.");
            using var stream=entry.Open();
            var bytes=new byte[(int)entry.Length];stream.ReadExactly(bytes);
            if(stream.ReadByte()!=-1)throw new InvalidDataException("Incorrect entry length.");
            return bytes;
        }
        using var zip=new ZipArchive(new MemoryStream(archive));
        using var header=JsonDocument.Parse(Read(zip.GetEntry("definition.json"),65536));
        var meta=header.RootElement;
        var doc=meta.Deserialize<SeasonDefinition>(JsonSerializerOptions.Web)??throw new InvalidDataException();
        if(zip.Entries.Count!=2||meta.GetProperty("schema").GetInt32()!=1||doc.Id!=s.Id||s.ChangesJournal(doc)
            ||doc.Project?.Key!=s.ProjectKey||doc.StaffOnly!=s.StaffOnly||doc.Enabled!=s.Enabled)
            throw new InvalidDataException("Publication and journal do not match.");
        var hash=meta.GetProperty("sha256").GetString();
        var data=Read(zip.GetEntry(hash+".irlseason"),33554432);
        if(data.Length!=meta.GetProperty("bytes").GetInt32()||Convert.ToHexString(SHA256.HashData(data))!=hash)
            throw new InvalidDataException("Incorrect season artwork pack.");
        using var pack=new ZipArchive(new MemoryStream(data));
        using var scene=JsonDocument.Parse(Read(pack.GetEntry("scene.json"),4096));
        var root=scene.RootElement;
        if(root.GetProperty("schema").GetInt32()!=1||root.GetProperty("id").GetString()!=doc.Id)throw new InvalidDataException("Wrong season scene.");
        doc.Snow=root.GetProperty("snow").GetInt32();
        doc.World=root.GetProperty("world").GetBoolean();
        doc.Home=root.GetProperty("home").GetBoolean();
        doc.Guild=root.GetProperty("guild").GetBoolean();
        doc.Art=[];
        long left=33550336;
        foreach(var entry in pack.Entries.Where(x=>x.FullName!="scene.json")){
            string k=Path.GetFileNameWithoutExtension(entry.FullName);
            if(!SeasonDefinition.Keys.Contains(k)||entry.FullName!="art/"+k+".png")throw new InvalidDataException("Unknown seasonal artwork.");
            doc.Art.Add(k,Read(entry,Math.Min(left,8388608)));
            left-=entry.Length;
        }
        doc.ServerRevision=s.Revision;
        doc.Validate();
        return doc;
    }
}

internal partial class SeasonWorkspace
{
    internal Func<string,bool,bool,Task<SeasonRead?>>? ReadSeason {get;init;}
    bool loadingSeason;
    bool initialPreset=true;
    async void OnSeasonLoaded(object sender,RoutedEventArgs args){
        if(initialPreset&&!dirty&&!loadingSeason)await LoadSeason(true,true);
    }
    async void PullSeason(object sender,RoutedEventArgs args)=>await LoadSeason(true,false);
    async void RefreshTotals(object sender,RoutedEventArgs args)=>await LoadSeason(false,false);
    internal async Task LoadSeason(bool full,bool auto){
        if(loadingSeason||ReadSeason==null)return;
        string id=EventId.Text.Trim();
        if(id!="frostlight"){Status.Text="Server sync is available for Frostlight.";return;}
        if(full&&!auto&&!CanLeave())return;
        var original=doc;
        int tab=Tabs.SelectedIndex;
        loadingSeason=true;IsEnabled=false;
        try{
            Status.Text="Reading the published season…";
            var result=await ReadSeason(id,full,auto);
            if(result==null){
                Status.Text=auto?"Local preset. Use Sync from server to open an existing season.":"Sync cancelled. Local content unchanged.";
                return;
            }
            if(doc!=original||auto&&dirty)return;
            if(result.Event is {} remote&&full){
                ShowEvent(remote,null);
                Tabs.SelectedIndex=tab;
                initialPreset=false;
            }
            DisplayProgress(result.Info);
            Status.Text=!result.Info.Published?"No season published at this portal. Local content unchanged.":
                full?"Loaded the published event. Edits stay local until you publish.":"Refreshed progress only. Local settings preserved.";
        }catch(Exception ex){
            ServerNote.Text="Sync failed. Local content unchanged. "+ex.Message;
            Status.Text=ServerNote.Text;
        }finally{loadingSeason=false;IsEnabled=true;}
    }
    internal void DisplayProgress(SeasonStatus s){
        ProjectMeter.Visibility=Visibility.Collapsed;
        ServerNote.Text="";
        if(!s.Published){ServerHeading.Text="No published season";return;}
        var audience=s.StaffOnly?"Staff":"Public";
        ServerHeading.Text=s.ProjectKey==null?"Published without a community project":
            $"{s.Title}   ·   {s.Edition}   ·   {audience}"+(s.Enabled?"":"   ·   Disabled");
        if(s.ProjectKey!=null&&s.Goal>0){
            ProjectMeter.Value=Math.Clamp(100.0*s.Total/s.Goal,0,100);
            ProjectMeter.Visibility=Visibility.Visible;
            ServerNote.Text=$"{s.Total:N0} / {s.Goal:N0} Spirit   ·   {Math.Floor(ProjectMeter.Value)}%   ·   {s.Contributors:N0} contributors   ·   Stage {s.Stage}%\n";
        }else if(s.ProjectKey!=null)ServerNote.Text="The server has not set a goal yet.\n";
        ServerNote.Text+=$"Server snapshot at {s.AsOfUtc:yyyy-MM-dd HH:mm:ss} UTC   ·   {s.Revision![..8]}";
        if(s.Revision!=doc.ServerRevision)ServerNote.Text+="\nYour local copy differs from the publication. Sync before publishing.";
    }
}

public partial class MainWindow
{
    async Task<SeasonRead?> ReadSeasonFromPortal(string id,bool full,bool auto){
        var cached=dungeonPortal==editorPortalAddress&&ServerSnapshotClient.IsConnectionKey(dungeonKey);
        if(!cached&&auto)return null;
        var portal=ServerSnapshotClient.PortalAddress(editorPortalAddress);
        var secret=dungeonKey;
        if(!cached){
            var panel=new StackPanel{Margin=new Thickness(16),Width=430};
            var site=new TextBox{Text=editorPortalAddress};
            var key=new PasswordBox{MaxLength=64,Padding=new Thickness(5)};
            site.TextChanged+=(_,_)=>key.Clear();
            panel.Children.Add(ExplainRelease(site,"Staff portal","Use the same portal as Publish Frostlight. Only use the default HTTP address on your trusted local network."));
            panel.Children.Add(ExplainRelease(key,"Dungeon testing code","Use a current code with Manage dungeon releases. This only reads the current publication."));
            var dialog=new Window{Title="Sync seasonal event",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Content=panel,SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize};
            var submit=Button(full?"Load from server":"Refresh progress",()=>dialog.DialogResult=true);
            submit.IsEnabled=false;
            key.PasswordChanged+=(_,_)=>submit.IsEnabled=ServerSnapshotClient.IsConnectionKey(key.Password.Trim());
            panel.Children.Add(Buttons(submit,new Button{Content="Cancel",IsCancel=true}));
            if(dialog.ShowDialog()!=true)return null;
            portal=ServerSnapshotClient.PortalAddress(site.Text);secret=key.Password.Trim();
        }
        try{
            var snapshot=await SeasonSync.Read(portal,secret,id,full);
            dungeonPortal=editorPortalAddress=portal.AbsoluteUri;dungeonKey=secret;
            return snapshot;
        }catch{dungeonKey="";throw;}
    }
}
