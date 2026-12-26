using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public sealed record GameplayRule(string Id, string Scope, string? OwnerId, string Group, string Name, string Value,
    string Applies, string Repository, string SourceFile, string Symbol, string? SourceRevision);

public sealed record ShieldCooldownPreview(int Numerator, int Denominator, int? MinimumMilliseconds);

public sealed record CooldownPreview(string Mode, int AuthoredMilliseconds, int? RevivalBaseMilliseconds,
    int? AfterClassRulesMilliseconds, int? SharedMultiplier, int? AfterSharedRulesMilliseconds,
    ShieldCooldownPreview? ShieldRule, int EffectiveMilliseconds, bool? StartsGlobalCooldown, int GlobalCooldownMilliseconds);

public partial class MainWindow
{
    private TabControl? serverSettingsWorkspace;

    private TabControl SettingsWorkspace(RecordWorkspaceView workspace) =>
        serverSettingsWorkspace ??= Tabs(("Settings", workspace),
            ("Rules", GameplayRulesPage(working.Rules.Where(rule => rule.Scope == "system"), "the server settings")));

    private FrameworkElement ClassMechanicsPage(PlayerClass playerClass) =>
        GameplayRulesPage(working.Rules.Where(rule => rule.Scope == "class" && rule.OwnerId == playerClass.Id), playerClass.Name);

    private FrameworkElement EncounterRulesPage(Enemy enemy) =>
        GameplayRulesPage(working.Rules.Where(rule => rule.Scope == "encounter" && rule.OwnerId == enemy.EncounterKey), enemy.CatalogueName);

    private FrameworkElement GameplayRulesPage(IEnumerable<GameplayRule> source, string subject)
    {
        var panel = new StackPanel();
        var rows = source.ToArray();
        if (rows.Length == 0)
        {
            var message = working.Rules.Count == 0
                ? "Pull current content after updating the GameServer to see its read-only rules."
                : $"There are no rules listed for {subject} in this snapshot.";
            panel.Children.Add(Hint(message));
            return Page(panel);
        }

        panel.Children.Add(Hint(working.ServerBuild is { Length: > 0 } build
            ? $"Read-only rules from snapshot {working.Revision} • Server build {build}"
            : $"Read-only rules from snapshot {working.Revision}"));

        var filter = new TextBox { MinHeight = 26 };
        panel.Children.Add(Labeled("Search rules", filter));
        var table = Table(rows, TextColumn("Group", nameof(GameplayRule.Group), 2, true),
            TextColumn("Rule", nameof(GameplayRule.Name), 3, true),
            TextColumn("Value", nameof(GameplayRule.Value), 5, true));
        table.IsReadOnly = true;
        table.MaxHeight = 335;
        panel.Children.Add(table);

        var details = new StackPanel();
        panel.Children.Add(details);
        table.SelectionChanged += (_, _) =>
        {
            details.Children.Clear();
            if (table.SelectedItem is not GameplayRule rule)
                return;
            details.Children.Add(Label(rule.Name));
            details.Children.Add(Hint(rule.Value));
            details.Children.Add(Hint(rule.Applies));
            var location = new TextBox
            {
                IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = WebsiteTheme.Panel,
                Text = $"{rule.Repository} / {rule.SourceFile}{Environment.NewLine}{rule.Symbol}"
            };
            details.Children.Add(Labeled("Code source", location));
            if (rule.SourceRevision is { Length: > 0 } revision)
                details.Children.Add(Hint($"Source revision {revision}"));
        };
        filter.TextChanged += (_, _) =>
        {
            var search = filter.Text.Trim();
            table.ItemsSource = rows.Where(rule => Matches(rule, search)).ToArray();
            table.SelectedIndex = table.Items.Count == 0 ? -1 : 0;
        };
        table.SelectedIndex = 0;
        return Page(panel);

        static bool Matches(GameplayRule rule, string search) =>
            rule.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            rule.Group.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            rule.Value.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            rule.Applies.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            rule.Symbol.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private FrameworkElement AbilityCooldownReadout(AbilityValuePreview? preview)
    {
        var panel = new StackPanel();
        panel.Children.Add(Label("Effective cooldown"));

        if (preview?.Cooldown is not { } cooldown)
        {
            panel.Children.Add(Hint("Pull current content to see the server's cooldown breakdown for this ability."));
            return panel;
        }

        panel.Children.Add(Hint($"Last synced at level {preview.Level}, with no allocated talents or temporary effects."));
        var rows = new List<CooldownStep> { new("Synced ability definition", Duration(cooldown.AuthoredMilliseconds)) };
        if (cooldown.RevivalBaseMilliseconds is int revival)
            rows.Add(new("Companion revival rule", $"{Duration(revival)} • starts on successful revival"));
        if (cooldown.AfterClassRulesMilliseconds is int afterClass)
            rows.Add(new("After class and talent rules", Duration(afterClass)));
        if (cooldown is { SharedMultiplier: int multiplier, AfterSharedRulesMilliseconds: int afterShared })
            rows.Add(new($"Shared cooldown ×{multiplier}", Duration(afterShared)));
        if (cooldown.ShieldRule is { } shield)
        {
            var factor = (decimal)shield.Numerator / shield.Denominator;
            var minimum = shield.MinimumMilliseconds is int floor ? $" • {Duration(floor)} minimum" : "";
            rows.Add(new($"Shield rule ×{factor:G}{minimum}", Duration(cooldown.EffectiveMilliseconds)));
        }
        rows.Add(new("Effective ability cooldown", Duration(cooldown.EffectiveMilliseconds)));
        if (cooldown.StartsGlobalCooldown is bool startsGlobal)
            rows.Add(new("Global cooldown on commitment", startsGlobal
                ? $"{Duration(cooldown.GlobalCooldownMilliseconds)} • runs alongside recovery"
                : "Does not start for this action"));
        else if (cooldown.Mode != "WorldAction")
            panel.Children.Add(Hint("The server supplied the effective result from its combat policy."));


        var table = Table(rows, TextColumn("Calculation", nameof(CooldownStep.Label), 4, true),
            TextColumn("Time", nameof(CooldownStep.Time), 3, true));
        table.IsReadOnly = true;
        panel.Children.Add(table);
        if (cooldown.Mode == "WorldAction")
            panel.Children.Add(Hint("This world action bypasses shared combat cooldown scaling."));
        return panel;
    }

    private sealed record CooldownStep(string Label, string Time);

    private static string Duration(int milliseconds) =>
        $"{(milliseconds / 1000m).ToString("0.###", CultureInfo.CurrentCulture)} s";
}
