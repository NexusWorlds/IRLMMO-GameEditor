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
            !Keys.TryGetValue(auth[7..],out var session) || session.Until<=DateTimeOffset.UtcNow ||
            await For(db,session.User,ct)!=Access.Manage)
            return Results.StatusCode(403);
        if(id!="frostlight")return Results.NotFound();
        var expected=request.Query["revision"].ToString();
        var saved=await db.Database.SqlQuery<StoredSeason>($"""
            SELECT archive AS "Archive",revision AS "Revision" FROM authored_season_current WHERE id={id}
            """).SingleOrDefaultAsync(ct);
        if(expected.Length>0){
            if(saved==null||saved.Revision!=expected)return Results.StatusCode(409);
            return Results.File(saved.Archive,"application/zip");
        }
        if(saved==null)return Results.Ok(new{id,published=false});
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
        return Results.Ok(new{id,published=true,saved.Revision,s.Info.Enabled,s.Info.StaffOnly,
            projectKey=r?.Key,edition=r?.Edition,title=r?.Title,total,goal,contributors,asOfUtc=now,
            stage=goal>0&&r!=null?r.Stage(total,goal,now):0});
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
