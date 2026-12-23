using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private FrameworkElement EnemyStatsPage(Enemy enemy)
    {
        var panel = new StackPanel();
        var details = new ContentControl { Content = EnemyStatsDetails(enemy) };
        panel.Children.Add(EnemyDifficultyPicker(enemy, () => details.Content = EnemyStatsDetails(enemy)));
        panel.Children.Add(details);
        return Page(panel);
    }

    private FrameworkElement EnemyStatsDetails(Enemy enemy)
    {
        var stats = enemy.Stats;
        var panel = new StackPanel { DataContext = stats };
        var advanced = new StackPanel { DataContext = stats };
        if (stats.Scaling is { } scaling && working.EnemyBaseStatsByLevel is { Count: > 0 } curve)
        {
            panel.Children.Add(EnemyScalingPreview(enemy, scaling, curve, advanced));
        }
        else if (stats.Scaling is not null || working.Source == "IRLMMO GameServer")
        {
            panel.Children.Add(Hint("Pull a server snapshot to edit primary attributes and preview their level curve."));
        }
        if (stats.Scaling is { } draftScaling)
            advanced.Children.Add(AdvancedScalingFields(draftScaling));

        advanced.Children.Add(Label("Creature definition"));
        AddStatFields(advanced,
            ("Authored level", nameof(EnemyStats.Level),
                "The creature's listed level and the starting point for the preview. Encounter rules can select a different combat level."),
            ("Minimum encounter level", nameof(EnemyStats.MinimumEncounterLevel),
                "The lowest level allowed by this creature's encounter range. The selected combat level drives natural stat growth."),
            ("Maximum encounter level", nameof(EnemyStats.MaximumEncounterLevel),
                "The highest level allowed by this creature's encounter range. The selected combat level drives natural stat growth."),
            (stats.Scaling is null ? "Maximum health" : "Spawn health / fallback", nameof(EnemyStats.MaxHealth),
                "The stored creature health before combat scaling or when a derived result is unavailable. Ordinary combat health comes from level and Stamina. Raid health can come from roster size."));

        advanced.Children.Add(Label("Manual stat proposals"));
        AddStatFields(advanced,
            ("Attack power", nameof(EnemyStats.AttackPower),
                "Proposed physical attack power for the export. The live chart uses the direct override and multipliers above. Strength contributes 1.55 per point and Agility 0.60."),
            ("Spell power", nameof(EnemyStats.SpellPower),
                "Proposed magical attack power for the export. The live chart uses the direct override and multipliers above. Intelligence contributes 2.15 per point on top of the level bonus."),
            ("Armor", nameof(EnemyStats.Armor),
                "Proposed armor for the export. Armor reduces physical damage and scales with level. Defense adds its own mitigation."),
            ("Magic resistance", nameof(EnemyStats.MagicResistance),
                "Proposed resistance for the export. Resistance reduces magical damage and scales with level. Defense adds its own mitigation."),
            ("Attack power multiplier", nameof(EnemyStats.AttackPowerMultiplier),
                "Proposed multiplier for the export. A value of 1 means full physical attack power. Strength and Agility determine the power being multiplied."),
            ("Armor multiplier", nameof(EnemyStats.ArmorMultiplier),
                "Proposed multiplier for the export. A value of 1 preserves the level-based armor. Defense is calculated separately."),
            ("Health per additional player (%)", nameof(EnemyStats.HealthPerAdditionalPlayerPercent),
                "Proposed increase in health per extra player beyond the first. Enter 15 for 15%. The raid preview uses its separate flat health settings."),
            ("Damage per additional player (%)", nameof(EnemyStats.DamagePerAdditionalPlayerPercent),
                "Proposed increase in damage per extra player beyond the first. Enter 15 for 15%. This is separate from Strength, Agility, and Intelligence."));

        advanced.Children.Add(Label("Additional modifiers"));
        advanced.Children.Add(Rows(stats.Modifiers, () => new ContentRule { Kind = "stat" }, "Modifier",
            DescribeModifierColumn(TextColumn("Stat", nameof(ContentRule.Kind), 2), "The stat key that a proposed modifier changes."),
            DescribeModifierColumn(TextColumn("Target", nameof(ContentRule.Target), 2), "A target or qualifier for the proposed modifier, when the rule uses one."),
            DescribeModifierColumn(DecimalColumn("Amount", nameof(ContentRule.Amount), 1), "The proposed magnitude. The selected stat or rule determines its units and whether it adds or multiplies.")));
        panel.Children.Add(new Expander
        {
            Header = "Advanced settings", IsExpanded = stats.Scaling is null || working.EnemyBaseStatsByLevel is not { Count: > 0 },
            Content = advanced, Margin = new Thickness(0, 10, 0, 0)
        });
        return panel;
    }

    private FrameworkElement EnemyScalingPreview(Enemy enemy, EnemyScaling scaling, Dictionary<int, EnemyCombatValues> curve, Panel advanced)
    {
        var levelOne = curve.GetValueOrDefault(1) ?? curve.Values.First();
        var currentScaling = baseline.Enemies.FirstOrDefault(entry => entry.Id == enemy.Id)?.Stats.Scaling ?? new EnemyScaling();
        var currentAttributes = currentScaling.PrimaryAtLevelOne;
        var initialLevel = Math.Clamp(Math.Max(enemy.Stats.Level ?? 1, scaling.MinimumRaidLevel ?? 1), 1, curve.Keys.Max());
        var level = new TextBox { Text = initialLevel.ToString(), MinWidth = 54 };
        var fighters = new TextBox { Text = (scaling.MinimumRaidSize ?? 1).ToString() };
        var panel = new StackPanel();
        panel.Children.Add(Label("Level 1 attributes"));

        var attributes = new (string Name, string Property, decimal Base, decimal Current)[]
        {
            ("Strength", nameof(EnemyPrimaryOverrides.Strength), levelOne.Strength, currentAttributes.Strength ?? levelOne.Strength),
            ("Agility", nameof(EnemyPrimaryOverrides.Agility), levelOne.Agility, currentAttributes.Agility ?? levelOne.Agility),
            ("Stamina", nameof(EnemyPrimaryOverrides.Stamina), levelOne.Stamina, currentAttributes.Stamina ?? levelOne.Stamina),
            ("Intelligence", nameof(EnemyPrimaryOverrides.Intelligence), levelOne.Intelligence, currentAttributes.Intelligence ?? levelOne.Intelligence),
            ("Spirit", nameof(EnemyPrimaryOverrides.Spirit), levelOne.Spirit, currentAttributes.Spirit ?? levelOne.Spirit),
            ("Defense", nameof(EnemyPrimaryOverrides.Defense), levelOne.Defense, currentAttributes.Defense ?? levelOne.Defense)
        };
        var primary = StatsTable(attributes.Length + 1);
        primary.DataContext = scaling.PrimaryAtLevelOne;
        AddStatText(primary, "Attribute", 0, 0);
        AddStatText(primary, "Current", 0, 1);
        AddStatText(primary, "Draft", 0, 2);
        for (var index = 0; index < attributes.Length; index++)
        {
            var item = attributes[index];
            var row = index + 1;
            AddStatText(primary, item.Name, row, 0);
            AddStatText(primary, item.Current.ToString("0.##"), row, 1);
            var input = new TextBox { Margin = new Thickness(4, 1, 0, 1), Padding = new Thickness(6, 2, 6, 2) };
            System.Windows.Automation.AutomationProperties.SetName(input, $"Draft {item.Name}");
            var binding = DecimalBinding(item.Property);
            binding.ConverterParameter = item.Base;
            input.SetBinding(TextBox.TextProperty, binding);
            Grid.SetRow(input, row);
            Grid.SetColumn(input, 2);
            primary.Children.Add(input);
        }
        panel.Children.Add(primary);

        var growth = new Slider
        {
            DataContext = scaling, Minimum = 1, Maximum = Math.Max(3d, (double)scaling.LateGameGrowth),
            TickFrequency = 0.05, IsSnapToTickEnabled = true, Margin = new Thickness(0, 1, 0, 5),
            ToolTip = "Multiplies natural attribute gains by this amount at level 50. Level 1 stays the same."
        };
        System.Windows.Automation.AutomationProperties.SetName(growth, "Late-game growth");
        growth.SetBinding(RangeBase.ValueProperty, Edit(nameof(EnemyScaling.LateGameGrowth)));
        var amount = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var sliderRow = new DockPanel();
        DockPanel.SetDock(amount, Dock.Right);
        sliderRow.Children.Add(amount);
        sliderRow.Children.Add(growth);
        panel.Children.Add(Labeled("Late-game growth", sliderRow));

        var metrics = new (string Name, Func<EnemyCombatValues, int, decimal> Read, string Format)[]
        {
            ("Health", (row, _) => row.MaxHealth, "N2"),
            ("Attack power", (row, _) => row.AttackPower, "N2"),
            ("Spell power", (row, _) => row.SpellPower, "N2"),
            ("Healing power", (row, _) => row.HealingPower, "N2"),
            ("Guard strength", (row, _) => row.GuardStrength, "N2"),
            ("Physical mitigation", (row, at) => row.Mitigation(at, magical: false), "P1"),
            ("Magic mitigation", (row, at) => row.Mitigation(at, magical: true), "P1"),
            ("Armor", (row, _) => row.Armor, "N2"),
            ("Magic resistance", (row, _) => row.MagicResistance, "N2")
        };
        var metric = new ComboBox { ItemsSource = metrics.Select(item => item.Name).ToArray(), SelectedIndex = 1 };
        var plotControls = new DockPanel();
        var levelControl = Labeled("Level", level);
        levelControl.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(levelControl, Dock.Right);
        plotControls.Children.Add(levelControl);
        plotControls.Children.Add(Labeled("Level 1–50 chart", metric));
        panel.Children.Add(plotControls);
        if (scaling.MinimumRaidSize.HasValue)
            panel.Children.Add(Labeled("Raid roster for preview", fighters));
        var chart = new EnemyCurveChart { Height = 148, Margin = new Thickness(0, 5, 0, 0), ToolTip = "Click to preview that level" };
        panel.Children.Add(chart);
        var legend = new TextBlock { FontSize = 11, Margin = new Thickness(0, 2, 0, 0) };
        legend.Inlines.Add(new Run("● Current") { Foreground = Brushes.SlateGray });
        legend.Inlines.Add(new Run("   ● Draft") { Foreground = Brushes.Teal });
        panel.Children.Add(legend);

        var previewError = Hint("");
        panel.Children.Add(previewError);
        var previewTitle = Label("");
        panel.Children.Add(previewTitle);
        var preview = StatsTable(metrics.Length + 1);
        AddStatText(preview, "Stat", 0, 0);
        AddStatText(preview, "Current", 0, 1);
        AddStatText(preview, "Draft", 0, 2);
        var currentCells = new TextBlock[metrics.Length];
        var draftCells = new TextBlock[metrics.Length];
        for (var index = 0; index < metrics.Length; index++)
        {
            var row = index + 1;
            AddStatText(preview, metrics[index].Name, row, 0);
            currentCells[index] = AddStatText(preview, "", row, 1);
            draftCells[index] = AddStatText(preview, "", row, 2);
        }
        panel.Children.Add(preview);

        var refreshBinding = new EventHandler<DataTransferEventArgs>((_, _) => Refresh());
        panel.AddHandler(Binding.SourceUpdatedEvent, refreshBinding);
        advanced.AddHandler(Binding.SourceUpdatedEvent, refreshBinding);
        level.TextChanged += (_, _) => Refresh();
        fighters.TextChanged += (_, _) => Refresh();
        metric.SelectionChanged += (_, _) => Refresh();
        chart.LevelSelected += chosen => level.Text = chosen.ToString();
        Refresh();
        return panel;

        void Refresh()
        {
            amount.Text = $"{scaling.LateGameGrowth:0.00}×";
            if (!int.TryParse(level.Text, out var at) || !curve.TryGetValue(at, out var basis))
            {
                ShowError($"Enter an effective level from 1 to {curve.Keys.Max()}.");
                return;
            }
            if (!int.TryParse(fighters.Text, out var roster) || roster < (scaling.MinimumRaidSize ?? 1))
            {
                ShowError($"Enter a raid roster of at least {scaling.MinimumRaidSize}.");
                return;
            }
            if (!scaling.PrimaryAtLevelOne.IsValid || scaling.LateGameGrowth < 1m ||
                !scaling.BaseAtLevelOne.IsValid || !scaling.Archetype.IsValid || !scaling.Encounter.IsValid ||
                (scaling.MinimumRaidSize.HasValue && (scaling.RaidBaseHealth is null or < 0 || scaling.RaidHealthPerFighter is null or < 0)))
            {
                ShowError("Enter valid non-negative stat values.");
                return;
            }

            try
            {
                var current = currentScaling.PreviewAt(at, basis, levelOne, roster);
                var draft = scaling.PreviewAt(at, basis, levelOne, roster);
                var plot = metrics[Math.Max(0, metric.SelectedIndex)];
                var samples = Enumerable.Range(1, EnemyScaling.GrowthAnchorLevel).Where(curve.ContainsKey).Select(index =>
                {
                    var row = curve[index];
                    return (index, plot.Read(currentScaling.PreviewAt(index, row, levelOne, roster), index),
                        plot.Read(scaling.PreviewAt(index, row, levelOne, roster), index));
                }).ToArray();
                chart.Show(samples, at, plot.Format == "P1");
                previewTitle.Text = $"Combat stats at level {at}";
                for (var index = 0; index < metrics.Length; index++)
                {
                    var stat = metrics[index];
                    currentCells[index].Text = stat.Read(current, at).ToString(stat.Format);
                    draftCells[index].Text = stat.Read(draft, at).ToString(stat.Format);
                }
                previewError.Visibility = Visibility.Collapsed;
                previewTitle.Visibility = preview.Visibility = Visibility.Visible;
            }
            catch (OverflowException)
            {
                ShowError("The scaled result is too large to display.");
            }
        }

        void ShowError(string message)
        {
            chart.Show([], 0);
            previewError.Text = message;
            previewError.Visibility = Visibility.Visible;
            previewTitle.Visibility = preview.Visibility = Visibility.Collapsed;
        }
    }

    private FrameworkElement AdvancedScalingFields(EnemyScaling scaling)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var direct = new StackPanel { DataContext = scaling.BaseAtLevelOne };
        direct.Children.Add(Label("Direct level 1 overrides"));
        if (scaling.MinimumRaidSize is null)
            AddStatFields(direct, ("Health", nameof(EnemyBaseOverrides.Health),
                "Override the level 1 health baseline before multipliers. Leave blank to use the server baseline. Stamina edits still add 10 health per point, and natural level growth still applies."));
        AddStatFields(direct,
            ("Attack power", nameof(EnemyBaseOverrides.AttackPower),
                "Override the level 1 physical power baseline. Strength and Agility still add physical power at 1.55 and 0.60 per point. Leave blank to inherit."),
            ("Spell power", nameof(EnemyBaseOverrides.SpellPower),
                "Override the level 1 magical power baseline. Intelligence still adds 2.15 spell power per point, and the level bonus still applies. Leave blank to inherit."),
            ("Armor", nameof(EnemyBaseOverrides.Armor),
                "Override the level 1 armor baseline. Armor grows with level and reduces physical damage. Edits to Defense affect mitigation separately. Leave blank to inherit."),
            ("Magic resistance", nameof(EnemyBaseOverrides.MagicResistance),
                "Override the level 1 resistance baseline. Resistance grows with level and reduces magical damage. Edits to Defense affect mitigation separately. Leave blank to inherit."),
            ("Healing power", nameof(EnemyBaseOverrides.Healing),
                "Override the level 1 healing baseline. Spirit still adds 1.35 healing power per point and Intelligence adds 0.45. Leave blank to inherit."));
        panel.Children.Add(direct);

        AddMultipliers(scaling.MinimumRaidSize.HasValue ? $"Boss base multipliers · {scaling.EncounterSource}" : $"Archetype multipliers · {scaling.ArchetypeId}", scaling.Archetype);
        if ((scaling.DifficultyTemplate ?? scaling.EncounterSource) is { } encounterSource)
            AddMultipliers($"Encounter multipliers · {encounterSource}", scaling.Encounter);

        if (scaling.MinimumRaidSize.HasValue)
        {
            var raid = new StackPanel { DataContext = scaling };
            raid.Children.Add(Label("Raid health"));
            AddStatFields(raid,
                ("Base health", nameof(EnemyScaling.RaidBaseHealth),
                    "Fixed raid health before adding the contribution from each fighter. This roster-based health calculation is independent of Stamina and level."),
                ("Health per fighter", nameof(EnemyScaling.RaidHealthPerFighter),
                    "Flat health added for each fighter in the raid roster. The preview multiplies this by the full roster size, then adds Base health."));
            panel.Children.Add(raid);
        }
        return panel;

        void AddMultipliers(string label, EnemyMultipliers multipliers)
        {
            var fields = new StackPanel { DataContext = multipliers };
            fields.Children.Add(Label(label));
            if (scaling.MinimumRaidSize is null)
                AddStatFields(fields, ("Health ×", nameof(EnemyMultipliers.Health),
                    "Scales ordinary combat health after level and Stamina. A value of 1 preserves the underlying health. Archetype and encounter multipliers multiply together."));
            AddStatFields(fields,
                ("Attack power ×", nameof(EnemyMultipliers.AttackPower),
                    "Scales physical attack power after Strength and Agility. A value of 1 preserves the underlying power. Archetype and encounter multipliers multiply together."),
                ("Spell power ×", nameof(EnemyMultipliers.SpellPower),
                    "Scales spell power after Intelligence and the level bonus. A value of 1 preserves the underlying power. Archetype and encounter multipliers multiply together."),
                ("Armor ×", nameof(EnemyMultipliers.Armor),
                    "Scales level-based armor. A value of 1 preserves the underlying armor. Defense still contributes separately to physical and magical mitigation."),
                ("Magic resistance x", nameof(EnemyMultipliers.MagicResistance),
                    "Scales level-based resistance. Defense also contributes to magical mitigation."),
                ("Healing ×", nameof(EnemyMultipliers.Healing),
                    "Scales healing power after Spirit, Intelligence, and the level bonus. A value of 1 preserves the underlying healing power."));
            panel.Children.Add(fields);
        }
    }

    private void AddStatFields(Panel panel, params (string Label, string Property, string Help)[] fields)
    {
        foreach (var (label, property, help) in fields)
        {
            var field = EnemyField(panel, label, property);
            field.ToolTip = StatToolTipText(help);
            foreach (FrameworkElement child in field.Children)
            {
                child.ToolTip = StatToolTipText(help);
                System.Windows.Automation.AutomationProperties.SetHelpText(child, help);
            }
            panel.Children.Add(field);
        }
    }

    private static DataGridTextColumn DescribeModifierColumn(DataGridTextColumn column, string help)
    {
        column.Header = new TextBlock { Text = (string)column.Header, ToolTip = StatToolTipText(help) };
        var style = new Style(typeof(DataGridCell), column.CellStyle);
        style.Setters.Add(new Setter(ToolTipService.ToolTipProperty, help));
        column.CellStyle = style;
        return column;
    }

    private static TextBlock StatToolTipText(string help) =>
        new() { Text = help, MaxWidth = 340, TextWrapping = TextWrapping.Wrap };

    private static Grid StatsTable(int rows)
    {
        var table = new Grid();
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition());
        table.ColumnDefinitions.Add(new ColumnDefinition());
        for (var row = 0; row < rows; row++)
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        return table;
    }

    private static TextBlock AddStatText(Grid table, string text, int row, int column)
    {
        var cell = new TextBlock
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 2, 4, 2),
            TextAlignment = column == 0 ? TextAlignment.Left : TextAlignment.Right,
            FontWeight = row == 0 ? FontWeights.SemiBold : FontWeights.Normal
        };
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        table.Children.Add(cell);
        return cell;
    }
}
