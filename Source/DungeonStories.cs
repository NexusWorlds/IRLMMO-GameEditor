using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IRLMMO.Authoring;

namespace IRLMMO.GameEditor;

public sealed partial class DungeonDefinition
{
    internal void ValidateStories(){
        if(Stories is not {Length:>0})return;
        if(Arena!=null)throw new InvalidDataException("Story pages require a non-arena map.");
        MapStory.Validate(Stories,Width,Height,Zone!=null,id=>(int?)Objects.FirstOrDefault(o=>o.Id==id)?.Kind);
        foreach(var s in Stories.Where(s=>s.Trigger=="area"))
            if(!IndexedTiles.Any(t=>t.Layer==DungeonLayer.Floor && t.Cell.X>=s.X&&t.Cell.X<s.X+s.Width&&
                t.Cell.Y>=s.Y&&t.Cell.Y<s.Y+s.Height&&IsWalkable(t.Cell)))
                throw new InvalidDataException(s.Title+" needs a walkable floor in the marked area.");
    }
}

internal sealed partial class DungeonPlaytest
{
    internal readonly List<MapStory> Journal=[];
    internal MapStory? DiscoverStories(){
        MapStory? latest=null;
        foreach(var page in dungeon.Stories??[]){
            if(Journal.Any(p=>p.Id==page.Id)||!page.Matches(Player.X,Player.Y,Exited,
                id=>Objects.GetValueOrDefault(id)?.Activated==true,
                id=>Objects.GetValueOrDefault(id)?.Open==true,
                id=>Objects.GetValueOrDefault(id)?.Cleared==true)) continue;
            Journal.Add(page);
            Log("Journal · "+page.Title+" — "+page.Cue);
            latest=page;
        }
        return latest;
    }
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private (DungeonDefinition Map,MapStory Page)? pendingPage;
        static readonly Dictionary<string,string> storyTriggers=new(){
            ["arrival"]="Enter map",["area"]="Enter marked area",["activated"]="Switch activated",
            ["open"]="Gate open",["defeated"]="Enemy defeated",["complete"]="Dungeon complete"
        };

        void PreviewJournal(){
            var pages=travelTests.Values.SelectMany(t=>t.Journal).OrderBy(p=>p.Book).ThenBy(p=>p.Order)
                .Select(p=>$"{p.Book}   /   {p.Order}  ·  {p.Title}\n{p.Source}\n\n{p.Passage}").ToArray();
            owner.ShowText("Adventure Journal   ·   This playtest",pages.Length==0?"No discoveries yet.":string.Join("\n\n────────────────────\n\n",pages));
        }

        void StoryTools(StackPanel panel,DungeonDefinition d){
            panel.Children.Add(owner.Label("Storytelling   ·   Adventure Journal"));
            panel.Children.Add(owner.Hint("Discoveries are personal. A shared switch, gate or defeat can unlock a page for everyone present. Reuse a book name across maps."));
            EscortTools(panel,d);
            panel.Children.Add(owner.Button("+ Story page",()=>EditStory(d,null)));
            foreach(var p in (d.Stories??[]).OrderBy(x=>x.Book).ThenBy(x=>x.Order)){
                panel.Children.Add(owner.Label($"{p.Order}  ·  {p.Title}"));
                panel.Children.Add(owner.Hint(p.Book+"   /   "+storyTriggers.GetValueOrDefault(p.Trigger,"Review trigger")+
                    (p.Trigger=="area"?$"   ({p.X}, {p.Y})   {p.Width} × {p.Height}":"")));
                var bar=Buttons(owner.Button("Edit",()=>EditStory(d,p)),owner.Button("Copy",()=>EditStory(d,p,true)),
                    owner.Button("Remove",()=>{
                        if(MessageBox.Show(owner,"Remove “"+p.Title+"” from future discoveries? Existing journal pages are retained.",
                            "Remove story",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                        var rest=d.Stories!.Where(x=>x.Id!=p.Id).ToArray();
                        d.Stories=rest.Length==0?null:rest;Mode(Tool.Select);Changed();RenderInspector();
                    }));
                if(p.Trigger=="area")bar.Children.Add(owner.Button("Move",()=>StartStory(d,p)));
                panel.Children.Add(bar);
            }
        }

        void StartStory(DungeonDefinition d,MapStory p){
            pendingPage=(d,p);Mode(Tool.StoryArea);
            status.Text=$"Click the centre of the {p.Width} × {p.Height} discovery area. Esc cancels.";
        }
        void PlaceStory(DungeonDefinition d,DungeonCell cell){
            if(pendingPage is not {} pair||pair.Map!=d){Mode(Tool.Select);return;}
            var p=pair.Page;
            if(!SaveStory(d,p with{X=cell.X-p.Width/2,Y=cell.Y-p.Height/2}))return;
            pendingPage=null;Mode(Tool.Select);RenderInspector();
        }
        bool SaveStory(DungeonDefinition d,MapStory p){
            var old=d.Stories;
            d.Stories=[..(old??[]).Where(x=>x.Id!=p.Id),p];
            try{d.ValidateStories();}
            catch(InvalidDataException ex){d.Stories=old;status.Text=ex.Message;return false;}
            Changed();status.Text="Story saved  ·  "+p.Title;return true;
        }

        void EditStory(DungeonDefinition d,MapStory? prior,bool copy=false){
            var body=new StackPanel{Margin=new Thickness(18)};
            foreach(var type in new[]{typeof(TextBox),typeof(ComboBox),typeof(Button),typeof(TextBlock)})body.Resources[type]=owner.FindResource(type);
            var win=new Window{Owner=owner,Title="Story page   ·   "+d.Name,Width=550,Height=Math.Min(820,SystemParameters.WorkArea.Height*.92),
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background = WebsiteTheme.Card,
                Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
            TextBox Field(string name,string value,int max){
                var box=new TextBox{Text=value,MaxLength=max};
                body.Children.Add(owner.Labeled(name,box));return box;
            }
            var books=Project.Dungeons.SelectMany(m=>m.Stories??[]).ToArray();
            var book=new ComboBox{IsEditable=true,ItemsSource=books.Select(p=>p.Book).Distinct().Order().ToArray(),
                Text=prior?.Book??d.Stories?.LastOrDefault()?.Book??d.Name};
            body.Children.Add(owner.Labeled("Journal book   ·   select or type a name",book));
            int next=books.Where(p=>p.Book==book.Text).Select(p=>p.Order).DefaultIfEmpty().Max()+1;
            var number=Field("Reading order",((copy?null:prior?.Order)??next).ToString(),4);
            var title=Field("Page title",prior?.Title??"",64);
            var source=Field("Source   ·   place, speaker or document",prior?.Source??d.Name,80);
            var cue=Field("Short line shown on discovery",prior?.Cue??"",90);
            var text=Field("Full text kept in the journal",prior?.Passage??"",1200);
            text.AcceptsReturn=true;text.TextWrapping=TextWrapping.Wrap;text.Height=125;
            text.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;text.VerticalContentAlignment=VerticalAlignment.Top;
            var choices=storyTriggers.Where(p=>p.Key!="complete"||d.Zone==null).ToArray();
            var trigger=new ComboBox{ItemsSource=choices,DisplayMemberPath="Value",SelectedValuePath="Key",SelectedValue=prior?.Trigger??"arrival"};
            body.Children.Add(owner.Labeled("Discover when",trigger));
            var target=new ComboBox{SelectedValuePath="Id",DisplayMemberPath="Label"};
            var linked=owner.Labeled("Linked placement",target);body.Children.Add(linked);
            var width=Field("Area width in tiles",(prior?.Width??3).ToString(),4);
            var height=Field("Area height in tiles",(prior?.Height??3).ToString(),4);
            var error=owner.Hint("");body.Children.Add(error);
            var save=owner.Button("Save page",()=>{
                var key=trigger.SelectedValue as string??"";
                int w=1,h=1;
                if(!int.TryParse(number.Text,out var n)||key=="area"&&(!int.TryParse(width.Text,out w)||!int.TryParse(height.Text,out h))){
                    error.Text="Use whole numbers for reading order and area size.";return;
                }
                var page=new MapStory(copy||prior==null?Guid.NewGuid().ToString("N"):prior.Id,
                    book.Text.Trim(),n,title.Text.Trim(),source.Text.Trim(),text.Text.Trim(),cue.Text.Trim(),
                    key,target.SelectedValue as string??"",0,0,w,h);
                try{MapStory.Validate([page],d.Width,d.Height,d.Zone!=null,id=>(int?)d.Objects.FirstOrDefault(o=>o.Id==id)?.Kind);}
                catch(InvalidDataException ex){error.Text=ex.Message;return;}
                if(key=="area")StartStory(d,page);
                else if(!SaveStory(d,page)){error.Text=status.Text;return;}
                else {Mode(Tool.Select);RenderInspector();}
                win.Close();
            });
            void Refresh(){
                var key=trigger.SelectedValue as string;
                var kind=key switch{"activated"=>DungeonObjectKind.Switch,"open"=>DungeonObjectKind.Gate,"defeated"=>DungeonObjectKind.Enemy,_=>(DungeonObjectKind?)null};
                linked.Visibility=kind!=null?Visibility.Visible:Visibility.Collapsed;
                target.ItemsSource=d.Objects.Where(o=>o.Kind==kind).Select(o=>new{o.Id,Label=$"{o.Name}   ({o.Cell.X}, {o.Cell.Y})"}).ToArray();
                target.SelectedValue=prior?.Target;
                if(target.SelectedIndex<0&&target.Items.Count==1)target.SelectedIndex=0;
                ((FrameworkElement)width.Parent).Visibility=((FrameworkElement)height.Parent).Visibility=key=="area"?Visibility.Visible:Visibility.Collapsed;
                save.Content=key=="area"?"Place on map…":"Save page";
                error.Text=kind!=null&&target.Items.Count==0?"Place the linked object on your map first.":"";
            }
            trigger.SelectionChanged+=(_,_)=>Refresh();
            body.Children.Add(Buttons(save,owner.Button("Cancel",()=>win.Close())));
            Refresh();win.ShowDialog();
        }
    }
}
