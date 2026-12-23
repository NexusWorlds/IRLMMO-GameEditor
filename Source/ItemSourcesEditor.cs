using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed record ItemSource(string Type, string Name, string Details, CatalogueKind Kind, string Id, string Tab);

    private FrameworkElement ItemSourcesEditor(Item item)
    {
        var panel = new StackPanel { DataContext = item };
        panel.Children.Add(Field("Source notes", nameof(Item.SourceNotes), multiline: true));
        panel.Children.Add(Hint("Source notes are stored in this draft and export. Open a linked record to change how players obtain the item."));
        var sources = SourcesFor(item.Id).OrderBy(source => source.Type).ThenBy(source => source.Name).ToArray();
        var table = Table(sources, TextColumn("Source", nameof(ItemSource.Type), 2, true),
            TextColumn("From", nameof(ItemSource.Name), 4, true), TextColumn("Details", nameof(ItemSource.Details), 4, true));
        table.IsReadOnly = true;
        panel.Children.Add(table);
        if (sources.Length == 0)
            panel.Children.Add(Hint("No source links were found in this snapshot."));
        else
            panel.Children.Add(Buttons(Button("Open source", () =>
            {
                if (table.SelectedItem is ItemSource source)
                    OpenLinkedTab(source.Kind, source.Id, source.Tab);
            })));
        return Page(panel);
    }

    private IEnumerable<ItemSource> SourcesFor(string itemId)
    {
        foreach (var recipe in working.Recipes)
            foreach (var line in recipe.Outputs.Where(line => line.ItemDefinitionId == itemId))
                yield return new("Crafted", recipe.Name, $"{recipe.Profession} • {line.QuantityPerCraft} per craft" +
                    (recipe.IsEnabled ? "" : " • Disabled"), CatalogueKind.Recipe, recipe.Id, "Outputs");

        foreach (var enemy in working.Enemies)
        {
            foreach (var loot in enemy.Loot.Where(loot => loot.ItemId == itemId))
            {
                var quest = loot.RequiredQuestId is { Length: > 0 } id ? $" • Quest {id}" : "";
                yield return new("Drop", enemy.CatalogueName,
                    $"{loot.ChancePercent:G}% • {loot.MinimumQuantity}–{loot.MaximumQuantity}{quest}", CatalogueKind.Enemy, enemy.Id, "Loot");
            }
            if (enemy.CombatRewards is { EssenceItemId: var essence, EssenceQuantity: > 0 } && essence == itemId)
                yield return new("Combat reward", enemy.CatalogueName, "Automatic Essence reward",
                    CatalogueKind.Enemy, enemy.Id, "Loot");
            foreach (var bonus in enemy.WorldBossLoot?.BonusRewards ?? [])
                if (bonus.ItemDefinitionId == itemId)
                    yield return new("Raid bonus", enemy.CatalogueName, $"{bonus.ChancePercent:G}% | {bonus.Distribution} | Class level {bonus.MinimumActiveClassLevel}+", CatalogueKind.Enemy, enemy.Id, "Loot");
            if (enemy.WorldBossLoot is { } pool &&
                (pool.Pets.Contains(itemId) || pool.StandardWeapons.Contains(itemId) || pool.AscendantWeapons.Contains(itemId)))
                yield return new("Raid drop", enemy.CatalogueName, "Shared raid loot pool", CatalogueKind.Enemy, enemy.Id, "Loot");
        }

        foreach (var npc in working.Npcs)
            foreach (var offer in npc.Shop.Where(offer => offer.ItemId == itemId))
                yield return new("Vendor", npc.Name, $"{offer.Price} gold • {offer.Quantity} per purchase" +
                    (offer.Enabled ? "" : " • Disabled"), CatalogueKind.Npc, npc.Id, "Shop");

        foreach (var quest in working.Quests)
            foreach (var reward in quest.Rewards.Where(reward => reward.Target == itemId && reward.Kind is "item" or "grantItem"))
                yield return new("Quest reward", quest.Name, $"{reward.Amount} awarded", CatalogueKind.Quest, quest.Id, "Rewards");
    }
}
