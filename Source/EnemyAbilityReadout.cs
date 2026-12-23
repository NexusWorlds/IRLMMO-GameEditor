using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private FrameworkElement AbilityReadout(Enemy enemy, EnemyAbility ability)
    {
        var panel = new StackPanel();
        panel.Children.Add(Label("What this ability does"));
        var firstLevel = Math.Max(1, Math.Max(enemy.Stats.Level ?? 1, enemy.Stats.Scaling?.MinimumRaidLevel ?? 1));
        var level = new TextBox { Text = firstLevel.ToString() };
        panel.Children.Add(Labeled("Enemy level for estimate", level));
        var report = new StackPanel();
        panel.Children.Add(report);
        level.TextChanged += (_, _) => Refresh();
        panel.Loaded += (_, _) => Refresh();
        panel.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => Refresh()));
        var effects = Rows(ability.Effects, () => new EnemyEffect(), "Effect",
            TextColumn("Type", nameof(EnemyEffect.Kind), 2), TextColumn("Effect key", nameof(EnemyEffect.EffectKey), 2),
            DecimalColumn("Base", nameof(EnemyEffect.BaseValue), 1), DecimalColumn("Factor", nameof(EnemyEffect.Coefficient), 1),
            TextColumn("Duration (ms)", nameof(EnemyEffect.DurationMilliseconds), 2), TextColumn("Tick (ms)", nameof(EnemyEffect.TickIntervalMilliseconds), 1));
        effects.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => Refresh()));
        panel.Children.Add(effects);
        // Rebuild after additions and removals while this ability is shown.
        System.Collections.Specialized.NotifyCollectionChangedEventHandler change = (_, _) => Refresh();
        panel.Loaded += (_, _) => ability.Effects.CollectionChanged += change;
        panel.Unloaded += (_, _) => ability.Effects.CollectionChanged -= change;
        Refresh();
        return panel;

        void Refresh()
        {
            report.Children.Clear();
            if (ability.Effects.Count == 0)
            {
                report.Children.Add(Hint("No effects are available for this ability."));
                return;
            }

            EnemyCombatValues? scaled = null;
            if (int.TryParse(level.Text, out var selected) && selected > 0 &&
                working.EnemyBaseStatsByLevel is { } curve && curve.TryGetValue(selected, out var row))
            {
                var scaling = enemy.Stats.Scaling;
                try
                {
                    scaled = scaling is null ? row : scaling.PreviewAt(selected, row, curve.GetValueOrDefault(1) ?? row,
                        scaling.MinimumRaidSize ?? 1);
                }
                catch (OverflowException)
                {
                    report.Children.Add(Hint("The scaled stats are too large to estimate damage."));
                }
            }

            foreach (var effect in ability.Effects)
                report.Children.Add(Hint(DescribeAbilityEffect(effect, scaled)));

            if (enemy.EncounterKey == "cinderback" && ability.AbilityKey == "enemy_arcane_burst")
                report.Children.Add(Hint("Arcane Burst also splashes the target's group. See Mechanics Editor for the raid rules."));
        }
    }

    private static string DescribeAbilityEffect(EnemyEffect effect, EnemyCombatValues? stats)
    {
        var basis = effect.BaseValue ?? Number("baseValue") ?? (effect.Amount == 0 ? 1m : effect.Amount);
        var factor = effect.Coefficient ?? Number("coefficient") ?? 1m;
        var duration = effect.DurationMilliseconds > 0 ? effect.DurationMilliseconds : Number("durationMs");
        var time = duration is > 0 ? $" for {duration / 1000m:0.##} s" : "";
        var formula = $"{basis:0.##} + {factor:0.##} × ";
        var (stat, power, result) = effect.EffectKey switch
        {
            "physical_contact" => ("attack power", stats?.AttackPower, "physical damage"),
            "magical_contact" => ("spell power", stats?.SpellPower, "magical damage"),
            "healing" => ("healing power", stats?.HealingPower, "healing"),
            _ => ("", null, "")
        };

        if (stat.Length > 0)
        {
            var estimate = "";
            if (power is { } value)
            {
                try
                {
                    estimate = $" ≈ {Math.Max(1m, basis + factor * value):0.##} {result}";
                }
                catch (OverflowException)
                {
                    estimate = " (outside the numeric range)";
                }
            }
            return $"{formula}{stat}{estimate} per target. Starting estimate before defense, crits and encounter effects.";
        }

        return effect.EffectKey switch
        {
            "enemy_stun" => $"Cancels the target's action and prevents new actions{time}.",
            "angel_shatter" => "Hits the entire raid for 32% of maximum health and destroys any remaining orbs.",
            "angel_bolt" => "Deals 48% of a random fighter's maximum health every 3 seconds.",
            "world_boss_eruption" => "Eruption hits the raid based on each target's maximum health. See Mechanics Editor for the damage cap.",
            "marshal_hold_the_line_shield" => "Raises a shield based on the Marshal's maximum health. The cast can be interrupted.",
            "commitment_delay" when Number("milliseconds") is { } delay => $"Delays the target's action by {delay / 1000m:0.##} s.",
            "guard_window" => $"Guards against incoming damage{time}. Strength uses {effect.Coefficient ?? Number("coefficient") ?? 0.5m:0.##} × guard strength.",
            _ => $"{IconCatalogue.DisplayName(effect.EffectKey.Length > 0 ? effect.EffectKey : effect.Kind)}{time}."
        };

        decimal? Number(string key) =>
            effect.AdditionalFields?.GetValueOrDefault("server") is { ValueKind: JsonValueKind.Object } source &&
            source.TryGetProperty(key, out var number) && number.ValueKind == JsonValueKind.Number &&
            number.TryGetDecimal(out var parsed) ? parsed : null;
    }

    private FrameworkElement PublishedEnemyMechanics(Enemy enemy)
    {
        var panel = new StackPanel();
        if (enemy.ServerMechanics is { Count: > 0 } rows)
        {
            foreach (var rule in rows)
            {
                panel.Children.Add(Label(rule.Name));
                panel.Children.Add(Hint(rule.Trigger));
                panel.Children.Add(new TextBlock { Text = rule.Description, Margin = new Thickness(0, 0, 0, 10) });
            }
        }
        else
        {
            panel.Children.Add(Hint(enemy.ServerMechanics is null && working.Source == "IRLMMO GameServer"
                ? "Pull a new snapshot after applying the server update to see mechanics defined by the game."
                : "The snapshot supplies no special encounter rules for this enemy. See Abilities for its combat actions."));
        }
        return Page(panel);
    }
}
