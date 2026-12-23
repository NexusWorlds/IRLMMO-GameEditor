using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using IRLMMO.GameEditor;
using System.Reflection;

partial class SceneCheck
{
 static void TestAdvanced(DockPanel dock,CombatCanvas canvas,Grid workspace,WrapPanel tools,string path)
 {
    var designer=canvas.Pick!.Target!;
    const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
    object? Call(string name,params object?[] args)=>designer.GetType().GetMethod(name,flags)!.Invoke(designer,args);
    void Keypress(Key key,ModifierKeys mods=ModifierKeys.Control)=>Check((bool)Call("HandleKey",key,mods,false,canvas)!,"hotkey "+key);
    void Load()=>Call("Load",path);
    var preview=tools.Children.OfType<CheckBox>().Single(b=>(string)b.Content=="Preview");
    void Demo(bool state){preview.IsChecked=state;preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    var sim=(WrapPanel)dock.Children[1];
    var scenes=sim.Children.OfType<ComboBox>().Single(c=>c.Items.Contains("Loot roll"));
    Demo(false);scenes.SelectedItem="Casting";Load();
    canvas.Preview=new();canvas.Compose();
    LayoutPart Add(string kind)
    {
       var inserts=(WrapPanel)((DockPanel)workspace.Children[0]).Children[1];
       var b=AddTool(workspace,kind);
       b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return canvas.Selected!;
    }
    CombatCanvas.Instance View(LayoutPart p)=>canvas.ViewOf(p)??throw new Exception("Hidden: "+p.Name);
    LayoutPart Get(string id)=>CombatLayout.Walk(canvas.Roots).Single(p=>p.Id==id);
    double Left(LayoutPart p)=>View(p).Box.Left;
    var a=Add("Bar");var b=Add("Button");var c=Add("Text");
    a.X=-85;a.Y=-50;b.X=8;c.X=140;c.Y=44;canvas.Compose();
    canvas.Pick!(a);canvas.Toggle(b);canvas.Toggle(c);Check(canvas.Others.Count==2,"Ctrl-select");
    var area=canvas.InArea(View(a).Box);Check(area.Contains(a) && !area.Contains(a.Children[0]),"Marquee deduplicates descendants");
    Call("Arrange",4);
    Check(View(a).Box.Y+View(a).Box.Height/2==View(b).Box.Y+View(b).Box.Height/2,"Vertical centres");
    Call("Arrange",6);Check(Math.Abs(Left(c)-View(b).Box.Right-(Left(b)-View(a).Box.Right))<.01,"Equal spacing");
    var original=Left(a);Keypress(Key.Right,ModifierKeys.Shift);
    Check(Left(a)==original+10,"Nudge selection");
    Keypress(Key.G);var group=canvas.Selected!;
    Check(group.IsGroup && group.Children.Count==3 && Math.Abs(Left(a)-original-10)<.01,"Group preserves bounds");
    Keypress(Key.G,ModifierKeys.Control|ModifierKeys.Shift);
    Check(canvas.Others.Count==2 && canvas.Roots.Contains(a) && Math.Abs(Left(a)-original-10)<.01,"Ungroup preserves bounds");
    Keypress(Key.D);Check(canvas.Others.Count==2,"Duplicate all selected");
    Keypress(Key.Delete,ModifierKeys.None);Check(canvas.Selected==null,"Delete selection");
    Keypress(Key.Z);Check(canvas.Others.Count==2,"Undo restores multi-selection");
    Keypress(Key.Z);a=Get(a.Id);b=Get(b.Id);c=Get(c.Id);
    canvas.Pick!(a);a.LockAspect=true;var start=View(a);
    foreach(int grip in Enumerable.Range(0,8)){
        var scaled=CombatCanvas.DragBounds(start,new Vector(37,17),grip,true);
        Check(Math.Abs(scaled.Width/scaled.Height-start.Box.Width/start.Box.Height)<.001,"Locked aspect "+grip);
    }
    var snap=canvas.SnapToParts(start,new Rect(2,2,55,55),-1);
    Check(snap.Left==0 && snap.Top==0,"Guide to parent");
    var x=Left(a);Call("MoveLayer",a,b,0);
    Check(b.Children.Contains(a) && Math.Abs(Left(a)-x)<.01,"Reparent with preserved geometry");
    Call("MoveLayer",b,a,0);Check(canvas.Roots.Contains(b),"Cycle rejected");
    Call("MoveLayer",a,c,-1);Check(canvas.Roots.IndexOf(a)==canvas.Roots.IndexOf(c)-1,"Reorder before");
    Call("MoveLayer",a,c,1);Check(canvas.Roots.IndexOf(a)==canvas.Roots.IndexOf(c)+1,"Reorder after");
    Console.WriteLine("Selection, grouping, spacing, multi-edit history, aspect, guides and tree moves passed.");

    Load();var panel=Add("Button");panel.Binding="";panel.Children.Clear();panel.W=220;panel.H=144;panel.Menu=true;panel.Name="Bag menu";
    var opener=Add("Text");opener.MenuTarget=panel.Id;opener.MenuAction="Toggle";opener.Y=-150;
    var closer=Add("Text");closer.MenuTarget=panel.Id;closer.MenuAction="Close";canvas.Compose();
    Call("MoveLayer",closer,panel,0);
    var graphic=Get("partyBuff");
    var icon=new LayoutPart{Art=graphic.Art,Kind="Image",W=20,H=20};panel.Children.Add(icon);canvas.Compose();
    canvas.Pick!(panel);canvas.Toggle(opener);Keypress(Key.G);
    var componentFile=Path.GetFullPath("sample-component.json");
    Call("SaveComponent",componentFile);
    Check(CombatLayout.Open(componentFile).Images.ContainsKey(graphic.Art),"Template includes art");
    var first=canvas.Selected!;
    Call("InsertComponent",componentFile,false);
    var clone=canvas.Selected!;
    var menu=clone.Children[0];var launch=clone.Children[1];var close=menu.Children[0];
    Check(first!=clone && panel.Id!=menu.Id && launch.MenuTarget==menu.Id && close.MenuTarget==menu.Id,"Remap menu targets");
    Check(CombatLayout.Walk(canvas.Roots).Select(p=>p.Id).Distinct().Count()==CombatLayout.Walk(canvas.Roots).Count(),"Independent template IDs");
    Demo(true);Check(canvas.ViewOf(menu)==null,"Preview starts closed");
    canvas.Activate!("menu:"+launch.Id);Check(canvas.ViewOf(menu)!=null && canvas.ViewOf(panel)==null,"Toggle correct copy");
    var centre=View(close).Box;var action=canvas.ActionAt(new Point(centre.X+centre.Width/2,centre.Y+centre.Height/2));
    Check(action=="menu:"+close.Id,"Nested button hit");
    canvas.Activate!(action!);Check(canvas.ViewOf(menu)==null,"Close menu");
    Demo(false);Check(canvas.ViewOf(menu)!=null,"Back to editing");
    Console.WriteLine("Component save, insert, art, internal links and Preview menu actions passed.");

    Load();var bar=Add("Bar");var label=bar.Children.Single();
    var profilePicker=sim.Children.OfType<ComboBox>().Single(combo=>combo.Items.Contains("Bard"));
    for(int i=0;i<CombatData.Classes.Length;i++){
        var profile=CombatData.Classes[i];
        profilePicker.SelectedIndex=i;Check(canvas.Preview.ClassIndex==i,"Class picker");
        for(int j=0;j<6;j++){
            var ability=canvas.Equipped(j);
            if(ability.Id==""){Check(!canvas.CanUse(j),"Empty slot disabled");continue;}
            Check(ability.Id.StartsWith(profile.Id+"_") && canvas.Art.ContainsKey(ability.Art),"Ability art "+ability.Id);
            Check(canvas.Caption(View(Get("action"+j)))==ability.Label,"Ability caption "+ability.Id);
        }
        var binding="class."+profile.Id+".progress";
        CombatBindings.Bind(bar,CombatBindings.Choices("Meter").First(choice=>choice.Key==binding));
        canvas.Compose();
        Check(Math.Abs(canvas.Ratio(View(bar))-(double)profile.Value/profile.Max)<.0001 && canvas.Caption(View(label)).Contains(profile.Meter),"Class bar and label "+profile.Name);
        foreach(var field in profile.Details)Check(canvas.Data("class."+profile.Id+"."+field.Key)?.Label==field.Sample,"Detail "+field.Key);
    }
    profilePicker.SelectedIndex=0;Check(canvas.ViewOf(bar)==null,"Other class hidden");
    var picker=OptionsTray(sim).Children.OfType<ComboBox>().Single(combo=>combo.Items.Contains("Pug"));
    var cosmetic=Add("Pet");var combat=Add("Class pet");
    Check(canvas.Picture(View(cosmetic))=="cosmetic_pug" && combat.Binding=="self.classPet.panel","Pet insertion");
    picker.SelectedItem="Chick";Check(canvas.Picture(View(cosmetic))=="cosmetic_chick","Pet picker");
    picker.SelectedItem="None";Check(canvas.ViewOf(cosmetic)==null && canvas.ViewOf(combat)!=null,"Independent pet visibility");
    CombatBindings.Bind(bar,CombatBindings.Choices("Meter").Single(choice=>choice.Key=="self.classPet.health"));
    canvas.Compose();Check(canvas.Caption(View(label))=="504 / 600","Class pet bar label");
    profilePicker.SelectedItem="Mage";Check(canvas.ViewOf(combat)==null && canvas.ViewOf(bar)==null,"Unbound class hides pet");
    profilePicker.SelectedItem="Hunter";picker.SelectedItem="Pug";Load();
    var buff=Add("Buff");var debuff=Add("Debuff");buff.Y=-180;debuff.Y=172;
    canvas.Preview=canvas.Preview with{Animate=true,Ready=false};canvas.Elapsed=.52;canvas.Compose();
    Check(canvas.Ratio(View(buff.Children[^1]))<1 && canvas.Caption(View(debuff.Children[2])).EndsWith("s"),"Timed effects");
    Check(!canvas.CanUse(1) && canvas.CanUse(0),"Initial cooldown");
    Shot(dock,1160,740,"effects.png");Shot(canvas,412,892,"feedback.png");
    canvas.Elapsed=5;canvas.Compose();Check(canvas.CanUse(1) && canvas.ViewOf(Get("cooldown"))==null,"Cooldown expired");
    Demo(true);canvas.Activate!("action.2");
    Check(!canvas.CanUse(2) && !canvas.CanUse(1) && canvas.GlobalLeft>0,"Slot plus global cooldown");
    canvas.Elapsed+=2;Check(!canvas.CanUse(2) && canvas.CanUse(1),"Global cooldown expires before slot");
    canvas.Preview=canvas.Preview with{Buffs=false,Debuffs=false,Low=true};canvas.Compose();
    Check(canvas.ConditionMet("low") && !canvas.ConditionMet("healthy") && canvas.ViewOf(buff)==null && canvas.ViewOf(debuff)==null,"Conditional visibility");
    Demo(false);Call("Load",path);
    Console.WriteLine("All ten class profiles, effects, cooldowns, availability, animation and conditions passed.");
 }
}
