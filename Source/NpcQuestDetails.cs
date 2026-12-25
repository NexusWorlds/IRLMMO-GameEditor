using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private FrameworkElement PlacementEditor(Npc npc) => Page(PlacementFields(npc.Placements,
        () => npc.Placements ??= [], "Describe where this NPC belongs. Add coordinates when you know them. Placement is included in the export for review."));

    private StackPanel PlacementFields(ObservableCollection<NpcPlacement>? existing,
        Func<ObservableCollection<NpcPlacement>> getOrCreate, string hint)
    {
        var panel = new StackPanel();
        var placements = Table(existing, TextColumn("Type", nameof(NpcPlacement.Kind), 1, true),
            TextColumn("Area", nameof(NpcPlacement.Area), 2, true),
            TextColumn("Landmark / anchor", nameof(NpcPlacement.Anchor), 2, true));
        placements.IsReadOnly = true;
        var details = new StackPanel();
        panel.Children.Add(Hint(hint));
        panel.Children.Add(placements);
        panel.Children.Add(Buttons(Button("+ Placement", () =>
        {
            existing = getOrCreate();
            placements.ItemsSource = existing;
            placements.SelectedItem = Add(existing, new NpcPlacement());
        }), Button("Remove placement", () =>
        {
            if (placements.SelectedItem is NpcPlacement placement)
                existing?.Remove(placement);
        })));
        panel.Children.Add(details);
        placements.SelectionChanged += (_, _) => ShowPlacement();
        placements.SelectedIndex = existing?.Count > 0 ? 0 : -1;
        ShowPlacement();
        return panel;

        void ShowPlacement()
        {
            details.Children.Clear();
            if (placements.SelectedItem is not NpcPlacement placement)
                return;

            details.DataContext = placement;
            details.Children.Add(Labeled("Placement type", ChoiceList(["Description", "GPS", "Indoor", "Region"], nameof(NpcPlacement.Kind))));
            details.Children.Add(Field("Area, region, or scene", nameof(NpcPlacement.Area)));
            details.Children.Add(Field("Landmark or anchor", nameof(NpcPlacement.Anchor)));
            details.Children.Add(Field("Placement instructions", nameof(NpcPlacement.Notes), multiline: true));
            details.Children.Add(CoordinatePair("Latitude", nameof(NpcPlacement.Latitude), "Longitude", nameof(NpcPlacement.Longitude)));
            details.Children.Add(CoordinatePair("Local X", nameof(NpcPlacement.LocalX), "Local Y", nameof(NpcPlacement.LocalY)));
        }
    }

    private Grid CoordinatePair(string firstLabel, string firstProperty, string secondLabel, string secondProperty)
    {
        var pair = new Grid();
        pair.ColumnDefinitions.Add(new());
        pair.ColumnDefinitions.Add(new());
        var first = Field(firstLabel, firstProperty);
        first.Margin = new Thickness(0, 0, 6, 0);
        var second = Field(secondLabel, secondProperty);
        Grid.SetColumn(second, 1);
        pair.Children.Add(first);
        pair.Children.Add(second);
        return pair;
    }

    private TabControl QuestEditor(Quest quest)
    {
        if(quest.Festival!=null)return Tabs(("Details",SeasonalDetails(quest)),("Dialogue",SeasonalWords(quest)));
        var details = new StackPanel { DataContext = quest };
        details.Children.Add(Field("Name", nameof(Quest.Name)));
        details.Children.Add(Field("Description", nameof(Quest.Description), multiline: true));
        var authored=WorldReview.CanCreate(baseline) && (baseline.Quests.All(q=>q.Id!=quest.Id) || WorldReview.Listed(baseline,"authoredQuestIds",quest.Id));
        if(authored)details.Children.Add(Hint("Publish world needs an offer NPC, turn-in NPC and one objective. Choose a target enemy, any victory, gathering, crafting or an item hand-in. For multiple items use inventory_items and add hasItem conditions. Hand-ins consume items. Related class limits the active class and related profession requires at least level 1."));
        var serverQuest=authored || quest.HasSetting("category");
        var types=serverQuest ? working.Quests.Where(q=>q.HasSetting("category")).Select(q=>q.Type)
            .OfType<string>().Append(quest.Type ?? "quest").Distinct().ToArray()
            : new[]{"Main story", "Side quest", "Class specific", "Profession related", "Tutorial", "Repeatable"};
        details.Children.Add(Labeled("Quest type", ChoiceList(types, nameof(Quest.Type))));
        details.Children.Add(Labeled("Quest schedule", ChoiceList(["Once", "Daily", "Weekly"], nameof(Quest.Cadence))));
        details.Children.Add(Field("Rotation group (optional)", nameof(Quest.RotationGroup)));
        details.Children.Add(Hint("A shared group ID lets the server offer one quest per account each reset. Leave it blank to let each recurring quest repeat independently."));
        details.Children.Add(Field("Minimum active class level", nameof(Quest.MinimumActiveClassLevel)));
        if(serverQuest)
        {
            if(!string.IsNullOrEmpty(quest.RelatedClass))details.Children.Add(Hint("Related class · " + CatalogueMetadata.Humanize(quest.RelatedClass) + " (from requirements or rewards)"));
            if(!string.IsNullOrEmpty(quest.RelatedProfession))details.Children.Add(Hint("Related profession · " + CatalogueMetadata.Humanize(quest.RelatedProfession) + " (from requirements or rewards)"));
        }
        else
        {
            details.Children.Add(RecordLookup("Related class", nameof(Quest.RelatedClass), working.Classes, true));
            details.Children.Add(ProfessionLookup("Related profession", nameof(Quest.RelatedProfession)));
        }
        details.Children.Add(QuestNpcLookup(quest, "Offer NPC", nameof(Quest.OfferNpcId), advanced: true));
        details.Children.Add(QuestNpcLookup(quest, "Turn-in NPC", nameof(Quest.TurnInNpcId), advanced: true));

        var payout = new StackPanel { DataContext = quest };
        payout.Children.Add(Field("Experience", nameof(Quest.Experience)));
        if(!serverQuest || quest.Gold != 0) payout.Children.Add(Field("Gold", nameof(Quest.Gold)));
        else payout.Children.Add(Hint("The server awards XP and items. Use Rewards for item quantities."));
        var mailOverflow = new CheckBox { Content = "Mail item rewards when the bag is full" };
        mailOverflow.SetBinding(CheckBox.IsCheckedProperty, Edit(nameof(Quest.MailOverflowRewards)));
        payout.Children.Add(mailOverflow);
        payout.Children.Add(QuestRules(quest, quest.Rewards, QuestStepKind.Reward,
            "Add item rewards and unlocks."));

        return Tabs(("Details", Page(details)),
            ("Requirements", Page(QuestRules(quest, quest.Conditions, QuestStepKind.Condition,
                "Set level, class, profession, or prerequisite requirements."))),
            ("Objectives", Page(QuestRules(quest, quest.Objectives, QuestStepKind.Objective,
                "Define what the player needs to do."))),
            ("Rewards", Page(payout)));
    }

    private StackPanel QuestRules(Quest quest, IList<ContentRule> rules, QuestStepKind kind, string hint)
    {
        var grid = Table(rules, TextColumn("Type", nameof(ContentRule.Kind), 2, true),
            TextColumn("Target", nameof(ContentRule.Target), 3, true), TextColumn("Amount", nameof(ContentRule.Amount), 1, true));
        grid.IsReadOnly = true;
        var panel = new StackPanel();
        panel.Children.Add(Hint(hint));
        panel.Children.Add(grid);
        var fields = new ContentControl();
        panel.Children.Add(fields);
        grid.SelectionChanged += (_, _) => fields.Content = grid.SelectedItem is ContentRule rule
            ? QuestRuleFields(quest, rule, kind) : null;
        grid.SelectedIndex = 0;
        panel.Children.Add(Buttons(Button("+ Rule", () =>
        {
            QuestFlow.AddRule(quest, kind);
            grid.SelectedItem = rules.Last();
        }), Button("Remove rule", () =>
        {
            if (grid.SelectedItem is ContentRule rule &&
                QuestFlow.Steps(quest).FirstOrDefault(step => step.Rule == rule) is { } step)
                QuestFlow.DeleteRule(quest, step);
        })));
        return panel;
    }
}
