using System.Windows.Controls;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private readonly ComboBox scenes=new(){Margin=new(2),Padding=new(5,3,5,3),ToolTip="Choose a combat scene. Enable Staff for Fight Stats."};
        private readonly DispatcherTimer clock=new(){Interval=TimeSpan.FromSeconds(1)};
        private string previousBoss="Boss victory";
        private int revealTicks;
        private readonly DispatcherTimer frames=new(){Interval=TimeSpan.FromMilliseconds(33)};
        private readonly System.Diagnostics.Stopwatch animation=new();
        private int lastFrame;
        private void Motion()
        {
            if(canvas.Fight!=null)return;
            frames.Stop();animation.Reset();canvas.ResetAnimation();lastFrame=0;
            if(View.IsVisible && canvas.Live && canvas.Preview.Animate){animation.Start();frames.Start();}
            canvas.Compose();
        }
        private void SetupScenes()
        {
            scenes.ItemsSource=CombatPreview.Modes[..^1];
            scenes.SelectedItem="Casting";
            scenes.SelectionChanged+=(_,_)=>{
                if(scenes.SelectedItem is not string mode)return;
                if(mode is "Boss victory" or "Boss party")previousBoss=mode;
                canvas.CancelGesture();canvas.ResetScroll();
                Sim(canvas.Preview with{State=mode,Seconds=10});
                Motion();RestartDemo();
            };
            canvas.Activate=PreviewAction;
            View.Unloaded+=(_,_)=>{clock.Stop();frames.Stop();animation.Stop();};
            View.Loaded+=(_,_)=>{Motion();RestartDemo();};
            frames.Tick+=(_,_)=>{
                if(canvas.IsMouseCaptured)return;
                canvas.Elapsed=animation.Elapsed.TotalSeconds;
                int tenth=(int)(canvas.Elapsed*10);
                if(tenth!=lastFrame){lastFrame=tenth;canvas.Compose();}
                else canvas.InvalidateVisual();
            };
            clock.Tick+=(_,_)=>{if(View.IsVisible)AdvanceDemo();else clock.Stop();};
        }
        private void StaffView(bool enabled)
        {
            string state=canvas.Preview.State;
            if(!enabled && state=="Fight Stats")state=previousBoss;
            canvas.Preview=canvas.Preview with{Staff=enabled};
            scenes.ItemsSource=enabled?CombatPreview.Modes:CombatPreview.Modes[..^1];
            scenes.SelectedItem=state;
            Refresh(false);
        }
        private void RestartDemo()
        {
            clock.Stop();revealTicks=0;
            if(canvas.Fight!=null)return;
            if(canvas.Clean && View.IsVisible && canvas.Preview.State is "Loot roll" or "Roll result")clock.Start();
        }
        private void AdvanceDemo()
        {
            if(!canvas.Clean){clock.Stop();return;}
            if(canvas.Preview.State=="Roll result"){
                if(++revealTicks>=2)scenes.SelectedItem="Boss victory";
            }
            else if(canvas.Preview.State=="Loot roll")
            {
                if(canvas.Preview.Seconds<=1)scenes.SelectedItem="Boss victory";
                else {canvas.Preview=canvas.Preview with{Seconds=canvas.Preview.Seconds-1};canvas.Compose();}
            }
            else clock.Stop();
        }
        private void PreviewAction(string key)
        {
            if(!canvas.Clean)return;
            if(canvas.Fight!=null){FightAction(key);return;}
            if(sheetUi && key.StartsWith("ui.")){SheetAction(key);return;}
            if(accountUi && key.StartsWith("account.")){AccountAction(key);return;}
            if(worldHud && key.StartsWith("hud.")){WorldAction(key);return;}
            if(guild && !key.StartsWith("menu:")){GuildAction(key);return;}
            if(social && !key.StartsWith("menu:")){SocialAction(key);return;}
            if(npcs && !key.StartsWith("menu:")){NpcAction(key);return;}
            if(crafting && !key.StartsWith("menu:")){RecipeAction(key);return;}
            if(quests && !key.StartsWith("menu:")){QuestAction(key);return;}
            if(skills && !key.StartsWith("menu:")){SkillAction(key);return;}
            if(inventory && !key.StartsWith("menu:")){InventoryAction(key);return;}
            if(key.StartsWith("menu:")){
                var control=CombatLayout.Walk(layout.Nodes).FirstOrDefault(p=>p.Id==key[5..]);
                if(control==null || !canvas.ToggleMenu(control))Status("Choose a menu target on this control.");
                else QueueReview();
                return;
            }
            var state=canvas.Preview.State;
            string? destination=key switch{
                "loot.roll" when state=="Loot roll"=>"Roll result",
                "loot.pass" when state=="Loot roll"=>"Boss victory",
                "report.open" when canvas.Preview.Staff=>"Fight Stats",
                "report.close" when canvas.Preview.Staff=>previousBoss,
                "victory.rewards"=>"Victory",
                "dungeon.return" or "finishCombatPresentation"=>"Fighting",
                _=>null};
            if(destination!=null){scenes.SelectedItem=destination;return;}
            int slot=CombatBindings.Slot(key);
            if(slot>=0 && !canvas.CanUse(slot)){Status("Preview · This action is unavailable.");return;}
            if(slot is >=0 and <6 && canvas.Preview.Animate && !canvas.Preview.Ready)
            {
                canvas.NextReady[slot]=canvas.Elapsed+4;canvas.GlobalEnd=canvas.Elapsed+1.5;canvas.Compose();
            }
            if(slot>=0)Status($"Preview only   ·   {CombatBindings.Slots[slot]}   ·   {canvas.Equipped(slot).Id.Replace('_',' ')}");
        }
    }
}
