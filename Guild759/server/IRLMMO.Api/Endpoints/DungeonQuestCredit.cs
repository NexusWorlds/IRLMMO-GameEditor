using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace IRLMMO.Api.Endpoints;

// All writes run under the finder gate. Chest and rescue events join the existing loot transaction.
internal static class DungeonQuestCredit
{
    internal static async Task Flush(IrlmmoDbContext db,DungeonFinderInstance? instance,TestDungeonRun run,
        DateTimeOffset now,CancellationToken ct)
    {
        if(run.Events.Count==0&&!run.QuestDirty)return;
        if(instance==null){run.Events.Clear();run.QuestDirty=false;return;}
        try{
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
            await Apply(db,instance,run,now,ct);
            await db.SaveChangesAsync(ct);
            await DungeonFinderRegistry.SaveAsync(db,ct);
            await tx.CommitAsync(ct);
        }catch{
            DungeonFinderRegistry.ReloadRequired();
            throw;
        }
    }

    internal static async Task Apply(IrlmmoDbContext db,DungeonFinderInstance instance,TestDungeonRun run,
        DateTimeOffset now,CancellationToken ct,bool entering=false)
    {
        if(!entering&&run.Completed&&run.QuestDirty&&instance.Arrived.ContainsKey(run.Viewer)){
            var op=IRLMMO.Infrastructure.Guilds.GuildProgressionService.DeterministicOperationId(run.Viewer,"dungeon_clear",instance.Id.ToString());
            await new IRLMMO.Infrastructure.Guilds.GuildProgressionService(db).StageExperienceContributionAsync(
                run.Viewer,250,"dungeon_clear",instance.Id.ToString(),op,now,ct);
        }
        var missions=instance.Dungeon.Layout.Missions;
        if(missions.Count>0&&(entering||run.Events.Count!=0)){
            var keys=missions.Keys.ToArray();
            var present=instance.Arrived.Where(pair=>entering?pair.Key==run.Viewer:!pair.Value.Completed||pair.Value==run)
                .Select(pair=>pair.Key).ToArray();
            var active=await db.CharacterObjectives.Where(row=>present.Contains(row.CharacterId)
                &&keys.Contains(row.ObjectiveDefinitionKey)&&(row.Status=="active"||row.Status=="completed")).ToListAsync(ct);
            if(entering){
                // A track toggle, turn-in or schedule rollover may have happened outside the run.
                run.WorldTasks.Clear();
                run.RefreshWorldTasksAt=now.AddSeconds(3);
            }
            foreach(var row in active){
                var mission=missions[row.ObjectiveDefinitionKey];
                var spec=mission.Definition;
                if(spec.Schedule is {} schedule && row.CreatedAt<schedule.PeriodStart(now))continue;
                // The claim service reads this JSON only after claim. Until then store the bounded
                // per-placement breakdown here. Grant resets it and claim replaces it with the receipt.
                var tally=JsonSerializer.Deserialize<QuestTally>(row.ClaimResultSnapshot)??new();
                var changed=false;
                if(!entering&&row.Status=="active")
                    foreach(var e in run.Events)changed|=tally.Apply(mission.Steps,e.Id,e.Repeat);
                if(changed){
                    row.ProgressCurrent=mission.Steps.Sum(tally.Count);
                    row.ProgressRequired=spec.RequiredCount;
                    row.UpdatedAt=now;
                    if(row.ProgressCurrent>=row.ProgressRequired){row.Status="completed";row.CompletedAt=now;}
                    row.ClaimResultSnapshot=JsonSerializer.Serialize(tally);
                }
                instance.Arrived[row.CharacterId].WorldTasks[spec.Key]=new{
                    id=spec.Key,name=spec.Title,steps=tally.Rows(mission.Steps),progress=row.ProgressCurrent,
                    required=row.ProgressRequired,ready=row.Status=="completed",turnIn=spec.TurnInDisplayName,tracked=row.IsTracked
                };
            }
        }
        if(!entering){run.Events.Clear();run.QuestDirty=false;}
    }
}
