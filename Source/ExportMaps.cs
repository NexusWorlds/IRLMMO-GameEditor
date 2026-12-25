using System.IO;
using System.Windows;

namespace IRLMMO.GameEditor;

internal sealed record MapUploadChoice(DungeonDefinition? Map, string Label, string? Error)
{
    public bool Send {get;set;}

    internal static MapUploadChoice[] Review(IEnumerable<DungeonDefinition> pending, bool queues, DungeonProject project,
        ContentSnapshot working, DungeonImages images)
    {
        var options=new List<MapUploadChoice>();
        // Stage destinations before maps whose guides offer them.
        foreach(var map in pending.OrderBy(m=>m.Objects.Any(n=>n.FinderService!=null))){
            var stage=project.Workspace?.Maps.GetValueOrDefault(map.Id)?.Stage??"New";
            string? issue;
            try{issue=DungeonFiles.Check(map,project,working,images).FirstOrDefault();}
            catch(InvalidDataException error){issue=error.Message;}
            options.Add(new(map,$"{map.Name}  /  {stage} to Test",issue));
        }
        if(queues)options.Add(new(null,"Replace arena queues and their NPC services",null));
        // If the original batch would have failed, require a deliberate selection before sending anything.
        if(options.All(o=>o.Error==null))foreach(var o in options)o.Send=true;
        return options.ToArray();
    }

    internal static string? MissingDestination(MapUploadChoice[] choices,WorkspaceState state)
    {
        var selected=choices.Where(c=>c.Send && c.Map!=null).Select(c=>c.Map!).ToArray();
        foreach(var map in selected)
            foreach(var npc in map.Objects)
                if(npc.FinderService is {} service && selected.All(m=>m.Id!=service.DungeonId) &&
                    string.IsNullOrEmpty(state.Maps.GetValueOrDefault(service.DungeonId)?.Revision))
                    return $"{map.Name} needs the destination for {npc.Name}. Select {service.Title} or upload it first.";
        return null;
    }
}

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
        var deferred=new HashSet<string>();
        var staged=new HashSet<string>();
        if(maps.Count>0||queues){
            var portal=ServerSnapshotClient.PortalAddress(editorPortalAddress);
            Status.Text="Checking pending maps...";
            var images=FestivalMapUpload.Images(AppContext.BaseDirectory);
            var choices=MapUploadChoice.Review(maps,queues,project,working,images);
            foreach(var option in choices.Where(c=>c.Error!=null))
                errors.Add(option.Map!.Name+" stays local. "+option.Error);
            if(choices.All(c=>c.Error!=null)){errors.Add("No valid maps to send. Event changes remain local.");return;}
            string summary=choices.Any(o=>o.Error!=null)
                ? "Some maps failed validation. Select the valid maps you want to send. Unchecked changes stay local."
                : "Select what to send. Unchecked changes stay local.";
            if(maps.Count>0)summary+="\nReplacing a map ends active runs and removes it from public play until republished.";
            var key=AskCode(portal,false,summary,true,choices);
            if(key==null){errors.Add("Map and queue publication skipped. Event changes remain local.");return;}
            if(MapUploadChoice.MissingDestination(choices,state) is {} missing)
                throw new InvalidDataException(missing+" No maps sent.");
            foreach(var option in choices.Where(c=>!c.Send)){
                if(option.Map!=null)deferred.Add(option.Map.Id);
                if(option.Error==null)results.Add((option.Map?.Name??"Arena queues")+" left pending.");
            }
            maps=choices.Where(c=>c.Send&&c.Map!=null).Select(c=>c.Map!).ToList();
            queues=choices.Any(c=>c.Send&&c.Map==null);
            try{
                if(maps.Count>0){
                    Status.Text="Checking map revisions...";
                    var live=(await DungeonDownload.List(portal,key)).ToDictionary(m=>m.Id);
                    using var staging=new ReleaseJob();
                    var uploads=new List<(DungeonDefinition Map,string Path)>();
                    foreach(var map in maps){
                        var before=state.Maps.GetValueOrDefault(map.Id);
                        if((live.GetValueOrDefault(map.Id)?.Revision??"")!=(before?.Revision??""))
                            throw new InvalidOperationException(map.Name+" changed on the server. Sync before sending maps.");
                        var path=Path.Combine(staging.Folder,uploads.Count+".dungeon.zip");
                        try{DungeonFiles.Export(path,map,project,baseline,working,images);}
                        catch(Exception ex){throw new InvalidDataException(map.Name+" export failed. No maps sent. "+ex.Message,ex);}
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
                        staged.Add(map.Id);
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
            if(doc.Enabled && doc.Plan.Ids.Any(deferred.Contains)){
                results.Add(doc.Title+" settings remain local because a linked map was left pending.");
                continue;
            }
            if(doc.Enabled && !doc.StaffOnly && doc.Plan.Ids.Any(staged.Contains)){
                results.Add(doc.Title+" settings remain local. Publish the linked Test maps in game first, then sync the catalogue and apply the event settings.");
                continue;
            }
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
