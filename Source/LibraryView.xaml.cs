using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace IRLMMO.GameEditor;

public partial class LibraryView : UserControl
{
    internal readonly WorkshopActor AnimatedPreview=new(){Foot=.5};
    private AuditRow[] rows=[];
    private bool loading=true, tiles;
    private bool showEarlier=true;
    private static bool Earlier(AuditRow? row)=>row is {Value:AvatarLayer{EarlierVersion:true},UsedBy.Count:0};
    private Action<AuditRow>? accept,follow;
    internal AuditRow? Current {get;private set;}
    internal Action<AuditRow?>? Changed;
    internal Button Tool(string label,Action action,bool extra=false)
    {
        var b=new Button{Content=label};
        b.Click+=(_,_)=>action();
        (extra?Extras:Tools).Children.Add(b);
        return b;
    }

    internal LibraryView(string title,IEnumerable<AuditRow> source,Action<AuditRow> choose,Action<AuditRow>? visit=null,
        bool grid=false,string start="All",string? category=null,AuditRow? initial=null,string? type=null)
    {
        InitializeComponent();
        ActorHost.Children.Add(AnimatedPreview);
        Heading.Text=title;
        List.SizeChanged+=(_,args)=>{
            double space=Math.Max(340,args.NewSize.Width-52-SystemParameters.VerticalScrollBarWidth-5);
            List.Columns[1].Width=new DataGridLength(space*.49);
            List.Columns[2].Width=new DataGridLength(space*.27);
            List.Columns[3].Width=new DataGridLength(space*.24);
        };
        rows=source.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Id).ToArray();
        accept=choose;follow=visit;tiles=grid;
        Button mode=null!;mode=Tool(grid?"List view":"Grid view",Toggle);
        if(grid && rows.Any(Earlier)){
            showEarlier=Earlier(initial);
            string Caption()=>showEarlier?"Hide earlier styles":"Show earlier styles";
            Button earlier=null!;
            earlier=Tool(Caption(),()=>{showEarlier=!showEarlier;earlier.Content=Caption();Apply(Current);});
            earlier.ToolTip="Unassigned templates with a newer style of the same name. Assigned styles always remain visible.";
        }
        void Toggle(){tiles=!tiles;mode.Content=tiles?"List view":"Grid view";Apply(Current);}
        Fill(Kind,rows.Select(x=>x.Kind),type??(rows.Select(x=>x.Kind).Distinct().Count()==1?rows.FirstOrDefault()?.Kind:null));
        Usage.ItemsSource=rows.Any(x=>x.Value is AvatarLayer) ? AuditRow.Filters.Concat(["No item use","Unused by items and NPCs","On items","NPC only"]).ToArray() : AuditRow.Filters;
        Usage.SelectedItem=start;
        Options(category);
        Query.TextChanged+=(_,_)=>Apply();
        Kind.SelectionChanged+=(_,_)=>{if(!loading){loading=true;Options();loading=false;Apply();}};
        foreach(var combo in new[]{Category,Usage,Pack})combo.SelectionChanged+=(_,_)=>Apply();
        Clear.Click+=(_,_)=>{loading=true;Kind.SelectedIndex=Usage.SelectedIndex=0;Options();Query.Clear();loading=false;Apply();};
        List.SelectionChanged+=(_,_)=>{if(!loading&&List.SelectedItem is AuditRow row)SelectRow(row);};
        List.MouseDoubleClick+=(_,args)=>{
            if(args.OriginalSource is DependencyObject element && ItemsControl.ContainerFromElement(List,element) is DataGridRow {Item:AuditRow row})choose(row);
        };
        Query.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter&&Current!=null){e.Handled=true;choose(Current);}};
        List.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter&&Current!=null){e.Handled=true;choose(Current);}};
        Accept.Click+=(_,_)=>{if(Current!=null)choose(Current);};
        Motion.SelectionChanged+=(_,_)=>Play();
        Unloaded+=(_,_)=>Stop();
        Loaded+=(_,_)=>{Query.Focus();Play();};
        loading=false;
        Apply(initial);
    }
    private void Fill(ComboBox box,IEnumerable<string> values,string? selected=null){
        var all=values.Where(x=>!string.IsNullOrWhiteSpace(x)&&x!="All").Distinct().OrderBy(x=>x).Prepend("All").ToArray();
        box.ItemsSource=all;box.SelectedIndex=Math.Max(0,Array.IndexOf(all,selected));
    }
    private void Options(string? category=null){
        var subset=rows.Where(r=>Test(Kind,r.Kind)).ToArray();
        Fill(Category,subset.Select(r=>r.Category),category);
        Fill(Pack,subset.Select(r=>r.Pack));
        PackLabel.Text=(Kind.SelectedItem as string??"") switch{
            "Enemy"=>"Faction","Item"=>"Slot","Quest"=>"Class","NPC"=>"Mentor","Ability"=>"Category","LayerLab"=>"Layer group",_=>"Pack / source"};
    }
    private static bool Test(ComboBox combo,string text)=>combo.SelectedIndex<=0||text==combo.SelectedItem as string;
    private void Apply(AuditRow? initial=null)
    {
        if(loading)return;
        loading=true;
        var words=Query.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var visible=rows.Where(r=>(showEarlier||!Earlier(r))&&Test(Kind,r.Kind)&&Test(Category,r.Category)&&Test(Pack,r.Pack)&&r.Matches(Usage.SelectedItem as string??"All")&&
            words.All(w=>r.Keywords.Contains(w,StringComparison.OrdinalIgnoreCase))).ToArray();
        Count.Text=$"{visible.Length:N0} of {rows.Length:N0}";
        Empty.Visibility=visible.Length==0?Visibility.Visible:Visibility.Collapsed;
        List.Visibility=tiles?Visibility.Collapsed:Visibility.Visible;
        Tiles.Visibility=tiles?Visibility.Visible:Visibility.Collapsed;
        var selected=initial!=null&&visible.Contains(initial)?initial:visible.FirstOrDefault();
        List.ItemsSource=tiles?null:visible;
        if(tiles){
            var chunks=visible.Chunk(4).ToArray();
            Tiles.ItemsSource=chunks;
            if(selected!=null)Tiles.ScrollIntoView(chunks[Array.IndexOf(visible,selected)/4]);
        }else{
            Tiles.ItemsSource=null;List.SelectedItem=selected;
            if(selected!=null)List.ScrollIntoView(selected);
        }
        loading=false;
        SelectRow(selected);
    }
    internal void UpdateRows()=>Apply(Current);
    internal void SetUsageChoices(string[] choices)
    {
        var previous=Current;
        loading=true;
        Usage.ItemsSource=choices;
        Usage.SelectedIndex=0;
        loading=false;
        Apply(previous);
    }
    private void TileClicked(object sender,RoutedEventArgs e){if(((Button)sender).DataContext is AuditRow row)SelectRow(row);}
    private void TileDouble(object sender,MouseButtonEventArgs e){if(((Button)sender).DataContext is AuditRow row)accept?.Invoke(row);}
    private void SelectRow(AuditRow? row)
    {
        Stop();
        if(Current!=null)Current.Marked=false;
        Current=row;
        if(row!=null)row.Marked=true;
        Accept.IsEnabled=row!=null;
        Title.Text=row?.Name??"Select an entry";
        Key.Text=row?.Id??"";
        Badge.Text=row?.Badge??"";
        State.Text=row?.DisplayState??"";
        Preview.Source=row?.Picture;
        Description.Text=row==null?"":row.Info+"\n"+row.Detail;
        Errors.Text=row==null?"":string.Join("\n",row.Problems);
        Links.Children.Clear();
        if(row!=null){
            if(row.UsedBy.Count==0)Links.Children.Add(new TextBlock{Text=row.Unknown?"Coverage incomplete":"No known references"});
            foreach(var link in row.UsedBy){
                var text=new TextBlock{Text=link.Text};
                if(follow!=null && link.Source is {} target){
                    var button=new Button{Content=text,HorizontalContentAlignment=HorizontalAlignment.Left,ToolTip=target.Info+" / "+target.Id};
                    button.Click+=(_,_)=>follow(target);
                    Links.Children.Add(button);
                }else Links.Children.Add(text);
            }
        }
        var visual=row?.Value as AuditVisual;
        Motion.SelectedIndex=-1;
        Motion.ItemsSource=visual?.Animations.Keys;
        Motion.Visibility=visual?.Renderer=="sprite_sheet"?Visibility.Visible:Visibility.Collapsed;
        if(visual!=null)Motion.SelectedItem=visual.Animations.ContainsKey("idle")?"idle":visual.Animations.Keys.FirstOrDefault();
        Changed?.Invoke(row);
    }
    private void Stop(){AnimatedPreview.ClearPreview();Preview.Visibility=Visibility.Visible;}
    private void Play()
    {
        Stop();
        if(!IsLoaded||Current?.Value is not AuditVisual v||Motion.SelectedItem is not string name)return;
        try{
            AnimatedPreview.Play(v,name);
            if(AnimatedPreview.Frames!=null)Preview.Visibility=Visibility.Collapsed;
        }catch(Exception ex) when(ex is not OutOfMemoryException){Errors.Text=ex.Message;}
    }
}
