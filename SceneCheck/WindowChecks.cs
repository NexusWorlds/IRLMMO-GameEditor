using System.IO;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;
using System.Reflection;

partial class SceneCheck
{
 static void CheckDiscordSettings(string folder)
 {
    Directory.CreateDirectory(folder);
    var doc=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Windows.editor.json"));
    var canvas=new CombatCanvas{Roots=doc.Nodes,Art=doc.Decode(),Clean=true};
    foreach(var (w,h) in new[]{(320,640),(412,892),(800,1280),(640,320)}){
        canvas.Preview=new(State:"Window · General",Width:w,Height:h);
        canvas.Compose();
        double bottom=0;
        foreach(var role in new[]{"plateHeading","showName","showTitle","showTag","plateInfo","discordTitle","discordStatus","discordSocial","discordLink","discordSharing","discordPreview"}){
            var row=canvas.VisibleParts.Single(v=>v.Part.Id=="general_"+role);
            Check(row.Part.Binding=="ui."+role && row.Box.Width>0 && row.Box.Left>=0 && row.Box.Right<=w+1 &&
                row.Box.Top>=bottom-1 && row.Box.Height>0,$"{w}x{h} invalid {role} {row.Box}");
            bottom=row.Box.Bottom;
        }
        Shot(canvas,w,h,Path.Combine(folder,$"settings-{w}.png"));
    }
    var docSocial=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Social.editor.json"));
    var sample=new SocialPreview();
    var view=new CombatCanvas{Clean=true,Roots=docSocial.Nodes,Art=docSocial.Decode()};
    foreach(int page in new[]{0,24,14})foreach(var (w,h) in new[]{(320,640),(412,892),(800,1280),(640,320)}){
        sample.Open(page);
        view.Preview=new(State:sample.Scene,Width:w,Height:h,Social:sample);
        view.ResetScroll();view.Compose();
        var key=page==0?"social.discordFriends":page==14?"social.voicePeer.0":"social.discordOption.0";
        var first=view.VisibleParts.Single(v=>v.Part.Binding==key);
        Check(first.Box.Width>0 && first.Box.Left>=0 && first.Box.Right<=w+1,"Discord friends binding "+key);
        if(page==14){
            Check(view.VisibleParts.Any(v=>v.Part.Binding=="social.voiceLevels")&&SocialPreview.Action(key),"Voice mix instructions and action");
            foreach(int level in new[]{50,0,100}){
                sample.VoiceLevel=level;sample.Open(page);
                Check(sample.Value(key)=="Mira   ·   "+(level==0?"Muted":level+"%"),"Voice preview level");
            }
        }
        Shot(view,w,h,Path.Combine(folder,$"friends-{page}-{w}.png"));
    }
    Console.WriteLine("Discord settings, friends and voice passed at four sizes.");
 }

 static void TestScenes(string path)
 {
    var doc=CombatLayout.Open(path);
    var canvas=new CombatCanvas{Roots=doc.Nodes,Art=doc.Decode()};
    CombatCanvas.Instance Part(string id)=>canvas.VisibleParts.First(x=>x.Part.Id==id);
    int cases=0;
    foreach(var (w,h) in new[]{(320,640),(412,892),(480,960),(393,945),(800,1280),(673,841)})
    foreach(var landscape in new[]{false,true})
    foreach(var state in CombatPreview.Modes)
    foreach(var staff in new[]{false,true})
    foreach(var scale in new[]{1.0,1.3})
    {
        canvas.Preview=new(State:state,Width:landscape?h:w,Height:landscape?w:h,Staff:staff,FontScale:scale);
        canvas.Compose();cases++;
        Check(canvas.Warning=="",$"{state} {w} {h} {canvas.Warning}");
        Check(canvas.VisibleParts.Any(v=>v.Part.Id=="post_report")==(staff && state=="Fight Stats"),"Staff report gated");
        Check(canvas.VisibleParts.Any(v=>v.Part.Id=="post_statsButton")==(staff && state is "Boss victory" or "Boss party"),"Staff button gated");
        Check(canvas.VisibleParts.Any(v=>v.Part.Id=="post_score")==(state=="Roll result"),"Dice score state");
        if(canvas.Preview.Modal && staff && scale==1 && w==412 && !landscape)Shot(canvas,w,h,state+".png");
        if(state=="Loot roll" && !landscape && w==320 && scale>1)Shot(canvas,w,h,"narrow.png");
    }
    canvas.Preview=new(State:"Fight Stats",Staff:true,Width:640,Height:320);canvas.Compose();
    var last=Part("post_fighter3Absorption");
    Check(!last.Clip!.Value.IntersectsWith(last.Box),"Clipped content starts out of view");
    Check(canvas.Scroll(Part("post_fighters"),2000),"Scroll staff report");
    last=Part("post_fighter3Absorption");
    Check(last.Clip!.Value.Contains(last.Box),"Reach final minion");
    Shot(canvas,640,320,"landscape.png");
    var old=CombatLayout.Open(path);old.Version=1;old.Nodes.RemoveAll(p=>p.Id.StartsWith("post_"));
    old.Nodes[0].Name="My battlefield";
    old.Upgrade(CombatLayout.Open(path));old.Save("upgrade.json");
    var loaded=CombatLayout.Open("upgrade.json");
    Check(loaded.Version==5 && loaded.Nodes.Count==doc.Nodes.Count && loaded.Nodes[0].Name=="My battlefield","Upgrade");
    var stylePath=Path.GetFullPath("test-styles.json");
    var styles=new StyleLibrary(stylePath);
    var style=StyleLibrary.Defaults["Game window"];styles.Store("Menu",style);
    var reopen=new StyleLibrary(stylePath);reopen.Load();var layer=CombatBindings.Create("Bar",false);
    reopen.Custom["Menu"].Apply(layer);
    Check(LayerStyle.From(layer)==style && layer.Binding=="party.0.health" && layer.W==164 && layer.Children.Count==1,"Reopen preset");
    reopen.Store("Menu",null);reopen.Load();Check(reopen.Custom.Count==0,"Remove preset");
    Console.WriteLine($"{cases} scene checks, scroll reachability, layout migration and preset persistence passed.");
 }
 static void TestDesigner(DockPanel dock,CombatCanvas canvas,Grid workspace,WrapPanel tools)
 {
    var inserts=(WrapPanel)((DockPanel)workspace.Children[0]).Children[1];
    void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    void Add(string name)=>Click(AddTool(workspace,name[2..]));
    var fields=(StackPanel)((ScrollViewer)workspace.Children[2]).Content;
    void Choose(string key){
        var p=canvas.Selected!;
        var picker=fields.Children.OfType<ComboBox>().First();
        picker.SelectedItem=picker.Items.Cast<CombatBindings.Choice>().First(c=>c.Key==key);
        Check(p.Binding==key,"Binding picker "+key);
    }
    Add("+ Bar");
    Check(canvas.Ratio(canvas.Current!)==.84,"Player 1 HP");
    Choose("party.1.health");
    Check(canvas.Ratio(canvas.Current!)==.56 && canvas.Caption(canvas.VisibleParts.Last())=="700 / 1250","Player 2 linked HP");
    Choose("self.health");canvas.Preview=canvas.Preview with{Low=true};canvas.Compose();
    Check(canvas.Ratio(canvas.Current!)==.14 && canvas.Caption(canvas.VisibleParts.Last())=="175 / 1250","Low HP");
    var preset=fields.Children.OfType<ComboBox>().Last(c=>c.Items.Contains("Apply appearance preset…"));
    var previous=LayerStyle.From(canvas.Selected!);preset.SelectedIndex=1;
    Check(LayerStyle.From(canvas.Selected!)!=previous,"Preset click");
    Click((Button)tools.Children[3]);Check(LayerStyle.From(canvas.Selected!)==previous,"Undo preset");
    Add("+ Button");Choose("action.1");
    var button=canvas.Selected!;
    CombatCanvas.Instance Child(int index)=>canvas.VisibleParts.Single(v=>v.Part==button.Children[index]);
    Check(canvas.Caption(Child(1))=="Gap" && canvas.Picture(Child(0))==CombatBindings.Icons[1],"Ability binding");
    canvas.Preview=canvas.Preview with{Alternate=true};canvas.Compose();
    Check(canvas.Caption(Child(1))=="Read" && canvas.Picture(Child(0))=="ability_hunter_read_the_sign","Loadout swap");
    Choose("action.6");Check(canvas.Caption(Child(1))=="Bag","Consumable");
    Choose("loot.roll");Check(button.Children[0].Art=="ic_group_loot_dice","Loot button icon");
    Choose("action.7");Check(canvas.Caption(Child(1))=="Retreat","Retreat");
    Shot(dock,1140,700,"button.png");
    var sim=(WrapPanel)dock.Children[1];
    var scenes=sim.Children.OfType<ComboBox>().Single(c=>c.Items.Contains("Loot roll"));
    void Toggle(WrapPanel bar,string text,bool value){
        var flag=bar.Children.OfType<CheckBox>().Single(c=>(string)c.Content==text);
        flag.IsChecked=value;flag.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    Toggle(OptionsTray(sim),"Staff",true);scenes.SelectedItem="Loot roll";Toggle(tools,"Preview",true);
    void Tap(string id,string next){
        var b=canvas.VisibleParts.Single(v=>v.Part.Id==id).Box;
        var key=canvas.ActionAt(new Point(b.Left+b.Width/2,b.Top+b.Height/2));
        Check(key!=null,"Action hit "+id);canvas.Activate!(key!);
        Check(canvas.Preview.State==next,"Navigate "+id+" to "+next);
    }
    Tap("post_dice","Roll result");
    var designer=canvas.Pick!.Target!;
    void Tick()=>designer.GetType().GetMethod("AdvanceDemo",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(designer,null);
    Tick();Tick();Check(canvas.Preview.State=="Boss victory","Score reveal");
    Tap("post_statsButton","Fight Stats");Tap("post_back","Boss victory");Tap("post_rewards","Victory");
    scenes.SelectedItem="Loot roll";Tap("post_pass","Boss victory");
    scenes.SelectedItem="Loot roll";for(int i=0;i<10;i++)Tick();
    Check(canvas.Preview.State=="Boss victory","Timed pass");
    scenes.SelectedItem="Fight Stats";Toggle(OptionsTray(sim),"Staff",false);
    Check(!scenes.Items.Contains("Fight Stats") && !canvas.VisibleParts.Any(v=>v.Part.Binding.StartsWith("report.")),"Staff off");
    Console.WriteLine("Designer binding controls, slot loadout, presets and interactive loot / honors / staff flow passed.");
 }
}
