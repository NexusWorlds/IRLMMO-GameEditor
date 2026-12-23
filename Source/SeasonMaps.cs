using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IRLMMO.Activities;

namespace IRLMMO.GameEditor;

internal partial class SeasonWorkspace
{
    sealed record MapOption(string Id,string Name);
    bool changingMaps;

    void ShowNonMapLinks()=>Links.ItemsSource=doc.Links.Where(l=>l.Kind!="Dungeon").ToArray();
    void InitSeasonMaps(){
        Tabs.SelectionChanged+=(_,e)=>{if(e.OriginalSource==Tabs&&MapsTab.IsSelected)RefreshSeasonMaps();};
        MapSearch.TextChanged+=(_,_)=>RefreshSeasonMaps(searchOnly:true);
        EntryPicker.SelectionChanged+=(_,_)=>{
            if(!changingMaps&&EntryPicker.SelectedItem is MapOption entry)
                SaveMapChoices(doc.Plan with{Entry=entry.Id});
        };
        TreePicker.SelectionChanged+=(_,_)=>{
            if(!changingMaps&&TreePicker.SelectedItem is MapOption tree)
                SaveMapChoices(doc.Plan with{ProjectMap=tree.Id});
        };
    }

    void SaveMapChoices(SeasonMapPlan plan){
        var published=Publications.GetValueOrDefault(doc.Id)?.Event;
        var baseline=published?.Plan??SeasonMapPlan.Defaults(doc.Id);
        var next=plan.Replace(plan.Maps,plan.Entry,plan.ProjectMap,baseline);
        if(WorkspaceState.Hash(next)==WorkspaceState.Hash(baseline)){
            doc.MapPlan=published?.MapPlan;
            if(doc.MapPlan==null && doc.Id=="frostlight"&&!doc.Links.Any(l=>l.Kind=="Dungeon"))
                doc.Links.InsertRange(0,Festival().Links.Where(l=>l.Kind=="Dungeon"));
        }else doc.MapPlan=next;
        if(doc.MapPlan!=null)doc.Links.RemoveAll(l=>l.Kind=="Dungeon");
        dirty=true;
        UpdateSeasonHeader();
        RefreshSeasonMaps();
    }

    void RefreshSeasonMaps(bool searchOnly=false){
        if(changingMaps||!MapsTab.IsSelected)return;
        changingMaps=true;
        try{
            var plan=doc.Plan;
            var catalogue=ArenaProject?.Invoke()??new DungeonProject();
            var maps=catalogue.Dungeons.Where(d=>d.Arena==null).OrderBy(d=>d.Name).ToArray();
            var selected=plan.Maps.ToDictionary(m=>m.Id);
            var options=maps.Where(d=>d.Zone!=null&&selected.ContainsKey(d.Id))
                .Select(d=>new MapOption(d.Id,d.Name+"  ·  "+d.Id)).ToArray();
            EntryPicker.ItemsSource=options;
            EntryPicker.SelectedValue=plan.Entry;
            TreeLocation.Visibility=doc.Id=="frostlight"&&doc.Project!=null?Visibility.Visible:Visibility.Collapsed;
            TreePicker.ItemsSource=options.Where(o=>maps.Any(m=>m.Id==o.Id&&m.ProjectSite?.Key==doc.Project?.Key&&m.ProjectSite!=null)).ToArray();
            TreePicker.SelectedValue=plan.ProjectMap;
            MatchLocation.Visibility=Visibility.Visible;
            ArenaLink.Content="Arena queues…";
            MapRows.Children.Clear();
            foreach(var id in plan.Ids.Concat(maps.Select(m=>m.Id)).Distinct()){
                var map=maps.FirstOrDefault(m=>m.Id==id);
                var item=selected.GetValueOrDefault(id);
                string kind=map?.Kind==MapKind.AdventureZone?"Adventure Zone":map?.Kind.ToString()??"Missing";
                string name=map?.Name??"Unavailable map";
                if(!(name+" "+kind+" "+id).Contains(MapSearch.Text.Trim(),StringComparison.OrdinalIgnoreCase))continue;
                var row=new DockPanel{LastChildFill=true};
                var access=new ComboBox{ItemsSource=new[]{"Seasonal","Permanent"},SelectedIndex=item?.Permanent==true?1:0,
                    IsEnabled=item!=null&&map!=null,Width=116,VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(5)};
                DockPanel.SetDock(access,Dock.Right);
                row.Children.Add(access);
                var labels=new StackPanel();
                labels.Children.Add(new TextBlock{Text=name,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
                labels.Children.Add(new TextBlock{Text=kind+"  ·  "+id,Foreground=Brushes.SlateGray,TextWrapping=TextWrapping.Wrap});
                var include=new CheckBox{Content=labels,IsChecked=item!=null,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=id};
                row.Children.Add(include);
                MapRows.Children.Add(new Border{Child=row,Background=item!=null?new SolidColorBrush(Color.FromRgb(225,241,239)):Brushes.White,
                    Padding=new Thickness(6,2,10,2),Margin=new Thickness(0,0,3,4),CornerRadius=new CornerRadius(4)});
                include.Click+=(_,_)=>{
                    var updated=include.IsChecked==true?plan.Maps.Append(new(id)).ToArray():plan.Maps.Where(m=>m.Id!=id).ToArray();
                    bool Remains(string? key)=>updated.Any(m=>m.Id==key);
                    var entry=Remains(plan.Entry)?plan.Entry:updated.FirstOrDefault(m=>options.Any(o=>o.Id==m.Id)||m.Id==id&&map?.Zone!=null)?.Id;
                    var tree=Remains(plan.ProjectMap)?plan.ProjectMap:null;
                    if(tree==null&&doc.Project!=null&&Remains(id)&&map?.ProjectSite?.Key==doc.Project.Key)tree=id;
                    SaveMapChoices(plan with{Maps=updated,Entry=entry,ProjectMap=tree});
                };
                access.SelectionChanged+=(_,_)=>{
                    if(changingMaps||item==null||access.SelectedIndex<0)return;
                    SaveMapChoices(plan with{Maps=plan.Maps.Select(m=>m.Id==id?m with{Permanent=access.SelectedIndex==1}:m).ToArray()});
                };
            }
            if(MapRows.Children.Count==0)MapRows.Children.Add(new TextBlock{Text="No matching maps. Check the search or sync the map catalogue."});
            if(!searchOnly)MapSummary.Text=FestivalMapUpload.Summary(doc,catalogue);
        }finally{changingMaps=false;}
    }
}
