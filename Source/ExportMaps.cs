using System.IO;
using System.Windows;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    async Task PublishSavedMaps(List<string> results,List<string> errors){
        var project=dungeonProject;
        var state=State;
        var book=state.Queues??state.PublishedQueues;
        var all=ContentFiles.Compare(baseline,working);
        var local=ContentFiles.DungeonOnlyKeys(working,project.Dungeons);
        var changed=all.Where(x=>local.Contains((x.Category,x.Id))).ToDictionary(r=>(r.Category,r.Id));
        var maps=new List<DungeonDefinition>();
        var signatures=new Dictionary<string,string>();
        foreach(var map in project.Dungeons){
            bool dirty=!state.Maps.TryGetValue(map.Id,out var saved)||saved.Hash!=WorkspaceState.Hash(map);
            if(map.Arena!=null){
                if(dirty&&book?.Queues.Any(q=>q.Maps.Contains(map.Id))!=true)
                    errors.Add(map.Name+" stays local. Assign the arena to a queue or attach it to a season.");
                continue;
            }
            var records=DungeonFiles.Dependencies(map,working).Where(x=>changed.ContainsKey((x.Category,x.Record.Id)))
                .Select(x=>changed[(x.Category,x.Record.Id)]).ToArray();
            if(records.Length>0){
                signatures[map.Id]=WorkspaceState.Hash(records);
                if(state.SentRecords.GetValueOrDefault(map.Id)!=signatures[map.Id])dirty=true;
            }
            if(dirty)maps.Add(map);
        }
        bool queues=book!=null && (state.QueuesPending||project.Dungeons.Any(m=>m.Arena!=null&&
            book.Queues.Any(q=>q.Maps.Contains(m.Id))&&state.Maps.GetValueOrDefault(m.Id)?.Hash!=WorkspaceState.Hash(m)));
        if(maps.Count>0||queues){
            var portal=ServerSnapshotClient.PortalAddress(editorPortalAddress);
            var summary=string.Join("\n",maps.Select(m=>m.Name+"  /  "+(state.Maps.GetValueOrDefault(m.Id)?.Stage??"New")+" to Test"));
            if(maps.Count>0)summary+="\nReplacing a map ends active runs and removes it from public play until republished.";
            if(queues)summary+="\nReplace all arena queues and NPC services with the saved settings.";
            var key=AskCode(portal,false,summary,queues||maps.Any(m=>state.Maps.ContainsKey(m.Id)));
            if(key==null){errors.Add("Map and queue publication skipped. Event changes remain local.");return;}
            try{
                if(maps.Count>0){
                    Status.Text="Checking map revisions...";
                    var live=(await DungeonDownload.List(portal,key)).ToDictionary(m=>m.Id);
                    var images=FestivalMapUpload.Images(AppContext.BaseDirectory);
                    using var staging=new ReleaseJob();
                    var uploads=new List<(DungeonDefinition Map,string Path)>();
                    foreach(var map in maps){
                        var before=state.Maps.GetValueOrDefault(map.Id);
                        if((live.GetValueOrDefault(map.Id)?.Revision??"")!=(before?.Revision??""))
                            throw new InvalidOperationException(map.Name+" changed on the server. Sync before sending maps.");
                        var path=Path.Combine(staging.Folder,uploads.Count+".dungeon.zip");
                        DungeonFiles.Export(path,map,project,baseline,working,images);
                        uploads.Add((map,path));
                    }
                    foreach(var (map,path) in uploads){
                        Status.Text="Sending "+map.Name+" to Test...";
                        var bytes=File.ReadAllBytes(path);
                        var receipt=await DungeonUpload.Send(portal,key,map.Id,bytes,confirmed:(stage,revision)=>{
                            AcceptMapUpload(map.Id,bytes,stage,revision);
                            if(signatures.TryGetValue(map.Id,out var hash))state.SentRecords[map.Id]=hash;
                            else state.SentRecords.Remove(map.Id);
                            draftDirty=true;
                        });
                        results.Add("Server confirmed "+receipt);
                        PersistDraft();
                    }
                }
                if(queues&&book!=null){
                    var bundle=WorkspaceState.CompileQueues(project,book,state.QueueRevision);
                    Status.Text="Sending queues and arena layouts...";
                    var receipt=await DungeonUpload.Send(portal,key,"arena_queues",bundle.Pack(),confirmed:(_,revision)=>{
                        foreach(var arena in bundle.Arenas){
                            var map=project.Dungeons.Single(m=>m.Id==arena.MapId);
                            state.Maps[map.Id]=MapBaseline.Create(map,"Queue",revision);
                        }
                        foreach(var pair in state.Maps.Where(p=>p.Value.Stage=="Queue"&&!bundle.Arenas.Any(a=>a.MapId==p.Key)).ToArray())
                            state.Maps[pair.Key]=pair.Value with{Stage="Local only",Revision=""};
                        state.QueueRevision=revision;state.PublishedQueues=book;state.Queues=null;draftDirty=true;
                    });
                    results.Add("Server confirmed "+receipt);PersistDraft();
                }
                dungeonKey=key;dungeonPortal=portal.AbsoluteUri;
            }catch(UnauthorizedAccessException){dungeonKey="";throw;}
        }
        foreach(var doc in state.Edits.Values.ToArray()){
            try{
                if(doc.Id=="frostlight"&&doc.Enabled&&!SeasonWorkspace.Festival().Links.Where(l=>l.Kind!="Dungeon").All(doc.Links.Contains))
                    throw new InvalidDataException("Restore required festival links before enabling the event.");
                var receipt=await SendFestival(doc,text=>Status.Text=text,false);
                if(receipt==null){errors.Add(doc.Title+" publication skipped.");continue;}
                results.Add(doc.Title+" confirmed. "+receipt);
                var current=await SeasonSync.Read(ServerSnapshotClient.PortalAddress(editorPortalAddress),dungeonKey,doc.Id,true);
                if(current.Info.Revision!=doc.ServerRevision)throw new InvalidDataException("Read-back differs. Sync before retrying.");
                state.Seasons[doc.Id]=current;state.Edits.Remove(doc.Id);
                draftDirty=true;
                if(EditorHost.Content is SeasonWorkspace open&&open.CurrentSeason.Id==doc.Id&&current.Event!=null)
                    open.AcceptIncoming(current);
                PersistDraft();
            }catch(Exception ex){errors.Add(doc.Title+". "+ex.Message);}
        }
    }
}
