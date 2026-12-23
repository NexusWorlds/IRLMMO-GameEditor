using System.Windows.Controls;
namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private WorldHudPreview HudSample=>canvas.Preview.World!;
        private ComboBox hudMenu=null!,hudChat=null!,hudQuests=null!;
        private WrapPanel WorldTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=WorldHudPreview.Views;scenes.SelectedIndex=0;
            scenes.SelectionChanged+=(_,_)=>{
                if(scenes.SelectedIndex<0)return;
                HudSample.FilterOpen=false;
                HudSample.Editing=false;
                HudSample.Scene=scenes.SelectedIndex;
                ShowHud();
            };
            hudMenu=Options(WorldHudPreview.Menus,0,"Open a HUD menu",i=>{HudSample.Menu=i;ShowHud();});
            hudChat=Options(["Chat · Floating","Chat · Minimized","Chat · Full screen"],0,"Preview chat size",i=>{
                HudSample.FilterOpen=false;
                HudSample.ChatMode=i;
                if(i==2)hudMenu.SelectedIndex=0;
                ShowHud();
            });
            hudQuests=Options(["Quests · None","Quests · 1","Quests · 2","Quests · 3","Quests · 4","Quests · 5","Quests · Folded"],2,
                "Sample tracked quests on the map. Select the tracker, title or progress in the layer tree.",i=>{
                    HudSample.Folded=i==6;
                    if(i!=6)HudSample.QuestCount=i;
                    ShowHud();
                });
            var roster=Options(["Party · Solo","Party · 2","Party · 3","Party · 4","Party · 5"],0,
                "Party size including you. Drag Party members to place the group.",i=>{HudSample.Members=i;ShowHud();});
            var pet=Options(["Pet · None","Hunter · Wolf","Necromancer · Skeleton","Warlock · Bound Demon"],HudSample.PetChoice,
                "Choose a class pet to edit its card. These samples do not change your character.",i=>{HudSample.PetChoice=i;ShowHud();});
            var skills=Options(["Radar · Neither","Radar · Herbalism","Radar · Mining","Radar · Both"],3,
                "Preview profession unlocks on the minimap",i=>{HudSample.Professions=i;ShowHud();});
            return Row(Label("Location"),scenes,hudMenu,hudChat,hudQuests,roster,pet,
                Tick("Downed",HudSample.PetDown,"Preview a downed class companion.",value=>{HudSample.PetDown=value;ShowHud();}),skills,
                Btn("Reset chat","Clear the preview's drag and resize changes",()=>{HudSample.Windows.Clear();HudSample.FilterOpen=false;hudChat.SelectedIndex=0;ShowHud();}),
                Tick("Staff",false,"Preview the permission-gated shortcut",enabled=>{HudSample.Staff=enabled;ShowHud();}),
                Btn("Anchor","Toggle the offline joystick anchor",()=>{HudSample.Home=!HudSample.Home;ShowHud();}));
        }
        private void ShowHud(){
            if(HudSample.Menu!=0 || HudSample.Scene is 11 or 12){
                HudSample.FilterOpen=false;
                if(HudSample.ChatMode==2 || HudSample.Scene is 11 or 12)hudChat.SelectedIndex=0;
            }
            hudChat.IsEnabled=HudSample.Scene is not (11 or 12);
            hudQuests.IsEnabled=!HudSample.Indoor && HudSample.Scene!=12 && !HudSample.FullChat;
            canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;canvas.ResetScroll();
            canvas.Preview=canvas.Preview with{State=WorldHudPreview.Views[HudSample.Scene]};
            Refresh(true);
            Status("Offline HUD · "+canvas.Preview.State+" · "+(HudSample.Home?"Home":"Last GPS"));
        }
        private void WorldAction(string key){
            var h=HudSample;
            if(key=="hud.radarLock"){h.NorthLocked=!h.NorthLocked;ShowHud();Status(h.NorthLocked?"Radar locked · North up":"Compass mode · Sample heading");return;}
            if(h.FilterAction(key)){ShowHud();return;}
            if(key=="hud.tracking"){hudQuests.SelectedIndex=h.Folded?h.QuestCount:6;return;}
            if(key=="hud.expand"){hudChat.SelectedIndex=2;return;}
            if(key=="hud.dock"){hudChat.SelectedIndex=1;return;}
            if(key=="hud.restore"){hudChat.SelectedIndex=0;return;}
            var shortKey=key.Split('.')[1];
            var menu=shortKey switch{"character"=>1,"social"=>2,"location"=>3,"system"=>4,_=>0};
            if(menu>0){hudMenu.SelectedIndex=h.Menu==menu?0:menu;return;}
            var title=shortKey=="row"?h.Items.ElementAtOrDefault(RecipePreview.Index(key)).Item2:shortKey;
            hudMenu.SelectedIndex=0;
            if(title is "Edit Mode" or "Finish Editing"){h.Editing=title=="Edit Mode";ShowHud();return;}
            if(title==h.Anchor){h.Home=!h.Home;ShowHud();return;}
            if(title?.StartsWith("Movement ·")==true){scenes.SelectedIndex=h.NearHome?(h.Joystick?2:14):(h.Joystick?0:1);return;}
            var next=title switch{
                "Enter House"=>6,"Go to Yard"=>5,"Enter Guild Hall"=>8,"Teleport to Tavern"=>9,
                "Return to Outdoor Map" or "Leave Tavern" or "Leave Guild Hall" or "Leave Visit" or "Leave Dungeon"=>0,
                "enterHome"=>5,_=>-1};
            if(next>=0)scenes.SelectedIndex=next;
            else Status("Offline HUD · "+title);
        }
    }
}
