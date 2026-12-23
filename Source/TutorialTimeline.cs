using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Data;
using Microsoft.Win32;
using Path=System.IO.Path;

namespace IRLMMO.GameEditor;

internal sealed partial class TutorialWorkspace
{
    private static string Baseline=>Path.Combine(AppContext.BaseDirectory,"Tutorials.json");
    private static string Draft=>Path.Combine(AppContext.BaseDirectory,"drafts","Tutorials.json");
    private TutorialDocument doc;
    string staged="";
    internal string? StageChanges(){
        if(staged==WorkspaceState.Hash(doc))return null;
        doc.Validate();doc.Write(Draft);return Draft;
    }
    private TutorialCourse course=TutorialCourse.All.Single(c=>c.Id=="hunter");
    private string mode="guided";
    private TutorialGroup? onboarding;
    private TreeViewItem onboardingTree=null!;
    private readonly TreeView tree=new(){BorderThickness=new(0),Background=Brushes.White};
    private readonly ListBox timeline=new(){MinHeight=220,BorderThickness=new(1),HorizontalContentAlignment=HorizontalAlignment.Stretch};
    private readonly StackPanel properties=new(){Margin=new(8)};
    private readonly TextBlock title=new(){FontSize=17,FontWeight=FontWeights.SemiBold,Margin=new(8,7,8,4)};
    private readonly TextBlock status=new(){Margin=new(7),TextWrapping=TextWrapping.Wrap};
    private readonly ContentControl preview=new(){HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    private readonly ComboBox devices=new(){ItemsSource=new[]{"Phone","Compact","Landscape","Tablet"},SelectedIndex=0,Margin=new(3)};
    private readonly ComboBox editTool=new(){ItemsSource=new[]{"Move / resize card","Move / resize card contents","Pick HUD highlight","Draw / move highlight"},SelectedIndex=0,Margin=new(3)};
    private readonly CheckBox alternatives=new(){Content="Show conditional alternatives",Margin=new(8,4,4,4)};
    private readonly CombatLayout combat=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Combat.layout.json"));
    private readonly CombatLayout style=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"AdventurePrompts.editor.json"));
    private readonly Dictionary<string,ImageSource> combatArt,coachArt;
    private sealed record Section(LessonMoment Moment,TutorialGroup Group);
    private sealed record Row(Section Section,TutorialPage Page,bool Active,string Caption){public override string ToString()=>Caption;}
    private List<Section> sections=[];
    private Row? Selected=>timeline.SelectedItem as Row;
    private bool refreshing;
    internal TutorialWorkspace(){
        Background=Brushes.White;combatArt=combat.Decode();coachArt=style.Decode();
        var potionArt=Path.Combine(AppContext.BaseDirectory,"TutorialPotion.png");
        if(File.Exists(potionArt)){var bitmap=new System.Windows.Media.Imaging.BitmapImage(new Uri(potionArt));bitmap.Freeze();combatArt["icon_inventory_minor_healing_tonic"]=bitmap;}
        doc=TutorialDocument.Open(File.Exists(Draft)?Draft:Baseline);
        staged=WorkspaceState.Hash(TutorialDocument.Open(Baseline));
        if(File.Exists(Draft))MergeUpdatedDefaults(doc);
        DockPanel.SetDock(status,Dock.Bottom);Children.Add(status);
        var tools=new WrapPanel{Margin=new(4),Background=CombatCanvas.Brush("#EAF0F6")};
        tools.Children.Add(ButtonFor("▶ Play tutorial",Play));tools.Children.Add(ButtonFor("Save draft",()=>{doc.Write(Draft);status.Text="Saved tutorial draft.";}));
        tools.Children.Add(ButtonFor("Export Android",()=>{var d=new SaveFileDialog{FileName="Tutorials.json",Filter="Tutorials JSON|*.json"};if(d.ShowDialog()==true){doc.Write(d.FileName);doc.Write(Draft);(Window.GetWindow(this) as MainWindow)?.OfferLayout(d.FileName);status.Text="Saved. Open Release Centre to review Tutorials.json.";}}));
        tools.Children.Add(ButtonFor("Import",()=>{var d=new OpenFileDialog{Filter="Tutorials JSON|*.json"};if(d.ShowDialog()==true){var next=TutorialDocument.Open(d.FileName);next.Validate();doc=next;onboarding=null;RefreshOnboardingTree();LoadCourse();}}));
        tools.Children.Add(devices);
        foreach(var (name,index) in new[]{("Card",0),("Card contents",1),("Pick highlight",2),("Draw highlight",3)}){
            var radio=new RadioButton{Content=name,GroupName="tutorialCanvasTools",IsChecked=index==0,Margin=new(7,0,4,0),VerticalAlignment=VerticalAlignment.Center,ToolTip=editTool.Items[index]?.ToString()};radio.Checked+=(_,_)=>editTool.SelectedIndex=index;tools.Children.Add(radio);
        }
        tools.Children.Add(ButtonFor("+ Adventure lesson",NewOnboarding));tools.Children.Add(ButtonFor("Delete adventure lesson",DeleteOnboarding));tools.Children.Add(ButtonFor("Appearance",EditAppearance));tools.Children.Add(ButtonFor("Reset layout",()=>{if(Selected is {} r){r.Page.Layout=new();Commit(r.Section);Draw();}}));
        DockPanel.SetDock(tools,Dock.Top);Children.Add(tools);
        var columns=new Grid();columns.ColumnDefinitions.Add(new(){Width=new(180)});columns.ColumnDefinitions.Add(new(){Width=new(360)});columns.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var nav=new DockPanel{Margin=new(4)};var root=new TreeViewItem{Header="Combat Tutorial",IsExpanded=true};tree.Items.Add(root);
        foreach(var c in TutorialCourse.All.OrderBy(c=>c.Name)){var n=new TreeViewItem{Header=c.Name,Tag=c};root.Items.Add(n);if(c.Id==course.Id)n.IsSelected=true;}
        onboardingTree=new TreeViewItem{Header="Adventure Tutorials",IsExpanded=true};tree.Items.Add(onboardingTree);RefreshOnboardingTree();
        tree.SelectedItemChanged+=(_,_)=>{if(tree.SelectedItem is TreeViewItem {Tag:TutorialCourse c}){onboarding=null;course=c;LoadCourse();}else if(tree.SelectedItem is TreeViewItem {Tag:TutorialGroup g}){onboarding=g;LoadCourse();}};
        nav.Children.Add(tree);columns.Children.Add(nav);
        var middle=new Grid();middle.RowDefinitions.Add(new(){Height=GridLength.Auto});middle.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star),MinHeight=200});middle.RowDefinitions.Add(new(){Height=GridLength.Auto});middle.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star),MinHeight=180});
        var heading=new StackPanel();heading.Children.Add(title);var modeRow=new WrapPanel{Margin=new(6,0,4,4)};
        var modes=new ComboBox{ItemsSource=new[]{"Full guided lesson","Class mechanics only"},SelectedIndex=0,MinWidth=160};modes.SelectionChanged+=(_,_)=>{mode=modes.SelectedIndex==1?"class":"guided";LoadCourse();};modeRow.Children.Add(modes);heading.Children.Add(modeRow);heading.Children.Add(alternatives);middle.Children.Add(heading);
        ScrollViewer.SetHorizontalScrollBarVisibility(timeline,ScrollBarVisibility.Disabled);
        var itemText=new FrameworkElementFactory(typeof(TextBlock));itemText.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);itemText.SetValue(TextBlock.MarginProperty,new Thickness(1,3,2,3));itemText.SetBinding(TextBlock.TextProperty,new Binding("Caption"));timeline.ItemTemplate=new DataTemplate{VisualTree=itemText};
        Grid.SetRow(timeline,1);middle.Children.Add(timeline);
        var frameTools=new WrapPanel{Margin=new(4)};frameTools.Children.Add(ButtonFor("+ Frame",()=>AddFrame(false)));frameTools.Children.Add(ButtonFor("Duplicate",()=>AddFrame(true)));frameTools.Children.Add(ButtonFor("Delete",DeleteFrame));frameTools.Children.Add(ButtonFor("↑",()=>MoveFrame(-1)));frameTools.Children.Add(ButtonFor("↓",()=>MoveFrame(1)));Grid.SetRow(frameTools,2);middle.Children.Add(frameTools);
        FieldMarkers.Mark(properties, FieldDelivery.Lesson);
        var fields=new ScrollViewer{Content=properties,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Grid.SetRow(fields,3);middle.Children.Add(fields);Grid.SetColumn(middle,1);columns.Children.Add(middle);
        var right=new ScrollViewer{Content=preview,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=CombatCanvas.Brush("#263747")};Grid.SetColumn(right,2);columns.Children.Add(right);Children.Add(columns);
        timeline.SelectionChanged+=(_,_)=>{if(!refreshing)Inspect();};alternatives.Click+=(_,_)=>Refresh(Selected?.Page);devices.SelectionChanged+=(_,_)=>Draw();editTool.SelectionChanged+=(_,_)=>Draw();LoadCourse();
    }
    private Button ButtonFor(string name,Action action){var b=new Button{Content=name,Padding=new(8,4,8,4),Margin=new(3)};b.Click+=(_,_)=>{try{action();}catch(Exception e){status.Text=e.Message;MessageBox.Show(e.Message,"Tutorial editor");}};return b;}
    private static T Clone<T>(T value)=>JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value,CombatLayout.Json),CombatLayout.Json)!;
    private static void MergeUpdatedDefaults(TutorialDocument draft){
        // Upgrade untouched default groups only. Scoped/custom edits retain their content.
        var previous=Path.Combine(AppContext.BaseDirectory,"Tutorials.previous.json");
        if(!File.Exists(previous))return;
        var old=TutorialDocument.Open(previous);var updated=TutorialDocument.Open(Baseline);
        foreach(var next in updated.Tutorials){
            var i=draft.Tutorials.FindIndex(g=>g.Id==next.Id);
            var prior=old.Tutorials.FirstOrDefault(g=>g.Id==next.Id);
            if(i<0&&prior==null)draft.Tutorials.Add(next);
            else if(i>=0&&prior!=null&&JsonSerializer.Serialize(draft.Tutorials[i],CombatLayout.Json)==JsonSerializer.Serialize(prior,CombatLayout.Json))draft.Tutorials[i]=next;
        }
    }
    private void LoadCourse(){
        if(onboarding is {} lesson){sections=[new Section(new LessonMoment(lesson.Event,new LessonState(0),-1,"",lesson.Name),lesson)];Refresh();status.Text="Edit the adventure lesson: select pages, drag the coach or its contents, or pick a live highlight. Export to Android to apply changes.";return;}
        sections=TutorialRoute.Moments(course,mode).Select(m=>new Section(m,Scope(m))).ToList();Refresh();
        status.Text="Select a frame; drag the card or its contents, or click a HUD control to highlight it. Changes affect only this class and lesson mode.";
    }
    private TutorialGroup Scope(LessonMoment moment){
        var move=moment.Move(course)?.Id??"";var key=$"editor_{course.Id}_{mode}_{moment.State.Step}_{moment.Event}_{move}";
        var existing=doc.Tutorials.LastOrDefault(t=>t.Id==key);if(existing!=null)return existing;
        var matching=doc.Tutorials.Where(t=>t.Enabled&&t.Screen=="combat_training"&&t.Event==moment.Event&&(t.ClassId=="*"||t.ClassId==course.Id)&&(t.Mode=="*"||t.Mode==mode)&&(t.Step<0||t.Step==moment.State.Step)&&(t.Move==""||t.Move==move)).ToList();
        if(matching.LastOrDefault(t=>t.ReplaceMatching) is {} replace)matching=[replace];
        var all=matching.SelectMany(t=>t.Frames).ToList();var frames=all.Where(f=>!f.Action).Select(Clone).ToList();
        if(moment.Action){var active=all.LastOrDefault(f=>f.Action&&moment.State.Condition(f.Condition,course,moment.Move(course)));frames.Add(active!=null?Clone(active):new TutorialPage{Target=moment.Event=="required_action"?"required_slot":"interaction",Text=moment.Event switch{"required_action"=>"{actionInstruction}","tonic_target"=>"{potionDrink}","companion_target"=>"Tap Focus Target.",_=>"Tap the highlighted ally."},Title="{mentor} · {moveName}",Action=true,Button=""});}
        return new TutorialGroup{Id=key,Name=$"{course.Name} · {moment.Label}",ClassId=course.Id,Mode=mode,Step=moment.State.Step,Event=moment.Event,Move=move,ReplaceMatching=true,Frames=frames};
    }
    private void Commit(Section section){if(!doc.Tutorials.Contains(section.Group))doc.Tutorials.Add(section.Group);status.Text=$"Edited {onboarding?.Name??course.Name} · {section.Moment.Label} (not yet exported).";}
    private List<Row> Rows(bool showAlternates){var rows=new List<Row>();int number=0;foreach(var s in sections){foreach(var p in s.Group.Frames){bool active=s.Group.Screen!="combat_training"||s.Moment.State.Condition(p.Condition,course,s.Moment.Move(course));if(!active&&!showAlternates)continue;var text=Sample(p.Text,s.Moment);if(text.Length>66)text=text[..66]+"…";rows.Add(new(s,p,active,$"{++number:00}  {(p.Action?"TAP":"READ")} · {s.Moment.Label}\n      {(!active?"[Conditional] ":"")}{text}"));}}return rows;}
    private void Refresh(TutorialPage? keep=null){refreshing=true;var rows=Rows(alternatives.IsChecked==true);timeline.ItemsSource=rows;timeline.SelectedItem=rows.FirstOrDefault(r=>ReferenceEquals(r.Page,keep))??rows.FirstOrDefault();title.Text=$"{onboarding?.Name??course.Name} - {rows.Count} frames";refreshing=false;Inspect();}
    private void AddFrame(bool duplicate){if(Selected is not {} r)return;var p=duplicate?Clone(r.Page):new TutorialPage{Target=r.Section.Group.Screen=="combat_training"?"target_health":"none",Text="Explain the highlighted control."};p.Action=false;if(p.Target is "required_slot" or "interaction")p.Target="target_health";int i=r.Section.Group.Frames.IndexOf(r.Page);r.Section.Group.Frames.Insert(r.Page.Action?i:i+1,p);Commit(r.Section);Refresh(p);}
    private void DeleteFrame(){if(Selected is not {} r)return;if(r.Section.Group.Screen!="combat_training"&&r.Section.Group.Frames.Count==1){status.Text="Keep at least one page or disable the lesson.";return;}if(r.Page.Action){status.Text="The required action cannot be deleted: the game needs this step. Edit its instructions instead.";return;}r.Section.Group.Frames.Remove(r.Page);Commit(r.Section);Refresh();}
    private void MoveFrame(int d){
        if(Selected is not {} r)return;if(r.Page.Action){status.Text="Required actions follow the server's lesson order. Move the explanatory frames around them instead.";return;}
        var fs=r.Section.Group.Frames;int i=fs.IndexOf(r.Page),j=i+d;if(j>=0&&j<fs.Count&&!fs[j].Action){fs.RemoveAt(i);fs.Insert(j,r.Page);Commit(r.Section);Refresh(r.Page);return;}
        int destination=sections.IndexOf(r.Section)+d;if(destination<0||destination>=sections.Count){status.Text="Already at the end of this lesson.";return;}
        var target=sections[destination];var list=target.Group.Frames;int at=d>0?0:list.FindIndex(f=>f.Action);if(at<0)at=list.Count;fs.RemoveAt(i);list.Insert(at,r.Page);Commit(r.Section);Commit(target);Refresh(r.Page);
        if(!target.Moment.State.Condition(r.Page.Condition,course,target.Moment.Move(course)))status.Text="Moved to the new checkpoint. Its condition is false here; show conditional alternatives to edit it.";
    }
    private void Inspect(){properties.Children.Clear();if(Selected is not {} r){preview.Content=null;return;}var p=r.Page;var label=new TextBlock{Text=r.Section.Moment.Label+(p.Action?" · player must tap highlighted control":" · read and continue"),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};properties.Children.Add(label);
        void Edit(string name,string value,Action<string> set,bool multi=false){properties.Children.Add(new TextBlock{Text=name,Margin=new(0,6,0,1)});var box=new TextBox{Text=value,AcceptsReturn=multi,TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=multi?84:26,VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden};box.TextChanged+=(_,_)=>{set(box.Text);Commit(r.Section);Draw();};properties.Children.Add(box);}
        if(r.Section.Group.Screen!="combat_training"){var group=r.Section.Group;Edit("Lesson name",group.Name,v=>{group.Name=v;Commit(r.Section);});properties.Children.Add(new TextBlock{Text="Gameplay trigger"});var trigger=new ComboBox{ItemsSource=OnboardingTriggers[group.Screen],SelectedItem=group.Event};trigger.SelectionChanged+=(_,_)=>{if(trigger.SelectedItem is string value){group.Event=value;Commit(r.Section);}};properties.Children.Add(trigger);var enabled=new CheckBox{Content="Enabled",IsChecked=group.Enabled};enabled.Click+=(_,_)=>{group.Enabled=enabled.IsChecked==true;Commit(r.Section);};properties.Children.Add(enabled);}
        Edit("Heading",p.Title,v=>p.Title=v);Edit("Instructions",p.Text,v=>p.Text=v,true);if(!p.Action)Edit("Next button label",p.Button,v=>p.Button=v);
        if(!p.Action){properties.Children.Add(new TextBlock{Text="Highlight (or click HUD in Pick mode)",Margin=new(0,6,0,1)});var target=new ComboBox{ItemsSource=TargetsFor(r.Section.Group.Screen),SelectedItem=p.Target};target.SelectionChanged+=(_,_)=>{if(target.SelectedItem is string t){p.Target=t;p.Layout.Focus=null;Commit(r.Section);Draw();}};properties.Children.Add(target);}
        properties.Children.Add(new TextBlock{Text="Condition",Margin=new(0,6,0,1)});var condition=new ComboBox{ItemsSource=r.Section.Group.Screen=="combat_training"?Conditions:new[]{""},SelectedItem=p.Condition,IsEnabled=!p.Action&&r.Section.Group.Screen=="combat_training"};condition.SelectionChanged+=(_,_)=>{if(condition.SelectedItem is string c){p.Condition=c;Commit(r.Section);Draw();}};properties.Children.Add(condition);Draw();
    }
    private void EditAppearance(){
        if(Selected is not {} row)return;var p=row.Page;var v=Clone(p.Layout);var root=style.Nodes.Single(x=>x.When=="Combat tutorial coach");var card=root.Children.Single(x=>x.Binding=="ui.frame");var text=card.Children.Single(x=>x.Binding=="ui.explanation");
        var body=new StackPanel{Margin=new(14)};var dialog=new Window{Title="Frame appearance",Owner=Window.GetWindow(this),Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Width=355,Height=Math.Min(720,SystemParameters.WorkArea.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner};
        void Colour(string label,string initial,Action<string> set){body.Children.Add(new TextBlock{Text=label,Margin=new(0,7,0,1)});var chip=new Border{Height=25,Background=CombatCanvas.Brush(initial),BorderBrush=Brushes.Gray,BorderThickness=new(1)};body.Children.Add(chip);var hex=new TextBox{Text=initial,Margin=new(0,2,0,3)};body.Children.Add(hex);var c=CombatCanvas.Brush(initial).Color;var sliders=new Slider[4];bool busy=false;
            for(int i=0;i<4;i++){var grid=new Grid();grid.ColumnDefinitions.Add(new(){Width=new(25)});grid.ColumnDefinitions.Add(new());grid.Children.Add(new TextBlock{Text="RGBA"[i].ToString()});var s=new Slider{Minimum=0,Maximum=255,Value=i==0?c.R:i==1?c.G:i==2?c.B:c.A};sliders[i]=s;Grid.SetColumn(s,1);grid.Children.Add(s);body.Children.Add(grid);}
            foreach(var slider in sliders)slider.ValueChanged+=(_,_)=>{if(busy)return;var color=Color.FromArgb((byte)sliders[3].Value,(byte)sliders[0].Value,(byte)sliders[1].Value,(byte)sliders[2].Value);hex.Text=color.ToString();};
            hex.TextChanged+=(_,_)=>{if(!System.Text.RegularExpressions.Regex.IsMatch(hex.Text,"^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$"))return;try{var color=CombatCanvas.Brush(hex.Text);chip.Background=color;busy=true;sliders[0].Value=color.Color.R;sliders[1].Value=color.Color.G;sliders[2].Value=color.Color.B;sliders[3].Value=color.Color.A;busy=false;set(hex.Text);}catch(FormatException){busy=false;}};
        }
        Colour("Highlight and pointer",v.HighlightColor??root.Children.Single(x=>x.Binding=="ui.focus").Stroke,c=>v.HighlightColor=c);
        Colour("Screen dimming",v.DimColor??root.Fill,c=>v.DimColor=c);
        Colour("Coach panel",v.PanelFill??card.Fill,c=>v.PanelFill=c);
        Colour("Instruction text",v.TextColor??text.Ink,c=>v.TextColor=c);
        body.Children.Add(new TextBlock{Text="Instruction font size",Margin=new(0,7,0,1)});var font=new Slider{Minimum=8,Maximum=40,Value=v.BodyFont??text.Font,TickFrequency=1,IsSnapToTickEnabled=true,AutoToolTipPlacement=System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft};font.ValueChanged+=(_,_)=>v.BodyFont=font.Value;body.Children.Add(font);
        var buttons=new WrapPanel();buttons.Children.Add(ButtonFor("Apply",()=>dialog.DialogResult=true));buttons.Children.Add(ButtonFor("Cancel",()=>dialog.DialogResult=false));body.Children.Add(buttons);if(dialog.ShowDialog()==true){p.Layout=v;Commit(row.Section);Draw();}
    }
    private string Sample(string text,LessonMoment m){var move=m.Move(course);return text.Replace("{mentor}",course.Mentor).Replace("{className}",course.Name).Replace("{principle}",course.Principle).Replace("{health}",m.State.Health.ToString()).Replace("{companion}",course.Companion).Replace("{moveName}",move?.Name??"").Replace("{actionInstruction}",m.Instruction==""?move?.Hint??"":m.Instruction).Replace("{rewards}","Finish to earn EXP and 50 gold.").Replace("{potionIntro}",$"You're at {m.State.Health}/100 HP. A healing potion restores lost health. In a real fight you need one in your bag, and healing potions share a cooldown.").Replace("{potionOpen}","Tap Consumable to open the potion tray. You'll choose what to drink next.").Replace("{potionDrink}","Tap the healing potion to drink it now. This practice tonic restores up to 30 HP. It won't use anything from your bag.");}
    private (int W,int H) Size=>devices.SelectedIndex switch{1=>(320,640),2=>(640,320),3=>(800,1280),_=>(412,892)};
    private void Draw(){if(Selected is not {} r){preview.Content=null;return;}preview.Content=RenderFrame(r,true);}
    internal int FrameCount(string classId,string lessonMode){onboarding=null;course=TutorialCourse.All.Single(c=>c.Id==classId);mode=lessonMode;LoadCourse();return Rows(false).Count;}
    internal FrameworkElement CheckAdventureFrame(string id,int index,int band){onboarding=doc.Tutorials.Single(t=>t.Id==id);LoadCourse();devices.SelectedIndex=band;timeline.SelectedIndex=index;return RenderFrame((Row)timeline.SelectedItem,false);}
    internal FrameworkElement CheckFrame(string classId,string lessonMode,int index,int band){FrameCount(classId,lessonMode);devices.SelectedIndex=band;timeline.SelectedIndex=index;return RenderFrame((Row)timeline.SelectedItem,false);}
    internal string[] CheckActions(string classId,string lessonMode){FrameCount(classId,lessonMode);return Rows(false).Where(r=>r.Page.Action&&r.Section.Moment.Event=="required_action").Select(r=>r.Section.Moment.Move(course)!.Id).ToArray();}
    internal bool CheckIsolatedEdit(){
        FrameCount("hunter","guided");var r=Rows(false).First();r.Page.Text="Isolated editor test.";r.Page.Layout.Panel=new(.1,.2,.8,.25);r.Page.Layout.Parts["explanation"]=new(.2,.2,.7,.5);r.Page.Layout.HighlightColor="#FFD700";Commit(r.Section);
        doc.Validate();FrameCount("mage","guided");bool separate=Rows(false).First().Page.Text!="Isolated editor test.";FrameCount("hunter","class");separate&=Rows(false).First().Page.Text!="Isolated editor test.";FrameCount("hunter","guided");var page=Rows(false).First().Page;bool kept=page.Text=="Isolated editor test."&&page.Layout.Panel?.Y==.2&&page.Layout.Parts.ContainsKey("explanation");doc.Tutorials.Remove(r.Section.Group);LoadCourse();return separate&&kept;
    }
}
