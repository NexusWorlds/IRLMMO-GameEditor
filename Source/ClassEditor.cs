using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private TabControl PlayerClassEditor(PlayerClass playerClass)
    {
        var profile = new StackPanel { DataContext = playerClass };
        AddEnemyFields(profile, ("Class name", nameof(PlayerClass.Name)));
        profile.Children.Add(ValueLookup("Role", nameof(PlayerClass.Role), "class.role", working.Classes.Select(row => row.Role)));
        profile.Children.Add(Field("Description", nameof(PlayerClass.Description), multiline: true));
        profile.Children.Add(EnemyFlag("Starting class", nameof(PlayerClass.IsStartingClass)));
        profile.Children.Add(EnemyFlag("Enabled", nameof(PlayerClass.IsEnabled)));
        var abilities = playerClass.Abilities.OrderBy(ability => ability.UnlockLevel).ThenBy(ability => ability.Name).ToArray();
        var panel = new StackPanel();
        var table = Table(abilities, IconColumn(nameof(ClassAbility.IconKey)), TextColumn("Ability", nameof(ClassAbility.Name), 4, true),
            TextColumn("Level", nameof(ClassAbility.UnlockLevel), 1, true),
            TextColumn("Category", nameof(ClassAbility.Category), 2, true),
            TextColumn("Cost", nameof(ClassAbility.ResourceCost), 1, true));
        table.IsReadOnly = true;
        classAbilityTable = table;
        panel.Children.Add(table);
        var details = new ContentControl();
        panel.Children.Add(details);
        table.SelectionChanged += (_, _) =>
            details.Content = table.SelectedItem is ClassAbility ability ? ClassAbilityEditor(ability) : null;
        table.SelectedIndex = 0;
        return Tabs(("Profile", Page(profile)), ("Stats & Calculations", ClassStatsEditor(playerClass)),
            ("Abilities", Page(panel)), ("Talents", TalentTreesEditor(playerClass)), ("Mechanics", ClassMechanicsPage(playerClass)));
    }

    private TabControl ClassAbilityEditor(ClassAbility ability)
    {
        var profile = new StackPanel { DataContext = ability };
        profile.Children.Add(Hint($"{ability.Id} · Definition {ability.DefinitionVersion}"));
        if (!string.IsNullOrWhiteSpace(ability.CatalogSource))
            profile.Children.Add(Hint("Built-in definition. Exported changes point to its server catalogue."));
        AddEnemyFields(profile, ("Ability name", nameof(ClassAbility.Name)));
        profile.Children.Add(ValueLookup("Acquisition", nameof(ClassAbility.AcquisitionSource), "ability.acquisition",
            ["baseline", "level", "talent", "quest"]));
        profile.Children.Add(ValueLookup("Category", nameof(ClassAbility.Category), "ability.category",
            AbilityKeys(row => row.Category).Concat(["combat", "fallback", "utility", "mechanic"])));
        profile.Children.Add(IconAssetField("Icon", nameof(ClassAbility.IconKey), () => ability.Name, () => "Abilities"));
        profile.Children.Add(ValueLookup("Audio cue", nameof(ClassAbility.AudioKey), "ability.audio", AbilityKeys(row => row.AudioKey), true));
        profile.Children.Add(Field("Description", nameof(ClassAbility.Description), multiline: true));
        profile.Children.Add(EnemyFlag("Enabled", nameof(ClassAbility.IsEnabled)));

        var combat = new StackPanel { DataContext = ability };
        combat.Children.Add(ValueLookup("Action family", nameof(ClassAbility.ActionFamily), "ability.family", AbilityKeys(row => row.ActionFamily)));
        combat.Children.Add(ValueLookup("Target rule", nameof(ClassAbility.TargetRule), "ability.target", AbilityKeys(row => row.TargetRule)));
        combat.Children.Add(ValueLookup("Formation reach", nameof(ClassAbility.FormationReach), "ability.reach", AbilityKeys(row => row.FormationReach)));
        AddEnemyFields(combat, ("Cast time (ms)", nameof(ClassAbility.CommitmentMilliseconds)),
            ("Recovery (ms)", nameof(ClassAbility.RecoveryMilliseconds)), ("Base cooldown (ms)", nameof(ClassAbility.CooldownMilliseconds)));
        combat.Children.Add(AbilityCooldownReadout(ability.ValuePreview));
        AddEnemyFields(combat, ("Unlock level", nameof(ClassAbility.UnlockLevel)), ("Maximum rank", nameof(ClassAbility.MaxRank)));
        combat.Children.Add(Field("Resource cost", nameof(ClassAbility.ResourceCost), decimals: true));
        combat.Children.Add(EnemyFlag("Interruptible", nameof(ClassAbility.CanBeInterrupted)));
        combat.Children.Add(EnemyFlag("Can be dodged", nameof(ClassAbility.CanBeDodged)));
        combat.Children.Add(EnemyFlag("Can critically hit", nameof(ClassAbility.CanCritical)));
        combat.Children.Add(EnemyFlag("Fallback ability", nameof(ClassAbility.IsFallback)));

        var effects = new StackPanel { DataContext = ability };
        if (ability.ValuePreview is { } preview)
        {
            effects.Children.Add(Label($"Server preview at level {preview.Level}"));
            effects.Children.Add(Hint("Last synced ability values with no gear or allocated talents. Damage is before target defenses."));
            effects.Children.Add(Hint($"{preview.TargetLine} • {preview.TimingLine}"));
            foreach (var line in preview.EffectLines.Concat(preview.ConditionalLines))
                effects.Children.Add(Hint(line));
        }
        effects.Children.Add(JsonValues("Effects", nameof(ClassAbility.Effects)));
        effects.Children.Add(JsonValues("Status tags", nameof(ClassAbility.StatusTags)));
        effects.Children.Add(JsonValues("Class engine rules", nameof(ClassAbility.ClassEngineRules)));

        var rules = new StackPanel { DataContext = ability };
        rules.Children.Add(JsonValues("Prerequisites", nameof(ClassAbility.Prerequisites)));
        rules.Children.Add(JsonValues("Mentor rules", nameof(ClassAbility.MentorRules)));
        rules.Children.Add(JsonValues("Animation keys", nameof(ClassAbility.AnimationKeys)));
        rules.Children.Add(JsonValues("AI profile", nameof(ClassAbility.AiProfile)));
        return Tabs(("Profile", profile), ("Combat", combat), ("Effects & values", effects), ("Rules", rules));
    }
}
