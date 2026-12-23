using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private IEnumerable<ContentRule> RulesOf(Quest quest, QuestStepKind kind) => kind switch
    {
        QuestStepKind.Condition => quest.Conditions,
        QuestStepKind.Objective => quest.Objectives,
        _ => quest.Rewards
    };

    private StackPanel QuestRuleFields(Quest quest, ContentRule rule, QuestStepKind kind, Action? changed = null)
    {
        var known = kind switch
        {
            QuestStepKind.Condition => new[] { "minLevel", "class", "classLevel", "anyClassLevel", "professionLevel", "hasItem", "completedQuest" },
            QuestStepKind.Objective => ["collectItem", "defeatEnemy", "combat_victory", "inventory_items", "resource_definition", "crafting_recipe", "talkToNpc", "visitLocation", .. DungeonQuestRules.Labels.Keys],
            _ => ["item", "unlockProfession", "unlockClass", "unlockContent", "unlockCompanion"]
        };
        var options = known.Concat(working.Quests.SelectMany(row => RulesOf(row, kind)).Select(row => row.Kind))
            .Distinct(StringComparer.Ordinal).Select(key => new LookupOption(key, FriendlyRule(key))).ToArray();
        var panel = new StackPanel { DataContext = rule };
        var kindPicker = LookupPicker(options, nameof(ContentRule.Kind));
        if(kind==QuestStepKind.Objective)kindPicker.DisplayMemberPath=nameof(LookupOption.Name);
        panel.Children.Add(Labeled("Type", kindPicker));
        var target = new ContentControl();
        panel.Children.Add(target);
        panel.Children.Add(Field("Amount", nameof(ContentRule.Amount)));
        target.Content = QuestRuleTarget(quest, rule, kind);

        panel.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, args) =>
        {
            if (ReferenceEquals(args.TargetObject, kindPicker)){
                if(kind==QuestStepKind.Objective && (rule.DungeonId!=null || DungeonQuestRules.IsDungeon(rule))){
                    rule.Target="";rule.Amount=1;
                    if(!DungeonQuestRules.IsDungeon(rule))rule.DungeonId=null;
                    else if(rule.Kind=="completeDungeon")rule.Target=rule.DungeonId??"";
                }
                target.Content = QuestRuleTarget(quest, rule, kind);
            }
            changed?.Invoke();
        }));
        return panel;
    }

    private FrameworkElement QuestRuleTarget(Quest quest, ContentRule rule, QuestStepKind kind)
    {
        if(kind==QuestStepKind.Objective && DungeonQuestRules.IsDungeon(rule))return DungeonGoalPicker(rule);
        const string target = nameof(ContentRule.Target);
        if(kind==QuestStepKind.Objective && rule.Kind=="crafting_recipe")return RecordLookup("Recipe",target,working.Recipes);
        if(kind==QuestStepKind.Objective && rule.Kind=="combat_victory")return Hint("Any eligible combat victory counts. Enter how many wins are needed.");
        if(kind==QuestStepKind.Objective && rule.Kind=="inventory_items")return Hint("Add hasItem conditions. Progress equals the total quantity handed in.");
        if(kind==QuestStepKind.Objective && rule.Kind=="resource_definition")return ValueLookup("Resource",target,"quest.resource",[],true);
        if (kind == QuestStepKind.Objective && working.Lookups.TryGetValue("quest.resource", out var resources) &&
            resources.Options.Any(option => option.Id == rule.Target || working.Quests.SelectMany(row => row.Objectives)
                .Any(objective => objective.Kind == rule.Kind && objective.Target == option.Id)))
            return ValueLookup("Resource", target, "quest.resource", [], true);

        return rule.Kind switch
        {
            "completedQuest" => RecordLookup("Required quest", target, working.Quests.Where(row => row.Id != quest.Id)),
            "item" or "grantItem" or "hasItem" or "collectItem" => RecordLookup("Item", target, working.Items),
            "talkToNpc" => RecordLookup("NPC", target, working.Npcs),
            "defeatEnemy" or "creature" => RecordLookup("Enemy", target, working.Enemies),
            "class" or "playerClass" or "classLevel" or "unlockClass" => RecordLookup("Class", target, working.Classes),
            "professionLevel" or "hasProfession" or "unlockProfession" => ProfessionLookup("Profession", target),
            "unlockContent" => DungeonRuleTarget(rule),
            "minLevel" or "anyClassLevel" => Hint("This condition checks a level. Specify the level in Amount."),
            _ => ValueLookup("Target", target, "quest.target." + rule.Kind, working.Quests.SelectMany(row => RulesOf(row, kind))
                .Where(row => row.Kind == rule.Kind).Select(row => row.Target), true)
        };
    }

    private StackPanel DungeonRuleTarget(ContentRule rule)
    {
        var options = dungeonProject.Dungeons.Select(row => new LookupOption(row.Id, row.Name));
        var picker = LookupPicker(options, nameof(ContentRule.Target), allowBlank: true);
        SharedLookup(picker,"Dungeon",id=>{
            var graph=Audit();
            return PickRows("Choose dungeon",graph.Rows.Values.Where(x=>x.Kind=="Dungeon"),graph.Find("Dungeon",id))?.Id;
        });
        return LookupWithLink("Dungeon", picker, id =>
        {
            if (dungeonProject.Dungeons.FirstOrDefault(row => row.Id == id) is not { } dungeon)
                return;
            RunAfterAdvancedEditor(() =>
            {
                if (NavigateTo(DungeonSection))
                    openDungeonRecord?.Invoke(dungeon);
            });
        }, id => dungeonProject.Dungeons.Any(row => row.Id == id));
    }

    private void RunAfterAdvancedEditor(Action action)
    {
        if (advancedWindow is null)
        {
            action();
            return;
        }
        if (!CommitEdits())
            return;
        sourceAfterAdvancedEditor = action;
        advancedWindow.Close();
    }

    private Action? sourceAfterAdvancedEditor;
}
