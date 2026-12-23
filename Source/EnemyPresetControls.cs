using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private FrameworkElement EnemyDifficultyPicker(Enemy enemy, Action refreshStats)
    {
        var presets = EnemyPresets.Difficulties;
        var picker = new ComboBox { ItemsSource = presets, DisplayMemberPath = nameof(EnemyDifficultyPreset.Label) };
        AutomationProperties.SetName(picker, "Difficulty template");
        var summary = Hint("");
        var applied = Hint("");
        var apply = Button("Apply template", () =>
        {
            if (picker.SelectedItem is not EnemyDifficultyPreset selected)
                return;
            selected.Apply(enemy);
            applied.Text = $"Applied to draft: {selected.Name}";
            refreshStats();
        });
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is EnemyDifficultyPreset selected)
                summary.Text = selected.Summary;
        };
        var current = enemy.Stats.Scaling?.DifficultyTemplate;
        picker.SelectedItem = presets.FirstOrDefault(preset => preset.Name == current) ?? presets[0];
        applied.Text = current is null ? "" : $"Applied to draft: {current}";

        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(Labeled("Difficulty template", picker));
        panel.Children.Add(summary);
        panel.Children.Add(Hint("Applies encounter multipliers on top of the enemy’s archetype and level curve."));
        panel.Children.Add(Buttons(apply));
        panel.Children.Add(applied);
        return panel;
    }

    private FrameworkElement EnemyAbilityPicker(Enemy enemy, Action<EnemyAbility> selectAbility)
    {
        var presets = EnemyPresets.Abilities(baseline);
        return EnemyPresetPicker("Ability preset", ["Melee", "Ranged", "Magic", "Control", "Defense", "Support", "Boss", "All"],
            EnemyPresets.SuggestedAbilityCategory(enemy), presets, preset => preset.Category,
            preset => preset.Label, preset =>
                $"{(preset.IsNew ? "New ability draft" : "Existing game ability")} · {preset.Ability.Description}",
            preset => selectAbility(EnemyPresets.AddAbility(enemy, preset)));
    }

    private FrameworkElement EnemyMechanicPicker(Enemy enemy, Action<EnemyMechanic> selectRule)
    {
        var abilities = EnemyPresets.Abilities(baseline);
        var category = enemy.Rank.Equals("world_boss", StringComparison.OrdinalIgnoreCase) ||
            enemy.EncounterKey is "hollow_marshal" or "cinderback" or "angel" ? "World Boss" :
            enemy.Rank.Contains("boss", StringComparison.OrdinalIgnoreCase) ? "Event / Dungeon Boss" : "Elite";
        return EnemyPresetPicker("Mechanic preset", ["Elite", "Event / Dungeon Boss", "World Boss", "All"],
            category, EnemyPresets.Mechanics, preset => preset.Category, preset => preset.Label,
            preset => preset.Summary, preset =>
            {
                var existing = enemy.Mechanics.FirstOrDefault(rule =>
                    rule.Name.Equals(preset.Label, StringComparison.OrdinalIgnoreCase));
                if (existing is not null)
                {
                    selectRule(existing);
                    return;
                }

                Enemy? summon = null;
                if (preset.SummonName is { } role)
                {
                    var candidates = working.Enemies.Where(candidate => candidate.Id != enemy.Id && candidate.IsEnabled).ToArray();
                    if (candidates.Length == 0)
                    {
                        MessageBox.Show(this, "Add or load another enabled enemy to use as the summon.", "Summon preset");
                        return;
                    }
                    summon = ChooseRecord($"Choose the {role} to summon", candidates) as Enemy;
                    if (summon is null)
                        return;
                }
                selectRule(EnemyPresets.AddMechanic(enemy, preset, abilities, summon));
            });
    }

    private FrameworkElement EnemyPresetPicker<T>(string label, string[] categories, string defaultCategory,
        IReadOnlyList<T> entries, Func<T, string> categoryFor, Func<T, string> nameFor, Func<T, string> summaryFor,
        Action<T> add) where T : class
    {
        var category = new ComboBox { ItemsSource = categories };
        var preset = new ComboBox { DisplayMemberPath = nameof(EnemyPresetOption<T>.Name) };
        AutomationProperties.SetName(category, $"{label} category");
        AutomationProperties.SetName(preset, label);
        var description = Hint("");
        var button = Button("Add preset", () =>
        {
            if (preset.SelectedItem is EnemyPresetOption<T> selection)
                add(selection.Value);
        });
        preset.SelectionChanged += (_, _) =>
        {
            var selection = preset.SelectedItem as EnemyPresetOption<T>;
            description.Text = selection is null ? "" : summaryFor(selection.Value);
            button.IsEnabled = selection is not null;
        };
        category.SelectionChanged += (_, _) =>
        {
            var selected = category.SelectedItem as string;
            preset.ItemsSource = entries.Where(entry => selected == "All" || categoryFor(entry) == selected)
                .Select(entry => new EnemyPresetOption<T>(nameFor(entry), entry)).ToArray();
            preset.SelectedIndex = 0;
        };
        category.SelectedItem = defaultCategory;

        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
        panel.Children.Add(Labeled("Category", category));
        panel.Children.Add(Labeled(label, preset));
        panel.Children.Add(description);
        panel.Children.Add(Buttons(button));
        return panel;
    }

    private sealed record EnemyPresetOption<T>(string Name, T Value);
}
