using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static partial class DungeonReleases
{
    // Same short-lived key and fresh permission check as the authored map download.
    internal static async Task<IResult> SeasonDownload(string id,HttpRequest request,IrlmmoDbContext db,CancellationToken ct)
    {
        request.HttpContext.Response.Headers.CacheControl="no-store";
        string auth=request.Headers.Authorization.ToString();
        if(!auth.StartsWith("Bearer ",StringComparison.Ordinal) ||
            (!Keys.TryGetValue(auth[7..],out var session) && !WorkspaceDownloads.TryGetValue(auth[7..],out session)) || session.Until<=DateTimeOffset.UtcNow ||
            await For(db,session.User,ct)!=Access.Manage)
            return Results.StatusCode(403);
        if(!SeasonPublication.ValidId(id))return Results.NotFound();
        var expected=request.Query["revision"].ToString();
        var saved=await db.Database.SqlQuery<StoredSeason>($"""
            SELECT archive AS "Archive",revision AS "Revision" FROM authored_season_current WHERE id={id}
            """).SingleOrDefaultAsync(ct);
        if(expected.Length>0){
            if(saved==null||saved.Revision!=expected)return Results.StatusCode(409);
            return Results.File(saved.Archive,"application/zip");
        }
        if(saved==null)return Results.Ok(new{id,published=false});
        return Results.Ok(await DescribeSeason(id,saved,db,ct));
    }
    private static async Task<object> DescribeSeason(string id,StoredSeason saved,IrlmmoDbContext db,CancellationToken ct){
        var s=SeasonPublication.Parse(saved.Archive);
        var now=DateTimeOffset.UtcNow;
        var r=s.Project;
        long total=0,goal=0,contributors=0;
        if(r!=null){
            var edition=$"{s.Info.Id}:{r.Key}:{r.Edition}:"+(s.Info.StaffOnly?"staff":"live");
            var data=await db.Database.SqlQuery<ProjectProgress>($"""
                SELECT coalesce((SELECT goal FROM season_projects WHERE edition={edition}),0)::bigint AS "Goal",
                  coalesce(sum(spirit),0)::bigint AS "Total",
                  count(DISTINCT player) FILTER (WHERE spirit>0) AS "Contributors"
                FROM season_project_entries WHERE edition={edition}
                """).SingleAsync(ct);
            total=data.Total;goal=data.Goal;contributors=data.Contributors;
        }
        return new{id,published=true,saved.Revision,s.Info.Enabled,s.Info.StaffOnly,
            effectiveGuildEdition=s.GuildProject?.Edition,projectKey=r?.Key,edition=r?.Edition,title=r?.Title,total,goal,contributors,asOfUtc=now,
            stage=goal>0&&r!=null?r.Stage(total,goal,now):0};
    }
    // Read grants are deliberately separate from the keys accepted by upload routes.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,UploadSession> WorkspaceDownloads=new();
    static string GrantWorkspaceRead(Guid user){
        var now=DateTimeOffset.UtcNow;
        foreach(var pair in WorkspaceDownloads)
            if(pair.Value.Until<=now||pair.Value.User==user)WorkspaceDownloads.TryRemove(pair.Key,out _);
        var key=Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        WorkspaceDownloads[key]=new(user,now.AddMinutes(10));
        return key;
    }

    // Only the staff portal download includes these. World publishing and catalogue revisions stay unchanged.
    internal static async Task<byte[]> AttachSeasons(HttpContext context,IrlmmoDbContext db,byte[] snapshot,CancellationToken ct){
        var principal=context.User;
        if(!Guid.TryParse(principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value??principal.FindFirst("sub")?.Value,out var user)
            ||await For(db,user,ct)!=Access.Manage)return snapshot;
        var rows=await db.Database.SqlQueryRaw<StoredSeason>("""
            SELECT archive AS "Archive",revision AS "Revision" FROM authored_season_current ORDER BY id
            """).ToListAsync(ct);
        var entries=new List<object>();
        var queues=ArenaDirectory.Live?.Download;
        long room=31*1024*1024-snapshot.Length-(queues?.Archive.Length??0)*2;
        foreach(var saved in rows){
            var id=SeasonPublication.Parse(saved.Archive).Info.Id;
            var size=4L*((saved.Archive.Length+2)/3);
            byte[]? archive=size<=room?saved.Archive:null;
            if(archive!=null)room-=size;
            entries.Add(new{info=await DescribeSeason(id,saved,db,ct),archive});
        }
        using var json=System.Text.Json.JsonDocument.Parse(snapshot);
        using var target=new MemoryStream();
        using(var writer=new System.Text.Json.Utf8JsonWriter(target)){
            writer.WriteStartObject();
            foreach(var prop in json.RootElement.EnumerateObject())prop.WriteTo(writer);
            writer.WriteString("workspaceRead",GrantWorkspaceRead(user));
            if(queues!=null){writer.WritePropertyName("arenaCatalogue");System.Text.Json.JsonSerializer.Serialize(writer,queues,System.Text.Json.JsonSerializerOptions.Web);}
            writer.WritePropertyName("zoneEventOptions");
            System.Text.Json.JsonSerializer.Serialize(writer,IRLMMO.Core.Gameplay.MinorWorldEventCatalog.All
                .Where(e=>e.NaturalSchedulingEnabled).Select(e=>new IRLMMO.Activities.ZoneEventOption(e.EventDefinitionId,e.DisplayName,e.MaximumRequiredCreatureCount)),
                System.Text.Json.JsonSerializerOptions.Web);
            writer.WritePropertyName("seasonalEvents");
            System.Text.Json.JsonSerializer.Serialize(writer,entries,System.Text.Json.JsonSerializerOptions.Web);
            writer.WriteEndObject();
        }
        // Do not break catalogue sync if artwork exceeds the portal's maximum response size.
        return target.Length<=32*1024*1024?target.ToArray():snapshot;
    }
    public sealed class StoredSeason {
        public byte[] Archive {get;set;}=[];
        public string Revision {get;set;}="";
    }
    public sealed class ProjectProgress {
        public long Total {get;set;}
        public long Goal {get;set;}
        public long Contributors {get;set;}
    }
}
