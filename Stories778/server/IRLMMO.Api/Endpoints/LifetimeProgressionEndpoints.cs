using Microsoft.EntityFrameworkCore;
using IRLMMO.Infrastructure.Data;
using System.Security.Claims;
using IRLMMO.Api.Contracts;
using IRLMMO.Core.Constants;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Progression;

namespace IRLMMO.Api.Endpoints;

public static class LifetimeProgressionEndpoints
{
    public static IEndpointRouteBuilder MapLifetimeProgressionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/game/lifetime-progress", GetAsync)
            .RequireAuthorization();
        endpoints.MapPost("/api/game/lifetime-progress/time-played", RecordTimePlayedAsync)
            .RequireAuthorization();
        endpoints.MapPost("/api/game/lifetime-progress/achievements/{achievementKey}/acknowledge", AcknowledgeAsync)
            .RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> RecordTimePlayedAsync(
        RecordLifetimeTimePlayedRequest request,
        ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver,
        LifetimeProgressionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var resolved = await resolver.ResolveSelectedAsync(principal, cancellationToken);
        if (!resolved.Success)
        {
            return Results.Json(
                new { error = resolved.ErrorCode, message = resolved.Message },
                statusCode: resolved.StatusCode);
        }

        if (request.ExpectedCharacterId == Guid.Empty
            || request.ExpectedCharacterId != resolved.Context!.Character.Id)
        {
            return Results.Json(
                new
                {
                    error = "time_played_character_changed",
                    message = "The selected character changed before that Time Played interval could be recorded."
                },
                statusCode: StatusCodes.Status409Conflict);
        }

        var result = await service.RecordTimePlayedAsync(
            resolved.Context,
            request.ClientOperationId,
            request.ElapsedSeconds,
            cancellationToken);
        if (!result.Success)
        {
            return Results.BadRequest(new { error = result.ErrorCode, message = result.Message });
        }

        return Results.Ok(new RecordLifetimeTimePlayedResponse(
            PhaseInfo.Project,
            PhaseInfo.Phase,
            result.AcceptedSeconds,
            result.IsReplay,
            result.AccountSeconds,
            result.CharacterSeconds,
            result.RecordedAt,
            timeProvider.GetUtcNow()));
    }

    private static async Task<IResult> AcknowledgeAsync(
        string achievementKey,
        AcknowledgeAchievementUnlockRequest request,
        ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver,
        LifetimeProgressionService service,
        CancellationToken cancellationToken)
    {
        var resolved = await resolver.ResolveSelectedAsync(principal, cancellationToken);
        if (!resolved.Success)
        {
            return Results.Json(
                new { error = resolved.ErrorCode, message = resolved.Message },
                statusCode: resolved.StatusCode);
        }

        var result = await service.AcknowledgeUnlockAsync(
            resolved.Context!,
            achievementKey,
            request.ScopeType,
            request.DefinitionVersion,
            cancellationToken);
        if (result.Success)
        {
            return Results.Ok(new { acknowledged = true, result.AcknowledgedAt });
        }

        var statusCode = string.Equals(result.ErrorCode, "invalid_achievement_unlock", StringComparison.Ordinal)
            ? StatusCodes.Status400BadRequest
            : StatusCodes.Status404NotFound;
        return Results.Json(new { error = result.ErrorCode, message = result.Message }, statusCode: statusCode);
    }

    private static async Task<IResult> GetAsync(
        HttpRequest request,
        IrlmmoDbContext db,
        ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver,
        LifetimeProgressionService service,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var resolved = await resolver.ResolveSelectedAsync(principal, cancellationToken);
        if (!resolved.Success)
        {
            return Results.Json(
                new { error = resolved.ErrorCode, message = resolved.Message },
                statusCode: resolved.StatusCode);
        }

        var view = await service.GetSnapshotAsync(resolved.Context!, cancellationToken);
        var reply=LifetimeProgressionContractMapper.ToResponse(
            PhaseInfo.Project,
            PhaseInfo.Phase,
            view,
            timeProvider.GetUtcNow());
        if(!db.Database.IsRelational())return Results.Ok(reply);
        var id=reply.CharacterId;
        var journal=await db.Database.SqlQuery<ProjectService.Journal>($"""
            WITH mine AS (
                SELECT edition,sum(spirit)::bigint AS points,
                  count(*) FILTER(WHERE receipt LIKE 'gift:%' OR receipt LIKE 'daily:%') AS gifts,
                  sum(coalesce((SELECT sum(value::bigint) FROM jsonb_each_text(decorations::jsonb)),0))::bigint AS pieces
                FROM season_project_entries WHERE player={id} GROUP BY edition HAVING sum(spirit)>0
            ), players AS (
                SELECT e.edition,e.player,row_number() OVER(PARTITION BY e.edition ORDER BY sum(e.spirit) DESC,e.player) AS place,
                       sum(sum(e.spirit)) OVER(PARTITION BY e.edition)::bigint AS total
                FROM season_project_entries e JOIN mine USING(edition) GROUP BY e.edition,e.player HAVING sum(e.spirit)>0
            ), teams AS (
                SELECT e.edition,e.guild,row_number() OVER(PARTITION BY e.edition ORDER BY sum(e.spirit) DESC,e.guild) AS place,
                       sum(e.spirit) FILTER(WHERE e.player={id}) AS credit
                FROM season_project_entries e JOIN mine USING(edition) WHERE e.guild IS NOT NULL GROUP BY e.edition,e.guild
            )
            SELECT m.edition AS "Edition",m.points AS "Points",p.goal AS "Goal",m.gifts AS "Gifts",m.pieces AS "Pieces",
              me.place AS "Rank",me.total AS "Total",p.settled AS "Final",
              p.config::jsonb->'Rules'->'Festival'->>'Heading' AS "Heading",
              coalesce((SELECT place FROM teams t WHERE t.edition=m.edition AND t.credit>0
                  ORDER BY t.credit DESC,t.guild LIMIT 1),0)::bigint AS "GuildRank"
            FROM mine m JOIN season_projects p ON p.edition=m.edition
            JOIN players me ON me.edition=m.edition AND me.player={id} ORDER BY p.closes DESC
            """).ToListAsync(cancellationToken);
        // The Event Journal and Adventure Journal are independent.
        var stats=reply.CharacterStatistics.ToList();
        int order=20000;
        foreach(var row in journal){
            var terms=row.Edition.Split(':');
            var label=(row.Heading??terms[0])+" "+terms[2]+(terms[3]=="staff"?" (staff)":"");
            var title=row.Points switch{>=2000=>"Keeper of the light",>=500=>"Bell keeper",>=25=>"Tree tender",_=>"Visitor"};
            string key="event."+row.Edition.Replace(':','.');
            string group="Event Journal • "+label;
            stats.Add(new(key+".spirit",1,"Spirit • "+title,"Personal contribution",group,"points","character",row.Points,order++));
            stats.Add(new(key+".pieces",1,"Decorations","Crafted items donated",group,"items","character",row.Pieces,order++));
            stats.Add(new(key+".rank",1,row.Final?"Final rank":"Current rank","Personal standings",group,"rank","character",row.Rank,order++));
            if(row.GuildRank>0)stats.Add(new(key+".guild",1,row.Final?"Final guild rank":"Guild rank","Guild receiving most of your Spirit",group,"rank","character",row.GuildRank,order++));
            stats.Add(new(key+".gifts",1,"Gifts received","Collected and delivered",group,"items","character",row.Gifts,order++));
            stats.Add(new(key+".goal",1,"Community goal (%)","Total participation",group,"percent","character",Math.Min(100,row.Total*100/row.Goal),order++));
        }
        var result=reply with{CharacterStatistics=stats};
        if(request.Query["journal"]!="true")return Results.Ok(result);
        var pages=await AdventureJournalStore.ReadAsync(db,id,cancellationToken);
        if(pages.Count==0)return Results.Ok(result);
        var json=System.Text.Json.JsonSerializer.SerializeToNode(result,System.Text.Json.JsonSerializerOptions.Web)!.AsObject();
        json["adventureJournal"]=System.Text.Json.JsonSerializer.SerializeToNode(pages,System.Text.Json.JsonSerializerOptions.Web);
        return Results.Ok(json);
    }
}
