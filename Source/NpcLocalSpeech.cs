using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public sealed partial class Npc
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string[]? LocalRemarks {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public int? SpeechIntervalSeconds {get;set;}
}

public partial class MainWindow
{
    static string[] Remarks(string text)=>text.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);

    FrameworkElement LocalSpeechEditor(Npc npc)
    {
        var panel=new StackPanel{Margin=new Thickness(8)};
        TextBox Lines(string title,string[] lines){
            panel.Children.Add(Hint(title));
            var field=new TextBox{Text=string.Join(Environment.NewLine,lines),AcceptsReturn=true,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=120,MaxHeight=230,
                TextWrapping=TextWrapping.Wrap,Padding=new Thickness(6)};
            panel.Children.Add(field);
            return field;
        }
        if(npc.Id!="merrick_copperkeg"){
            panel.Children.Add(Hint("Nearby players hear a random line in /say while this NPC is on a dungeon or adventure map. Speech pauses during conversation. Leave empty for silence. Apply the NPC changes, save the draft and republish every affected map, including the event if seasonal."));
            panel.Children.Add(Hint("Time between remarks in seconds (5 to 600). The first line starts within a few seconds. Players within six tiles with a clear view can hear it."));
            var interval=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,4,0,8)};
            var value=new TextBox{Text=(npc.SpeechIntervalSeconds??35).ToString(),Padding=new Thickness(5)};
            void Timing(){
                bool valid=int.TryParse(value.Text,out int seconds)&&seconds is >=5 and <=600;
                value.Foreground=valid?System.Windows.Media.Brushes.Black:System.Windows.Media.Brushes.Firebrick;
                npc.SpeechIntervalSeconds=valid?(seconds==35?null:seconds):0;
                draftDirty=true;
            }
            value.TextChanged+=(_,_)=>Timing();
            interval.Children.Add(value);
            interval.Children.Add(Button("Reset to 35 seconds",()=>value.Text="35"));
            panel.Children.Add(interval);
            var field=Lines("One line per remark. Up to 64 lines, 160 characters each.",npc.LocalRemarks??[]);
            var notice=new TextBlock{TextWrapping=TextWrapping.Wrap};
            panel.Children.Add(notice);
            void Update(){
                var lines=Remarks(field.Text);
                notice.Text=lines.Length>64||lines.Any(l=>l.Length>160)?"Shorten the list or long lines before exporting.":$"{lines.Length} lines";
            }
            field.TextChanged+=(_,_)=>{var lines=Remarks(field.Text);npc.LocalRemarks=lines.Length==0?null:lines;draftDirty=true;Update();};
            Update();
            return new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }

        panel.Children.Add(Hint("Merrick Copperkeg  ·  Tavern /say. One remark per line. {name} becomes the visitor's name. Keep at least one line per group. In a mercenary exchange, the part after | is Merrick's reply."));
        var path=Path.Combine(AppContext.BaseDirectory,"Mercenaries.json");
        using var source=typeof(MainWindow).Assembly.GetManifestResourceStream("MerrickDefaults.json")!;
        var defaults=JsonNode.Parse(source)!.AsObject();
        if(!File.Exists(path)){panel.Children.Add(Hint("Restore Mercenaries.json beside the editor to edit tavern settings."));return new ScrollViewer{Content=panel};}
        var initial=JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var groups=initial["bartenderLines"] as JsonObject??defaults;
        var fields=new Dictionary<string,TextBox>();
        var replies=new Dictionary<string,TextBox>();
        var buttons=new WrapPanel();
        panel.Children.Add(buttons);
        var message=new TextBlock{TextWrapping=TextWrapping.Wrap};
        panel.Children.Add(message);
        panel.Children.Add(Hint("Save tavern lines updates this editor's Mercenaries.json separately from your map draft. Export that file to server/IRLMMO.Core/Party/Mercenaries.json and rebuild the API to publish."));
        foreach(var (id,title) in new[]{("house","General chatter"),("guests","Visitors"),("atBoard","Wanted board"),("atBar","At the bar"),("withPet","Visitors with pets")})
            fields[id]=Lines(title,(groups[id]??defaults[id])!.Deserialize<string[]>()!);
        foreach(var entry in initial["roster"]!.AsArray())
            replies[entry!["role"]!.ToString()]=Lines(entry["name"]+"  |  Merrick",entry["lines"]!.Deserialize<string[]>()!);
        void Save(bool export){
            try{
                var data=JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                if(!JsonNode.DeepEquals(initial["bartenderLines"],data["bartenderLines"])||!JsonNode.DeepEquals(initial["roster"],data["roster"]))
                    throw new InvalidDataException("Tavern settings changed. Reopen Merrick before saving.");
                var lines=new JsonObject();
                foreach(var (key,box) in fields){
                    var rows=Remarks(box.Text);
                    if(rows.Length is <1 or >100||rows.Any(s=>s.Length>160))throw new InvalidDataException(key+" needs 1–100 lines up to 160 characters.");
                    lines[key]=JsonSerializer.SerializeToNode(rows);
                }
                data["bartenderLines"]=lines;
                foreach(var entry in data["roster"]!.AsArray()){
                    var rows=Remarks(replies[entry!["role"]!.ToString()].Text);
                    if(rows.Length is <1 or >100||rows.Any(s=>s.Length>240||s.Count(c=>c=='|')>1||s.StartsWith('|')))
                        throw new InvalidDataException("Use 1–100 exchanges per mercenary, up to 240 characters with one optional | reply.");
                    entry["lines"]=JsonSerializer.SerializeToNode(rows);
                }
                var text=data.ToJsonString(new JsonSerializerOptions{WriteIndented=true});
                File.WriteAllText(path,text);
                initial=data;
                message.Text="Saved "+path;
                if(export){
                    var dialog=new SaveFileDialog{FileName="Mercenaries.json",Filter="Tavern settings|*.json"};
                    if(dialog.ShowDialog(this)==true){File.WriteAllText(dialog.FileName,text);message.Text="Exported "+dialog.FileName;}
                }
            }catch(Exception ex){message.Text=ex.Message;}
        }
        buttons.Children.Add(Button("Save tavern lines",()=>Save(false)));
        buttons.Children.Add(Button("Export for server",()=>Save(true)));
        return new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
}
