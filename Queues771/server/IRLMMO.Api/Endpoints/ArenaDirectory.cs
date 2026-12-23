using IRLMMO.Activities;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace IRLMMO.Api.Endpoints;

internal static partial class SeasonPublication
{
    internal static bool QueueHost(string? season,string host)=>season==null||outdoor.Any(p=>p.Info.Id==season&&Locations(p.Info).Contains(host));
    internal static bool KnownQueueSeason(string id)=>outdoor.Any(p=>p.Info.Id==id);
    internal static bool QueueOpen(string? season,string host,bool staff)=>season==null||
        outdoor.Any(p=>p.Info.Id==season&&Locations(p.Info).Contains(host)&&p.Calendar.Open(DateTimeOffset.UtcNow)&&(!p.Info.StaffOnly||staff));
}

internal sealed partial class TestDungeonRun
{
    internal ArenaOffer? OfferedArena;
    internal ArenaOffer? LiveOffer=>OfferedArena is {} o&&o.Open?o:null;
}

internal sealed record ArenaOffer(ArenaPool Pool,PublishedDungeon Host,string Spawn,string Npc,bool Staff)
{
    internal bool Open=>ArenaDirectory.Current(Pool)&&(!Host.Private||Staff)&&
        SeasonPublication.Allowed(Host,DateTimeOffset.UtcNow,Staff)&&
        SeasonPublication.QueueOpen(Pool.Queue.Season,Host.Id,Staff);
    internal object View=>new{id=Pool.Queue.Id,title=Pool.Queue.Title,spawn=Spawn,npc=Npc,exhibition=Pool.Queue.Season!="frostlight"};
}

internal sealed class ArenaDirectory
{
    internal ArenaPool? Find(string? id)=>id==null?null:pools.GetValueOrDefault(id);
    internal static volatile ArenaDirectory? Live;
    internal static volatile ArenaPool? Legacy;
    internal static bool Current(ArenaPool pool)=>ReferenceEquals(pool,Live is {} d?d.pools.GetValueOrDefault(pool.Queue.Id):Legacy);
    internal readonly QueueDownload Download;
    readonly Dictionary<string,ArenaPool> pools;
    readonly Dictionary<string,string> services;
    readonly Dictionary<string,HashSet<string>> sheets=[];
    readonly string prior;
    ArenaDirectory(byte[] bytes){
        var bundle=QueueBundle.Read(bytes);
        prior=bundle.BaseRevision;
        pools=bundle.Validate();
        services=bundle.Book.Services;
        Download=new(Convert.ToHexStringLower(SHA256.HashData(bytes)),bytes);
        foreach(var pool in pools.Values){
            var ids=sheets[pool.Queue.Id]=[];
            foreach(var map in pool.Maps){
                using var stream=new MemoryStream(Convert.FromBase64String(map.Layout!));
                using var gzip=new GZipStream(stream,CompressionMode.Decompress);
                using var doc=JsonDocument.Parse(gzip);
                foreach(var sheet in doc.RootElement.GetProperty("assets").EnumerateArray())
                    ids.Add(sheet.GetProperty("id").GetString()??throw new InvalidDataException("Missing arena artwork ID."));
            }
        }
    }
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<PublishedDungeon,HashSet<string>> artwork=new();
    static HashSet<string> Sheets(PublishedDungeon host){
        if(host.Package==null)return [];
        using var doc=JsonDocument.Parse(host.Package.DungeonJson);
        return doc.RootElement.GetProperty("assets").EnumerateArray().Select(a=>a.GetProperty("id").GetString()!).ToHashSet();
    }
    bool Compatible(PublishedDungeon host,string queue){
        return sheets[queue].IsSubsetOf(artwork.GetValue(host,Sheets));
    }
    internal ArenaOffer? Offer(PublishedDungeon host,TestDungeonLayout.Placement npc,bool staff){
        if(npc.ContentId==null||!services.TryGetValue(npc.ContentId,out var key)||!Compatible(host,key))return null;
        var result=new ArenaOffer(pools[key],host,npc.Id,npc.ContentId,staff);
        return result.Open?result:null;
    }
    internal static void Restore(IrlmmoDbContext db){
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS authored_arena_queues (
                singleton boolean PRIMARY KEY CHECK(singleton), archive bytea NOT NULL, revision text NOT NULL,
                actor uuid NOT NULL, changed_at timestamptz NOT NULL DEFAULT now())
            """);
        var data=db.Database.SqlQueryRaw<byte[]>("""SELECT archive AS "Value" FROM authored_arena_queues""").SingleOrDefault();
        Live=data==null?null:new(data);
    }
    internal static async Task<IResult> Publish(IrlmmoDbContext db,byte[] bytes,Guid user,CancellationToken ct){
        ArenaDirectory update;
        try{update=new(bytes);}
        catch(Exception ex) when(ex is not (OutOfMemoryException or OperationCanceledException)){
            return Results.Conflict(new{message="Invalid arena catalogue. "+ex.Message});
        }
        foreach(var pool in update.pools.Values)
            if(pool.Queue.Season is {} id&&!SeasonPublication.KnownQueueSeason(id))
                return Results.Conflict(new{message="Publish season "+id+" first."});
        if(update.sheets.Values.SelectMany(x=>x).Except(PublishedDungeonCatalog.All.SelectMany(host=>update.artwork.GetValue(host,Sheets))).Any())
            return Results.Conflict(new{message="Arena artwork is missing. Assign a marshal and upload its host map before publishing."});
        foreach(var pair in update.services){
            var season=update.pools[pair.Value].Queue.Season;
            if(!PublishedDungeonCatalog.All.Any(host=>host.Layout.Map.Objects.Any(n=>n.Kind==1&&n.Interactable&&n.ContentId==pair.Key)
                &&SeasonPublication.QueueHost(season,host.Id)&&update.Compatible(host,pair.Value)))
                return Results.Conflict(new{message="Upload a host map with an interactable "+pair.Key+" and the arena artwork first. For seasonal queues, include that map in the season."});
        }
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE authored_arena_queues IN SHARE ROW EXCLUSIVE MODE",ct);
        var revision=await db.Database.SqlQueryRaw<string>("""SELECT revision AS "Value" FROM authored_arena_queues""").SingleOrDefaultAsync(ct);
        if((revision??"")!=update.prior)return Results.Conflict(new{message="Arena queues changed. Sync before publishing."});
        var hash=update.Download.Revision;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO authored_arena_queues(singleton,archive,revision,actor) VALUES(true,{bytes},{hash},{user})
            ON CONFLICT(singleton) DO UPDATE SET archive=excluded.archive,revision=excluded.revision,actor=excluded.actor,changed_at=now()
            """,ct);
        await tx.CommitAsync(ct);
        Live=update;
        return Results.Ok(new{id="arena_queues",name="Arena queues",stage="Published",revision=hash});
    }
}
