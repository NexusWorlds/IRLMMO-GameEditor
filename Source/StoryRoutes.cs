using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
namespace IRLMMO.GameEditor;

internal static class StoryRoutes
{
    internal static DungeonObject? Preset(DungeonDefinition map){
        var assembly=typeof(StoryRoutes).Assembly;
        foreach(var name in assembly.GetManifestResourceNames().Where(n=>n.StartsWith("StoryRoutes."))){
            using var stream=assembly.GetManifestResourceStream(name)!;
            var actor=JsonSerializer.Deserialize<DungeonObject>(stream,JsonSerializerOptions.Web)!;
            if(map.Stories?.Any(p=>p.Book==actor.Group)==true)return actor;
        }
        return null;
    }
    internal static string? Validate(DungeonDefinition map,DungeonObject guide){
        if(map.Kind!=MapKind.Dungeon||guide.Kind!=DungeonObjectKind.Npc||guide.BlocksMovement||guide.Interactable||
            string.IsNullOrWhiteSpace(guide.Id)||map.Objects.Any(o=>o.Id==guide.Id)||map.Stories?.Any(p=>p.Book==guide.Group)!=true)
            return "Choose an escort linked to a story book on this dungeon.";
        if(guide.Patrol==null)return "Add a waypoint to the story escort or remove the escort.";
        guide.Patrol.Path(map,guide,out var problem);
        return problem==null?null:guide.Name+" - "+problem;
    }
}
public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        void EscortTools(StackPanel panel,DungeonDefinition d){
            if(d.Kind!=MapKind.Dungeon)return;
            void Show(DungeonObject guide){
                Mode(Tool.Select);selectedObject=null;selected=guide.Cell;inspectorTab=9;
                RenderInspector();canvas.CenterOn(guide.Cell);
            }
            if(d.Escort is {} existing){
                panel.Children.Add(owner.Label(existing.Name+" - "+existing.Group));
                panel.Children.Add(Buttons(owner.Button("Edit escort route",()=>Show(existing)),owner.Button("Remove escort",()=>{
                    if(MessageBox.Show(owner,"Remove this route and its stop dialogue? Journal pages will stay.","Remove escort",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                    d.Escort=null;Mode(Tool.Select);Changed();RenderInspector();
                })));
                return;
            }
            if(StoryRoutes.Preset(d) is {} preset){
                panel.Children.Add(owner.Button("Add "+preset.Name+" escort route",()=>{
                    d.Escort=preset;
                    if(StoryRoutes.Validate(d,preset) is {} error){d.Escort=null;status.Text=error;return;}
                    Changed();Show(preset);
                }));
            }
            if(d.Stories is not {Length:>0})return;
            var books=d.Stories.Select(p=>p.Book).Distinct().ToArray();
            var book=new ComboBox{ItemsSource=books,SelectedIndex=0,Margin=new Thickness(4)};
            panel.Children.Add(owner.Hint("Custom escort from the selected floor tile. Use a book with a guide in the Progress layout."));
            panel.Children.Add(book);
            panel.Children.Add(owner.Button("Start custom escort here",()=>{
                if(selected is not {} cell||!d.IsWalkable(cell)){status.Text="Select an open floor tile first.";return;}
                var actor=new DungeonObject{Id="guide_"+Guid.NewGuid().ToString("N"),Kind=DungeonObjectKind.Npc,
                    Name="Story guide",Group=books[book.SelectedIndex],Cell=cell};
                d.Escort=actor;Changed();Show(actor);Mode(Tool.Waypoint);
            }));
        }
    }
}
