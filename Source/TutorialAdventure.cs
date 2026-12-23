using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed partial class TutorialWorkspace
{
    internal static readonly Dictionary<string,string[]> OnboardingTriggers=new(){
        ["world"]=["first_login","first_quest","first_level","first_talent","first_class_unlock"],
        ["house"]=["first_house","first_edit"],
        ["quest_log"]=["first_journal"],
        ["mailbox"]=["first_mailbox"],
        ["home_storage"]=["first_storage"],
        ["class_change"]=["first_class_menu"],
        ["skills"]=["first_talent_menu","first_abilities"]
    };
    internal static readonly Dictionary<string,string[]> AdventureTargets=new(){
        ["world"]=["none","world_avatar","world_portrait","world_status","world_bar","world_zoom","world_radar","world_radar_lock","world_tracker","world_joystick","world_mail","world_character","world_inventory","world_objective","world_social","world_location","world_system"],
        ["house"]=["none","house_joystick","house_location","house_bag","house_status"],
        ["quest_log"]=["none","quest_active","quest_completed","quest_row","quest_track"],
        ["mailbox"]=["none","mail_header","mail_tabs","mail_message","mail_compose"],
        ["home_storage"]=["none","storage_vault","storage_bag","storage_status","storage_expansion"],
        ["class_change"]=["none","class_status","class_current","class_switch"],
        ["skills"]=["none","skills_points","skills_tree","skills_node","skills_reset","skills_bar","skills_ability","skills_tabs"]
    };
    internal static bool ValidTrigger(string screen,string trigger)=>screen=="combat_training"?Events.Contains(trigger):
        OnboardingTriggers.TryGetValue(screen,out var events)&&events.Contains(trigger);
    internal static string[] TargetsFor(string screen)=>screen=="combat_training"?Targets:AdventureTargets.GetValueOrDefault(screen,[]);
    internal static readonly Dictionary<string,string> AdventureBindings=new(){
        ["world_avatar"]="hud.mapFocus",["world_portrait"]="hud.player.portrait",["world_status"]="hud.player",["world_bar"]="hud.bar",
        ["world_radar"]="hud.radar",["world_radar_lock"]="hud.radarLock",["world_tracker"]="hud.tracker",["world_zoom"]="hud.zoom",
        ["world_joystick"]="hud.joystick",["world_mail"]="hud.mail",["world_character"]="hud.character",["world_inventory"]="hud.inventory",
        ["world_objective"]="hud.objective",["world_social"]="hud.social",["world_location"]="hud.location",["world_system"]="hud.system",
        ["house_joystick"]="hud.joystick",["house_location"]="hud.location",["house_bag"]="hud.inventory",
        ["quest_active"]="quest.tab.0",["quest_completed"]="quest.tab.1",["quest_row"]="quest.open.0",["quest_track"]="quest.track.0",
        ["mail_header"]="ui.heading",["mail_tabs"]="ui.tabs",["mail_message"]="ui.card",["mail_compose"]="ui.primary",
        ["storage_vault"]="ui.vault",["storage_bag"]="ui.bag",["storage_status"]="ui.stored",["storage_expansion"]="ui.chests",
        ["class_status"]="ui.current",["class_current"]="ui.activeClass",["class_switch"]="ui.availableClass",
        ["skills_points"]="skill.points",["skills_tree"]="skill.tree.0",["skills_node"]="skill.node.0",["skills_reset"]="skill.reset",
        ["skills_bar"]="skill.bar.0",["skills_ability"]="skill.ability.0",["skills_tabs"]="skill.tab.1"
    };
    private readonly Dictionary<string,(CombatLayout Layout,Dictionary<string,ImageSource> Art)> adventureLayouts=[];
    private CombatCanvas AdventureHud(Row r){
        var(w,h)=Size;var group=r.Section.Group;
        var file=group.Screen switch{
            "world" or "house"=>"WorldHud","quest_log"=>"Quests","mailbox"=>"Windows","home_storage"=>"Housing",
            "class_change"=>"Adventurers","skills"=>"Talents",_=>throw new InvalidDataException("Unregistered adventure screen.")
        };
        if(!adventureLayouts.TryGetValue(file,out var entry)){
            var layout=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,file+".editor.json"));
            entry=(layout,layout.Decode());adventureLayouts[file]=entry;
        }
        bool home=group.Screen=="house";
        WorldHudPreview? world=file=="WorldHud"?new WorldHudPreview{Scene=home?6:r.Page.Target=="world_joystick"?1:0,PetChoice=0,QuestCount=group.Event=="first_quest"?1:0,Editing=group.Event=="first_edit"}:null;
        var skill=file=="Talents"?new SkillBuild(0){Page=group.Event=="first_abilities"?1:0}:null;
        string scene=file switch{
            "WorldHud"=>WorldHudPreview.Views[world!.Scene],"Quests"=>"Active quests",
            "Windows"=>SheetCatalog.Views[6].Single(s=>s.EndsWith("Mailbox")),"Housing"=>"Shared Storage","Adventurers"=>"Change class",
            "Talents"=>skill!.Page==1?"Abilities":"Talents",_=>""
        };
        var preview=new CombatPreview(Width:w,Height:h,State:scene,World:world,Journal:file=="Quests"?new QuestPreview():null,Skills:skill,Buffs:false,Cosmetic:0);
        var hud=new CombatCanvas{Clean=true,Roots=entry.Layout.Nodes,Art=entry.Art,Preview=preview};hud.Compose();return hud;
    }
    private void RefreshOnboardingTree(){
        if(onboardingTree==null)return;
        onboardingTree.Items.Clear();
        foreach(var g in doc.Tutorials.Where(x=>x.Screen!="combat_training")){
            var item=new TreeViewItem{Header=(g.Enabled?"":"[Off] ")+g.Name,Tag=g};
            onboardingTree.Items.Add(item);
        }
    }
    private void DeleteOnboarding(){
        if(onboarding is not {} g)return;
        if(MessageBox.Show("Remove this adventure lesson from the exported document?","Delete adventure lesson",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        if(g.Id.StartsWith("onboarding_custom_"))doc.Tutorials.Remove(g);else g.Enabled=false;
        onboarding=null;RefreshOnboardingTree();LoadCourse();
    }
    private void NewOnboarding(){
        var pane=new StackPanel{Margin=new(12)};
        var screen=new ComboBox{ItemsSource=OnboardingTriggers.Keys,SelectedItem=onboarding?.Screen??"world",Margin=new(0,4,0,8)};
        var evt=new ComboBox{Margin=new(0,4,0,8)};
        void EventsForScreen(){if(screen.SelectedItem is string s){evt.ItemsSource=OnboardingTriggers[s];evt.SelectedIndex=0;}}
        screen.SelectionChanged+=(_,_)=>EventsForScreen();EventsForScreen();
        var name=new TextBox{Text="New adventure lesson",Margin=new(0,4,0,8)};
        pane.Children.Add(new TextBlock{Text="Gameplay screen"});pane.Children.Add(screen);
        pane.Children.Add(new TextBlock{Text="Registered trigger"});pane.Children.Add(evt);
        pane.Children.Add(new TextBlock{Text="Lesson name"});pane.Children.Add(name);
        var win=new Window{Title="Create adventure tutorial",Owner=Window.GetWindow(this),Content=pane,Width=350,
            SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        pane.Children.Add(ButtonFor("Create",()=>{if(!string.IsNullOrWhiteSpace(name.Text))win.DialogResult=true;}));
        if(win.ShowDialog()!=true||screen.SelectedItem is not string chosen||evt.SelectedItem is not string trigger)return;
        var fresh=new TutorialGroup{Id="onboarding_custom_"+Guid.NewGuid().ToString("N"),Name=name.Text,Screen=chosen,Event=trigger,
            Frames=[new TutorialPage{Target="none",Title=name.Text,Text="Explain the highlighted control.",Button="Finish"}]};
        doc.Tutorials.Add(fresh);RefreshOnboardingTree();
        var item=onboardingTree.Items.OfType<TreeViewItem>().Single(x=>ReferenceEquals(x.Tag,fresh));
        item.IsSelected=true;item.BringIntoView();
    }
}
