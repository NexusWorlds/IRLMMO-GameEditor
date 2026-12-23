using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

internal sealed class MercenarySettingsWindow : Window
{
    private static readonly string SettingsFile = Path.Combine(AppContext.BaseDirectory, "Mercenaries.json");
    private readonly JsonObject data = JsonNode.Parse(File.ReadAllText(SettingsFile))!.AsObject();
    private readonly List<Action> changes = new();
    private readonly TextBlock status = new() { Margin = new(8), TextWrapping = TextWrapping.Wrap };

    public MercenarySettingsWindow()
    {
        Title = "Tavern mercenaries";
        Width = 730;
        Height = 690;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new DockPanel { Margin = new(16) };
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        footer.Children.Add(status);
        var buttons = new WrapPanel();
        footer.Children.Add(buttons);
        void ButtonFor(string label, Action action)
        {
            var button = new Button { Content = label, Margin = new(4), Padding = new(12,6,12,6) };
            button.Click += (_,_) => { try { action(); } catch (Exception ex) { status.Text = ex.Message; } };
            buttons.Children.Add(button);
        }
        ButtonFor("Save settings", () => Save(SettingsFile));
        ButtonFor("Export for server", () => {
            var dialog = new SaveFileDialog { FileName = "Mercenaries.json", Filter = "Mercenary settings|*.json" };
            if (dialog.ShowDialog(this) == true) { Save(SettingsFile); Save(dialog.FileName); }
        });
        ButtonFor("Close", Close);
        var panel = new StackPanel();
        layout.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = layout;
        panel.Children.Add(new TextBlock { Text = "Contract terms", FontWeight = FontWeights.Bold, FontSize = 19 });
        panel.Children.Add(new TextBlock { Text = "Prices apply to the next purchase. Existing hires keep their period length and limit. Export the settings and deploy them on the server to change the game.", TextWrapping = TextWrapping.Wrap, Margin = new(0,6,0,10) });
        Number(panel, data, "hireGold", "Hire price in gold", 1, 100000000);
        Number(panel, data, "renewGold", "Renewal price in gold", 1, 100000000);
        Number(panel, data, "minutes", "Minutes per period", 2, 60);
        Number(panel, data, "maxPeriods", "Periods including hire", 1, 3);
        Number(panel, data, "warningMinutes", "Warning in minutes", 1, 59);
        var tabs = new TabControl { Margin = new(0,12,0,0) };
        panel.Children.Add(tabs);
        foreach (var entry in data["roster"]!.AsArray())
        {
            var npc = entry!.AsObject();
            var form = new StackPanel { Margin = new(8) };
            tabs.Items.Add(new TabItem { Header = npc["role"]!.ToString().ToUpperInvariant(), Content = form });
            var name = Field(form, "Name", npc["name"]!.ToString());
            changes.Add(() => {
                var value = name.Text.Trim();
                if (value.Length is < 1 or > 30) throw new InvalidDataException("Use 1 to 30 characters for each name.");
                npc["name"] = value;
            });
            Number(form, npc, "hairStyle", "Hair style", 0, 29);
            Number(form, npc, "beardStyle", "Beard (-1 for none)", -1, 9);
            form.Children.Add(new TextBlock { Text = "One quip per line. Use | before an optional reply from Merrick.", Margin = new(4,8,4,4) });
            var dialogue = new TextBox {
                Text = string.Join(Environment.NewLine, npc["lines"]!.AsArray().Select(x => x!.ToString())),
                AcceptsReturn = true, Height = 165, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top
            };
            form.Children.Add(dialogue);
            changes.Add(() => {
                var lines = dialogue.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (lines.Length is < 1 or > 100 || lines.Any(x => x.Length > 240 || x.Split('|').Length > 2 || x.Split('|').Any(string.IsNullOrWhiteSpace)))
                    throw new InvalidDataException("Use 1 to 100 lines per role, up to 240 characters each and at most one reply.");
                npc["lines"] = JsonSerializer.SerializeToNode(lines);
            });
        }
    }

    private static TextBox Field(Panel panel, string label, string value)
    {
        var row = new DockPanel { Margin = new(4,2,4,2) };
        row.Children.Add(new TextBlock { Text = label, Width = 250, VerticalAlignment = VerticalAlignment.Center });
        var input = new TextBox { Text = value, MinHeight = 26 };
        row.Children.Add(input);
        panel.Children.Add(row);
        return input;
    }

    private void Number(Panel panel, JsonObject node, string key, string label, int min, int max)
    {
        var input = Field(panel, $"{label} ({min} to {max})", node[key]!.ToString());
        changes.Add(() => {
            if (!int.TryParse(input.Text, out var value) || value < min || value > max)
                throw new InvalidDataException($"{label} must be between {min} and {max}.");
            node[key] = value;
        });
    }

    private void Save(string path)
    {
        foreach (var apply in changes) apply();
        if (data["warningMinutes"]!.GetValue<int>() >= data["minutes"]!.GetValue<int>())
            throw new InvalidDataException("Set the warning below the period length.");
        File.WriteAllText(path, data.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        status.Text = "Saved " + path;
    }
}
