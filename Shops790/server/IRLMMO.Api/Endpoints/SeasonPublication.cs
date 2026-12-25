using System.IO.Compression;
using FestivalQuest = IRLMMO.Authoring.FestivalQuest;
using VancouverClock = IRLMMO.Authoring.VancouverClock;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Activities;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static partial class SeasonPublication
{
    internal sealed record Link(string Kind,string Id);
    internal sealed record Definition(int Schema,string Id,string Title,bool Enabled,bool StaffOnly,
        DateTimeOffset? StartsUtc,DateTimeOffset? EndsUtc,Link[] Links,string Sha256,long Bytes){ public IRLMMO.Authoring.MarketListing[]? MarketOffers {get;init;} public IRLMMO.Authoring.FestivalBook? QuestBook {get;init;} public FestivalQuest[]? FestivalQuests {get;init;} public string? BaseRevision {get;init;} public SeasonMapPlan? MapPlan {get;init;} }
    internal sealed record Published(Definition Info,byte[] Pack,Frostlight.Calendar Calendar, IRLMMO.Activities.ArenaRules? Arena=null, IRLMMO.Activities.ProjectRules? Project=null, IRLMMO.Activities.GuildProjectRules? GuildProject=null);
    private static volatile Published[] outdoor=[];
    internal static bool ValidId(string? id)=>id!=null&&System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-z][a-z0-9_]{0,47}\z");
    internal static bool Overlaps(Definition a,Definition b)=>a.Enabled&&b.Enabled&&a.Id!=b.Id&&
        (a.StartsUtc==null||b.EndsUtc==null||a.StartsUtc<b.EndsUtc)&&
        (b.StartsUtc==null||a.EndsUtc==null||b.StartsUtc<a.EndsUtc);
    internal static readonly Link[] Required=[
        new("NPC","adventure.frostlight_bellrunner.santa"),
        new("Quest","adventure.frostlight_bellrunner.heart_of_frostlight"),
        new("Vendor","adventure.frostlight_market_preview.merchant"),
        new("World boss","kragthorn"),
        new("Currency","frostlight"),
        new("Reward item","frostlight.idol"),
        new("Reward item","frostlight.winterberry_sprig"),
        new("Reward item","frostlight.rimeglass_shard"),
        new("Reward item","frostlight.solstice_ember"),
        new("Reward item","world_boss_pet_cage_pip"),
        new("Reward item","companion_pet_pip"),
        new("Reward item","frostlight_warrior_ring"),
        new("Reward item","frostlight_paladin_ring"),
        new("Reward item","frostlight_dark_knight_ring"),
        new("Reward item","frostlight_hunter_ring"),
        new("Reward item","frostlight_bard_ring"),
        new("Reward item","frostlight_chloromancer_ring"),
        new("Reward item","frostlight_mage_ring"),
        new("Reward item","frostlight_priest_ring"),
        new("Reward item","frostlight_necromancer_ring"),
        new("Reward item","frostlight_warlock_ring"),
        new("Reward item","item.home.furniture.frostlight_gifts"),
        new("Reward item","item.home.furniture.frostlight_stool"),
        new("Reward item","item.home.furniture.frostlight_sapling"),
        new("Reward item","item.home.furniture.frostlight_stockings"),
        new("Reward item","item.home.furniture.frostlight_star"),
        new("Reward item","item.home.furniture.frostlight_garland"),
        new("Reward item","item.home.furniture.frostlight_icicles"),
        new("Reward item","item.home.furniture.frostlight_lights"),
        new("Reward item","item.home.furniture.frostlight_bell_wreath"),
        new("Reward item","item.home.furniture.frostlight_ice_wreath"),
        new("Reward item","item.home.furniture.frostlight_pine"),
        new("Reward item","item.home.furniture.frostlight_snowman"),
        new("Reward item","item.home.furniture.frostlight_tree"),
        new("Reward item","item.home.furniture.frostlight_antlers"),
        new("Reward item","item.home.furniture.frostlight_tapestry"),
        new("Reward item","item.home.furniture.frostlight_sleigh"),
        new("Reward item","item.home.furniture.frostlight_tree_grand")
    ];
    internal static bool IsSeason(byte[] bytes){
        try{using var zip=new ZipArchive(new MemoryStream(bytes));return zip.GetEntry("definition.json")!=null||zip.GetEntry(QueueBundle.FileName)!=null;}
        catch(InvalidDataException){return false;}
    }
    static byte[] Read(ZipArchiveEntry? entry,int max){
        if(entry==null||entry.Length<1||entry.Length>max)throw new InvalidDataException("Missing or oversized season file.");
        using var stream=entry.Open();
        var data=new byte[checked((int)entry.Length)];stream.ReadExactly(data);
        if(stream.ReadByte()!=-1)throw new InvalidDataException("Invalid length.");
        return data;
    }
    internal static Published Parse(byte[] bytes){
        using var zip=new ZipArchive(new MemoryStream(bytes));
        var header=Read(zip.GetEntry("definition.json"),65536);
        using var meta=JsonDocument.Parse(header);
        foreach(var key in new[]{"enabled","staffOnly","startsUtc","endsUtc","links"})_ = meta.RootElement.GetProperty(key);
        var d=JsonSerializer.Deserialize<Definition>(header,JsonSerializerOptions.Web)??throw new InvalidDataException();
        if(zip.Entries.Count!=2||d.Schema!=(d.MapPlan==null?1:2)||!ValidId(d.Id)||string.IsNullOrWhiteSpace(d.Title)||d.Title.Length>80||
           d.StartsUtc>=d.EndsUtc||d.Links==null||d.Links.Length>256||d.Id=="frostlight"&&d.Enabled&&!Required.All(d.Links.Contains))
            throw new InvalidDataException("Check the season ID, links and calendar.");
        Locations(d).Validate(d.Enabled);
        if(d.MapPlan!=null&&d.Links.Any(l=>l.Kind=="Dungeon"))
            throw new InvalidDataException("Set map membership only in Maps & entry.");
        var payload=Read(zip.GetEntry(d.Sha256+".irlseason"),33554432);
        if(payload.LongLength!=d.Bytes||Convert.ToHexString(SHA256.HashData(payload))!=d.Sha256)
            throw new InvalidDataException("Season pack mismatch.");
        using var pack=new ZipArchive(new MemoryStream(payload));
        using var scene=JsonDocument.Parse(Read(pack.GetEntry("scene.json"),4096));
        var root=scene.RootElement;
        if(root.GetProperty("schema").GetInt32()!=1||root.GetProperty("id").GetString()!=d.Id||
            root.GetProperty("snow").GetInt32() is <0 or >100||pack.Entries.Count>21)
            throw new InvalidDataException("Invalid outdoor scene.");
        foreach(var k in new[]{"world","home","guild"})_=root.GetProperty(k).GetBoolean();
        long pixels=0;
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in pack.Entries){
            if(!names.Add(entry.FullName))throw new InvalidDataException("Duplicate art.");
            if(entry.FullName=="scene.json")continue;
            var img=Read(entry,8388608);
            if(!System.Text.RegularExpressions.Regex.IsMatch(entry.FullName,@"\Aart/[a-z0-9_]+\.png\z")||
                img.Length<24||!img.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
                throw new InvalidDataException("Invalid seasonal PNG.");
            var w=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(img.AsSpan(16));
            var h=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(img.AsSpan(20));
            if(w<=0||h<=0||(pixels+=(long)w*h)>8000000)throw new InvalidDataException("Invalid seasonal image size.");
        }
        var activity=meta.RootElement.TryGetProperty("arena",out var node)
            ? node.Deserialize<IRLMMO.Activities.ArenaRules>(JsonSerializerOptions.Web) : null;
        if(d.Id!="frostlight"&&(activity!=null||d.Links.Length!=0||
            meta.RootElement.TryGetProperty("project",out var tree)&&tree.ValueKind!=JsonValueKind.Null||
            meta.RootElement.TryGetProperty("guildProject",out var site)&&site.ValueKind!=JsonValueKind.Null))
            throw new InvalidDataException("Use Maps & entry for map links. This preset does not support Frostlight rewards or activities.");
        if(d.MarketOffers!=null){
            if(d.Id!="frostlight")throw new InvalidDataException("Frostlight offers require the Frostlight preset.");
            IRLMMO.Authoring.ShopRules.Validate(d.MarketOffers);
        }
        if(d.QuestBook!=null){
            if(d.Id!="frostlight"||d.FestivalQuests==null||JsonSerializer.Serialize(d.FestivalQuests)!=JsonSerializer.Serialize(d.QuestBook.Routes))
                throw new InvalidDataException("Quest Editor records and seasonal settings differ.");
            d.QuestBook.Validate(d.Links.Where(l=>l.Kind=="Quest").Select(l=>l.Id));
        }
        if(d.FestivalQuests!=null){
            if(d.Id!="frostlight")throw new InvalidDataException("Festival quests require Frostlight.");
            FestivalQuest.Validate(d.FestivalQuests);
        }
        activity?.Validate();
        var project=meta.RootElement.TryGetProperty("project",out var projectNode)
            ? projectNode.Deserialize<IRLMMO.Activities.ProjectRules>(JsonSerializerOptions.Web) : null;
        var guild=meta.RootElement.TryGetProperty("guildProject",out var guildNode)
            ? guildNode.Deserialize<IRLMMO.Activities.GuildProjectRules>(JsonSerializerOptions.Web) : null;
        // Older published archives can omit the guild block. Keep the original bytes and
        // revision, but resolve an effective project on both restore and publication.
        if(d.Id=="frostlight"&&d.Enabled&&guild==null){
            var edition=project?.Edition;
            if(edition==null||edition.Length>16||!IRLMMO.Activities.ProjectRules.KeyOk(edition))
                edition=(d.StartsUtc?.UtcDateTime.Year??2026).ToString(System.Globalization.CultureInfo.InvariantCulture);
            guild=new(){Edition=edition};
        }
        if(d.Enabled&&project!=null&&Locations(d).ProjectMap==null)
            throw new InvalidDataException("Select the community project map.");
        if(d.Enabled&&activity!=null&&!Locations(d).Contains("frostlight_bellrunner"))
            throw new InvalidDataException("The Snowball Fight marshal needs the village.");
        guild?.Validate();
        if(d.Enabled)project?.Validate(d.StartsUtc,d.EndsUtc);
        return new(d,payload,new(d.Enabled,d.StaffOnly,d.StartsUtc,d.EndsUtc),activity,project,guild);
    }
    static void Install(Published revision){
        outdoor=[..outdoor.Where(s=>s.Info.Id!=revision.Info.Id),revision];
        if(revision.Info.Id!="frostlight")return;
        var season=revision.Info;
        FrostlightShop.Install(season.MarketOffers);
        var edition=revision.Project?.Edition??revision.GuildProject?.Edition??
            (season.StartsUtc is {} start?VancouverClock.Local(start).Year.ToString():"");
        FestivalJournal.Current=edition.Length==0?null:new(edition,revision.Calendar,
            Locations(season).Entry,season.FestivalQuests??FestivalQuest.Defaults(),
            "frostlight_forest","frozen_toy_factory");
        WorldObjectiveCatalog.RegisterFestivalQuests(FestivalJournal.Current?.Quests ?? [],season.QuestBook);
        Frostlight.Schedule=revision.Calendar;
        ArenaService.Current=revision.Arena;
        ProjectService.Configure(revision);
        GuildSite.Configure(revision);
    }
    internal static void Restore(IrlmmoDbContext db){
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS authored_season_current (
                id text PRIMARY KEY, archive bytea NOT NULL, revision text NOT NULL,
                actor uuid NOT NULL, changed_at timestamptz NOT NULL DEFAULT now())
            """);
        ArenaDirectory.Restore(db);
        AdventureChestStore.Schema(db);
        AdventureJournalStore.Schema(db);
        DungeonDelivery.FirstClearSchema(db);
        WorkshopCompanion.Register(db);
        AdventureHarvestStore.Schema(db);
        IRLMMO.Infrastructure.Gameplay.MinorWorldEventService.EnsureZoneReceipts(db);
        ProjectService.Schema(db);GuildSite.Schema(db);
        FestivalJournal.Schema(db);
        FestivalStock.Register(db);
        FestivalJournal.Current=null;
        FrostlightShop.Install(null);
        WorldObjectiveCatalog.RegisterFestivalQuests([]);
        outdoor=[];
        foreach(var data in db.Database.SqlQueryRaw<byte[]>("""SELECT archive AS "Value" FROM authored_season_current""").ToList())
            Install(Parse(data));
        if(FestivalJournal.Current is {} season)FestivalJournal.Recover(db,season);
    }
    internal sealed class ReleaseRow {
        public string Id {get;set;}="";
        public string Revision {get;set;}="";
        public string Stage {get;set;}="";
    }
    internal static IQueryable<ReleaseRow> Releases(IrlmmoDbContext db,string[]? ids=null) =>
        db.Database.SqlQuery<ReleaseRow>($"""
            SELECT id AS "Id", revision AS "Revision", stage AS "Stage"
            FROM authored_dungeon_current
            WHERE id = ANY({ids??Legacy.Ids.ToArray()})
            ORDER BY id FOR SHARE
            """);

    // The caller holds the finder gate. Never apply a saved stage to different map content.
    internal static string? CheckMaps(IReadOnlyList<PublishedDungeon> loaded, IReadOnlyList<ReleaseRow> saved,
        bool staffOnly, List<(PublishedDungeon Map,string Stage)> refresh,SeasonMapPlan? plan=null){
        var errors=new List<string>();
        var changes=new List<(PublishedDungeon Map,string Stage)>();
        plan??=Legacy;
        foreach(var id in plan.Ids){
            var rows=saved.Where(r=>r.Id==id).ToArray();
            var maps=loaded.Where(d=>d.Id==id).ToArray();
            if(rows.Length!=1){errors.Add($"{id} has no unique saved release. Check Dungeon Testing.");continue;}
            var row=rows[0];
            if(maps.Length!=1 || maps[0].Revision!=row.Revision || row.Revision.Length!=64){
                errors.Add($"{id} is out of sync with the saved revision. Restart the API and check the release.");continue;
            }
            var map=maps[0];
            var label=map.Layout.Map.Name+" ("+row.Revision[..8]+")";
            if(row.Stage is not ("Published" or "Pre-Release" or "Test"))
                errors.Add($"{label} has an unknown release stage.");
            else if(!staffOnly && row.Stage!="Published")
                errors.Add($"{label} is still {row.Stage}. Publish this map in game.");
            else if(row.Stage!=map.Stage)changes.Add((map,row.Stage));
            if(plan.CheckLayout(id,map.Layout.Map.Zone!=null) is {} reason)errors.Add($"{label} - {reason}");
            if(id=="frostlight_bellrunner" && map.Layout.HandIn?.Key!="adventure.frostlight_bellrunner.heart_of_frostlight")
                errors.Add($"{label} is missing Santa's Heart of Frostlight daily quest.");
            if(id=="frostlight_market_preview" && !map.Layout.Map.Objects.Any(o=>o.ContentId=="adventure.frostlight_market_preview.merchant"))
                errors.Add($"{label} is missing Merry's merchant link.");
        }
        if(errors.Count!=0)return string.Join(" ",errors);
        refresh.AddRange(changes);
        return null;
    }
    internal static async Task<IResult> Apply(IrlmmoDbContext db,byte[] bytes,Guid user,ILoggerFactory logs,CancellationToken ct){
        Published season;
        try{
            using var zip=new ZipArchive(new MemoryStream(bytes));
            if(zip.GetEntry(QueueBundle.FileName)!=null)return await ArenaDirectory.Publish(db,bytes,user,ct);
            season=Parse(bytes);
            if(season.Info.Id=="frostlight" && season.Info.QuestBook==null &&
                season.Info.Links.Any(l=>l.Kind=="Quest" && l.Id!=IRLMMO.Authoring.FestivalBook.Heart))
                throw new InvalidDataException("Publish seasonal quests with their dialogue from Game Editor 0.104.0 or later.");
        }
        catch(Exception ex) when(ex is InvalidDataException or JsonException or InvalidOperationException or KeyNotFoundException or IOException or FormatException or OverflowException){
            return Results.Conflict(new{message="Invalid season export. "+ex.Message});
        }
        var refresh=new List<(PublishedDungeon Map,string Stage)>();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE authored_season_current IN SHARE ROW EXCLUSIVE MODE",ct);
        var eventId=season.Info.Id;
        var prior=await db.Database.SqlQuery<string>($"""SELECT revision AS "Value" FROM authored_season_current WHERE id={eventId}""").SingleOrDefaultAsync(ct);
        if(season.Info.BaseRevision is {} expected&&(prior??"")!=expected)
            return Results.Conflict(new{message="Season changed on the server. Reload before publishing again."});
        var plan=Locations(season.Info);
        var current=await db.Database.SqlQueryRaw<byte[]>("""SELECT archive AS "Value" FROM authored_season_current""").ToListAsync(ct);
        var previous=eventId=="frostlight"?Legacy:Empty;
        foreach(var data in current){
            var other=Parse(data);
            if(other.Info.Id==eventId){
                if(other.Info.MarketOffers!=null && season.Info.MarketOffers==null)
                    return Results.Conflict(new{message="This update would discard shop edits. Sync with Game Editor 0.105.0 or later."});
                if(other.Info.QuestBook!=null&&season.Info.QuestBook==null)
                    return Results.Conflict(new{message="This update would remove the quest dialogue. Sync with Game Editor 0.104.0 or later."});
                previous=Locations(other.Info);
                continue;
            }
            if(Overlaps(season.Info,other.Info))
                return Results.Conflict(new{message=$"Overlaps {other.Info.Title}. Schedule only one event at a time."});
            if(plan.Conflict(Locations(other.Info)) is {} conflict)
                return Results.Conflict(new{message=conflict+" Check "+other.Info.Title+"."});
        }
        if(previous.Restricted.Except(plan.Ids.Concat(plan.Closed??[])).Any())
            return Results.Conflict(new{message="Detached seasonal maps must remain closed. Refresh the event and review Maps & entry."});
        if((plan.Closed??[]).Except(previous.Restricted).Any())
            return Results.Conflict(new{message="Only previously seasonal maps may be reserved after removal."});
        if(season.Info.Enabled&&plan.Maps.Length>0){
            if(season.Project is {} project && !PublishedDungeonCatalog.All.Any(map=>map.Id==plan.ProjectMap&&map.Layout.Map.ProjectSite?.Key==project.Key))
                return Results.Conflict(new{message="Upload the matching community marker on the selected project map first."});
            var saved=await Releases(db,plan.Ids.ToArray()).ToListAsync(ct);
            var problem=CheckMaps(PublishedDungeonCatalog.All,saved,season.Info.StaffOnly,refresh,plan);
            if(problem!=null){
                logs.CreateLogger("SeasonPublication").LogWarning("Season schedule unchanged. {Problem}",problem);
                return Results.Conflict(new{message="Schedule unchanged. "+problem});
            }
        }
        var hash=Convert.ToHexStringLower(SHA256.HashData(bytes));
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO authored_season_current(id,archive,revision,actor) VALUES ({eventId},{bytes},{hash},{user})
            ON CONFLICT(id) DO UPDATE SET archive=excluded.archive,revision=excluded.revision,actor=excluded.actor,changed_at=now()
            """,ct);
        await tx.CommitAsync(ct);
        foreach(var (map,savedStage) in refresh){
            logs.CreateLogger("SeasonPublication").LogInformation("Refreshing {Map} from {Old} to saved stage {New}",map.Id,map.Stage,savedStage);
            map.Stage=savedStage;
        }
        if(refresh.Count>0)PublishedDungeonCatalog.Activate(PublishedDungeonCatalog.All);
        Install(season);
        var d=season.Info;
        var stage=!d.Enabled?"Disabled":!season.Calendar.Open(DateTimeOffset.UtcNow)?"Outside schedule":d.StaffOnly?"Staff only":"Public";
        logs.CreateLogger("SeasonPublication").LogInformation("Staff {User} applied a seasonal event {Hash} ({Stage})",user,hash,stage);
        return Results.Ok(new{id=d.Id,name=d.Title,stage,revision=hash});
    }
    internal static async Task<bool> Visible(ClaimsPrincipal principal,IrlmmoDbContext db,Guid user,DateTimeOffset now,CancellationToken ct){
        if(Frostlight.Active(now))return true;
        return Frostlight.Active(now,true)&&principal.HasClaim("mfa","true")&&TestDungeonEndpoints.HasStaffRole(principal)
            &&await DungeonReleases.For(db,user,ct)!=DungeonReleases.Access.None;
    }
    internal static void Map(IEndpointRouteBuilder endpoints){
        endpoints.MapGet("/api/editor/seasons/{id}",DungeonReleases.SeasonDownload).AllowAnonymous();
        endpoints.MapPost("/api/game/guild/project",GuildSite.Handle).RequireAuthorization();
        endpoints.MapGet("/api/game/seasonal-events/current",Current).RequireAuthorization();
        endpoints.MapGet("/content/seasons/{hash}.irlseason",(string hash)=>{
            var s=outdoor.FirstOrDefault(x=>x.Info.Sha256==hash&&x.Calendar.Open(DateTimeOffset.UtcNow));
            if(s==null)return Results.NotFound();
            return Results.File(s.Pack,"application/octet-stream");
        }).AllowAnonymous();
    }
    private static async Task<IResult> Current(ClaimsPrincipal principal,IrlmmoDbContext db,CancellationToken ct){
        var now=DateTimeOffset.UtcNow;
        var s=outdoor.FirstOrDefault(x=>x.Calendar.Open(now));
        if(s!=null&&Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier)??principal.FindFirstValue("sub"),out var id)
            &&(!s.Info.StaffOnly||principal.HasClaim("mfa","true")&&TestDungeonEndpoints.HasStaffRole(principal)
                &&await DungeonReleases.For(db,id,ct)!=DungeonReleases.Access.None))
            return Results.Ok(new{active=new{id=s.Info.Id,sha256=s.Info.Sha256,bytes=s.Info.Bytes,leaseSeconds=90,guildCourt=s.GuildProject?.TemporaryCourt==true}});
        return Results.Json(new Dictionary<string,object?>{{"active",null}});
    }
}
