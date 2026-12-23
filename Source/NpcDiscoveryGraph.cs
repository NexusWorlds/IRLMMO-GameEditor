using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    // The graphical NPC workspace edits the same catalogue as the global Item
    // discoveries tool. No duplicate NPC, rules, or independent draft format.
    private FrameworkElement NpcDiscoveryGraph(Npc npc)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "NpcDiscoveries.json");
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        var all = JsonSerializer.Deserialize<List<NpcDiscoveryEntry>>(File.ReadAllText(path), json) ?? [];
        var rows = all.Where(row => row.SourceNpcId == npc.Id).ToList();
        var positions = LayoutFor("npc-discoveries:" + npc.Id);
        var graph = new GraphSurface(positions, MarkGraphLayoutChanged);
        var inspector = new StackPanel();
        FieldMarkers.Mark(inspector, FieldDelivery.Discovery);
        var keys = new Dictionary<string,NpcDiscoveryEntry>(StringComparer.Ordinal);
        const string entry = "discovery/entry";
        string Reply(NpcDiscoveryEntry row) => "discovery/reply/" + row.ChoiceId;
        string Result(NpcDiscoveryEntry row) => "discovery/result/" + row.ChoiceId;
        string ItemName(string id) => working.Items.FirstOrDefault(item => item.Id == id)?.Name ?? (id.Length == 0 ? "Choose an item" : id);
        void Refresh()
        {
            keys.Clear();
            var cards = new List<CanvasCard> { new(entry,"NPC",npc.Name,npc.Greeting,NpcBlue,Badge:"START") };
            var links = new List<CanvasLink>();
            foreach (var row in rows)
            {
                var reply = Reply(row); var result = Result(row);
                keys[reply]=row; keys[result]=row;
                cards.Add(new(reply,"PLAYER REPLY",row.Label,$"If carrying {row.Quantity} × {ItemName(row.ItemDefinitionId)}",ReplyMint));
                cards.Add(new(result,"DISCOVER NPC",NpcName(row.TargetNpcId),row.Text,QuestGold));
                links.Add(new(entry,reply)); links.Add(new(reply,result));
            }
            graph.SetContent(cards,links);
        }
        void Show(string? key)
        {
            inspector.Children.Clear();
            if(key is null || !keys.TryGetValue(key, out var row))
            {
                InspectorHeading(inspector,"Item possession dialogue",NpcBlue);
                inspector.Children.Add(Hint("Add a conditional player reply. The server checks the item in the character's bag, leaves it in their inventory, and reveals the selected NPC."));
                if (npc.Id == "merrick_copperkeg") inspector.Children.Add(Hint("Merrick's regular Wanted Board conversation remains a built-in Tavern service. This graph contains his editable item-triggered dialogue."));
                inspector.Children.Add(Buttons(Button("+ Conditional reply",AddReply)));
            }
            else
            {
                inspector.DataContext=row;
                InspectorHeading(inspector,"Conditional player reply",ReplyMint);
                inspector.Children.Add(DialogueField("What the player says",nameof(NpcDiscoveryEntry.Label),multiline:true));
                var type=new ComboBox { ItemsSource=new[] { DialogueConditions.Item },SelectedIndex=0,IsEditable=false };
                System.Windows.Automation.AutomationProperties.SetName(type,"Condition type");
                inspector.Children.Add(Labeled("Condition type",type));
                var itemLabel=new TextBlock { Text=ItemName(row.ItemDefinitionId),TextWrapping=TextWrapping.Wrap };
                inspector.Children.Add(Labeled("Required item",itemLabel));
                inspector.Children.Add(Buttons(Button("Choose item",() =>
                {
                    if (ChooseRecord("Choose required item",working.Items) is Item item)
                    { row.ItemDefinitionId=item.Id; itemLabel.Text=item.Name; Refresh(); }
                })));
                inspector.Children.Add(Field("Quantity",nameof(NpcDiscoveryEntry.Quantity)));
                inspector.Children.Add(Hint("The item is not consumed."));
                InspectorHeading(inspector,"Dialogue and discovery",QuestGold);
                inspector.Children.Add(DialogueField("NPC response",nameof(NpcDiscoveryEntry.Text),multiline:true));
                var targetLabel=new TextBlock { Text=NpcName(row.TargetNpcId),TextWrapping=TextWrapping.Wrap };
                inspector.Children.Add(Labeled("Discovered NPC",targetLabel));
                inspector.Children.Add(Buttons(Button("Choose NPC",() =>
                {
                    if(ChooseRecord("Choose an Instance NPC",working.Npcs.Where(candidate=>candidate.Id!=npc.Id).ToArray()) is Npc target)
                    { row.TargetNpcId=target.Id; targetLabel.Text=target.Name; Refresh(); }
                })));
                inspector.Children.Add(Field("Along road (metres)",nameof(NpcDiscoveryEntry.AlongRoadMeters)));
                inspector.Children.Add(Field("Roadside offset (metres)",nameof(NpcDiscoveryEntry.SideOffsetMeters)));
                inspector.Children.Add(Buttons(Button("Remove reply",() => Remove(key))));
            }
            inspector.Children.Add(Hint("Save rules to keep your changes. Export the catalogue to server/IRLMMO.Core/Gameplay/NpcDiscoveries.json and rebuild to publish them."));
        }
        void AddReply()
        {
            if(!CommitEdits())return;
            var row=new NpcDiscoveryEntry { SourceNpcId=npc.Id,ChoiceId=NewId("discovery"),Label="New conditional reply" };
            rows.Add(row); all.Add(row); Refresh(); graph.Select(Reply(row)); graph.FocusCard(Reply(row));
        }
        void Remove(string key)
        {
            if(!keys.TryGetValue(key,out var row))return;
            if(MessageBox.Show(EditorDialogOwner,"Remove this discovery reply?","Remove reply",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            all.Remove(row); rows.Remove(row); Refresh(); graph.Select(entry);
        }
        void Save(bool export)
        {
            try
            {
                if(!CommitEdits())return;
                if (all.Any(row => string.IsNullOrWhiteSpace(row.SourceNpcId) || string.IsNullOrWhiteSpace(row.ItemDefinitionId) ||
                    row.Quantity<1 || string.IsNullOrWhiteSpace(row.ChoiceId) || string.IsNullOrWhiteSpace(row.Label) ||
                    string.IsNullOrWhiteSpace(row.Text) || string.IsNullOrWhiteSpace(row.TargetNpcId) ||
                    !double.IsFinite(row.AlongRoadMeters) || !double.IsFinite(row.SideOffsetMeters) ||
                    row.AlongRoadMeters is <25 or >400 || row.SideOffsetMeters is <0 or >50) ||
                    all.Select(row=>(row.SourceNpcId,row.ChoiceId)).Distinct().Count()!=all.Count)
                    throw new InvalidDataException("Complete every rule with a valid item, quantity, response, discovered NPC and distances.");
                if(rows.Any(row=>!working.Items.Any(item=>item.Id==row.ItemDefinitionId) || !working.Npcs.Any(target=>target.Id==row.TargetNpcId)))
                    throw new InvalidDataException("Choose the required item and target NPC from the current catalogue. Pull current server content if they are missing.");
                var payload=JsonSerializer.Serialize(all,json);
                if(export)
                {
                    var dialog=new SaveFileDialog { FileName="NpcDiscoveries.json",Filter="NPC discoveries|*.json" };
                    if(dialog.ShowDialog(EditorDialogOwner)!=true)return;
                    File.WriteAllText(dialog.FileName,payload);
                }
                File.WriteAllText(path,payload);
                graph.SetMessage(export?"Exported server discovery catalogue.":"Discovery rules saved.");
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException)
            { graph.SetMessage(ex.Message); }
        }
        graph.SelectionChanged += Show;
        graph.DeleteRequested += Remove;
        graph.LinkRequested += (_,_) => "Discovery routes are generated from the required item and target NPC.";
        inspector.AddHandler(Binding.SourceUpdatedEvent,new EventHandler<DataTransferEventArgs>((_,_)=>Refresh()));
        var page=GraphPage(graph,inspector,GraphSurface.Control("+ Conditional reply",AddReply),
            GraphSurface.Control("Save rules",()=>Save(false)),GraphSurface.Control("Export for server",()=>Save(true)));
        Refresh(); graph.Select(rows.Count>0?Reply(rows[0]):entry);
        return page;
    }
}
