using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IRLMMO.Activities;

internal sealed record QueueDefinition(string Id,string Title,string? Season,string[] Maps,string Type="snowball");
internal sealed record QueueBook(QueueDefinition[] Queues,Dictionary<string,string> Services);
internal sealed record QueueDownload(string Revision,byte[] Archive);

internal sealed class ArenaPool(QueueDefinition queue,ArenaRules[] maps)
{
    internal readonly QueueDefinition Queue=queue;
    internal readonly ArenaRules[] Maps=maps;
    internal readonly string[] Modes=ArenaRules.QueueModes.Where(mode=>maps.Any(m=>m.Allows(mode))).ToArray();
    readonly Dictionary<string,int> cursors=[];
    // Called under the matchmaking lock only after a group has formed.
    internal ArenaRules Next(string mode){
        var eligible=Maps.Where(m=>m.Allows(mode)).ToArray();
        int index=cursors.GetValueOrDefault(mode);
        cursors[mode]=(index+1)%eligible.Length;
        return eligible[index];
    }
}

internal sealed record QueueBundle(string BaseRevision,QueueBook Book,ArenaRules[] Arenas)
{
    internal const string FileName="arena-queues.json";
    internal Dictionary<string,ArenaPool> Validate(){
        static bool Valid(string? id)=>id!=null&&Regex.IsMatch(id,@"\A[a-zA-Z0-9_.-]{1,128}\z");
        if(Book?.Queues==null||Book.Services==null||Arenas==null||Book.Queues.Length>64||Book.Services.Count>512||Arenas.Length>24)
            throw new InvalidDataException("Use at most 64 queues, 512 NPCs and 24 distinct arenas.");
        var maps=new Dictionary<string,ArenaRules>();
        foreach(var map in Arenas){
            if(map?.Layout==null||!Valid(map.MapId)||!maps.TryAdd(map.MapId!,map))
                throw new InvalidDataException("Missing or duplicate arena layout.");
            map.Validate();
        }
        var pools=new Dictionary<string,ArenaPool>();
        foreach(var q in Book.Queues){
            if(q==null||!Valid(q.Id)||pools.ContainsKey(q.Id)||q.Type!="snowball"||string.IsNullOrWhiteSpace(q.Title)||q.Title.Length>48||
               q.Title.Any(char.IsControl)||q.Season!=null&&!Valid(q.Season)||q.Maps==null||q.Maps.Length==0||
               q.Maps.Any(id=>id==null||!maps.ContainsKey(id))||q.Maps.Distinct().Count()!=q.Maps.Length)
                throw new InvalidDataException("Each queue needs a unique ID, a title and one or more valid arena maps.");
            var entries=q.Maps.Select(id=>maps[id]).ToArray();
            if(entries.Any(m=>m.TeamSize!=entries[0].TeamSize))
                throw new InvalidDataException(q.Title+" requires matching team sizes across its maps.");
            pools.Add(q.Id,new(q,entries));
        }
        if(Book.Services.Any(p=>!Valid(p.Key)||p.Value==null||!pools.ContainsKey(p.Value))||
           maps.Keys.Except(Book.Queues.SelectMany(q=>q.Maps)).Any())
            throw new InvalidDataException("Unassigned arena or invalid NPC service.");
        return pools;
    }
    internal byte[] Pack(){
        Validate();
        using var stream=new MemoryStream();
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true)){
            using var file=zip.CreateEntry(FileName).Open();
            JsonSerializer.Serialize(file,this,JsonSerializerOptions.Web);
        }
        var result=stream.ToArray();
        Read(result);
        return result;
    }
    internal static QueueBundle Read(byte[] archive){
        if(archive.Length>1024*1024)throw new InvalidDataException("Queue export exceeds 1 MiB.");
        using var zip=new ZipArchive(new MemoryStream(archive));
        if(zip.Entries.Count!=1||zip.GetEntry(FileName) is not {} entry||entry.Length is <1 or >2097152)
            throw new InvalidDataException("Invalid arena queue archive.");
        using var file=entry.Open();
        var data=new byte[(int)entry.Length];
        file.ReadExactly(data);
        if(file.ReadByte()!=-1)throw new InvalidDataException("Invalid queue data size.");
        return JsonSerializer.Deserialize<QueueBundle>(data,JsonSerializerOptions.Web)??throw new InvalidDataException("Empty arena catalogue.");
    }
}
