using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using IRLMMO.Authoring;

namespace IRLMMO.GameEditor;

internal static class DungeonQuestRules
{
    internal static readonly Dictionary<string,string> Labels=DungeonGoal.Labels;
    internal static bool IsDungeon(ContentRule rule)=>Labels.ContainsKey(rule.Kind);
    internal static bool Uses(Quest q)=>q.Objectives.Any(IsDungeon);
    internal static bool References(Quest q,DungeonDefinition d)=>q.Objectives.Any(r=>IsDungeon(r)&&r.DungeonId==d.Id);
    internal static bool Local(Quest q,DungeonDefinition d)=>d.Objects.Any(o=>o.Kind==DungeonObjectKind.Npc&&o.ContentId==q.OfferNpcId);
    internal static IEnumerable<Quest> World(DungeonDefinition d,ContentSnapshot c)=>
        c.Quests.Where(q=>References(q,d)&&!Local(q,d));
    internal static DungeonGoal.Marker[] Markers(DungeonDefinition map)=>map.Objects
        .Where(o=>o.Prize?.Pool.Length is not >0 && (o.Kind!=DungeonObjectKind.Enemy||o.StartsAs==DungeonDisposition.Hostile))
        .Select(o=>new DungeonGoal.Marker(o.Id,o.Name,DungeonGoal.MarkerKind((int)o.Kind,o.Passage?.Style),
            o.Passage?.RespawnSeconds>0,o.ContentId)).ToArray();
    internal static string Caption(DungeonProject p,ContentRule r){
        var d=p.Dungeons.FirstOrDefault(d=>d.Id==r.DungeonId);
        if(d==null)return "Choose dungeon";
        if(r.Kind=="completeDungeon")return d.Name;
        var label=r.Target=="*"?"Any":r.Target.StartsWith("name:")?r.Target[5..]:d.Objects.FirstOrDefault(o=>o.Id==r.Target)?.Name??"Choose placement";
        return d.Name+" · "+label;
    }

    internal static IEnumerable<string> Errors(ContentSnapshot c,DungeonProject project,DungeonDefinition? only=null){
        foreach(var q in c.Quests.Where(Uses)){
            if(only!=null&&!References(q,only)&&!Local(q,only))continue;
            var maps=q.Objectives.Where(IsDungeon).Select(o=>o.DungeonId).Distinct().ToList();
            var d=maps.Count==1?project.Dungeons.FirstOrDefault(d=>d.Id==maps[0]):null;
            string prefix=q.Name+" · ";
            if(d==null){yield return prefix+"Select one dungeon for all dungeon objectives.";continue;}
            if(only!=null&&d!=only)continue;
            string? issue=null;
            try{DungeonGoal.Resolve(q.Objectives.Select(r=>new DungeonGoal(r.Kind,r.Target,r.Amount,r.DungeonId)).ToArray(),d.Id,d.Name,Markers(d));}
            catch(InvalidDataException ex){issue=ex.Message;}
            if(issue!=null)yield return prefix+issue;
            var npc=c.Npcs.FirstOrDefault(n=>n.Id==q.OfferNpcId);
            if(npc==null || !c.Npcs.Any(n=>n.Id==q.TurnInNpcId))
                yield return prefix+"Choose an offer NPC and a turn-in NPC.";
            if(q.AdditionalFields?.ContainsKey("server")==true||q.Id==d.UnlockQuestId)
                yield return prefix+"Create a new quest with its own ID, separate from the dungeon unlock quest.";
            if(Local(q,d)){
                if(q.TurnInNpcId!=q.OfferNpcId||npc?.Quests.Any(link=>link.TargetId==q.Id)!=true)
                    yield return prefix+"Link the quest on the placed NPC and use the same NPC for turn-in.";
                if(q.Rewards.Count>0||q.Gold!=0||q.Experience!=0||q.Conditions.Count>0||q.Cadence!="Once"||q.MinimumActiveClassLevel!=0)
                    yield return prefix+"Use an outside quest giver for persistent rewards, schedules or conditions.";
            }else{
                if(q.Gold!=0||q.Rewards.Any(r=>r.Kind is not ("item" or "grantItem")||r.Amount<1||!c.Items.Any(i=>i.Id==r.Target))||
                    q.Conditions.Any(r=>r.Kind is not ("minLevel" or "completedQuest"))||q.Conditions.Count(r=>r.Kind=="completedQuest")>1)
                    yield return prefix+"World dungeon quests support XP, item rewards, minimum level and one prerequisite quest.";
                if(q.Experience<0||q.MinimumActiveClassLevel<0||q.Cadence is not ("Once" or "Daily" or "Weekly"))
                    yield return prefix+"Check XP, minimum level and cadence.";
            }
        }
        if(only!=null&&DungeonFiles.LocalQuests(only,c).Count()>1)
            yield return "Use one local NPC quest per map. Combine its objectives or give additional quests outside the dungeon.";
    }

    internal static object ExportWorld(Quest q,ContentSnapshot c)=>new{
        q.Id,q.Name,q.Description,q.OfferNpcId,q.TurnInNpcId,
        turnInName=c.Npcs.First(n=>n.Id==q.TurnInNpcId).Name,q.Objectives,q.Experience,q.Cadence,q.RotationGroup,q.MailOverflowRewards,
        minimumLevel=Math.Max(q.MinimumActiveClassLevel,q.Conditions.Where(r=>r.Kind=="minLevel").Select(r=>r.Amount).DefaultIfEmpty().Max()),
        prerequisite=q.Conditions.FirstOrDefault(r=>r.Kind=="completedQuest")?.Target,
        items=q.Rewards.Select(r=>new{itemKey=r.Target,name=c.Items.First(i=>i.Id==r.Target).Name,quantity=r.Amount})
    };
}

public partial class MainWindow
{
    private StackPanel DungeonGoalPicker(ContentRule rule)
    {
        var box=new StackPanel();
        var maps=LookupPicker(dungeonProject.Dungeons.Select(d=>new LookupOption(d.Id,d.Name)),nameof(ContentRule.DungeonId));
        maps.DisplayMemberPath=nameof(LookupOption.Name);
        box.Children.Add(Labeled("Dungeon",maps));
        var slot=new ContentControl();
        box.Children.Add(slot);
        void Refresh(){
            var map=dungeonProject.Dungeons.FirstOrDefault(d=>d.Id==rule.DungeonId);
            if(map==null){slot.Content=Hint("Choose a dungeon from this project.");return;}
            if(rule.Kind=="completeDungeon"){slot.Content=Hint("Use amount 1. The party must reach the exit after all required objectives.");return;}
            var markers=DungeonQuestRules.Markers(map).Where(m=>m.Kind==rule.Kind).ToList();
            var choices=new List<LookupOption>();
            if(markers.Count>0)choices.Add(new("*","Any matching placement"));
            foreach(var g in markers.GroupBy(m=>m.Name).Where(g=>g.Count()>1))
                choices.Add(new(DungeonGoal.Group(g.Key),$"Any {g.Key} ({g.Count()} placements)"));
            foreach(var m in markers){
                var cell=map.Objects.First(o=>o.Id==m.Id).Cell;
                choices.Add(new(m.Id,$"{m.Name} · {cell.X}, {cell.Y}"+(m.Repeats?" · respawns":"")));
            }
            var panel=new StackPanel();
            var destination=LookupPicker(choices,nameof(ContentRule.Target));
            destination.DisplayMemberPath=nameof(LookupOption.Name);
            panel.Children.Add(Labeled("Placement",destination));
            panel.Children.Add(Hint(choices.Count==0?"Place the matching object in Dungeon Editor → Tools first.":
                "Amount counts distinct placements. A timed rescue or quest item can count again after respawning."));
            slot.Content=panel;
        }
        maps.AddHandler(Binding.SourceUpdatedEvent,new EventHandler<DataTransferEventArgs>((_,args)=>{
            if(!ReferenceEquals(args.TargetObject,maps))return;
            rule.Target=rule.Kind=="completeDungeon"?rule.DungeonId??"":"";
            Refresh();
        }));
        Refresh();
        box.Children.Add(Hint("Export this dungeon ZIP. A giver placed inside offers a run quest. A world giver offers a persistent quest."));
        return box;
    }
}
