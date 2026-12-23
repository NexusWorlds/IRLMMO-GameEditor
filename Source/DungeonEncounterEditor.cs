using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void ShowEncounters()
        {
            if (map is null)
                return;
            if (pickedEnemies.Count == 0)
                activeEncounterId = selectedObject?.EncounterId ?? activeEncounterId;
            Mode(Tool.Select);
            inspectorTab = 3;
            RenderInspector();
        }

        private void UpdateEncounterHighlights()
        {
            var encounterId = inspectorTab == 3 ? activeEncounterId : selectedObject?.EncounterId;
            canvas.HighlightedEnemies = MapEnemies().Where(enemy => pickedEnemies.Count > 0
                ? pickedEnemies.Contains(enemy.Id) : encounterId is not null && enemy.EncounterId == encounterId)
                .Select(enemy => enemy.Id).ToHashSet(StringComparer.Ordinal);
            canvas.InvalidateVisual();
        }

        private IEnumerable<DungeonObject> MapEnemies() => map?.Objects.Where(obj => obj.Kind == DungeonObjectKind.Enemy) ?? [];

        private StackPanel EncounterSettings(DungeonDefinition dungeon)
        {
            var panel = new StackPanel();
            panel.Children.Add(owner.Hint("Ctrl+click enemies on the map, then choose + Encounter. You can also pick members by name."));
            var current = dungeon.Encounters.FirstOrDefault(entry => entry.Id == activeEncounterId);
            panel.Children.Add(EncounterControl("Encounter", dungeon, current?.Id ?? "", id =>
            {
                activeEncounterId = id.Length > 0 ? id : null;
                pickedEnemies.Clear();
                RenderInspector();
            }, recordChange: false));
            panel.Children.Add(owner.Button("+ Encounter", () => EditEncounter(dungeon, null)));
            if (current is null)
                return panel;

            panel.Children.Add(owner.Hint(current.Start == DungeonEncounterStart.RuleOnly
                ? "Starts when a dungeon rule starts this encounter."
                : "Pulling any hostile member starts the fight."));
            if (dungeon.Kind == MapKind.AdventureZone)
                panel.Children.Add(RespawnSettings(current));
            foreach (var member in dungeon.Objects.Where(obj => obj.EncounterId == current.Id))
                panel.Children.Add(owner.Hint($"{member.Name} · {(dungeon.Zone==null?"Level "+member.Level:"Scaled")} · {member.Difficulty} · {member.Cell}"));
            panel.Children.Add(Buttons(owner.Button("Edit encounter", () => EditEncounter(dungeon, current)),
                owner.Button("Remove encounter", () => RemoveEncounter(dungeon, current))));
            return panel;
        }

        private void EditEncounter(DungeonDefinition dungeon, DungeonEncounter? encounter)
        {
            var name = new TextBox { Text = encounter?.Name ?? $"Encounter {dungeon.Encounters.Count + 1}" };
            var start = Options("Start encounter", new[]
            {
                new Choice(DungeonEncounterStart.AggroOrEngage, "Aggro or manually engage"),
                new Choice(DungeonEncounterStart.RuleOnly, "Dungeon rule only")
            }, encounter?.Start ?? DungeonEncounterStart.AggroOrEngage);
            var enemies = new ListBox { SelectionMode = SelectionMode.Multiple, MinHeight = 100, MaxHeight = 290 };
            foreach (var enemy in MapEnemies())
            {
                var item = new ListBoxItem { Tag = enemy,
                    Content = $"{enemy.Name} · {(dungeon.Zone==null?"Level "+enemy.Level:"Scaled")} · {enemy.Difficulty} · {enemy.Cell}" };
                var otherEncounter = enemy.EncounterId is { } id && id != encounter?.Id;
                if (otherEncounter)
                    item.Content += $" ({dungeon.Encounters.FirstOrDefault(entry => entry.Id == enemy.EncounterId)?.Name ?? "Other encounter"})";
                enemies.Items.Add(item);
                item.IsSelected = encounter is null
                    ? pickedEnemies.Contains(enemy.Id) || (pickedEnemies.Count == 0 && selectedObject == enemy)
                    : enemy.EncounterId == encounter.Id;
            }
            var fields = new StackPanel();
            fields.Children.Add(owner.Labeled("Encounter name", name));
            fields.Children.Add(owner.Labeled("Starts on", start));
            fields.Children.Add(owner.Labeled("Enemy placements", enemies));
            fields.Children.Add(owner.Hint("Selecting an enemy from another encounter moves it here."));
            if (!Prompt(encounter is null ? "New encounter" : "Edit encounter", fields,
                    () => !string.IsNullOrWhiteSpace(name.Text) && enemies.SelectedItems.Count > 0, "Save encounter"))
                return;

            var members = enemies.SelectedItems.Cast<ListBoxItem>().Select(item => (DungeonObject)item.Tag).ToHashSet();
            if (encounter is null)
            {
                encounter = new DungeonEncounter { Id = Id() };
                dungeon.Encounters.Add(encounter);
            }
            encounter.Name = name.Text.Trim();
            encounter.Start = (DungeonEncounterStart)start.SelectedValue;
            foreach (var enemy in MapEnemies())
                if (members.Contains(enemy))
                    enemy.EncounterId = encounter.Id;
                else if (enemy.EncounterId == encounter.Id)
                    enemy.EncounterId = null;

            activeEncounterId = encounter.Id;
            pickedEnemies.Clear();
            Changed();
            RenderInspector();
        }

        private void RemoveEncounter(DungeonDefinition dungeon, DungeonEncounter encounter)
        {
            if (MessageBox.Show(owner, $"Remove {encounter.Name} and its linked rules? Its enemies stay on the map.",
                    "Remove encounter", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            dungeon.Encounters.Remove(encounter);
            dungeon.Rules.RemoveAll(rule => (rule.Trigger == DungeonTrigger.EncounterDefeated && rule.SourceId == encounter.Id) ||
                (rule.Action == DungeonAction.StartEncounter && rule.TargetId == encounter.Id));
            foreach (var enemy in MapEnemies().Where(enemy => enemy.EncounterId == encounter.Id))
                enemy.EncounterId = null;
            activeEncounterId = null;
            Changed();
            RenderInspector();
        }

        private FrameworkElement EncounterControl(string label, DungeonDefinition dungeon, string id, Action<string> select,
            bool recordChange = true)
        {
            var choices = new List<Choice> { new("", "None") };
            choices.AddRange(dungeon.Encounters.Select(entry => new Choice(entry.Id, entry.Name)));
            var picker = Options(label, choices, id);
            AutomationProperties.SetName(picker, label);
            picker.SelectionChanged += (_, _) =>
            {
                if (picker.SelectedValue is not string value)
                    return;
                select(value);
                if (recordChange)
                    Changed();
            };
            return owner.Labeled(label, picker);
        }

        private StackPanel RespawnSettings(object subject)
        {
            var group = subject as DungeonEncounter;
            var settings = Editable(subject);
            Fields(settings, (group == null ? "Respawn (seconds)" : "Encounter respawn (seconds)", nameof(DungeonObject.RespawnDelay), false));
            settings.Children.Add(owner.Hint((group == null ? "" : $"All members of {group.Name} return together. ") +
                "300 = 5 minutes. Set 0 to keep defeated until this instance closes. Maximum 86400."));
            return settings;
        }

        private void AddEnemyCombatSettings(StackPanel properties, DungeonDefinition dungeon, DungeonObject enemy)
        {
            if(dungeon.Zone==null)Fields(properties, ("Fixed enemy level", nameof(enemy.Level), false));
            var difficulty = new ComboBox { ItemsSource = DungeonEnemyDifficulty.Profiles.Select(profile => profile.Difficulty) };
            AutomationProperties.SetName(difficulty, "Difficulty");
            difficulty.SetBinding(ComboBox.SelectedItemProperty, Edit(nameof(enemy.Difficulty)));
            properties.Children.Add(owner.Labeled("Difficulty", difficulty));
            var templates = new ComboBox
            {
                ItemsSource = EnemyPresets.Difficulties.Where(preset => !preset.RaidBase.HasValue).ToArray(),
                DisplayMemberPath = nameof(EnemyDifficultyPreset.Label)
            };
            AutomationProperties.SetName(templates, "Dungeon enemy stat template");
            properties.Children.Add(owner.Labeled("Stat template", templates));
            var applyTemplate = owner.Button("Apply to placement", () =>
            {
                if (templates.SelectedItem is not EnemyDifficultyPreset preset)
                    return;
                DungeonEnemyDifficulty.ApplyTemplate(enemy, preset);
                Changed();
                RenderInspector();
            });
            applyTemplate.IsEnabled = false;
            templates.SelectionChanged += (_, _) => applyTemplate.IsEnabled = templates.SelectedItem is EnemyDifficultyPreset;
            properties.Children.Add(applyTemplate);
            var summary = owner.Hint("");
            var preview=new Slider{Minimum=1,Maximum=50,Value=25,TickFrequency=1,IsSnapToTickEnabled=true};
            var label=owner.Label("");
            if(dungeon.Zone!=null){
                properties.Children.Add(label);properties.Children.Add(preview);
                preview.ValueChanged+=(_,_)=>Refresh();
            }
            properties.Children.Add(summary);
            properties.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => Refresh()));
            Refresh();
            properties.Children.Add(EncounterControl("Fight together in", dungeon, enemy.EncounterId ?? "", id =>
            {
                enemy.EncounterId = id.Length > 0 ? id : null;
                UpdateEncounterHighlights();
                if (dungeon.Kind == MapKind.AdventureZone) RenderInspector();
            }));
            if (dungeon.Kind == MapKind.AdventureZone)
                properties.Children.Add(RespawnSettings((object?)dungeon.Encounters.FirstOrDefault(e => e.Id == enemy.EncounterId) ?? enemy));

            var advanced = new StackPanel();
            Fields(advanced, ("Health multiplier", nameof(enemy.HealthMultiplier), true),
                ("Attack multiplier", nameof(enemy.AttackMultiplier), true), ("Spell power multiplier", nameof(enemy.SpellPowerMultiplier), true),
                ("Armor multiplier", nameof(enemy.ArmorMultiplier), true), ("Magic resistance multiplier", nameof(enemy.MagicResistanceMultiplier), true),
                ("Defeat rule group", nameof(enemy.Group), false));
            properties.Children.Add(new Expander { Header = "Advanced stat overrides", Content = advanced, Margin = new Thickness(0, 6, 0, 4) });

            void Refresh()
            {
                if (RecordFor(enemy) is not Enemy record)
                {
                    summary.Text = "Choose a linked enemy to preview its combat stats.";
                    return;
                }
                try
                {
                    label.Text="Preview at player level "+(int)preview.Value;
                    var stats = DungeonEnemyDifficulty.Evaluate(enemy, record, owner.working.EnemyBaseStatsByLevel,dungeon.Zone==null?null:(int)preview.Value);
                    var line = $"Health {Format(stats.Health)} · Attack {Format(stats.AttackPower)} · Spell {Format(stats.SpellPower)}";
                    summary.Text = $"{line}\nArmor {Format(stats.Armor)} · Magic resist {Format(stats.MagicResistance)}";
                    if (!stats.UsesLevelCurve)
                        summary.Text += "\nShowing available source stats. A server snapshot with this level is needed for a level-adjusted preview.";
                }
                catch (OverflowException)
                {
                    summary.Text = "The current multipliers make these stats too large to preview.";
                }
            }

            static string Format(decimal? value) => value?.ToString("#,0.##") ?? "—";
        }
    }
}
