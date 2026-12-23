using IRLMMO.Visuals;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

// Entirely local scene. All controls mutate disposable preview state only.
internal sealed class LookSandbox:Window
{
    internal readonly List<WorkshopActor> Actors=[];
    internal readonly Image Hero=new(){Stretch=Stretch.Uniform};
    internal readonly ComboBox Potion=new(),Pet=new(),Enemy=new(),Extra=new(),Quality=new(),Lighting=new();
    internal readonly Dictionary<string,ComboBox> Outfit=new();
    internal Task? LastFrame;
    internal string? Error;
    internal LookSandbox(string android,AvatarPreview art,AvatarLayer? initial=null,EquipmentProfile? draft=null,string? pack=null){
        Title="Appearance sandbox";Width=1170;Height=785;MinWidth=890;MinHeight=590;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var book=new ActorBook(android);
        var catalogue=AvatarLayer.Catalogue(art).ToArray();
        var layers=catalogue.Where(l=>l.Equipment).ToArray();
        var main=initial??layers.First(l=>l.Style==1000 && l.Key=="gearRightStyle");
        var engine=new GearMotion(android,main,pack,wide:true);
        var root=new DockPanel{LastChildFill=true,Background=new SolidColorBrush(Color.FromRgb(240,244,249))};
        Content=new Border{Padding=new Thickness(16),Background=root.Background,Child=root};
        var form=new StackPanel();
        var settings=new ScrollViewer{Content=form,Width=305,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,14,0)};
        DockPanel.SetDock(settings,Dock.Left);root.Children.Add(settings);
        void Header(string text)=>form.Children.Add(new TextBlock{Text=text,FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,5)});
        void Row(string title,ComboBox box){
            var line=new DockPanel{Margin=new Thickness(0,3,1,3)};
            line.Children.Add(new TextBlock{Text=title,Width=89,VerticalAlignment=VerticalAlignment.Center});
            box.Padding=new Thickness(4);box.IsTextSearchEnabled=true;box.MaxDropDownHeight=270;
            line.Children.Add(box);form.Children.Add(line);
        }
        Header("Scene");
        Row("Lighting",Lighting);Lighting.ItemsSource=new[]{"Twilight","Snowfield","Embers","Moonlight"};Lighting.SelectedIndex=0;
        Row("Effects",Quality);Quality.ItemsSource=new[]{"Full","Reduced","Off"};Quality.SelectedIndex=0;
        var pose=new ComboBox{ItemsSource=new[]{"Idle","Walk","Run","Attack1","Attack2","Attack3","Attack_Magic","Hit"},SelectedIndex=0};
        Row("Player",pose);
        var actorPose=new ComboBox{ItemsSource=new[]{"idle","walk","attack","hit","dead"},SelectedIndex=0};
        Row("Creatures",actorPose);
        Header("Outfit");
        var styles=catalogue.Where(l=>l.Category=="hair_short").ToArray();
        var hair=new ComboBox{ItemsSource=new[]{"Default"}.Concat(styles.Select(l=>l.Name)),SelectedIndex=Math.Min(styles.Length,5)};
        Row("Hair",hair);
        var labels=new Dictionary<string,AvatarLayer[]>();
        foreach(var group in layers.GroupBy(l=>l.Key)){
            var list=group.OrderBy(l=>l.EarlierVersion).ToArray();labels[group.Key]=list;
            var selected=group.Key==main.Key?main:initial==null && group.Key=="gearLeftStyle"?list.FirstOrDefault(x=>x.Style==1000):null;
            var box=new ComboBox{ItemsSource=new[]{"Default"}.Concat(list.Select(l=>l.DisplayName)).ToArray(),SelectedIndex=selected==null?0:1+Array.FindIndex(list,x=>x.Skin==selected.Skin)};
            Outfit[group.Key]=box;
            Row(list[0].Label,box);
        }
        Header("Simulated coating");
        var options=new Dictionary<string,EquipmentProfile>(EquipmentProfile.Examples);
        foreach(var pair in SeasonalLibrary.All)options.TryAdd(pair.Key,EquipmentProfile.Plain with{Effect=pair.Value});
        foreach(var pair in new GearPresets(GearPresets.Location).Load())options[pair.Key]=pair.Value;
        options["Alchemist fire"]=EquipmentProfile.Plain with{Effect=new ActorEffect("fire","#FF551F",0,0,94,100,96,13,false)};
        if(draft!=null)options["Current draft"]=draft;
        Potion.ItemsSource=options.Keys;Potion.SelectedItem=draft==null?"Alchemist fire":"Current draft";Row("Effect",Potion);
        var target=new ComboBox{ItemsSource=labels.Select(p=>new{Key=p.Key,Label=p.Value[0].Label}),DisplayMemberPath="Label",SelectedValuePath="Key",SelectedValue=main.Key};Row("Target",target);
        Header("Companions and enemies");
        var board=new DockPanel();root.Children.Add(board);
        var status=new TextBlock{Margin=new Thickness(4,8,0,0),TextWrapping=TextWrapping.Wrap};
        DockPanel.SetDock(status,Dock.Bottom);board.Children.Add(status);
        var controls=new DockPanel{Margin=new Thickness(0,10,0,4)};
        DockPanel.SetDock(controls,Dock.Bottom);board.Children.Add(controls);
        var field=new Canvas{Width=860,Height=540,ClipToBounds=true};
        var view=new Viewbox{Child=field,Stretch=Stretch.Uniform};
        var stage=new Border{Child=view,CornerRadius=new CornerRadius(14),ClipToBounds=true};board.Children.Add(stage);
        void Light(){
            var scene=new[]{("#12263D","#477B79","#233D3B"),("#819FBE","#DFEFFF","#99BACB"),("#39192D","#CF6433","#472737"),("#12102D","#544D86","#282443")}[Lighting.SelectedIndex];
            Color Parse(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
            var sky=new LinearGradientBrush(Parse(scene.Item1),Parse(scene.Item3),90);
            sky.GradientStops.Add(new GradientStop(Parse(scene.Item2),.58));
            sky.GradientStops.Add(new GradientStop(Parse(scene.Item3),.59));
    
            stage.Background=sky;
        }
        Light();Lighting.SelectionChanged+=(_,_)=>Light();
        void Put(FrameworkElement obj,double x,double y,double w,double h){Canvas.SetLeft(obj,x);Canvas.SetTop(obj,y);obj.Width=w;obj.Height=h;field.Children.Add(obj);}
        void Shadow(double x,double y,double w)=>Put(new System.Windows.Shapes.Ellipse{Fill=new SolidColorBrush(Color.FromArgb(80,8,13,36))},x-w/2,y-11,w,22);
        Shadow(322,381,165);Put(Hero,90,61,464,372);
        var fills=new List<Action>();
        var issues=new Dictionary<string,string>();
        void Slot(ComboBox box,string label,bool pet,double x,double y,double width){
            var keys=new[]{""}.Concat(book.Keys(pet)).ToArray();
            Row(label,box);box.ItemsSource=keys.Select(k=>k==""?"None":book.Get(k)["displayName"]+" / "+k).ToArray();
            var sprite=new WorkshopActor{Mirror=pet,Foot=.88};
            Actors.Add(sprite);Put(sprite,x,y,width,width);
            void Refresh(){
                issues.Remove(label);
                sprite.Frames=null;sprite.Ink=null;sprite.InvalidateVisual();
                if(box.SelectedIndex<=0)return;
                try{
                    string id=keys[box.SelectedIndex];
                    var row=book.Get(id);
                    sprite.Frames=book.Open(id,(string)actorPose.SelectedItem);
                    sprite.Scale=(row["sizePercent"]?.GetValue<int>()??100)/100d;
                    var fx=ActorEffect.Read(row["actorEffect"]);
                    sprite.Ink=fx==null?null:new(fx);
                }catch(Exception ex){issues[label]=label+" / "+ex.Message;}
            }
            box.SelectionChanged+=(_,_)=>Refresh();fills.Add(Refresh);
            box.SelectedIndex=box==Extra?0:pet?Math.Max(1,Array.IndexOf(keys,"pet.bat")):Array.FindIndex(keys,k=>k!="" && book.Get(k)["avatarCategory"]?.ToString()!="boss");
        }
        Slot(Pet,"Pet",true,75,315,142);
        Slot(Enemy,"Enemy 1",false,477,191,278);
        Slot(Extra,"Enemy 2",false,661,176,170);
        Panel.SetZIndex(Actors[1],1);
        bool busy=false,closed=false,paused=false,turn=true,dirty=true;
        root.AddHandler(System.Windows.Controls.Primitives.Selector.SelectionChangedEvent,new SelectionChangedEventHandler((_,_)=>dirty=true),true);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(55)};
        var time=new Slider{Minimum=0,Maximum=6000,Margin=new Thickness(6,7,0,4)};
        void Restart(){time.Value=0;paused=false;dirty=true;}
        pose.SelectionChanged+=(_,_)=>Restart();
        actorPose.SelectionChanged+=(_,_)=>{fills.ForEach(a=>a());Restart();};
        var slow=new CheckBox{Content="0.25x",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(7,0,4,0)};
        Button Add(string label,Action action){
            var b=new Button{Content=label,Padding=new Thickness(10,6,10,6),Margin=new Thickness(2)};
            b.Click+=(_,_)=>{action();dirty=true;};controls.Children.Add(b);return b;
        }
        var play=Add("Pause",()=>paused=!paused);
        Add("-1",()=>{paused=true;time.Value=Math.Max(0,time.Value-1000d/30);});
        Add("+1",()=>{paused=true;time.Value=Math.Min(6000,time.Value+1000d/30);});
        Add("Turn",()=>turn=!turn);
        Add("Attack",()=>{time.Value=0;pose.SelectedItem="Attack1";actorPose.SelectedItem="attack";paused=false;});
        controls.Children.Add(slow);controls.Children.Add(time);
        time.PreviewMouseDown+=(_,_)=>{paused=true;dirty=true;};
        time.ValueChanged+=(_,_)=>dirty=true;
        async Task ShowFrame(){
            if(busy || closed || (paused && !dirty))return;
            busy=true;
            try{
                play.Content=paused?"Play":"Pause";
                if(!paused)time.Value=(time.Value+(slow.IsChecked==true?13.75:55))%6000;
                dirty=false;
                long ms=(long)time.Value;
                foreach(var actor in Actors){actor.Time=ms;actor.Off=Quality.SelectedIndex==2;actor.Reduced=Quality.SelectedIndex==1;actor.InvalidateVisual();}
                var selected=Outfit.Where(p=>p.Value.SelectedIndex>0).Select(p=>labels[p.Key][p.Value.SelectedIndex-1]).ToArray();
                var wearing=AvatarLayer.Wear(selected);
                if(hair.SelectedIndex>0)wearing.HairStyle=styles[hair.SelectedIndex-1].Style;
                var outfit=JsonSerializer.SerializeToNode(wearing,WorldReview.Json)!.AsObject();
                var slot=selected.FirstOrDefault(l=>l.Key==(string)target.SelectedValue);
                var profile=slot==null?null:options[(string)Potion.SelectedItem].For(slot);
                var clip=(string)pose.SelectedItem;
                var image=await engine.Frame(clip,turn,profile,ms,outfit,Quality.SelectedIndex switch{2=>0,1=>1,_=>18});
                if(closed || clip!=(string)pose.SelectedItem)return;
                Hero.Source=image;
                status.Text=issues.Count>0?string.Join("   ",issues.Values):slot==null?"Select an outfit part in the target slot to preview the coating.":$"Local preview   /   {ms/1000d:0.00} s   /   {slot.Name}   /   No inventory or stats changed";
            }catch(Exception ex){if(!closed){Error=status.Text=ex.Message;timer.Stop();}}
            finally{busy=false;}
        }
        timer.Tick+=(_,_)=>{if(!busy && IsVisible && WindowState!=WindowState.Minimized)LastFrame=ShowFrame();};
        Loaded+=(_,_)=>{LastFrame=ShowFrame();timer.Start();};
        Closed+=(_,_)=>{closed=true;timer.Stop();engine.Dispose();};
    }
}
