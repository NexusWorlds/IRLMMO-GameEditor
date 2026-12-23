using IRLMMO.Authoring;
using IRLMMO.Core.Gameplay;
using System.Text.Json;
using static IRLMMO.Api.Endpoints.TestDungeonLayout;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class TestDungeonLayout
{
    internal sealed record Item(string ItemKey,string Name,int Quantity);
    internal sealed record Outside(string Id,string Name,string Description,string OfferNpcId,string TurnInNpcId,
        string TurnInName,DungeonGoal[] Objectives,long Experience,string Cadence,string? RotationGroup,
        bool MailOverflowRewards,int MinimumLevel,string? Prerequisite,Item[] Items);
    internal sealed record Mission(WorldObjectiveDefinition Definition,DungeonGoal.Plan[] Steps);
    internal Dictionary<string,Mission> Missions {get;}=new(StringComparer.OrdinalIgnoreCase);
    internal DungeonGoal.Plan[] LocalSteps {get;private set;}=[];
    internal int Required=>LocalSteps.Sum(s=>s.Required);
    internal bool HasTasks=>Missions.Count!=0||LocalSteps.Length!=0;
    private void LoadGoals(Outside[] outside)
    {
        if(Quest.Id.Length==0&&outside.Length==0)return;
        var markers=Map.Objects.Where(o=>o.Prize?.Pool.Length is not >0 && (o.Kind!=0||o.IsHostileEnemy))
            .Select(o=>new DungeonGoal.Marker(o.Id,o.Name,DungeonGoal.MarkerKind(o.Kind,o.Passage?.Style),
                o.Passage?.RespawnSeconds>0,o.ContentId,
                o.ContentId!=null&&Content.TryGetValue(o.ContentId,out var actor)&&actor.TryGetProperty("creatureDefinitionId",out var creature)?creature.GetString():null))
            .ToArray();
        if(Quest.Id.Length>0)LocalSteps=DungeonGoal.Resolve(Quest.Objectives,Map.Id,Map.Name,markers);
        foreach(var q in outside){
            if(string.IsNullOrWhiteSpace(q.Id)||q.Id==Quest.Id||q.Id==Map.UnlockQuestId||string.IsNullOrWhiteSpace(q.Name)
                ||string.IsNullOrWhiteSpace(q.OfferNpcId)||string.IsNullOrWhiteSpace(q.TurnInNpcId)||q.MinimumLevel<0||
                q.Experience<0||q.Items.Any(i=>i.Quantity<=0||string.IsNullOrWhiteSpace(i.ItemKey)))
                throw new InvalidDataException("Invalid world dungeon quest "+q.Id);
            var steps=DungeonGoal.Resolve(q.Objectives,Map.Id,Map.Name,markers);
            WorldObjectiveSchedule? schedule=q.Cadence switch {
                "Once"=>null, "Daily"=>new(WorldObjectiveCadence.Daily,q.RotationGroup),
                "Weekly"=>new(WorldObjectiveCadence.Weekly,q.RotationGroup),
                _=>throw new InvalidDataException("Invalid schedule for "+q.Id)
            };
            var definition=new WorldObjectiveDefinition(q.Id,q.Name,q.Description,"dungeon","dungeon_tasks",Map.Id,"",
                string.Join(" · ",steps.Select(s=>s.Label+(s.Required>1?" × "+s.Required:""))),false,steps.Sum(s=>s.Required),
                q.Experience,q.OfferNpcId,q.TurnInNpcId,q.TurnInName,
                PrerequisiteClaimedObjectiveKey:q.Prerequisite,
                ItemRewards:q.Items.Select(i=>new WorldObjectiveItemReward(i.ItemKey,i.Name,i.Quantity)).ToArray(),
                Schedule:schedule,MinimumActiveClassLevel:q.MinimumLevel,MailOverflowRewards:q.MailOverflowRewards);
            Missions.Add(q.Id,new(definition,steps));
        }
    }
}

internal sealed class QuestTally
{
    public Dictionary<string,int> Counts {get;init;}=[];
    public bool TurnedIn {get;set;}
    internal int Count(DungeonGoal.Plan step)=>Math.Min(step.Required,step.Matches.Sum(k=>Counts.GetValueOrDefault(k)));
    internal bool Apply(DungeonGoal.Plan[] steps,string id,bool repeat){
        var step=steps.FirstOrDefault(s=>s.Matches.Contains(id));
        if(step==null||TurnedIn||Count(step)>=step.Required||!repeat&&Counts.ContainsKey(id))return false;
        Counts[id]=Counts.GetValueOrDefault(id)+1;
        return true;
    }
    internal object[] Rows(DungeonGoal.Plan[] steps)=>steps.Select(s=>(object)new{
        kind=s.Kind,label=s.Label,progress=Count(s),required=s.Required
    }).ToArray();
}

internal sealed partial class TestDungeonRun
{
    internal readonly List<(string Id,bool Repeat)> Events=[];
    internal bool QuestDirty;
    internal DateTimeOffset RefreshWorldTasksAt;
    internal readonly Dictionary<string,object> WorldTasks=[];
    private QuestTally? Local {
        get {
            var page=progress.Claims.Journals.GetValueOrDefault(Viewer);
            if(page!=null && !layout.Explore)
                foreach(var id in Defeated)page.Apply(layout.LocalSteps,id,false);
            return page;
        }
    }
    internal object[] QuestRows()=> (Local??new QuestTally()).Rows(layout.LocalSteps);
    private void Record(string id,bool repeat=false){
        if(!layout.HasTasks||!repeat&&!progress.Claims.Events.Add(id))return;
        Events.Add((id,repeat));
        foreach(var member in party.Append(this).Distinct()){
            if(member.Completed&&member!=this||member.Local is not {} page)continue;
            page.Apply(layout.LocalSteps,id,repeat);
            // Stepping through the exit leaves the instance. Exit quests finish here.
            if(layout.LocalSteps.Any(s=>s.Kind=="completeDungeon")&&member.QuestProgress==layout.Required)
                page.TurnedIn=true;
        }
    }
}
