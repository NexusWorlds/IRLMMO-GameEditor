using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace IRLMMO.GameEditor;

internal static class WorkspaceSync
{
    internal static string TakeGrant(ContentSnapshot snapshot)
    {
        if(snapshot.AdditionalFields?.Remove("workspaceRead",out var value)!=true||
           value.ValueKind!=JsonValueKind.String||!ServerSnapshotClient.IsConnectionKey(value.GetString()!))
            throw new InvalidDataException("Full sync needs Workspace 768 and Manage dungeon releases. The current workspace has been kept.");
        return value.GetString()!;
    }

    internal static async Task<(DungeonProject Project,ContentSnapshot Baseline)> Download(Uri portal,
        string grant,ContentSnapshot snapshot,DungeonProject local,string app,IProgress<string> progress,HttpMessageHandler? handler=null)
    {
        string cache=Path.Combine(app,"cache","maps");
        Directory.CreateDirectory(cache);
        var deferred=new List<string>();
        var events=MainWindow.ExtractSeasons(snapshot,deferred)??throw new InvalidDataException("Incomplete seasonal catalogue.");
        foreach(var id in deferred){
            progress.Report("Reading seasonal artwork for "+id);
            var read=await SeasonSync.Read(portal,grant,id,true,handler);
            if(read.Event==null)throw new InvalidDataException("Season changed during sync. Please retry.");
            events.Add(id,read);
        }
        var list=await DungeonDownload.List(portal,grant,handler);
        var maps=new List<(DungeonReleaseInfo,DungeonDownload.Source)>();
        foreach(var info in list){
            progress.Report($"Map {maps.Count+1} of {list.Length}   /   {info.Name}   /   {info.Stage}");
            string path=Path.Combine(cache,info.Revision+".zip");
            byte[]? bytes=null;
            if(File.Exists(path)&&new FileInfo(path).Length<=40*1024*1024){
                bytes=await File.ReadAllBytesAsync(path);
                if(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes))!=info.Revision)bytes=null;
            }
            if(bytes==null){
                bytes=await DungeonDownload.Fetch(portal,grant,info,handler);
                ContentFiles.WriteAtomic(path,tmp=>File.WriteAllBytes(tmp,bytes));
            }
            maps.Add((info,DungeonDownload.Read(bytes,info.Id)));
        }
        var final=await DungeonDownload.List(portal,grant,handler);
        if(final.Length!=list.Length||list.Any(m=>!final.Any(f=>m.Id==f.Id&&m.Revision==f.Revision&&m.Stage==f.Stage)))
            throw new InvalidDataException("Map releases changed during sync. Retry to receive a consistent catalogue.");
        progress.Report("Checking linked records and reconstructing arena maps...");
        return WorkspaceState.Prepare(snapshot,local,events,maps,Path.Combine(app,"dungeon-assets"),portal.AbsoluteUri);
    }
}
