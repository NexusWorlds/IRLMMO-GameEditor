using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private readonly DispatcherTimer playerTimer=new(){Interval=TimeSpan.FromMilliseconds(33)};
        private readonly Stopwatch wall=new();
        private CombatPreview? savedPreview;
        private bool savedClean,paused,autoplay=true;
        private int scenario;
        private double speed=1,carry;
        private WrapPanel transport=null!;
        private ScrollViewer rosterView=null!,logView=null!;
        private Button pauseButton=null!,stepButton=null!;
        private CheckBox autoBox=null!;
        private TextBlock timerLabel=null!,outcomeLabel=null!,totalsLabel=null!,actionLabel=null!;
        private readonly List<TextBlock> shortcutsLive=[];
        private StackPanel feed=null!;
        private CombatFight.Line? lastLog;
        private readonly List<Action> refreshRows=[];
        private static TextBlock Readout(string text,double size=12,string ink="#334659",bool bold=false)
        {
            return new TextBlock{Text=text,FontSize=size,Foreground=CombatCanvas.Brush(ink),
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Margin=new(4)};
        }
        private static ScrollViewer Side(Panel content,int column,string fill)
        {
            var holder=new ScrollViewer{Content=content,Background=CombatCanvas.Brush(fill),Padding=new(7),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            Grid.SetColumn(holder,column);return holder;
        }
        private void SetupPlayer(WrapPanel commands)
        {
            var simulate=Btn("▶  Simulate","Play this layout with local sample combat. Esc returns to the designer.",StartFight);
            simulate.Background=CombatCanvas.Brush("#11665F");simulate.Foreground=Brushes.White;simulate.FontWeight=FontWeights.SemiBold;
            commands.Children.Insert(6,simulate);
            playerTimer.Tick+=(_,_)=>{
                if(!View.IsVisible || canvas.Fight==null){playerTimer.Stop();return;}
                if(paused || !canvas.Fight.Advancing){wall.Restart();return;}
                double seconds=Math.Min(.25,wall.Elapsed.TotalSeconds);wall.Restart();
                carry+=seconds*20*speed;
                int steps=(int)carry;carry-=steps;
                if(steps>0)RunSteps(steps);
            };
            View.IsVisibleChanged+=(_,_)=>{
                if(canvas.Fight==null)return;
                if(!View.IsVisible){PauseFight(true);playerTimer.Stop();}
                else{wall.Restart();playerTimer.Start();}
            };
        }
        private void StartFight()
        {
            if(canvas.Fight!=null)return;
            ClosePalettes();comparison?.Close();checkStatus.Visibility=recoveryStatus.Visibility=Visibility.Collapsed;
            canvas.Focus();canvas.CancelGesture();clock.Stop();frames.Stop();animation.Stop();
            savedPreview=canvas.Preview;savedClean=canvas.Clean;
            scenario=savedPreview.State switch{
                "Boss" or "Boss victory" or "Boss party" or "Loot roll" or "Roll result" or "Fight Stats" or "Loot results"=>1,
                "Dungeon complete"=>2,_=>0};
            canvas.Clean=true;
            View.Children[0].Visibility=View.Children[1].Visibility=Visibility.Collapsed;
            workspace.Children[0].Visibility=right.Visibility=Visibility.Collapsed;
            pauseButton=Btn("Pause","Space pauses or resumes playback.",()=>PauseFight(!paused));
            stepButton=Btn("Step +0.5s","Advance half a second while paused.",()=>RunSteps(10));
            autoBox=Tick("Auto-play",autoplay,"Automatically use your abilities. Allies and enemies act in either mode.",v=>{
                autoplay=v;if(canvas.Fight is {} f)f.Auto=v;canvas.Focus();});
            transport=Row(Btn("■  Stop","Return to your unchanged layout (Esc).",StopFight),
                pauseButton,stepButton,Btn("Restart","Replay with the same setup.",RestartFight),
                Options(CombatFight.Scenarios,scenario,"Change encounter and restart.",i=>{scenario=i;RestartFight();}),
                Options(["0.5×","1×","2×","4×"],Array.IndexOf(new double[]{.5,1,2,4},speed),"Playback speed.",i=>speed=new double[]{.5,1,2,4}[i]),
                autoBox,Tick("Scrolling text",canvas.ScrollNumbers,"Show combat events over their targets.",v=>{canvas.ScrollNumbers=v;canvas.InvalidateVisual();}),
                Btn("Rotate","Switch orientation for this simulation.",()=>{
                    var p=canvas.Preview;canvas.Preview=p with{Width=p.Height,Height=p.Width};canvas.Compose();Fit();}),
                Options(["Fit","75%","100%","150%"],0,"Preview magnification.",i=>{zoom=new double[]{0,.75,1,1.5}[i];Fit();}));
            savedZoom=zoom;zoom=0;
            DockPanel.SetDock(transport,Dock.Top);View.Children.Insert(0,transport);
            RestartFight();
        }
        private double savedZoom;
        private void RestartFight()
        {
            if(savedPreview==null)return;
            if(canvas.Fight!=null){workspace.Children.Remove(rosterView);workspace.Children.Remove(logView);}
            canvas.Fight=null;canvas.OpenMenus.Clear();canvas.ResetScroll();canvas.ResetAnimation();
            canvas.Preview=savedPreview with{Width=canvas.Preview.Width,Height=canvas.Preview.Height};
            var fight=new CombatFight(canvas,scenario){Auto=autoplay};canvas.Fight=fight;
            var left=new StackPanel();
            left.Children.Add(Readout("SIMULATION",11,"#137569",true));
            left.Children.Add(timerLabel=Readout("00:00",26,"#132E3B",true));
            left.Children.Add(outcomeLabel=Readout("",13,"#137569",true));
            refreshRows.Clear();
            void Roster(string title,CombatFight.Unit[] units){
                left.Children.Add(Readout(title,11,"#536775",true));
                foreach(var u in units){
                    var name=Readout("",12,"#1E3544",true);
                    var hp=new ProgressBar{Height=6,Maximum=u.Max,Margin=new(4,0,4,5),BorderThickness=new(0),
                        Foreground=CombatCanvas.Brush(u.Foe?"#DA6255":"#15967D"),Background=CombatCanvas.Brush("#CCDCE0")};
                    var row=new StackPanel();row.Children.Add(name);row.Children.Add(hp);
                    var button=Btn("",u.Foe?"Focus attacks here.":"Target this ally for support.",()=>FightAction((u.Foe?"enemy:":"party:")+u.Index));
                    button.Content=row;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new(2);button.BorderThickness=new(1);
                    left.Children.Add(button);
                    refreshRows.Add(()=>{
                        bool chosen=(u.Foe?fight.Target:fight.Ally)==u.Index;
                        button.BorderBrush=CombatCanvas.Brush(chosen?"#188A83":"#D6E1E3");
                        button.Background=CombatCanvas.Brush(chosen?"#DDF4F0":"#FFFFFF");
                        name.Text=u.Name+"   "+(u.Alive?$"{u.Health*100:0}%":"Down");
                        hp.Value=u.HP;
                    });
                }
            }
            Roster("ENEMIES",fight.Foes);Roster("PARTY",fight.Team);
            left.Children.Add(Readout("YOUR LOADOUT",11,"#536775",true));
            left.Children.Add(actionLabel=Readout(""));
            shortcutsLive.Clear();
            for(int i=0;i<6;i++){
                var text=Readout("",12);text.Margin=new(4,1,4,1);shortcutsLive.Add(text);
                left.Children.Add(text);
            }
            left.Children.Add(Readout("Click a target or ally. Keys 1–6 use abilities, 7 drinks a potion and 8 retreats. Press 8 again to confirm.",11));
            rosterView=Side(left,0,"#F1F6F7");
            var log=new StackPanel();
            log.Children.Add(Readout("Combat log",17,CombatFight.White,true));
            log.Children.Add(totalsLabel=Readout("",12,CombatFight.Blue));
            log.Children.Add(new Separator{Margin=new(4,6,4,6),Opacity=.3});
            log.Children.Add(feed=new StackPanel());
            logView=Side(log,2,"#162635");lastLog=null;
            workspace.Children.Add(rosterView);workspace.Children.Add(logView);
            carry=0;PauseFight(false);playerTimer.Start();Fit();
        }
        private void PauseFight(bool stop)
        {
            paused=stop;wall.Restart();UpdatePlayer();canvas.Focus();
        }
        private void RunSteps(int ticks)
        {
            if(canvas.Fight is not {} f)return;
            f.Advance(ticks);UpdatePlayer();
        }
        private void UpdatePlayer()
        {
            if(canvas.Fight is not {} f)return;
            canvas.SyncFight();
            pauseButton.Content=paused?"Resume":"Pause";
            pauseButton.IsEnabled=f.Advancing;stepButton.IsEnabled=paused && f.Advancing;
            timerLabel.Text=f.TimeStamp;
            outcomeLabel.Text=f.Running?(paused?"Paused":f.Profile.Name+" · "+(f.Auto?"Auto":"Manual")):f.Scene;
            foreach(var update in refreshRows)update();
            actionLabel.Text=$"{f.Profile.Name}  ·  {f.Potions} potions\n{f.Progress}";
            for(int i=0;i<6;i++){
                var line=shortcutsLive[i];var reason=f.Blocked(i);
                line.Text=$"{i+1}   {f.Moves[i].Label}"+(f.Left(i)>0?$"    {f.Left(i):0.0}s":"");
                line.Foreground=CombatCanvas.Brush(reason==""?"#0D6259":"#647888");
                line.ToolTip=reason==""?f.Moves[i].Id.Replace('_',' '):reason;
            }
            totalsLabel.Text=$"Your damage   {f.Me.Damage:N0}   ·   {f.Me.Damage/Math.Max(1,f.Seconds):0} DPS\nHealing   {f.Me.Healing:N0}   ·   Blocked   {f.Me.Absorbed:N0}";
            if(!ReferenceEquals(lastLog,f.History.LastOrDefault())){
                foreach(var e in f.History.AsEnumerable().Reverse().TakeWhile(e=>!ReferenceEquals(e,lastLog)).Take(60).Reverse()){
                    feed.Children.Insert(0,Readout(CombatFight.Stamp(e.At)+"   "+e.Message,12,e.Color,e.Big));
                }
                while(feed.Children.Count>60)feed.Children.RemoveAt(feed.Children.Count-1);
                lastLog=f.History.LastOrDefault();
            }
            status.Text="Offline simulation    ·    "+(f.Advancing?"Space to pause or resume    ·    ":"")+"Esc to return to the editor    ·    Sample values and rewards";
        }
        private void FightAction(string key)
        {
            if(canvas.Fight is not {} f)return;
            canvas.Focus();
            if(key.StartsWith("menu:") && f.Running){
                var part=CombatLayout.Walk(layout.Nodes).FirstOrDefault(p=>p.Id==key[5..]);
                if(part!=null)canvas.ToggleMenu(part);
                return;
            }
            if(f.Running){
                if(key.StartsWith("party:") && int.TryParse(key[6..],out int ally) && ally>=0 && ally<f.Team.Length)f.Ally=ally;
                if(key.StartsWith("enemy:") && int.TryParse(key[6..],out int foe) && foe>=0 && foe<f.Foes.Length && f.Foes[foe].Alive)f.Target=foe;
                int slot=CombatBindings.Slot(key);
                if(slot>=0){
                    if(paused){status.Text="Paused. Resume or step forward to continue.";return;}
                    if(slot==7){autoBox.IsChecked=autoplay=f.Auto=false;}
                    f.Use(slot);
                }
            }
            else switch(key){
                case "loot.roll":case "loot.pass":if(!paused)f.RollLoot(key=="loot.roll");break;
                case "report.open" when f.Setup.Staff && f.Scene=="Boss victory":f.Scene="Fight Stats";break;
                case "report.close" when f.Scene=="Fight Stats":f.Scene="Boss victory";break;
                case "victory.rewards" when f.Scene=="Boss victory":f.Scene="Loot results";break;
                case "dungeon.return":case "finishCombatPresentation":StopFight();return;
            }
            UpdatePlayer();
        }
        private bool PlayerKey(Key key,ModifierKeys mods,bool repeat)
        {
            if(mods!=ModifierKeys.None)return true;
            if(repeat)return true;
            if(key==Key.Escape)StopFight();
            else if(key==Key.Space && canvas.Fight!.Advancing)PauseFight(!paused);
            else if(key>=Key.D1 && key<=Key.D8)FightAction("action."+(key-Key.D1));
            else if(key>=Key.NumPad1 && key<=Key.NumPad8)FightAction("action."+(key-Key.NumPad1));
            else return false;
            return true;
        }
        private void StopFight()
        {
            if(savedPreview==null)return;
            playerTimer.Stop();wall.Reset();
            workspace.Children.Remove(rosterView);workspace.Children.Remove(logView);refreshRows.Clear();
            View.Children.Remove(transport);
            View.Children[0].Visibility=View.Children[1].Visibility=Visibility.Visible;
            workspace.Children[0].Visibility=right.Visibility=Visibility.Visible;
            checkStatus.Visibility=recoveryStatus.Visibility=Visibility.Visible;
            canvas.Fight=null;canvas.Preview=savedPreview;savedPreview=null;canvas.Clean=savedClean;
            zoom=savedZoom;canvas.OpenMenus.Clear();canvas.ResetScroll();
            Motion();RestartDemo();Refresh(false);Fit();canvas.Focus();
        }
    }
}
