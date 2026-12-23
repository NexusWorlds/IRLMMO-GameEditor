using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public sealed class RaidBonusReward : ContentObject
{
    public string ItemDefinitionId { get; set; } = "";
    public decimal ChancePercent { get; set; }
    public string Distribution { get; set; } = "personal";
    public int MinimumActiveClassLevel { get; set; } = 1;
}

public sealed class WorldBossLootSettings : ContentObject
{
    public decimal WeaponChancePercent { get; set; }
    public int AscendantHumanMinimum { get; set; }
    public long StandardGold { get; set; }
    public long AscendantGold { get; set; }
    public string Distribution { get; set; } = EnemyLoot.GroupRoll;
    public ObservableCollection<string> StandardWeapons { get; init; } = [];
    public ObservableCollection<string> AscendantWeapons { get; init; } = [];
    public ObservableCollection<string> Pets { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ObservableCollection<RaidBonusReward>? BonusRewards { get; set; }
}

public partial class MainWindow
{
    private FrameworkElement WorldBossLootEditor(WorldBossLootSettings settings)
    {
        var panel = new StackPanel { DataContext = settings };
        panel.Children.Add(Hint("Each credited party draws one item. The remaining chance after the equipment chance goes to the pet pool. Gold is awarded per credited player."));
        panel.Children.Add(Hint("Raid victories award 0 combat XP and use the pools below for loot."));
        AddEnemyFields(panel,
            ("Equipment chance (%)", nameof(WorldBossLootSettings.WeaponChancePercent)),
            ("Humans needed for Ascendant rewards", nameof(WorldBossLootSettings.AscendantHumanMinimum)),
            ("Standard gold", nameof(WorldBossLootSettings.StandardGold)),
            ("Ascendant gold", nameof(WorldBossLootSettings.AscendantGold)));
        var distribution = Picker(
            new[] { new { Id = EnemyLoot.GroupRoll, Name = "Group Roll" }, new { Id = EnemyLoot.Everyone, Name = "Everyone" } },
            "Id", "Name", nameof(WorldBossLootSettings.Distribution));
        panel.Children.Add(Labeled("Distribution", distribution));

        AddPool("Standard equipment", settings.StandardWeapons);
        AddPool("Ascendant equipment", settings.AscendantWeapons);
        AddPool("Pet cages", settings.Pets);
        panel.Children.Add(Label("Independent bonus drops"));
        panel.Children.Add(Hint("These are additional rolls, not replacements for the normal equipment and pet pools. Personal rolls occur once per credited human; raid_roll occurs once per raid. The level requirement is the active class level in combat."));
        var bonus = settings.BonusRewards ?? new ObservableCollection<RaidBonusReward>();
        var distributions = new[] { new { Id = "personal", Label = "Personal" }, new { Id = "raid_roll", Label = "Raid-wide roll" } };
        var grid = Table(bonus,
            TextColumn("Item ID", nameof(RaidBonusReward.ItemDefinitionId), 3),
            TextColumn("Chance (%)", nameof(RaidBonusReward.ChancePercent), 1),
            PickColumn("Distribution", nameof(RaidBonusReward.Distribution), distributions, "Id", "Label", 2),
            TextColumn("Min class level", nameof(RaidBonusReward.MinimumActiveClassLevel), 1));
        panel.Children.Add(grid);
        panel.Children.Add(Buttons(Button("+ Bonus drop", () =>
        {
            if (ChooseRecord("Choose bonus item", working.Items) is not Item item) return;
            settings.BonusRewards ??= bonus;
            grid.SelectedItem = Add(bonus, new RaidBonusReward { ItemDefinitionId = item.Id, ChancePercent = 5 });
        }), Button("Choose item", () =>
        {
            if (grid.SelectedItem is RaidBonusReward row && ChooseRecord("Choose bonus item", working.Items) is Item item)
            { row.ItemDefinitionId = item.Id; grid.Items.Refresh(); }
        }), Button("Remove bonus drop", () =>
        {
            if (grid.SelectedItem is RaidBonusReward row) bonus.Remove(row);
        })));
        return Page(panel);

        void AddPool(string label, ObservableCollection<string> pool)
        {
            panel.Children.Add(Label(label));
            var items = new ListBox { MinHeight = 42, MaxHeight = 180 };
            var display = new ObservableCollection<string>(pool.Select(ItemName));
            items.ItemsSource = display;
            panel.Children.Add(items);
            panel.Children.Add(Buttons(Button("+ Item", () =>
            {
                if (ChooseRecord("Choose an item", working.Items.Where(item => !pool.Contains(item.Id))) is not Item item)
                    return;
                pool.Add(item.Id);
                display.Add(item.Name);
                items.SelectedIndex = pool.Count - 1;
            }), Button("Open item", () =>
            {
                if (items.SelectedIndex >= 0)
                    OpenLinkedTab(CatalogueKind.Item, pool[items.SelectedIndex], "Details");
            }), Button("Remove item", () =>
            {
                var index = items.SelectedIndex;
                if (index < 0) return;
                pool.RemoveAt(index);
                display.RemoveAt(index);
                items.SelectedIndex = Math.Min(index, pool.Count - 1);
            })));
        }

        string ItemName(string id) => working.Items.FirstOrDefault(item => item.Id == id)?.Name ?? id;
    }
}
