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
            SELECT e.edition AS "Edition",sum(e.spirit)::bigint AS "Points",p.goal AS "Goal",
              count(*) FILTER(WHERE e.receipt LIKE 'gift:%' OR e.receipt LIKE 'daily:%') AS "Gifts",
              (SELECT sum(t.spirit)::bigint FROM season_project_entries t WHERE t.edition=e.edition) AS "Total"
            FROM season_project_entries e JOIN season_projects p ON p.edition=e.edition
            WHERE e.player={id} GROUP BY e.edition,p.goal,p.closes HAVING sum(e.spirit)>0 ORDER BY p.closes DESC
            """).ToListAsync(cancellationToken);
        if(journal.Count==0)return Results.Ok(reply);
        var stats=reply.CharacterStatistics.ToList();
        int order=20000;
        foreach(var row in journal){
            var terms=row.Edition.Split(':');
            var label=terms[0]+" "+terms[2]+(terms[3]=="staff"?" (staff)":"");
            var title=row.Points switch{>=2000=>"Keeper of the light",>=500=>"Bell keeper",>=25=>"Tree tender",_=>"Visitor"};
            string key="event."+row.Edition.Replace(':','.');
            string group="Event Journal • "+label;
            stats.Add(new(key+".spirit",1,"Spirit • "+title,"Personal contribution",group,"points","character",row.Points,order++));
            stats.Add(new(key+".gifts",1,"Gifts received","Collected and delivered",group,"items","character",row.Gifts,order++));
            stats.Add(new(key+".goal",1,"Community goal (%)","Total participation",group,"percent","character",Math.Min(100,row.Total*100/row.Goal),order++));
        }
        return Results.Ok(reply with{CharacterStatistics=stats});
    }
}
