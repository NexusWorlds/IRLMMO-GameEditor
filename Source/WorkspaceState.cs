using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using IRLMMO.Activities;

namespace IRLMMO.GameEditor;

// Stored in the same atomic file as the editable document. Never serialized into a release.
internal sealed class WorkspaceState
{
    public ZoneEventOption[]? EventOptions {get;set;}
    public QueueBook? Queues {get;set;}
    public QueueBook? PublishedQueues {get;set;}
    // Defaults also cover NPCs configured before their first map placement.
    public Dictionary<string,DungeonFinderService> NpcFinders {get;set;}=[];
    internal static IEnumerable<DungeonObject> Hosts(DungeonProject project,string id) =>
        project.Dungeons.Where(m=>m.Zone!=null && m.Arena==null).SelectMany(m=>m.Objects)
            .Where(o=>o.Kind==DungeonObjectKind.Npc && o.ContentId==id && o.Interactable);

    internal DungeonFinderService? FinderFor(DungeonProject project,string id){
        var hosts=Hosts(project,id).ToArray();
        return hosts.Length==0 ? NpcFinders.GetValueOrDefault(id) : hosts.Select(n=>n.FinderService).FirstOrDefault(x=>x!=null);
    }

    internal void SetFinder(DungeonProject project,string id,DungeonFinderService? service){
        if(service==null)NpcFinders.Remove(id);else NpcFinders[id]=service;
        foreach(var npc in Hosts(project,id))npc.FinderService=service;
    }

    public Dictionary<string,string> SentRecords {get;set;}=[];
    public string QueueRevision {get;set;}="";
    internal bool QueuesPending=>Queues!=null&&Hash(Queues)!=Hash(PublishedQueues);
    internal QueueBook QueueChoices(DungeonProject project){
        if((Queues??PublishedQueues) is {} saved)return saved;
        var id=Seasons.GetValueOrDefault("frostlight")?.Event?.Arena?.MapId;
        if(id==null&&!Seasons.ContainsKey("frostlight"))id="frostlight_snowgrounds";
        return id!=null&&project.Dungeons.Any(m=>m.Id==id&&m.Arena!=null)
            ?new([new("snowgrounds","Snowball Fight","frostlight",[id])],new(){["adventure.frostlight_bellrunner.nell"]="snowgrounds"})
            :new([],[]);
    }
    internal static QueueBundle CompileQueues(DungeonProject project,QueueBook book,string revision){
        var arenas=book.Queues.SelectMany(q=>q.Maps).Distinct().Select(id=>{
            var m=project.Dungeons.SingleOrDefault(d=>d.Id==id&&d.Arena!=null)
                ??throw new InvalidDataException($"Missing arena {id}. Edit queue membership before publishing.");
            return DungeonFiles.CompileArena(m,project);
        }).ToArray();
        return new(revision,book,arenas);
    }
    public Dictionary<string,MapBaseline> Maps {get;set;} = [];
    public Dictionary<string,SeasonRead> Seasons {get;set;} = [];
    public Dictionary<string,SeasonDefinition> Edits {get;set;} = [];
    public DateTimeOffset? CatalogueSync {get;set;}
    public string? Portal {get;set;}
    public string? RecentEvent {get;set;}
    

    internal static string Hash<T>(T value) => Convert.ToHexStringLower(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(value,JsonSerializerOptions.Web)));

    internal IEnumerable<string> Changes(DungeonProject project)
    {
        if(QueuesPending)yield return "Arena queues and NPC services";
        foreach(var map in project.Dungeons)
            if(!Maps.TryGetValue(map.Id,out var saved))yield return "New map   "+map.Name;
            else if(saved.Hash!=Hash(map))yield return "Edited map   "+map.Name;
        foreach(var entry in Edits.Values)yield return "Season   "+entry.Title;
    }

    internal static DungeonDefinition RestoreArena(ArenaRules rules,DungeonProject catalogue)
    {
        rules.Validate();
        if(rules.Layout==null || rules.MapId==null)throw new InvalidDataException("Arena has no saved layout.");
        using var input=new MemoryStream(Convert.FromBase64String(rules.Layout));
        using var gzip=new GZipStream(input,CompressionMode.Decompress);
        using var data=new MemoryStream();
        var buffer=new byte[16384];
        int count;
        while((count=gzip.Read(buffer))>0){
            if(data.Length+count>4*1024*1024)throw new InvalidDataException("Arena layout exceeds 4 MiB.");
            data.Write(buffer,0,count);
        }
        using var layout=JsonDocument.Parse(data.ToArray());
        var root=layout.RootElement;
        var arena=root.GetProperty("dungeon").Deserialize<DungeonDefinition>(JsonSerializerOptions.Web);
        if(arena==null||arena.Id!=rules.MapId||arena.Width!=rules.Columns||arena.Height!=rules.Height)
            throw new InvalidDataException("Invalid arena identity or dimensions.");
        var sheets=root.GetProperty("assets").EnumerateArray().Select(a=>a.GetProperty("id").GetString()!).ToArray();
        if(sheets.Length==0||sheets.Any(id=>!catalogue.Assets.Any(a=>a.Id==id)))throw new InvalidDataException("Arena artwork missing from map catalogue.");
        arena.Arena=rules with {Layout=null,MapId=null};
        // Marker objects aren't in the player layout. Their positions are in the collision rows.
        for(int y=0;y<arena.Height;y++)
        for(int x=0;x<arena.Width;x++){
            var role=rules.Rows[y][x] switch {'A'=>"spawnA",'B'=>"spawnB",'o'=>"pile",_=>null};
            if(role==null)continue;
            var marker=DungeonFiles.MatchProp(role,new(x,y),sheets[0]);
            var markerId=Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                $"{arena.Id}/{role}/{x}/{y}")))[..32];
            arena.Objects.Add(marker.CopyPlacement(markerId,new(x,y),null,""));
        }
        if(!DungeonFiles.CompileArena(arena,catalogue).Rows.SequenceEqual(rules.Rows))
            throw new InvalidDataException("The reconstructed arena does not match the published layout.");
        return arena;
    }

    internal static (DungeonProject Project,ContentSnapshot Baseline) Prepare(
        ContentSnapshot snapshot,DungeonProject local,Dictionary<string,SeasonRead> events,
        IReadOnlyList<(DungeonReleaseInfo Info,DungeonDownload.Source Source)> maps,string directory,string portal)
    {
        var old=local.Workspace??new();
        var options=snapshot.AdditionalFields?.Remove("zoneEventOptions",out var choices)==true?choices.Deserialize<ZoneEventOption[]>(JsonSerializerOptions.Web):null;
        QueueDownload? download=null;
        if(snapshot.AdditionalFields?.Remove("arenaCatalogue",out var queues)==true){
            download=queues.Deserialize<QueueDownload>(JsonSerializerOptions.Web);
            if(download==null||Convert.ToHexStringLower(SHA256.HashData(download.Archive))!=download.Revision)
                throw new InvalidDataException("Arena catalogue revision mismatch.");
        }
        if(download==null&&old.QueueRevision!="")throw new InvalidDataException("Server did not return the saved arena queues. Workspace kept.");
        var (server,world,_)=DungeonDownload.Merge(new(),snapshot,maps.Select(m=>m.Source).ToArray(),directory,true,true);
        var state=new WorkspaceState{EventOptions=options,Portal=portal,CatalogueSync=DateTimeOffset.UtcNow,Seasons=events,
            Edits=new(old.Edits),NpcFinders=new(old.NpcFinders),RecentEvent=old.RecentEvent};
        var stages=maps.ToDictionary(m=>m.Info.Id,m=>(m.Info.Stage,m.Info.Revision));
        if(download!=null){
            var bundle=QueueBundle.Read(download.Archive);
            bundle.Validate();
            state.PublishedQueues=bundle.Book;
            state.QueueRevision=download.Revision;
            foreach(var rules in bundle.Arenas){
                var arena=RestoreArena(rules,server);
                stages.Add(arena.Id,("Queue",download.Revision));
                server.Dungeons.Add(arena);
            }
        }
        if(old.QueuesPending&&Hash(old.Queues)!=Hash(state.PublishedQueues)){
            if(old.QueueRevision!=state.QueueRevision)throw new InvalidDataException("Arena queues changed here and on the server. Save a recovery copy before discarding or merging your edits.");
            state.Queues=old.Queues;
        }
        if(download==null)foreach(var season in events.Values)
            if(season.Event?.Arena is {Layout:not null} rules){
                var arena=RestoreArena(rules,server);
                stages.Add(arena.Id,("Season",season.Info.Revision!));
                server.Dungeons.Add(arena);
            }
        foreach(var id in state.Edits.Keys.ToArray())
            if(events.TryGetValue(id,out var current)&&Hash(current.Event)==Hash(state.Edits[id]))
                state.Edits.Remove(id);

        var next=new DungeonProject{Workspace=state};
        next.Prefabs.AddRange(local.Prefabs);
        next.Assets.AddRange(server.Assets);
        next.Assets.AddRange(local.Assets.Where(a=>next.Assets.All(b=>b.Id!=a.Id)));
        foreach(var incoming in server.Dungeons){
            var stage=stages[incoming.Id];
            var previous=old.Maps.GetValueOrDefault(incoming.Id);
            var edited=local.Dungeons.FirstOrDefault(m=>m.Id==incoming.Id);
            var pending=edited!=null && (previous==null || Hash(edited)!=previous.Hash);
            var saved=MapBaseline.Create(incoming,stage.Stage,stage.Revision);
            state.Maps.Add(incoming.Id,saved);
            if(pending && Hash(edited)!=saved.Hash){
                if(previous==null || (previous.Revision!=stage.Revision && previous.Hash!=saved.Hash))
                    throw new InvalidDataException($"Both copies of {incoming.Name} changed. Sync stopped. Your workspace is intact. Export your map or discard its edits before retrying.");
                next.Dungeons.Add(edited!);
            }else next.Dungeons.Add(incoming);
        }
        // An older season may have been published without its arena. Retain authoring
        // sources absent from the server as explicitly local, never as playable releases.
        foreach(var map in local.Dungeons.Where(m=>!state.Maps.ContainsKey(m.Id))){
            if(old.Maps.TryGetValue(map.Id,out var prior))
                state.Maps.Add(map.Id,prior with {Stage="Local only",Revision=""});
            next.Dungeons.Add(map);
        }
        return (next,world);
    }
}

internal sealed record MapBaseline(string Stage,string Revision,string Hash,byte[] Data)
{
    internal static MapBaseline Create(DungeonDefinition map,string stage,string revision){
        using var bytes=new MemoryStream();
        using(var compressed=new BrotliStream(bytes,CompressionLevel.Fastest,true))
            JsonSerializer.Serialize(compressed,map,JsonSerializerOptions.Web);
        return new(stage,revision,WorkspaceState.Hash(map),bytes.ToArray());
    }
    internal DungeonDefinition Restore(){
        using var data=new MemoryStream(Data);
        using var stream=new BrotliStream(data,CompressionMode.Decompress);
        return JsonSerializer.Deserialize<DungeonDefinition>(stream,JsonSerializerOptions.Web)!;
    }
}
