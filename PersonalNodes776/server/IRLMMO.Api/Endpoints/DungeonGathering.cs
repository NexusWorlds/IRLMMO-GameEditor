using System.Security.Cryptography;
using System.Text;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class TestDungeonRun
{
    internal int HarvestIndex(TestDungeonLayout.Placement node) => progress.Claims.Uses.GetValueOrDefault(ClaimKey(node))?.Count ?? 0;
}

internal static class DungeonGathering
{
    // Including the harvest count invalidates outstanding sessions if another player takes a shared node,
    // even if the respawn delay is zero. Personal claim counts belong to the authenticated viewer.
    internal static Guid Spawn(Guid run, string marker, int index) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"harvest:{run:N}:{index}:{marker}")).AsSpan(0,16));

    internal static async Task<(string? Error, object? Data)> Act(TestDungeonEndpoints.Request request,
        AuthenticatedCharacterContext context, IrlmmoDbContext db, IServiceProvider services, DungeonFinderInstance instance,
        TestDungeonRun run, TestDungeonLayout.Placement node, DateTimeOffset now, CancellationToken ct)
    {
        if(node.Kind==10 && node.Prize?.Profession is not ("mining" or "herbalism"))
            return ("This older node needs Mining or Herbalism selected in the dungeon editor.",null);
        if(node.Kind!=10 || node.Prize is not {} prize ||
           request.ClientActionId is not Guid action || action==Guid.Empty || run.Viewer!=context.Character.Id)
            return ("Invalid gathering request.",null);
        bool mining=prize.Profession=="mining";
        string resourceId=mining ? GenericGatheringCatalog.OreDepositResourceDefinitionId : GenericGatheringCatalog.WildPlantsResourceDefinitionId;
        bool begin=request.Action=="beginHarvest";
        int current=run.HarvestIndex(node);
        int index=begin ? current : request.HarvestIndex ?? -1;
        if(index<0)return ("This harvest has ended.",null);
        Guid spawn=Spawn(instance.Id,node.Id,index);
        var rewards=services.GetRequiredService<ResourceRewardService>();
        object Receipt(ResourceRewardGrantOutcome result) => new {prize.Profession,result.Success,result.IsReplay,result.ResultCode,result.Message,result.Reward};
        var existing=await rewards.TryGetExistingOutcomeAsync(run.Viewer,action,ct);
        if(existing!=null){
            if(begin || existing.Reward?.ResourceSpawnId!=spawn)return ("This action was already used.",null);
            return (null,Receipt(existing));
        }
        // The last harvest of the day can still replay its original receipt.
        if(!run.AllowsHarvest(node,index))
            return (instance.Dungeon.Layout.IsPersonalHarvest(node)
                ? "Daily limit reached for this node. Resets at 00:00 UTC." : "This harvest has ended.",null);
        if(index!=current || !run.MayClaim(node))
            return ("Move closer, check the conditions or wait for this resource to return.",null);
        var sessions=services.GetRequiredService<ProfessionInteractionSessionAuthority>();
        if(begin){
            var definition=await db.ResourceDefinitions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==resourceId&&x.IsEnabled,ct);
            if(definition==null || !string.Equals(definition.ProfessionId,prize.Profession,StringComparison.OrdinalIgnoreCase))
                return ("The resource definition is unavailable.",null);
            var access=await services.GetRequiredService<ProfessionProgressionAuthority>().EvaluateResourceEligibilityAsync(run.Viewer,definition,ct);
            if(!access.Allowed)return (access.Message,null);
            if((access.ProfessionLevel ?? (access.IsQuestException?1:0))<prize.Level)
                return ($"Requires {prize.Profession} level {prize.Level}.",null);
            var result=mining ? await sessions.BeginMiningAsync(context,spawn,action,"standard",ct)
                              : await sessions.BeginHerbalismAsync(context,spawn,action,"standard",ct);
            if(!result.Success || result.Session is not {} started)return (result.Message,null);
            return (null,new {prize.Profession,harvestIndex=index,started.InteractionSessionId,started.InteractionType,
                started.InputMode,started.ExpiresAt,requiredStrokeCount=mining?MiningInteractionScoringPolicy.RequiredStrokeCount:HerbalismInteractionScoringPolicy.RequiredStrokeCount});
        }
        if(request.Action!="finishHarvest" || request.InteractionSessionId is not Guid session ||
           request.InteractionEvidence is not {Strokes.Count:3} evidence ||
           evidence.Strokes.Any(s=>s?.Points==null || s.Points.Count>48 || s.Points.Any(p=>p==null)))
            return ("Complete the gathering minigame first.",null);
        var scored=mining ? await sessions.ResolveMiningAsync(context,spawn,action,session,evidence,ct)
                          : await sessions.ResolveHerbalismAsync(context,spawn,action,session,evidence,ct);
        if(!scored.Success || scored.Score==null)return (scored.Message,null);

        async Task SaveClaim()
        {
            // ResourceRewardService calls this inside the same transaction as the grant.
            if(instance.Dungeon.Layout.IsPersonalHarvest(node) &&
               !await AdventureHarvestStore.Reserve(db,run.Viewer,instance.Dungeon.Layout.Map.Id,node.Id,
                   now,run.HarvestDelay(node),run.HarvestedToday(node),prize.ZoneHarvestLimit,ct))
                throw new AdventureHarvestStore.StaleClaim();
            if(run.HarvestIndex(node)!=index || !run.Claim(node))throw new InvalidOperationException("Harvest no longer available.");
            await DungeonQuestCredit.Apply(db,instance,run,now,ct);
            await db.SaveChangesAsync(ct);
            await DungeonFinderRegistry.SaveAsync(db,ct);
        }
        try{
            var grant=await rewards.GrantDungeonAsync(new(run.Viewer,spawn,action,now,scored.Score),
                resourceId,prize.Level,run.HarvestDelay(node),SaveClaim,ct);
            if(!grant.Success)return (grant.Message,null);
            if(grant.Reward?.ResourceSpawnId!=spawn)return ("This action was already used.",null);
            return (null,Receipt(grant));
        }catch(AdventureHarvestStore.StaleClaim){
            // The transaction has rolled back. Reload the saved timer before the next action.
            DungeonFinderRegistry.ReloadRequired();
            return ("This resource was harvested elsewhere. Wait for it to return.",null);
        }catch{
            DungeonFinderRegistry.ReloadRequired();
            throw;
        }
    }
}
