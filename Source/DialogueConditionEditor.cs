using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

// Keep server-authored condition arrays intact. An ordinary graph's item
// requirement is an authoring annotation; real item-gated discoveries are
// exported through the NPC's Item possession tab.
internal static class DialogueConditions
{
    internal const string None = "No condition";
    internal const string Item = "Item in inventory";
    internal const string Flag = "Story flag equals";
    internal const string Existing = "Existing condition (preserve)";
    internal const string ServerKey = "serverConditions";
    internal const string ItemPrefix = "hasItem:";

    internal static bool TryItem(DialogueChoice c, out string id, out int quantity)
    {
        id = ""; quantity = 1;
        if (!c.Condition.StartsWith(ItemPrefix, StringComparison.Ordinal)) return false;
        var split = c.Condition.LastIndexOf(':');
        if (split < ItemPrefix.Length || !int.TryParse(c.Condition[(split + 1)..], out quantity) || quantity < 1) return false;
        id = c.Condition[ItemPrefix.Length..split];
        return true;
    }

    internal static bool TryFlag(DialogueChoice c, out string key, out bool value)
    {
        key = ""; value = true;
        if (c.AdditionalFields?.TryGetValue(ServerKey, out var array) != true ||
            array.ValueKind != JsonValueKind.Array || array.GetArrayLength() != 1) return false;
        var rule = array[0];
        if (rule.ValueKind != JsonValueKind.Object || !rule.TryGetProperty("type", out var type) ||
            type.ValueKind != JsonValueKind.String || type.GetString() != "story_flag_equals" || !rule.TryGetProperty("key", out var flag) ||
            flag.ValueKind != JsonValueKind.String || !rule.TryGetProperty("value", out var expected) ||
            expected.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        // Don't discard additional fields from a server-authored condition.
        if (rule.EnumerateObject().Count() != 3) return false;
        key = flag.GetString()!; value = expected.GetBoolean();
        return true;
    }

    internal static string Kind(DialogueChoice c, bool published)
    {
        if (published && TryFlag(c, out _, out _)) return Flag;
        if (c.AdditionalFields?.TryGetValue(ServerKey, out var array) == true &&
            (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() != 0)) return Existing;
        if (!published && TryItem(c, out _, out _)) return Item;
        return string.IsNullOrWhiteSpace(c.Condition) ? None : Existing;
    }

    internal static void Clear(DialogueChoice c, bool published)
    {
        c.Condition = "";
        if (published || c.AdditionalFields?.ContainsKey(ServerKey) == true)
            (c.AdditionalFields ??= new())[ServerKey] = JsonSerializer.SerializeToElement(Array.Empty<object>());
    }

    internal static void SetItem(DialogueChoice c, string id, int quantity)
    {
        c.Condition = $"{ItemPrefix}{id}:{Math.Max(1, quantity)}";
    }

    internal static void SetFlag(DialogueChoice c, string key, bool value)
    {
        c.Condition = "";
        (c.AdditionalFields ??= new())[ServerKey] = JsonSerializer.SerializeToElement(new[] {
            new { type = "story_flag_equals", key, value }
        });
    }

    internal static string Describe(DialogueChoice c)
    {
        if (TryFlag(c, out var key, out var value)) return $"Story flag {key} = {value.ToString().ToLowerInvariant()}";
        if (TryItem(c, out var item, out var quantity)) return $"Item in inventory: {quantity} x {item}";
        if (!string.IsNullOrWhiteSpace(c.Condition)) return c.Condition;
        return c.AdditionalFields?.TryGetValue(ServerKey, out var array) == true &&
            (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > 0) ? "Existing server condition(s)" : "";
    }
}

public partial class MainWindow
{
    private FrameworkElement DialogueConditionFields(DialogueScript script, DialogueChoice choice, Action changed)
    {
        var published = script is StoryDialogue { IsNpcChapter: true };
        var container = new StackPanel();
        FieldMarkers.Mark(container, FieldDelivery.Manual(
            "Changing a dialogue condition requires Individual exports. Use Item possession for an item-gated discovery."));
        var kind = DialogueConditions.Kind(choice, published);
        var options = new List<string> { DialogueConditions.None, published ? DialogueConditions.Flag : DialogueConditions.Item };
        if (kind == DialogueConditions.Existing) options.Add(DialogueConditions.Existing);
        var selector = new ComboBox { ItemsSource = options, SelectedItem = kind, IsEditable = false };
        System.Windows.Automation.AutomationProperties.SetName(selector, "Dialogue condition type");
        container.Children.Add(Labeled("Condition type", selector));
        var details = new StackPanel();
        container.Children.Add(details);
        void Render()
        {
            details.Children.Clear();
            if (kind == DialogueConditions.Item)
            {
                DialogueConditions.TryItem(choice, out var item, out var quantity);
                var itemLabel = new TextBlock { Text = working.Items.FirstOrDefault(row => row.Id == item)?.Name ?? (item == "" ? "Choose an item" : item), TextWrapping = TextWrapping.Wrap };
                details.Children.Add(Labeled("Required item", itemLabel));
                details.Children.Add(Buttons(Button("Choose item", () =>
                {
                    if (ChooseRecord("Choose required item", working.Items) is Item picked)
                    {
                        DialogueConditions.SetItem(choice, picked.Id, quantity);
                        item = picked.Id; itemLabel.Text = picked.Name; changed();
                    }
                })));
                var count = new TextBox { Text = Math.Max(1, quantity).ToString() };
                details.Children.Add(Labeled("Required quantity", count));
                count.TextChanged += (_,_) => { if (int.TryParse(count.Text, out var n) && n > 0) { quantity=n; DialogueConditions.SetItem(choice,item,n); changed(); } };
                details.Children.Add(Hint("For a live NPC discovery, use the Item possession tab to configure the target and export the server rule. This general dialogue graph is an authoring draft."));
            }
            else if (kind == DialogueConditions.Flag)
            {
                DialogueConditions.TryFlag(choice, out var key, out var expected);
                var flag = new TextBox { Text = key };
                var value = new ComboBox { ItemsSource = new[] { "True", "False" }, SelectedIndex = expected ? 0 : 1 };
                details.Children.Add(Labeled("Story flag key", flag));
                details.Children.Add(Labeled("Expected value", value));
                flag.TextChanged += (_,_) => { DialogueConditions.SetFlag(choice,flag.Text.Trim(),value.SelectedIndex==0); changed(); };
                value.SelectionChanged += (_,_) => { DialogueConditions.SetFlag(choice,flag.Text.Trim(),value.SelectedIndex==0); changed(); };
            }
            else if (kind == DialogueConditions.Existing)
                details.Children.Add(Hint("Existing condition preserved: " + DialogueConditions.Describe(choice)));
        }
        selector.SelectionChanged += (_,_) =>
        {
            if (selector.SelectedItem is not string next || next == kind) return;
            if (kind == DialogueConditions.Existing &&
                MessageBox.Show(EditorDialogOwner,"Replace the existing condition(s)? This will remove the original condition data.","Replace condition",MessageBoxButton.YesNo,MessageBoxImage.Warning) != MessageBoxResult.Yes)
            { selector.SelectedItem = kind; return; }
            var replacingExisting = kind == DialogueConditions.Existing;
            kind = next;
            if (replacingExisting) { options.Remove(DialogueConditions.Existing); selector.ItemsSource = options.ToArray(); selector.SelectedItem = next; }
            DialogueConditions.Clear(choice,published);
            if (kind == DialogueConditions.Item) DialogueConditions.SetItem(choice,"",1);
            if (kind == DialogueConditions.Flag) DialogueConditions.SetFlag(choice,"",true);
            Render(); changed();
        };
        Render();
        return container;
    }
}
