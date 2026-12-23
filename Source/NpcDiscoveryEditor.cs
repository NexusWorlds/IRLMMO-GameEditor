using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public sealed class NpcDiscoveryEntry
{
    public string SourceNpcId { get; set; } = "";
    public string ItemDefinitionId { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public string ChoiceId { get; set; } = "";
    public string Label { get; set; } = "";
    public string Text { get; set; } = "";
    public string TargetNpcId { get; set; } = "";
    public double AlongRoadMeters { get; set; } = 180;
    public double SideOffsetMeters { get; set; } = 12;
}

public partial class MainWindow
{
    private void OpenItemDiscoveriesClick(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "NpcDiscoveries.json");
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        var rows = new ObservableCollection<NpcDiscoveryEntry>(
            JsonSerializer.Deserialize<NpcDiscoveryEntry[]>(File.ReadAllText(path), options) ?? []);
        var window = new Window { Owner = this, Title = "Item possession dialogue & discoveries", Width = 1100, Height = 650,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new DockPanel { Margin = new Thickness(16) };
        var top = new StackPanel();
        DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        top.Children.Add(new TextBlock { Text = "Show a dialogue choice only while the character carries the item. The item is not consumed. Selecting the choice permanently reveals a character-owned Instance NPC near the village road.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12) });
        var grid = new DataGrid { ItemsSource = rows, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
            SelectionMode = DataGridSelectionMode.Single };
        void Column(string header, string member, double width) =>
            grid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(member) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = new DataGridLength(width) });
        Column("Source NPC ID", nameof(NpcDiscoveryEntry.SourceNpcId), 135);
        Column("Item ID", nameof(NpcDiscoveryEntry.ItemDefinitionId), 135);
        Column("Quantity", nameof(NpcDiscoveryEntry.Quantity), 70);
        Column("Choice ID", nameof(NpcDiscoveryEntry.ChoiceId), 155);
        Column("Choice label", nameof(NpcDiscoveryEntry.Label), 165);
        Column("Discovered NPC ID", nameof(NpcDiscoveryEntry.TargetNpcId), 150);
        Column("Along road (m)", nameof(NpcDiscoveryEntry.AlongRoadMeters), 90);
        Column("Roadside offset (m)", nameof(NpcDiscoveryEntry.SideOffsetMeters), 110);
        var bottom = new StackPanel();
        DockPanel.SetDock(bottom, Dock.Bottom); panel.Children.Add(bottom);
        bottom.Children.Add(new TextBlock { Text = "Dialogue shown when the item is presented", Margin = new Thickness(0,8,0,3) });
        var dialogue = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 100, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        dialogue.SetBinding(TextBox.TextProperty, new Binding("SelectedItem.Text") { Source = grid, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        bottom.Children.Add(dialogue);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,8) };
        bottom.Children.Add(status);
        var buttons = new WrapPanel(); bottom.Children.Add(buttons);
        void Btn(string label, Action action)
        {
            var b = new Button { Content = label };
            b.Click += (_,_) => { try { action(); } catch(Exception ex) { status.Text = ex.Message; } };
            buttons.Children.Add(b);
        }
        void Save(string destination)
        {
            grid.CommitEdit(DataGridEditingUnit.Cell, true); grid.CommitEdit(DataGridEditingUnit.Row, true);
            if (rows.Any(r => string.IsNullOrWhiteSpace(r.SourceNpcId) || string.IsNullOrWhiteSpace(r.ItemDefinitionId)
                || r.Quantity < 1 || string.IsNullOrWhiteSpace(r.ChoiceId) || string.IsNullOrWhiteSpace(r.Label)
                || string.IsNullOrWhiteSpace(r.Text) || string.IsNullOrWhiteSpace(r.TargetNpcId)
                || !double.IsFinite(r.AlongRoadMeters) || !double.IsFinite(r.SideOffsetMeters)
                || r.AlongRoadMeters is < 25 or > 400 || r.SideOffsetMeters is < 0 or > 50)
                || rows.Select(r => (r.SourceNpcId,r.ChoiceId)).Distinct().Count() != rows.Count)
                throw new InvalidDataException("Fill all fields, use unique source/choice IDs and valid distances (25–400 m along the road, 0–50 m to the side).");
            File.WriteAllText(destination, JsonSerializer.Serialize(rows, options));
            status.Text = "Saved. Deploy exported NpcDiscoveries.json to server/IRLMMO.Core/Gameplay and rebuild the server.";
        }
        Btn("+ Discovery", () => { var row = new NpcDiscoveryEntry(); rows.Add(row); grid.SelectedItem = row; });
        Btn("Choose source NPC", () => { if (grid.SelectedItem is NpcDiscoveryEntry row && ChooseRecord("Choose source NPC", working.Npcs) is Npc npc) { row.SourceNpcId = npc.Id; grid.Items.Refresh(); } });
        Btn("Choose item", () => { if (grid.SelectedItem is NpcDiscoveryEntry row && ChooseRecord("Choose required item", working.Items) is Item item) { row.ItemDefinitionId = item.Id; grid.Items.Refresh(); } });
        Btn("Choose target NPC", () => { if (grid.SelectedItem is NpcDiscoveryEntry row && ChooseRecord("Choose character-bound NPC", working.Npcs) is Npc npc) { row.TargetNpcId = npc.Id; grid.Items.Refresh(); } });
        Btn("Remove", () => { if (grid.SelectedItem is NpcDiscoveryEntry row) rows.Remove(row); });
        Btn("Save", () => Save(path));
        Btn("Export for server", () => { var dialog = new SaveFileDialog { FileName = "NpcDiscoveries.json", Filter = "NPC discoveries|*.json" }; if(dialog.ShowDialog(window)==true) { Save(path); Save(dialog.FileName); } });
        FieldMarkers.Mark(panel, FieldDelivery.Discovery);
        panel.Children.Add(grid); window.Content = panel;
        grid.SelectedIndex = rows.Count > 0 ? 0 : -1;
        window.ShowDialog();
    }
}