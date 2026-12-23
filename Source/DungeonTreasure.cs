using System.Windows;
using System.Windows.Controls;
using IRLMMO.Authoring;

namespace IRLMMO.GameEditor;

internal static class DungeonTreasure
{
    internal static bool UsesPrizes(this DungeonDefinition map)=>map.Objects.Any(o=>o.IsReward||o.Objective||o.Prize!=null);
    internal static IEnumerable<string> Errors(DungeonDefinition map,ContentSnapshot data)
    {
        foreach(var o in map.Objects){
            var name=$"{o.Name} at {o.Cell}";
            if(o.Objective&&!o.IsReward&&o.Kind!=DungeonObjectKind.Checkpoint)yield return $"Choose a treasure, gathering, rescue or checkpoint objective for {name}.";
            bool node=o.Kind==DungeonObjectKind.Harvest;
            if((node||o.Kind==DungeonObjectKind.Chest)!=(o.Prize!=null))yield return $"Repair the reward settings on {name}.";
            if(!o.IsReward)continue;
            if(o.InteractionVisual?.OpenClearsCollision==true)yield return $"Clear the state artwork and transition on {name} to remove its collision override.";
            if(!o.Interactable||o.StartsOpen||o.Passage?.CloseSeconds>0||o.Cell==map.Exit||map.Rules.Any(r=>r.TargetId==o.Id||r.SourceId==o.Id&&r.Trigger!=DungeonTrigger.Interact))
                yield return $"{name} must start available away from the exit. Use it only as an Interact source.";
            if(o.Prize is not {} p)continue;
            if(p.Error(node) is {} problem)yield return name+" · "+problem;
            if(p.Pool.Length>0 && (o.Objective||o.BlocksMovement||map.Rules.Any(r=>r.SourceId==o.Id)))
                yield return $"{name} is randomized. Remove its collision, required objective or rule.";
            if(node)continue;
            foreach(var line in p.Lines){
                if(!data.Items.Any(i=>i.Id==line.Item))yield return $"{name} needs a valid reward item.";
                if(line.Quest.Length>0&&!data.Quests.Any(q=>q.Id==line.Quest))yield return $"{name} needs a valid active quest.";
            }
        }
        foreach(var group in map.Objects.Where(o=>o.Prize?.Pool.Length>0).GroupBy(o=>o.Prize!.Pool))
            if(group.Any(o=>o.Prize!.Active>group.Count()||o.Prize.Active!=group.First().Prize!.Active))
                yield return $"Group {group.Key} needs the same active count on all {group.Count()} placements, up to {group.Count()}.";
    }
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private StackPanel ObjectiveSettings(DungeonDefinition d)
        {
            var panel=new StackPanel();
            panel.Children.Add(owner.Hint("Check the objectives the party must finish before exiting. Select a marker below to edit its settings."));
            if(!d.Objects.Any(x=>x.IsReward||x.Kind==DungeonObjectKind.Checkpoint))
                panel.Children.Add(owner.Hint("Use Tools to place a chest, harvest node, rescue or checkpoint."));
            foreach(var o in d.Objects.Where(x=>x.IsReward||x.Kind==DungeonObjectKind.Checkpoint)){
                var row=Editable(o);
                var link=owner.Button($"{o.Name} · {o.Cell}",()=>{
                    selectedObject=o;selected=o.Cell;inspectorTab=1;canvas.CenterOn(o.Cell);RenderInspector();
                });
                row.Children.Add(link);
                Check(row,"Required for exit",nameof(o.Objective));
                panel.Children.Add(row);
            }
            return panel;
        }

        private void RewardSettings(StackPanel parent,DungeonDefinition d,DungeonObject o)
        {
            if(!o.IsReward && o.Kind is not (DungeonObjectKind.Gate or DungeonObjectKind.Teleport))return;
            var sources=Project.Dungeons.SelectMany(m=>m.Objects.Where(x=>x!=o&&x.Kind==o.Kind&&(o.Kind!=DungeonObjectKind.Rescue||(o.Passage?.Style=="Pickup")== (x.Passage?.Style=="Pickup"))).Select(x=>(m,x))).ToList();
            if(sources.Count>0){
                var body=new StackPanel();
                var list=Options("Preset",sources.Select((s,i)=>new Choice(i,$"{s.m.Name} · {s.x.Name} · {s.x.Cell}")),0);
                body.Children.Add(list);
                body.Children.Add(owner.Hint("Copies appearance and settings. Keeps this marker’s local landing, locks and objective."));
                body.Children.Add(owner.Button("Copy settings",()=>{
                    if(list.SelectedValue is not int i)return;
                    var source=sources[i].x.CopyEnemy(o.Id,o.Cell);
                    o.Display=source.Display;o.Prize=source.Prize;o.InteractionVisual=source.InteractionVisual;o.AssetId=source.AssetId;o.SpriteIndex=source.SpriteIndex;
                    o.SpriteTiles=source.SpriteTiles;o.Animation=source.Animation;o.Scale=source.Scale;o.VerticalOffsetTiles=source.VerticalOffsetTiles;
                    o.BlocksMovement=source.BlocksMovement;o.Interactable=source.Interactable;
                    if(source.Passage is {} path){
                        var local=o.Passage??new Passage();
                        o.Passage=path with {Landing=local.Landing,Key=local.Key,Quest=local.Quest,Switch=local.Switch,Encounter=local.Encounter};
                    }
                    Changed();RenderInspector();
                }));
                if(o.Kind==DungeonObjectKind.Chest && o.Prize!=null)body.Children.Add(owner.Button("Copy loot only",()=>{
                    if(list.SelectedValue is not int i||sources[i].x.Prize is not {} src)return;
                    o.Prize=o.Prize with {Minimum=src.Minimum,Maximum=src.Maximum,Duplicates=src.Duplicates,Gold=src.Gold,Lines=src.Copy().Lines};
                    Changed();RenderInspector();
                }));
                parent.Children.Add(new Expander{Header="Reuse a preset",Content=body});
            }
            if(o.Prize is not {} p)return;
            var box=Editable(p);parent.Children.Add(box);
            bool node=o.Kind==DungeonObjectKind.Harvest;
            if(node){
                var professions=new[]{"mining","herbalism"};
                var preview = new Image { Width=44, Height=44, Source=DungeonHarvestArt.Icon(o),
                    ToolTip="Overworld map icon", Margin=new Thickness(0,6,6,0) };
                var professionRow = new DockPanel();
                if (preview.Source != null) professionRow.Children.Add(preview);
                professionRow.Children.Add(Pick("Profession",p.Profession,professions.Select(s=>new Choice(s,CatalogueMetadata.Humanize(s))),v=>{
                    p.Profession=v;
                    preview.Source=DungeonHarvestArt.Icon(o);
                }));
                box.Children.Add(professionRow);
                if (!DungeonHarvestArt.Automatic(o))
                    box.Children.Add(owner.Hint("Clear artwork to restore the overworld icon."));
                box.Children.Add(owner.Hint("Uses the overworld minigame. Gathering level determines available materials. Performance affects bonus materials and profession XP."));
                if(p.Lines.Count>0)box.Children.Add(owner.Hint("This draft has an old loot table. It is ignored for harvests and omitted from export."));
                Fields(box,("Minimum profession level","Level",false),("Harvest limit per run","Charges",false),("Respawn delay (seconds)","Respawn",false));
                Check(box,"Personal harvests",nameof(p.Personal));
                box.Children.Add(owner.Hint("Only the gatherer receives items. Shared nodes use one limit and timer for the party. Set delay to 0 for immediate reuse until depleted."));
                Fields(box,("Random group (blank for fixed)","Pool",false),("Active nodes in group","Active",false));
                return;
            }
            else{
                box.Children.Add(owner.Hint("One opening per instance. Gold goes to each human present. Items use party rolls unless marked for everyone."));
                Fields(box,("Gold per player","Gold",false));
            }
            Fields(box,("Minimum random draws","Minimum",false),("Maximum random draws","Maximum",false));
            Check(box,"Allow duplicate items","Duplicates");
            box.Children.Add(owner.Hint("Guaranteed lines are extra. Set both counts to 0 for guaranteed items only. Quest checks happen before drawing."));
            box.Children.Add(owner.Button("+ Add item",()=>{
                if(PickContent("Choose reward",owner.working.Items) is not Item item)return;
                p.Lines.Add(new(){Item=item.Id});Changed();RenderInspector();
            }));
            foreach(var line in p.Lines){
                var row=Editable(line);
                row.Children.Add(owner.RecordLookup("Reward item","Item",owner.working.Items,false));
                Fields(row,("Minimum quantity","Low",false),("Maximum quantity","High",false),("Weight if random","Weight",false));
                Check(row,"Guaranteed","Guaranteed");
                Check(row,"Give each eligible player","Each");
                row.Children.Add(owner.RecordLookup("Requires active quest","Quest",owner.working.Quests,true));
                row.Children.Add(owner.Button("Remove item",()=>{p.Lines.Remove(line);Changed();RenderInspector();}));
                box.Children.Add(new Expander{Header=owner.working.Items.FirstOrDefault(i=>i.Id==line.Item)?.Name??"Choose item",Content=row,IsExpanded=p.Lines.Count==1});
            }
        }
    }
}
