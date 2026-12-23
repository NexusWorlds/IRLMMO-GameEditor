using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.Json;
using System.Globalization;
using IRLMMO.Activities;

namespace IRLMMO.GameEditor;

internal static class ProjectDesigner
{
    internal static DungeonObject? OriginalFir(DungeonDefinition d)=>d.Id=="frostlight_bellrunner"&&d.ProjectSite==null?
        d.Objects.FirstOrDefault(o=>o.Kind==DungeonObjectKind.Prop&&o.Name=="Frostlight fir"&&o.SpriteIndex==117&&o.SpriteTiles?.Length==20&&!o.Interactable):null;
    internal static string? ConvertFir(DungeonDefinition d){
        if(OriginalFir(d) is not {} fir)return "Select the original Frostlight Village first.";
        var site=new ProjectSite{X=fir.Cell.X,Y=fir.Cell.Y,Width=4,Height=5,BaseWidth=4,BaseHeight=3,Scale=120};
        var index=d.Objects.IndexOf(fir);
        d.Objects.RemoveAt(index);
        if(Error(d,site) is {} issue){d.Objects.Insert(index,fir);return issue;}
        d.ProjectSite=site;
        return null;
    }
    public static string? Error(DungeonDefinition d,ProjectSite site){
        if(d.Arena!=null||!site.Valid(d.Width,d.Height))return "Check project bounds, key and collision size.";
        for(int y=site.Y;y<site.Y+site.Height;y++)
        for(int x=site.X;x<site.X+site.Width;x++){
            var c=new DungeonCell(x,y);
            if(d.Entrance==c||d.Exit==c||d.Objects.Any(o=>o.Covers(o.Cell,c))||site.Blocks(x,y)&&!d.IsWalkable(c))
                return "Clear the project footprint at "+c+". Keep entrances, props and actors outside it.";
        }
        return null;
    }
    static Stream Resource(string name)=>typeof(ProjectDesigner).Assembly.GetManifestResourceStream("tree."+name)!;
    static readonly Lazy<JsonElement[][]> Layers=new(()=>{using var stream=Resource("layers.dat");return JsonSerializer.Deserialize<JsonElement[][]>(stream)!;});
    static readonly Dictionary<string,BitmapSource> Art=[];
    internal static void Tree(DrawingContext dc,double x,double y,double w,int stage){
        foreach(var layer in Layers.Value){
            if(layer[1].GetInt32()>stage)continue;
            string key=layer[0].GetString()!;
            if(!Art.TryGetValue(key,out var image)){
                using var stream=Resource(key+".png");
                image=BitmapDecoder.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
                if(layer.Length==10)image=new CroppedBitmap(image,new Int32Rect(layer[6].GetInt32(),layer[7].GetInt32(),layer[8].GetInt32(),layer[9].GetInt32()));
                image.Freeze();Art[key]=image;
            }
            double At(int index)=>layer[index].GetInt32()*w/100;
            dc.DrawImage(image,new Rect(x+At(2),y+At(3),At(4),At(5)));
        }
    }
    internal static void Draw(DrawingContext dc,Rect first,ProjectSite a,int stage){
        if(!a.Valid(4096,4096))return;
        var size=first.Width;
        var bounds=new Rect(first.X,first.Y,size*a.Width,size*a.Height);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(52,42,215,198)),new Pen(Brushes.Turquoise,2),bounds);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(90,218,136,57)),new Pen(Brushes.Gold,1),
            new Rect(first.X+(a.Left-a.X)*size,first.Y+(a.Top-a.Y)*size,a.BaseWidth*size,a.BaseHeight*size));
        if(stage>=0){
            double w=bounds.Width*a.Scale/100;
            Tree(dc,bounds.X+(bounds.Width-w)/2,bounds.Bottom-a.Lift*size-1.29*w,w,stage);
        }else{
            var label=new FormattedText(a.Key,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),Math.Clamp(size*.6,10,22),Brushes.White,1);
            dc.DrawRectangle(Brushes.DarkSlateGray,null,new Rect(first.X,first.Y,label.Width+12,label.Height+6));
            dc.DrawText(label,new Point(first.X+6,first.Y+3));
        }
    }
}
public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        StackPanel ProjectPanel(DungeonDefinition d){
            var site=d.ProjectSite;
            var panel=site==null?new StackPanel():Editable(site);
            if(d.Kind==MapKind.Event){
                panel.Children.Add(owner.Label("Festival activities"));
                panel.Children.Add(Buttons(owner.Button("Event NPC",()=>PickPlace(DungeonObjectKind.Npc)),
                    owner.Button("Quest",()=>PickPlace(DungeonObjectKind.Quest)),
                    owner.Button("Harvest node",()=>Place(DungeonObjectKind.Harvest)),
                    owner.Button("Map links",EditTravel)));
                panel.Children.Add(owner.Label("Community tree"));
            }
            panel.Children.Add(owner.Hint("The marker is invisible in game. Click the top left tile of the reserve. The gold base blocks movement. Choose this map in Seasonal Events → Maps & entry and match the project ID."));
            panel.Children.Add(owner.Button(site==null?"Place community tree":"Move project",()=>{Mode(Tool.ProjectSite);status.Text="Select the upper left corner of the project area."; }));
            if(ProjectDesigner.OriginalFir(d)!=null){
                panel.Children.Add(owner.Button("Convert Frostlight fir in place",()=>{
                    if(ProjectDesigner.ConvertFir(d) is {} issue){status.Text=issue;return;}
                    selectedObject=null;canvas.ProjectPreview=100;Changed();Mode(Tool.Select);RenderInspector();
                    status.Text="Fir converted at its original position. Preview stages here. Undo restores the scenery.";
                }));
            }
            if(site==null)return panel;
            panel.Children.Add(owner.Hint("Choose a footprint, then move the marker to a clear area. The lower edge stays fixed. Change art scale separately to extend the canopy."));
            var sizes=new WrapPanel();
            foreach(var (w,h) in new[]{(4,5),(6,6),(6,8),(8,8),(10,10)}){
                sizes.Children.Add(owner.Button($"{w} × {h}",()=>{
                    if(w>d.Width||h>d.Height){status.Text="Enlarge the map first.";return;}
                    site.X=Math.Clamp(site.X+(site.Width-w)/2,0,d.Width-w);
                    site.Y=Math.Clamp(site.Y+site.Height-h,0,d.Height-h);
                    site.Width=w;site.Height=h;site.Scale=w==4?120:100;
                    site.BaseWidth=w==4?4:Math.Max(4,w-2);site.BaseHeight=Math.Max(3,h/2);
                    canvas.ProjectPreview=100;Changed();RenderInspector();
                    status.Text=ProjectDesigner.Error(d,site)??"Footprint updated. The gold base blocks movement.";
                }));
            }
            panel.Children.Add(sizes);
            foreach(var (label,field) in new[]{("Project ID","Key"),("Left column","X"),("Top row","Y"),("Width","Width"),("Height","Height"),("Base width","BaseWidth"),("Base height","BaseHeight"),("Reach in tiles","Range"),("Art scale %","Scale"),("Raise in tiles","Lift")})
                panel.Children.Add(owner.Field(label,field));
            var stages=new ComboBox{ItemsSource=new[]{"Marker only"}.Concat(ProjectRules.Stages.Select(i=>"Tree at "+i+"%")),SelectedIndex=Array.IndexOf(ProjectRules.Stages,canvas.ProjectPreview)+1};
            stages.SelectionChanged+=(_,_)=>{canvas.ProjectPreview=stages.SelectedIndex<1?-1:ProjectRules.Stages[stages.SelectedIndex-1];canvas.InvalidateVisual();};
            panel.Children.Add(stages);
            panel.Children.Add(owner.Button("Remove marker",()=>{d.ProjectSite=null;Changed();RenderInspector();}));
            return panel;
        }
        void PlaceProject(DungeonDefinition d,DungeonCell cell){
            var next=d.ProjectSite??new ProjectSite();
            var old=(next.X,next.Y);next.X=cell.X;next.Y=cell.Y;
            if(ProjectDesigner.Error(d,next) is {} issue){(next.X,next.Y)=old;status.Text=issue;return;}
            d.ProjectSite=next;Changed();Mode(Tool.Select);RenderInspector();
        }
    }
}
internal partial class SeasonWorkspace
{
    void ShowProject(){
        StyleFestival(doc.Project);
        var panel=ProjectHost.Children;
        panel.Clear();
        void Note(string text,int size=14)=>panel.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,Margin=new Thickness(4,7,4,4)});
        void Button(string name,Action click){
            var b=new Button{Content=name,Padding=new Thickness(12,6,12,6),Margin=new Thickness(4),HorizontalAlignment=HorizontalAlignment.Left};
            b.Click+=(_,_)=>Try(()=>{click();dirty=true;UpdateSeasonHeader();});panel.Add(b);
        }
        Note("Community project",21);
        Note("Place the matching marker in Map Editor → Event. Reuse the same edition for schedule changes. A new edition starts a separate journal. Staff and public runs are separate.");
        if(doc.Project is not {} r){
            Note("This local copy has no project. If one already exists, use Reload from server above.");
            Button("Add Great Frostlight Tree",()=>{
                var year=Start.SelectedDate?.Year??DateTime.UtcNow.Year;
                doc.Project=new(){Edition=year.ToString(),CelebrationUtc=new(year,12,25,8,0,0,TimeSpan.Zero)};
                if(Start.SelectedDate==null){Start.SelectedDate=new(year,12,5);StartTime.Text="08:00";}
                if(End.SelectedDate==null){End.SelectedDate=new(year+1,1,2);EndTime.Text="08:00";}
                ShowProject();
            });return;
        }
        var form=new WrapPanel();panel.Add(form);
        void Input(string title,object value,Func<string,bool> apply,int width=164){
            var group=new StackPanel{Margin=new Thickness(4),Width=width};
            group.Children.Add(new TextBlock{Text=title});
            var box=new TextBox{Text=value.ToString(),Padding=new Thickness(4)};
            box.TextChanged+=(_,_)=>{box.Tag=apply(box.Text??"")?null:"invalid";box.Background=box.Tag==null?Brushes.White:Brushes.MistyRose;dirty=true;};
            group.Children.Add(box);form.Children.Add(group);
        }
        void Number(string label,int value,Action<int> set)=>Input(label,value,t=>{if(!int.TryParse(t,out int n))return false;set(n);return true;});
        Input("Display name",r.Title,t=>{r.Title=t.Trim();return true;},230);
        Input("Project ID",r.Key,t=>{r.Key=t.Trim();return true;});
        Input("Edition",r.Edition,t=>{r.Edition=t.Trim();UpdateSeasonHeader();return true;});
        Input("Celebration (Vancouver)",VancouverClock.Local(r.CelebrationUtc).ToString("yyyy-MM-dd HH:mm"),t=>{
            if(!DateTime.TryParseExact(t,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var v))return false;
            try { r.CelebrationUtc=VancouverClock.ToUtc(v,r.CelebrationUtc.UtcDateTime);return true; } catch(ArgumentException){return false;}},190);
        Number("Active days",r.ActiveDays,v=>r.ActiveDays=v);
        Number("Spirit per account",r.PerAccount,v=>r.PerAccount=v);
        Number("Override (0 = auto)",r.FixedGoal,v=>r.FixedGoal=v);
        Number("Daily token cap",r.DailyTokens,v=>r.DailyTokens=v);
        Number("Celebration multiplier",r.CatchUp,v=>r.CatchUp=v);
        Number("Santa daily",r.Quest,v=>r.Quest=v);
        Number("Kragthorn",r.Boss,v=>r.Boss=v);
        Number("Eligible Snowgrounds",r.Match,v=>r.Match=v);
        Number("Win bonus",r.Win,v=>r.Win=v);
        Number("Daily gift target",r.DailySpirit,v=>r.DailySpirit=v);
        Number("Daily gift tokens",r.DailyGift,v=>r.DailyGift=v);
        Button("Simulate opening",()=>{Collect();Status.Text=string.Join("     ",new[]{1,2,5,25,100}.Select(i=>$"{i} active → {r.Goal(i):N0} Spirit"));});
        Note("Festival Decorations   •   Level 1 profession recipes",17);
        Note("Craft at home, carry the finished items to the village and confirm a donation. Only recipes with a matching hand-in are active. Default costs appear below. Use Recipes after server sync to tune ingredients and XP.");
        foreach(var x in TreeRecipe.All)
            Note($"{x.Title}  ·  {x.StationName}  ·  {x.A} {TreeRecipe.ItemName(x.First)} + {x.B} {TreeRecipe.ItemName(x.Second)}");
        if(TreeRecipe.All.Any(x=>r.Offers.All(o=>o.Material!=x.Product)))
            Button("Add missing decoration hand-ins",()=>{
                if(r.AddWorkshop()){dirty=true;ShowProject();}
                else Status.Text="The tree fits ten offers. Replace a material in the table to include that decoration.";
            });
        Note("Donation bundles   •   The material is the item taken from the bag",17);
        var grid=new DataGrid{AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,ItemsSource=r.Offers,MinHeight=160,MaxHeight=320};
        foreach(var key in new[]{"Label","Material","Count","Spirit","Tokens"}){
            var bind=new System.Windows.Data.Binding(key){UpdateSourceTrigger=System.Windows.Data.UpdateSourceTrigger.PropertyChanged};
            if(key=="Material")grid.Columns.Add(new DataGridComboBoxColumn{Header=key,ItemsSource=ProjectRules.Allowed,SelectedItemBinding=bind,Width=202});
            else grid.Columns.Add(new DataGridTextColumn{Header=key,Binding=bind,Width=key=="Label"?185:86});
        }
        grid.CellEditEnding+=(_,_)=>dirty=true;panel.Add(grid);
        Note("Gifts open at the celebration. The first is guaranteed for eligible contributors. Later gifts also require community progress.",16);
        for(int i=0;i<5;i++){
            int k=i;form=new WrapPanel();panel.Add(form);
            Number((i==0?"Base":ProjectRules.Stages[i+1]+"%")+" • personal Spirit",r.Personal[i],v=>r.Personal[k]=v);
            Number("Gift tokens",r.Gifts[i],v=>r.Gifts[k]=v);
        }
        Button("Detach from this draft",()=>{doc.Project=null;ShowProject();});
    }
    void CheckProjectFields(){
        if(invalidFestival.Count!=0)throw new InvalidDataException("Check the highlighted festival values.");
        foreach(var box in ProjectHost.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<StackPanel>()).SelectMany(p=>p.Children.OfType<TextBox>()))
            if(box.Tag!=null)throw new InvalidDataException("Correct the highlighted number or Vancouver time (yyyy-MM-dd HH:mm).");
        foreach(var table in ProjectHost.Children.OfType<DataGrid>())if(!table.CommitEdit(DataGridEditingUnit.Cell,true)||!table.CommitEdit(DataGridEditingUnit.Row,true))throw new InvalidDataException("Check the donation table.");
    }
}
