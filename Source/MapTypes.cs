using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

internal enum MapKind { Dungeon, AdventureZone, Event, Arena }

public sealed partial class DungeonDefinition
{
    // Omitted on old sources so simply opening the catalogue never changes a release hash.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? EventMap {get;set;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? EventCombat {get;set;}
    internal MapKind Kind => Arena!=null ? MapKind.Arena : Zone==null ? MapKind.Dungeon :
        (EventMap ?? (Id is "frostlight_bellrunner" or "frostlight_market_preview")) ? MapKind.Event : MapKind.AdventureZone;
    internal bool HasCombat => Encounters.Count!=0 || Objects.Any(o=>o.Kind==DungeonObjectKind.Enemy);
    internal bool CombatTools => Kind switch {MapKind.Event=>EventCombat??HasCombat, MapKind.Arena=>false, _=>true};
    internal bool HasTab(int index)=> index switch {
        3=>CombatTools, 5 or 7=>Kind==MapKind.Dungeon, 2 or 4 or 6 or 9=>Arena==null,
        8=>Kind is MapKind.Event or MapKind.Arena || ProjectSite!=null, _=>true
    };
    internal string? ChangeType(MapKind type,DungeonProject project)
    {
        if(type==Kind)return null;
        if(Stories is {Length:>0} && (type==MapKind.Arena || type!=MapKind.Dungeon && Stories.Any(p=>p.Trigger=="complete")))
            return "Remove incompatible story triggers before changing the map type.";
        if(WorldEvents is {Length:>0})return "Remove the world event sites before changing map type.";
        bool shared=type is MapKind.AdventureZone or MapKind.Event;
        if((shared!=(Zone!=null)||type==MapKind.Arena) && MapTravel.Routes(this,project).Any())
            return "Remove incoming and outgoing map links before changing access.";
        if(Kind==MapKind.Dungeon&&(RewardGold>0||RewardExperience>0||Rewards.Count>0||PartyPolicy!=null||UnlockQuestId.Length>0))
            return "Clear dungeon rewards, unlock quest and custom party rules before changing type.";
        if(Arena!=null && Objects.Any(o=>o.ArenaRole!=null))
            return "Remove match markers before leaving Arena. Duplicate the map to keep a copy.";
        if(type==MapKind.Arena){
            if(ProjectSite!=null||Encounters.Count>0||Rules.Count>0||Rooms.Count>0||
                Objects.Any(o=>o.Kind!=DungeonObjectKind.Prop||o.Interactable||o.InteractionVisual!=null||o.Scale!=1))
                return "Arena supports terrain and plain props at 1x. Remove incompatible placements, rooms and rules first.";
            if(Tiles.Count==0&&Objects.Count==0&&Entrance==null&&Exit==null){Width=32;Height=24;}
            else if(Width is <12 or >64||Height is <12 or >64)
                return "Resize the map to 12–64 tiles per side first. Existing tiles will not be cropped.";
        }
        Zone=shared?Zone??new():null;
        if(shared)ExplorationEnabled=true;
        EventMap=shared?type==MapKind.Event:null;
        EventCombat=type==MapKind.Event?HasCombat:null;
        Arena=type==MapKind.Arena?new(){Rows=[]}:null;
        return null;
    }
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private bool showProjectTools;
        private static ComboBox TypePicker(MapKind kind)=>new(){
            ItemsSource=new[]{"Dungeon","Adventure Zone","Event","Arena"},SelectedIndex=(int)kind
        };
        private void NewMap()
        {
            var name=new TextBox{Text="New map",MaxLength=80};
            var kind=TypePicker(MapKind.Dungeon);
            var preset=new CheckBox{Content="Start from Snowgrounds",Visibility=Visibility.Collapsed};
            kind.SelectionChanged+=(_,_)=>preset.Visibility=kind.SelectedIndex==(int)MapKind.Arena?Visibility.Visible:Visibility.Collapsed;
            var form=new StackPanel{Children={owner.Labeled("Map name",name),owner.Labeled("Map type",kind),preset}};
            if(!Prompt("New Map",form,()=>!string.IsNullOrWhiteSpace(name.Text)&&kind.SelectedIndex>=0&&
                (kind.SelectedIndex!=(int)MapKind.Arena||name.Text.Trim().Length<=40),"Create map"))return;
            StopPreview();
            var type=(MapKind)kind.SelectedIndex;
            if(type==MapKind.Arena&&preset.IsChecked==true){NewArena(name.Text.Trim());return;}
            var next=new DungeonDefinition{Id=Id(),Name=name.Text.Trim()};
            if(next.ChangeType(type,Project) is {} error){status.Text=error;return;}
            Project.Dungeons.Add(next);
            MarkDraftChanged();
            RefreshMaps(next);
        }
        private void MapTypeSettings(StackPanel panel,DungeonDefinition d)
        {
            var kind=TypePicker(d.Kind);
            panel.Children.Add(owner.Labeled("Map type",kind));
            kind.SelectionChanged+=(_,_)=>{
                if(kind.SelectedIndex<0||map!=d||kind.SelectedIndex==(int)d.Kind)return;
                if(d.ChangeType((MapKind)kind.SelectedIndex,Project) is {} error){
                    kind.SelectedIndex=(int)d.Kind;status.Text=error;return;
                }
                Mode(Tool.Select);activeRule=null;activeEncounterId=null;inspectorTab=0;
                Changed();RenderInspector();
            };
            if(d.Kind is MapKind.Dungeon or MapKind.AdventureZone && d.ProjectSite==null)
                panel.Children.Add(owner.Button("Add seasonal project…",()=>{showProjectTools=true;inspectorTab=8;RenderInspector();}));
            if(d.Zone is {} z){
                panel.Children.Add(owner.Hint("Shared instances. New arrivals shift to another instance at the soft cap. The hard cap is the absolute limit."));
                var soft=new TextBox{Text=z.SoftCap.ToString()};
                var hard=new TextBox{Text=z.HardCap.ToString()};
                var entry=new CheckBox{Content="List as entrance",IsChecked=z.Entry};
                panel.Children.Add(owner.Labeled("Soft cap",soft));
                panel.Children.Add(owner.Labeled("Hard cap",hard));
                panel.Children.Add(entry);
                panel.Children.Add(owner.Button("Apply instance settings",()=>{
                    if(!int.TryParse(soft.Text,out int s)||!int.TryParse(hard.Text,out int h)||s<1||h is <5 or >50||s>h){
                        status.Text="Use a hard cap of 5–50 and a soft cap of 1 through the hard cap.";return;}
                    var updated=new AdventureZone(s,h,entry.IsChecked==true);
                    if(d.Zone!=updated){d.Zone=updated;Changed();}
                    status.Text="Instance settings applied to "+d.Name+".";
                }));
                if(d.Kind==MapKind.Event){
                    var combat=new CheckBox{Content="Enable combat tools",IsChecked=d.CombatTools,Margin=new Thickness(0,6,0,6)};
                    combat.Click+=(_,_)=>{
                        if(combat.IsChecked!=true&&d.HasCombat){combat.IsChecked=true;status.Text="Remove enemies and encounters first.";return;}
                        d.EventCombat=combat.IsChecked==true;Mode(Tool.Select);Changed();RenderInspector();
                    };
                    panel.Children.Add(combat);
                    panel.Children.Add(owner.Button("Event tools",()=>{inspectorTab=8;RenderInspector();}));
                }
                if(d.Kind==MapKind.AdventureZone)EventSites(panel,d);
                if(d.CombatTools)panel.Children.Add(owner.Hint("Enemies scale to the active class. Difficulty and stat overrides still apply."));
            }else if(d.Arena!=null){
                panel.Children.Add(owner.Hint("Snowball Fight uses match rules and team sizes. Choose 12–64 tiles per side."));
                panel.Children.Add(owner.Button("Arena tools and queues",()=>{inspectorTab=8;RenderInspector();}));
            }else panel.Children.Add(owner.Hint("Private party instance. Enemy placements use fixed levels. The recommended range guides party selection."));
            if(d.Arena==null) StoryTools(panel,d);
        }
    }
}
