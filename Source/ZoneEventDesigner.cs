using IRLMMO.Activities;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal static class ZoneEventDesigner
{
    internal static void Validate(DungeonDefinition map,DungeonProject project){
        if(map.WorldEvents is not {Length:>0} sites)return;
        if(map.Kind!=MapKind.AdventureZone)throw new InvalidDataException("World event sites require an adventure zone.");
        ZoneEventSite.Validate(sites,map.Width,map.Height,map.Zone!.HardCap);
        var blocked=map.Objects.SelectMany(o=>o.Footprint(o.Cell)).ToHashSet();
        foreach(var site in sites){
            if(new[]{map.Entrance,map.Exit}.Any(p=>p is {} c&&site.Contains(c.X,c.Y))||
                map.Objects.Any(o=>(o.Interactable||o.Kind!=DungeonObjectKind.Prop)&&o.Footprint(o.Cell).Any(c=>site.Contains(c.X,c.Y)))||
                map.ProjectSite is {} tree&&tree.X<site.X+site.Width&&tree.X+tree.Width>site.X&&tree.Y<site.Y+site.Height&&tree.Y+tree.Height>site.Y)
                throw new InvalidDataException(site.Name+" overlaps an entrance, exit, project or gameplay object.");
            var cells=site.Clearing(map.Width,map.Height,(x,y)=>map.IsWalkable(new(x,y))&&!blocked.Contains(new(x,y)));
            if(project.Workspace?.EventOptions is {Length:>0} catalog){
                if(site.Events?.Any(id=>!catalog.Any(e=>e.Id==id))==true)
                    throw new InvalidDataException(site.Name+" references an unavailable event. Review the event list.");
                var eligible=catalog.Where(e=>site.Includes(e.Id)).ToArray();
                if(!eligible.Any(e=>e.Capacity<=cells.Length/4)||site.Events!=null&&eligible.Any(e=>e.Capacity>cells.Length/4))
                    throw new InvalidDataException("Enlarge "+site.Name+" for the selected event waves.");
            }
        }
    }
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        ZoneEventSite? placingSite;
        string? placingMap;
        void EventSites(StackPanel panel,DungeonDefinition map){
            panel.Children.Add(owner.Label("World event POIs"));
            panel.Children.Add(owner.Hint("These clearings stay walkable. Event timing is shared across instances. Each instance fights its own waves."));
            panel.Children.Add(owner.Button("+ World Event POI",()=>EditSite(map,null)));
            foreach(var site in map.WorldEvents??[]){
                panel.Children.Add(owner.Label($"{site.Name}   {site.Width} × {site.Height}   ({site.X}, {site.Y})"+(site.Enabled?"":"   Off")));
                panel.Children.Add(Buttons(owner.Button("Edit",()=>EditSite(map,site)),owner.Button("Move",()=>StartPlace(map,site)),owner.Button("Remove",()=>{
                    var kept=map.WorldEvents!.Where(s=>s.Id!=site.Id).ToArray();
                    map.WorldEvents=kept.Length==0?null:kept;Changed();Mode(Tool.Select);RenderInspector();
                })));
            }
        }
        void StartPlace(DungeonDefinition map,ZoneEventSite site){
            placingSite=site;placingMap=map.Id;Mode(Tool.WorldEvent);
            status.Text=$"Click the centre of the {site.Width} × {site.Height} event site. Leave room on all sides.";
        }
        void PlaceEventSite(DungeonDefinition map,DungeonCell cell){
            if(placingSite is not {} site||placingMap!=map.Id){Mode(Tool.Select);return;}
            if(!SaveSite(map,site with{X=cell.X-site.Width/2,Y=cell.Y-site.Height/2}))return;
            placingSite=null;Mode(Tool.Select);RenderInspector();
        }
        bool SaveSite(DungeonDefinition map,ZoneEventSite site){
            var prior=map.WorldEvents;
            map.WorldEvents=[..(prior??[]).Where(s=>s.Id!=site.Id),site];
            try{ZoneEventDesigner.Validate(map,Project);}
            catch(InvalidDataException ex){map.WorldEvents=prior;status.Text=ex.Message;return false;}
            Changed();status.Text=site.Name+" saved to this map.";return true;
        }
        void EditSite(DungeonDefinition map,ZoneEventSite? previous){
            var site=previous??new ZoneEventSite(Guid.NewGuid().ToString("N"),"World event "+((map.WorldEvents?.Length??0)+1),0,0);
            var body=new StackPanel{Margin=new Thickness(18)};
            foreach(var type in new[]{typeof(TextBox),typeof(ComboBox),typeof(Button),typeof(TextBlock)})body.Resources[type]=owner.FindResource(type);
            var dialog=new Window{Title="World Event POI",Width=480,SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height*.9,
                Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background = WebsiteTheme.Card,
                Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
            TextBox Field(string title,string value){
                var box=new TextBox{Text=value};
                body.Children.Add(owner.Labeled(title,box));return box;
            }
            var name=Field("Site name",site.Name);
            var w=Field("Width in tiles (minimum 12)",site.Width.ToString());
            var h=Field("Height in tiles (minimum 12)",site.Height.ToString());
            var minimum=Field("Minimum active players in this instance",site.MinimumPlayers.ToString());
            var codes=new[]{"natural","half","always"};
            var cadence=new ComboBox{ItemsSource=new[]{"Overworld frequency","Half the usual chance","Every opportunity"},SelectedIndex=Array.IndexOf(codes,site.Frequency)};
            body.Children.Add(owner.Labeled("Spawn frequency",cadence));
            var enabled=new CheckBox{Content="Enabled",IsChecked=site.Enabled,Margin=new Thickness(0,10,0,8)};
            body.Children.Add(enabled);
            var all=new CheckBox{Content="All eligible events, including future additions",IsChecked=site.Events==null};
            body.Children.Add(all);
            var list=new StackPanel{Margin=new Thickness(14,8,0,8),IsEnabled=site.Events!=null};
            all.Click+=(_,_)=>list.IsEnabled=all.IsChecked!=true;
            body.Children.Add(list);
            foreach(var option in Project.Workspace?.EventOptions??[])
                list.Children.Add(new CheckBox{Content=option.Name+"   /   up to "+option.Capacity+" enemies",Tag=option.Id,IsChecked=site.Includes(option.Id),Margin=new Thickness(0,4,0,2)});
            if(list.Children.Count==0)list.Children.Add(owner.Hint("Sync with Server 772 or later for individual event choices."));
            var note=owner.Hint("Keep entrances and regular encounters outside the clearing. Walkable terrain and decoration are allowed.");
            body.Children.Add(note);
            body.Children.Add(owner.Button(previous==null?"Place on map":"Apply",()=>{
                var ids=list.Children.OfType<CheckBox>().Where(c=>c.IsChecked==true).Select(c=>(string)c.Tag).ToArray();
                if(!int.TryParse(w.Text,out int width)||!int.TryParse(h.Text,out int height)||!int.TryParse(minimum.Text,out int players)||cadence.SelectedIndex<0){
                    note.Text="Enter whole numbers for size and player count.";return;
                }
                var next=site with{Name=name.Text.Trim(),Width=width,Height=height,Enabled=enabled.IsChecked==true,MinimumPlayers=players,
                    Frequency=codes[cadence.SelectedIndex],Events=all.IsChecked==true?null:ids};
                try{ZoneEventSite.Validate([next],map.Width,map.Height,map.Zone!.HardCap);}
                catch(InvalidDataException ex){note.Text=ex.Message;return;}
                if(previous!=null&&!SaveSite(map,next)){note.Text=status.Text;return;}
                dialog.Close();
                if(previous==null)StartPlace(map,next);else RenderInspector();
            }));
            dialog.ShowDialog();
        }
    }
}
