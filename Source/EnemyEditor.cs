using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private TabControl EnemyEditor(Enemy enemy)
    {
        var profile = new StackPanel { DataContext = enemy };
        if(WorldReview.CanCreate(baseline) && baseline.Enemies.All(r=>r.Id!=enemy.Id))
            profile.Children.Add(Hint("Choose existing art on Appearance, including unused enemies. Set level and health under Stats. Enable world spawning under Placement to enter the spawn pool. Leave scripted encounters and other creature definitions empty for direct publishing."));
        AddEnemyFields(profile, ("Creature name", nameof(Enemy.Name)), ("Variant key", nameof(Enemy.VariantKey)));
        profile.Children.Add(ValueLookup("Species", nameof(Enemy.SpeciesKey), "enemy.species", working.Enemies.Select(row => row.SpeciesKey), true));
        profile.Children.Add(ValueLookup("Faction", nameof(Enemy.FactionKey), "enemy.faction", working.Enemies.Select(row => row.FactionKey), true));
        profile.Children.Add(Labeled("Rank", ChoiceList(["normal", "standard", "elite", "rare", "rare_elite", "champion", "boss", "world_boss"], nameof(Enemy.Rank))));
        profile.Children.Add(Labeled("Disposition", ChoiceList(["passive", "neutral", "hostile"], nameof(Enemy.DefaultDisposition))));
        profile.Children.Add(Field("Description", nameof(Enemy.Description), multiline: true));
        profile.Children.Add(ValueLookup("Encounter", nameof(Enemy.EncounterKey), "enemy.encounter", ["cinderback", "hollow_marshal", "angel"], true));
        profile.Children.Add(RecordLookup("Creature definition", nameof(Enemy.CreatureDefinitionId), working.Enemies, true));
        profile.Children.Add(ValueLookup("Archetype", nameof(Enemy.EncounterArchetypeId), "enemy.archetype",
            working.Enemies.Select(row => row.EncounterArchetypeId).Concat(["brawler", "defender", "caster", "support", "ranged", "skirmisher", "swarm", "boss"])));
        profile.Children.Add(ValueLookup("Difficulty profile", nameof(Enemy.DifficultyProfileId), "enemy.difficulty",
            working.Enemies.Select(row => row.DifficultyProfileId)));
        profile.Children.Add(ValueLookup("Affix pool", nameof(Enemy.AffixPoolId), "enemy.affix", working.Enemies.Select(row => row.AffixPoolId).Append("none")));
        profile.Children.Add(EnemyFlag("Enabled", nameof(Enemy.IsEnabled)));

        var spawn = new StackPanel { DataContext = enemy };
        spawn.Children.Add(EnemyFlag("Eligible for world spawning", nameof(Enemy.IsWorldSpawnEligible)));
        var ranges = new StackPanel { DataContext = enemy.Movement };
        AddEnemyFields(ranges, ("Spawn weight", nameof(EnemyMovement.SpawnWeight)), ("Respawn (seconds)", nameof(EnemyMovement.RespawnSeconds)),
            ("Detection radius (m)", nameof(EnemyMovement.DetectionRadiusMeters)),
            ("Interaction radius (m)", nameof(EnemyMovement.InteractionRadiusMeters)),
            ("Aggro radius (m)", nameof(EnemyMovement.AggroRadiusMeters)),
            ("Encounter trigger radius (m)", nameof(EnemyMovement.EncounterTriggerRadiusMeters)),
            ("Leash radius (m)", nameof(EnemyMovement.LeashRadiusMeters)),
            ("Pursuit speed (m/s)", nameof(EnemyMovement.PursuitSpeedMetersPerSecond)),
            ("Return speed (m/s)", nameof(EnemyMovement.ReturnSpeedMetersPerSecond)),
            ("Alert time (seconds)", nameof(EnemyMovement.AlertSeconds)));
        spawn.Children.Add(ranges);
        spawn.Children.Add(Label("Placement"));
        spawn.Children.Add(PlacementFields(enemy.Placements, () => enemy.Placements, "Describe where this enemy can appear."));

        var tabs = Tabs(("Profile", Page(profile)), ("Appearance", EnemyAppearanceEditor(enemy)), ("Stats", EnemyStatsPage(enemy)),
            ("Abilities", EnemyAbilitiesEditor(enemy)), ("Placement", Page(spawn)), ("Loot", EnemyLootEditor(enemy)),
            ("Rules", EncounterRulesPage(enemy)));
        foreach (var tab in tabs.Items.OfType<TabItem>())
            tab.Padding = new Thickness(8, 8, 8, 8);
        return tabs;
    }

    private FrameworkElement EnemyAbilitiesEditor(Enemy enemy)
    {
        var abilities = Table(enemy.Abilities, TextColumn("Ability", nameof(EnemyAbility.Name), 3, true),
            TextColumn("Cooldown (ms)", nameof(EnemyAbility.CooldownMilliseconds), 2, true));
        abilities.IsReadOnly = true;
        var details = new StackPanel();
        var panel = new StackPanel();
        panel.Children.Add(EnemyAbilityPicker(enemy, ability => abilities.SelectedItem = ability));
        panel.Children.Add(abilities);
        panel.Children.Add(Buttons(Button("+ Ability", () =>
            abilities.SelectedItem = Add(enemy.Abilities, new EnemyAbility { Id = NewId("enemy_ability"), Name = "New ability" })),
            Button("Remove ability", () =>
            {
                if (abilities.SelectedItem is EnemyAbility ability)
                    enemy.Abilities.Remove(ability);
            })));
        panel.Children.Add(details);
        abilities.SelectionChanged += (_, _) => ShowAbility();
        abilities.SelectedIndex = enemy.Abilities.Count > 0 ? 0 : -1;
        return Page(panel);

        void ShowAbility()
        {
            details.Children.Clear();
            if (abilities.SelectedItem is not EnemyAbility ability)
                return;
            details.DataContext = ability;
            AddEnemyFields(details, ("Name", nameof(EnemyAbility.Name)));
            details.Children.Add(ValueLookup("Game ability", nameof(EnemyAbility.AbilityKey), "enemy.ability",
                working.Enemies.SelectMany(row => row.Abilities).Select(row => row.AbilityKey), true));
            details.Children.Add(Field("Description", nameof(EnemyAbility.Description), multiline: true));
            details.Children.Add(AbilityReadout(enemy, ability));
            details.Children.Add(Labeled("Target rule", ChoiceList(
                ["self", "enemy_single", "enemy_all", "enemy_area", "enemy_line", "ally_single", "ally_all",
                    "ally_lowest_health"], nameof(EnemyAbility.TargetRule))));
            details.Children.Add(Field("Telegraph", nameof(EnemyAbility.Telegraph)));
            AddEnemyFields(details, ("Cast time (ms)", nameof(EnemyAbility.CommitmentMilliseconds)),
                ("Cooldown (ms)", nameof(EnemyAbility.CooldownMilliseconds)), ("Range (m)", nameof(EnemyAbility.RangeMeters)),
                ("AI priority", nameof(EnemyAbility.Priority)));
            details.Children.Add(EnemyFlag("Interruptible", nameof(EnemyAbility.CanBeInterrupted)));
            details.Children.Add(EnemyFlag("Can be dodged", nameof(EnemyAbility.CanBeDodged)));
            details.Children.Add(EnemyFlag("Can critically hit", nameof(EnemyAbility.CanCritical)));
        }
    }

    private FrameworkElement EnemyLootEditor(Enemy enemy)
    {
        if (enemy.WorldBossLoot is { } raidLoot)
            return WorldBossLootEditor(raidLoot);
        if (enemy.EncounterKey is "cinderback" or "hollow_marshal" or "angel")
            return Page(Hint("Pull a fresh Staff Portal snapshot to load this World Boss loot table."));

        var panel = new StackPanel { DataContext = enemy };
        panel.Children.Add(ValueLookup("Reward profile", nameof(Enemy.RewardProfileId), "enemy.reward",
            working.Enemies.Select(row => row.RewardProfileId).Concat(
                ["standard_creature", "humanoid_cloth_heavy", "humanoid_cloth_standard", "humanoid_cloth_robed", "humanoid_cloth_textile_heavy"])));
        if (enemy.CombatRewards is { } rewards)
        {
            panel.Children.Add(Label("Standard victory rewards"));
            panel.Children.Add(Hint($"Level {rewards.ReferenceLevel} reference · {rewards.Experience:N0} XP · {rewards.Gold:N0} gold per eligible player"));
            if (rewards.EssenceItemId is { } essenceId && rewards.EssenceQuantity > 0)
            {
                var name = working.Items.FirstOrDefault(item => item.Id == essenceId)?.Name ?? essenceId;
                panel.Children.Add(Hint($"{name} ×{rewards.EssenceQuantity:N0} · Granted to each eligible player"));
            }
            if (rewards.UsesEncounterLevel)
                panel.Children.Add(Hint("World events use the actual encounter level and can scale gold and drops with the number of enemies."));
            panel.Children.Add(Hint("Reference assumes an equal-level player with full participation and no bonuses. The server calculates the actual payout."));
        }
        else
        {
            panel.Children.Add(Hint("Pull current content to see server-calculated rewards for synced enemies."));
            AddEnemyFields(panel, ("Authored XP", nameof(Enemy.Experience)), ("Authored gold", nameof(Enemy.Gold)));
        }
        panel.Children.Add(Label("Authored item drops"));
        panel.Children.Add(Hint("Group Roll awards the drop to one eligible player. Everyone gives each eligible player a copy. A required quest makes the drop personal to players with that quest active."));
        var distribution = new[]
        {
            new { Id = EnemyLoot.GroupRoll, Name = "Group Roll" },
            new { Id = EnemyLoot.Everyone, Name = "Everyone" }
        };
        var quests = new[] { new { Id = (string?)null, Name = "Any player" } }
            .Concat(working.Quests.Select(quest => new { Id = (string?)quest.Id, quest.Name })).ToArray();
        var table = Table(enemy.Loot,
            PickColumn("Item", nameof(EnemyLoot.ItemId), working.Items, nameof(Item.Id), nameof(Item.Name), 4),
            DecimalColumn("Chance (%)", nameof(EnemyLoot.ChancePercent), 2),
            TextColumn("Min.", nameof(EnemyLoot.MinimumQuantity), 1), TextColumn("Max.", nameof(EnemyLoot.MaximumQuantity), 1),
            PickColumn("Distribution", nameof(EnemyLoot.Distribution), distribution, "Id", "Name", 3),
            PickColumn("Required quest", nameof(EnemyLoot.RequiredQuestId), quests, "Id", "Name", 4));
        panel.Children.Add(table);
        panel.Children.Add(Buttons(Button("+ Drop", () =>
        {
            if (ChooseRecord("Choose a loot item", working.Items) is Item item)
                table.SelectedItem = Add(enemy.Loot, new EnemyLoot { ItemId = item.Id });
        }), Button("Open item", () =>
        {
            if (CommitEdits() && table.SelectedItem is EnemyLoot drop && working.Items.Any(item => item.Id == drop.ItemId))
                JumpTo(ItemSection, drop.ItemId);
        }), Button("Open required quest", () =>
        {
            if (CommitEdits() && table.SelectedItem is EnemyLoot { RequiredQuestId: { Length: > 0 } id } &&
                working.Quests.FirstOrDefault(row => row.Id == id) is { } quest)
                OpenSourceRecord(quest);
        }), Button("Remove drop", () =>
        {
            if (table.SelectedItem is EnemyLoot drop)
                enemy.Loot.Remove(drop);
        })));
        return Page(panel);
    }

    private TabControl EnemyMechanicsEditor(Enemy enemy)
    {
        var rules = Table(enemy.Mechanics, TextColumn("Rule", nameof(EnemyMechanic.Name), 3, true),
            TextColumn("Trigger", nameof(EnemyMechanic.Trigger), 2, true));
        rules.IsReadOnly = true;
        var details = new StackPanel();
        var panel = new StackPanel();
        panel.Children.Add(EnemyMechanicPicker(enemy, rule => rules.SelectedItem = rule));
        panel.Children.Add(Hint("Presets add editable draft rules for server review."));
        panel.Children.Add(Hint("Arrange rules in the order you want them evaluated."));
        panel.Children.Add(rules);
        panel.Children.Add(Buttons(Button("+ Mechanic", () =>
            rules.SelectedItem = Add(enemy.Mechanics, new EnemyMechanic { Id = NewId("mechanic"), Name = "New mechanic" })),
            Button("Move up", () => MoveRule(-1)), Button("Move down", () => MoveRule(1)),
            Button("Remove rule", () =>
            {
                if (rules.SelectedItem is EnemyMechanic rule)
                    enemy.Mechanics.Remove(rule);
            })));
        rules.SelectionChanged += (_, _) => ShowRule();
        rules.SelectedIndex = enemy.Mechanics.Count > 0 ? 0 : -1;

        var phases = Table(enemy.Phases, TextColumn("Phase", nameof(EnemyPhase.Name), 2, true),
            TextColumn("Starts at health (%)", nameof(EnemyPhase.StartsAtHealthPercent), 1, true));
        phases.IsReadOnly = true;
        var phaseFields = new StackPanel();
        var phasePanel = new StackPanel();
        phasePanel.Children.Add(phases);
        phasePanel.Children.Add(Buttons(Button("+ Phase", () =>
            phases.SelectedItem = Add(enemy.Phases, new EnemyPhase { Id = NewId("phase"), Name = "New phase" })),
            Button("Remove phase", () =>
            {
                if (phases.SelectedItem is EnemyPhase phase)
                    enemy.Phases.Remove(phase);
            })));
        phasePanel.Children.Add(phaseFields);
        phases.SelectionChanged += (_, _) =>
        {
            phaseFields.Children.Clear();
            if (phases.SelectedItem is not EnemyPhase phase)
                return;
            phaseFields.DataContext = phase;
            AddEnemyFields(phaseFields, ("Name", nameof(EnemyPhase.Name)), ("Starts at health (%)", nameof(EnemyPhase.StartsAtHealthPercent)));
            phaseFields.Children.Add(Field("Phase notes", nameof(EnemyPhase.Notes), multiline: true));
        };
        phases.SelectedIndex = enemy.Phases.Count > 0 ? 0 : -1;
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());
        layout.Children.Add(new Border
        {
            Child = Page(panel), Background = WebsiteTheme.Card,
            BorderThickness = new Thickness(0, 0, 1, 0), BorderBrush = WebsiteTheme.Gold
        });
        var rulePage = Page(details);
        Grid.SetColumn(rulePage, 1);
        layout.Children.Add(rulePage);
        var tabs = Tabs(("Mechanics", layout), ("Phases", Page(phasePanel)), ("Server rules", PublishedEnemyMechanics(enemy)));
        return tabs;

        void MoveRule(int offset)
        {
            var index = rules.SelectedIndex;
            var target = index + offset;
            if (index < 0 || target < 0 || target >= enemy.Mechanics.Count)
                return;
            var rule = enemy.Mechanics[index];
            enemy.Mechanics.Move(index, target);
            rules.SelectedItem = rule;
        }

        void ShowRule()
        {
            details.Children.Clear();
            if (rules.SelectedItem is not EnemyMechanic rule)
                return;

            details.DataContext = rule;
            details.Children.Add(Field("Rule name", nameof(EnemyMechanic.Name)));
            details.Children.Add(Label("When"));
            details.Children.Add(Labeled("Trigger", ChoiceList(
                ["Encounter start", "Health at or below (%)", "Elapsed time (seconds)", "Phase start", "Ability complete"],
                nameof(EnemyMechanic.Trigger))));
            details.Children.Add(Field("Trigger value", nameof(EnemyMechanic.Threshold)));
            details.Children.Add(Labeled("Phase", Picker(enemy.Phases, nameof(EnemyPhase.Id), nameof(EnemyPhase.Name), nameof(EnemyMechanic.PhaseId))));
            details.Children.Add(EnemyFlag("Run once per encounter", nameof(EnemyMechanic.Once)));
            details.Children.Add(Label("If"));
            details.Children.Add(Rows(rule.Conditions, () => new EnemyCondition(), "Condition",
                TextColumn("Field", nameof(EnemyCondition.Field), 2), TextColumn("Comparison", nameof(EnemyCondition.Comparison), 2),
                TextColumn("Value", nameof(EnemyCondition.Value), 2)));
            details.Children.Add(Label("Do"));
            var actions = Table(rule.Actions, TextColumn("Action", nameof(EnemyAction.Kind), 2, true),
                TextColumn("Target key", nameof(EnemyAction.TargetKey), 2, true));
            actions.IsReadOnly = true;
            var actionFields = new StackPanel();
            details.Children.Add(actions);
            details.Children.Add(Buttons(Button("+ Action", () =>
                actions.SelectedItem = Add(rule.Actions, new EnemyAction())), Button("Remove action", () =>
                {
                    if (actions.SelectedItem is EnemyAction action)
                        rule.Actions.Remove(action);
                })));
            details.Children.Add(actionFields);
            actions.SelectionChanged += (_, _) =>
            {
                actionFields.Children.Clear();
                if (actions.SelectedItem is not EnemyAction action)
                    return;
                actionFields.DataContext = action;
                var actionType = ChoiceList(["Cast ability", "Summon enemy", "Apply effect", "Enter phase", "Enrage", "Announce"],
                    nameof(EnemyAction.Kind));
                actionFields.Children.Add(Labeled("Action type", actionType));
                var target = new ContentControl();
                actionFields.Children.Add(target);
                AddEnemyFields(actionFields, ("Amount", nameof(EnemyAction.Amount)), ("Duration (ms)", nameof(EnemyAction.DurationMilliseconds)));
                actionType.AddHandler(System.Windows.Data.Binding.SourceUpdatedEvent,
                    new EventHandler<System.Windows.Data.DataTransferEventArgs>((_, _) => SetTarget()));
                SetTarget();

                void SetTarget() => target.Content = action.Kind switch
                {
                    "Cast ability" => RecordLookup("Ability", nameof(EnemyAction.AbilityId), enemy.Abilities),
                    "Enter phase" => RecordLookup("Phase", nameof(EnemyAction.PhaseId), enemy.Phases),
                    "Summon enemy" => RecordLookup("Enemy", nameof(EnemyAction.TargetKey), working.Enemies),
                    "Apply effect" => ValueLookup("Effect", nameof(EnemyAction.TargetKey), "combat.effect",
                        working.Enemies.SelectMany(row => row.Mechanics).SelectMany(mechanic => mechanic.Actions)
                            .Where(entry => entry.Kind == "Apply effect").Select(entry => entry.TargetKey)),
                    "Announce" => Field("Announcement", nameof(EnemyAction.TargetKey)),
                    _ => null
                };
            };
            actions.SelectedIndex = rule.Actions.Count > 0 ? 0 : -1;
        }
    }

    private FrameworkElement Rows<T>(IList<T> records, Func<T> create, string label, params DataGridColumn[] columns) where T : class
    {
        var grid = Table((System.Collections.IEnumerable)records, columns);
        var panel = new StackPanel();
        panel.Children.Add(grid);
        panel.Children.Add(Buttons(Button("+ " + label, () => grid.SelectedItem = Add(records, create())),
            Button("Remove", () =>
            {
                if (grid.SelectedItem is T record){
                    if(record is ContentRecord c && Audit().Record(c) is {} row && row.UsedBy.Any(x=>x.Label!="Enemy ability") &&
                        MessageBox.Show(EditorDialogOwner,"Referenced by "+string.Join(", ",row.UsedBy.Select(x=>x.Text))+". Remove anyway?",
                            "Check references",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    records.Remove(record);
                }
            })));
        return panel;
    }

    private void AddEnemyFields(Panel panel, params (string Label, string Property)[] fields)
    {
        foreach (var (label, property) in fields)
            panel.Children.Add(EnemyField(panel, label, property));
    }

    private StackPanel EnemyField(Panel panel, string label, string property)
    {
        var type = panel.DataContext?.GetType().GetProperty(property)?.PropertyType;
        return Field(label, property, decimals: type == typeof(decimal) || type == typeof(decimal?));
    }

    private static CheckBox EnemyFlag(string label, string property)
    {
        var flag = new CheckBox { Content = label, Margin = new Thickness(0, 8, 0, 0) };
        flag.SetBinding(ToggleButton.IsCheckedProperty, Edit(property));
        return flag;
    }
}
