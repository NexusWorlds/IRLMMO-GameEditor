using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Text.Json;
using IRLMMO.GameEditor;

partial class SceneCheck
{
    static void FightChecks(DockPanel dock,CombatCanvas canvas,WrapPanel tools,string path)
    {
        var doc=CombatLayout.Open(path);
        var c=new CombatCanvas{Roots=doc.Nodes,Art=doc.Decode(),Clean=true};
        CombatFight Start(CombatPreview p,int scenario=0)
        {
            c.Preview=p;c.Fight=null;c.Fight=new(c,scenario);c.SyncFight();return c.Fight;
        }
        int count=0,victories=0;
        var events=new HashSet<string>();
        foreach(var profile in Enumerable.Range(0,10))
        foreach(var (party,enemies) in new[]{(1,1),(1,2),(3,2),(4,3),(5,5)})
        foreach(var scenario in Enumerable.Range(0,3))
        foreach(bool alt in new[]{false,true})
        {
            var f=Start(new(Party:party,Enemies:enemies,ClassIndex:profile,PartyPets:true,Alternate:alt),scenario);
            for(int i=0;i<320 && f.Advancing;i++){
                f.Advance(10);
                foreach(var l in f.Floating)events.Add(l.Float.StartsWith("−")?l.Big?"crit":"hit":l.Float.StartsWith("+")?"heal":l.Float.Split(' ')[0]);
                if(i==7 || i==20){
                    c.SyncFight();
                    foreach(var v in c.VisibleParts){
                        if(v.Part.Kind=="Text")c.Caption(v);
                        if(v.Part.Kind=="Meter")Check(c.Ratio(v) is >=0 and <=1,"Meter bounds "+v.Part.Name);
                    }
                }
            }
            Check(!f.Advancing && f.Scene is "Defeat" or "Victory" or "Boss victory" or "Dungeon complete","Fight ends");
            if(f.Scene!="Defeat")victories++;
            Check(f.Team.Concat(f.Foes).All(u=>u.HP>=0 && u.HP<=u.Max && u.Mana>=0 && u.Mana<=100),"Fighter bounds");
            Check(f.Team.Concat(f.Pets.OfType<CombatFight.Unit>()).Sum(u=>u.Damage)==f.Foes.Sum(u=>u.Taken),"Damage accounting");
            count++;
        }
        Console.WriteLine($"{count} deterministic fights finished, {victories} victories. Feedback: {string.Join(", ",events)}");
        foreach(var e in new[]{"hit","crit","heal","Block","Dodge","Interrupt"})Check(events.Contains(e),"Scrolling "+e);
        var manual=Start(new(Low:true,ClassIndex:0,Party:1,Enemies:2));manual.Auto=false;
        CombatCanvas.Instance Layer(string id,int index=0)=>c.VisibleParts.Single(v=>v.Part.Id==id && v.Index==index);
        Check(c.ConditionMet("low") && c.Caption(Layer("partyNumber")).Contains("175"),"Low health");
        manual.Use(6);c.SyncFight();Check(manual.Potions==1 && !c.ConditionMet("low") && manual.Me.HP==615,"Drink potion");
        manual.Target=1;manual.Use(0);c.SyncFight();
        Check(c.Caption(Layer("encounter"))=="BONE SOLDIER" && Layer("target",1).Index==1 && c.Ratio(Layer("enemyHp",1))<1,"Target and damage");
        Check(c.Data("class.progress")?.Ratio==1 && !c.CanUse(2),"Mechanic and GCD");
        int life=manual.Selected.HP;manual.Use(2);Check(manual.Selected.HP==life,"Cooldown rejection");
        manual.Advance(31);manual.Use(4);c.SyncFight();Check(manual.Me.Interrupts==1,"Interrupt current target");
        manual.Use(7);Check(manual.RetreatAt==0,"Retreat confirmation");manual.Use(7);manual.Advance(60);
        Check(manual.Scene=="Retreated","Retreat delay");
        var feedback=Start(new(Party:1,Enemies:1,ClassIndex:4,Debuffs:false));feedback.Auto=false;
        feedback.Use(0);feedback.Advance(4);c.SyncFight();
        Check(feedback.Floating.Count==1,"Isolated scrolling hit");
        Shot(c,412,892,"hit-on.png");
        c.ScrollNumbers=false;c.InvalidateVisual();Shot(c,412,892,"hit-off.png");
        Check(!File.ReadAllBytes("hit-off.png").SequenceEqual(File.ReadAllBytes("hit-on.png")),"Damage paints on the canvas");
        c.ScrollNumbers=true;feedback.Advance(5);c.SyncFight();Shot(c,412,892,"hit-rising.png");
        Check(!File.ReadAllBytes("hit-rising.png").SequenceEqual(File.ReadAllBytes("hit-on.png")),"Scrolled frame");
        feedback.Advance(12);Check(feedback.Floating.Count==0,"Text expires");
        var loss=Start(new(Party:1,Enemies:5,ClassIndex:4,Low:true,Buffs:false));loss.Auto=false;loss.Advance(300);
        Check(loss.Scene=="Defeat","Defeat");
        var win=Start(new(Party:3,Enemies:2,Staff:true),1);
        while(win.Running)win.Advance(1);
        Check(win.Scene=="Loot roll","Default boss reaches loot");
        int end=win.Duration;
        win.RollLoot(true);win.Advance(39);Check(win.Scene=="Roll result" && win.Roll>0,"Roll hold");
        win.Advance(1);Check(win.Scene=="Boss victory" && win.Duration==end,"Victory after roll");
        var repeat=Start(new(Party:3,Enemies:2,Staff:true),1);repeat.Advance(end+200);
        Check(repeat.Scene=="Boss victory" && repeat.Roll==0 && repeat.Duration==end && repeat.Me.Damage==win.Me.Damage,"Repeatable playback and pass");
        var designer=canvas.Pick!.Target!;
        object? Call(string name,params object[] args)=>designer.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(designer,args);
        Call("Load",path);
        canvas.Preview=new(Party:3,Enemies:2,Staff:true,State:"Boss",PartyPets:true);
        canvas.Compose();var setup=canvas.Preview;
        string Snap()=>JsonSerializer.Serialize(canvas.Roots);
        var before=Snap();
        var launch=tools.Children.OfType<Button>().Single(x=>x.Content.ToString()!.Contains("Simulate"));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(launch);
        var toolbar=(WrapPanel)dock.Children[0];
        var live=canvas.Fight!;
        Check(canvas.Clean && live.Scenario==1,"Boss simulation");
        Button ButtonFor(string title)=>toolbar.Children.OfType<Button>().Single(b=>b.Content.ToString()==title);
        Click(ButtonFor("Pause"));Click(ButtonFor("Step +0.5s"));Check(live.Tick==10,"Pause step");
        Click(ButtonFor("Resume"));Call("RunSteps",99);
        Shot(dock,1280,840,"simulation.png");
        Check(live.Floating.Count>0,"Scrolling overlay during playback");
        var enemy=canvas.VisibleParts.First(v=>v.Part.Id=="enemyActor" && v.Index==1);
        var action=canvas.ActionAt(new Point(enemy.Box.Left+enemy.Box.Width*.7,enemy.Box.Top+enemy.Box.Height/2));
        Check(action=="enemy:1","Target hit");canvas.Activate!(action!);
        Check(live.Target==1,"Target changed");
        Click(ButtonFor("Restart"));live=canvas.Fight!;
        Check(live.Tick==0 && live.Target==0,"Restart");
        Call("RunSteps",end);Check(canvas.Preview.State=="Loot roll","Live loot");
        canvas.Activate!("loot.roll");Call("RunSteps",40);
        canvas.Activate!("report.open");Check(canvas.Preview.State=="Fight Stats","Staff report");
        Shot(canvas,412,892,"live-report.png");
        canvas.Activate!("report.close");canvas.Activate!("victory.rewards");
        Check(canvas.Preview.State=="Loot results","Loot summary");
        canvas.Activate!("finishCombatPresentation");
        Check(canvas.Fight==null && !canvas.Clean && canvas.Preview==setup && Snap()==before,"Exit restores designer");
        Click(launch);
        Call("HandleKey",Key.D1,ModifierKeys.None,false,canvas);
        var keyboard=canvas.Fight!;
        Check(keyboard.Me.Blocked>0 && keyboard.Foes[0].Shield==240-keyboard.Me.Blocked &&
            keyboard.Left(0)>0 && keyboard.Foes[0].HP==keyboard.Foes[0].Max,"Opening ability consumes boss shield");
        keyboard.Auto=false;Call("RunSteps",30);
        int hpBefore=keyboard.Selected.HP;
        Call("HandleKey",Key.NumPad2,ModifierKeys.None,false,canvas);
        Check(keyboard.Me.Damage>0 && keyboard.Selected.HP<hpBefore,"Second keyboard ability damages boss");
        Call("HandleKey",Key.Escape,ModifierKeys.None,false,canvas);
        Check(canvas.Fight==null && Snap()==before,"Escape");
        Console.WriteLine("Manual targeting, potions, interrupt, retreat, defeat, playback controls, boss flow and unchanged layout passed.");
    }
}
