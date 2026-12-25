using System.Security.Claims;
using IRLMMO.Api.Contracts;
using IRLMMO.Core.Constants;
using IRLMMO.Core.Economy;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Villages;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Crafting;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Stores;
using IRLMMO.Infrastructure.Villages;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace IRLMMO.Api.Endpoints;

public static partial class NpcEndpoints
{
    private static async Task<IResult?> TryTalkSelectedObjectiveAsync(
        NpcAccessResolution access,
        NpcDefinitionEntity definition,
        NpcTalkRequest request,
        IrlmmoDbContext db,
        ObjectiveProgressService objectiveProgressService,
        ObjectiveClaimService objectiveClaimService,
        bool canTrade,
        CancellationToken cancellationToken)
    {
        var selectedObjectiveKey = request.ObjectiveKey?.Trim();
        if (!string.IsNullOrWhiteSpace(selectedObjectiveKey)
            && WorldObjectiveCatalog.TryGet(selectedObjectiveKey, out var selectedObjective)
            && (string.Equals(selectedObjective.GrantNpcDefinitionId, definition.Id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(selectedObjective.TurnInNpcDefinitionId, definition.Id, StringComparison.OrdinalIgnoreCase))
            && selectedObjective.Key != WorldObjectiveCatalog.HomeSeedFoundingKey)
        {
            if (selectedObjective.Key == WorldObjectiveCatalog.FestivalInvitationKey
                && definition.Id != selectedObjective.GrantNpcDefinitionId) return null;
            if (selectedObjective.Schedule is not null || selectedObjective.Key == WorldObjectiveCatalog.FestivalInvitationKey)
            {
                var (_, objectives, grantable) = await objectiveProgressService.LoadNpcQuestStateAsync(
                    access.CharacterId, definition.Id, access.Now, cancellationToken);
                if (!grantable.Contains(selectedObjective.Key)
                    && !objectives.Any(item => item.ObjectiveDefinitionKey == selectedObjective.Key))
                    return Results.Conflict(new
                    {
                        error = "objective_schedule_unavailable",
                        message = "This quest is no longer available. Reopen the quest list to see the current offers."
                    });
            }
            else if (!await IsObjectiveGrantedOrGrantableAsync(
                access.CharacterId, selectedObjective, db, objectiveProgressService, cancellationToken))
                return null;

            if (!string.IsNullOrWhiteSpace(selectedObjective.UnlockProfessionId))
            {
                return await TalkProfessionUnlockAsync(
                    access,
                    definition,
                    selectedObjective,
                    request,
                    db,
                    objectiveProgressService,
                    objectiveClaimService,
                    canTrade,
                    cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(selectedObjective.UnlockClassId))
            {
                return await TalkClassUnlockAsync(
                    access,
                    definition,
                    selectedObjective,
                    request,
                    db,
                    objectiveProgressService,
                    objectiveClaimService,
                    canTrade,
                    cancellationToken);
            }

            return await TalkClassQuestAsync(
                access,
                definition,
                selectedObjective,
                request,
                db,
                objectiveProgressService,
                objectiveClaimService,
                canTrade,
                cancellationToken);
        }

        return null;
    }
}
