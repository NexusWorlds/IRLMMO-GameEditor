using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path=System.IO.Path;

namespace IRLMMO.GameEditor;

internal sealed class TutorialDocument {
    public string Format {get;set;}="irlmmo.tutorials";
    public int Version {get;set;}=1;
    public List<TutorialGroup> Tutorials {get;set;}=[];
    internal static TutorialDocument Open(string file) =>
        JsonSerializer.Deserialize<TutorialDocument>(File.ReadAllText(file),CombatLayout.Json)
            ?? throw new InvalidDataException("Empty tutorial document.");
    internal void Validate(){
        if(Format!="irlmmo.tutorials" || Version!=1)throw new InvalidDataException("Unsupported tutorial file.");
        if(Tutorials.Any(t=>string.IsNullOrWhiteSpace(t.Id)) || Tutorials.Select(t=>t.Id).Distinct().Count()!=Tutorials.Count)
            throw new InvalidDataException("Tutorial IDs must be nonempty and unique.");
        foreach(var t in Tutorials){
            if(!TutorialWorkspace.ValidTrigger(t.Screen,t.Event))
                throw new InvalidDataException(t.Name+": no registered runtime trigger.");
            if(t.Step< -1 || !TutorialWorkspace.Classes.Contains(t.ClassId) || !TutorialWorkspace.Modes.Contains(t.Mode) || (t.Screen!="combat_training"&&(t.ClassId!="*"||t.Mode!="*"||t.Step!=-1||t.Move!="")))
                throw new InvalidDataException(t.Name+": invalid class, mode or lesson step.");
            foreach(var f in t.Frames){
                if(!TutorialWorkspace.TargetsFor(t.Screen).Contains(f.Target) || !TutorialWorkspace.Conditions.Contains(f.Condition) || (t.Screen!="combat_training"&&(f.Action||f.Condition!="")) || string.IsNullOrWhiteSpace(f.Text))
                    throw new InvalidDataException(t.Name+": invalid target, condition or empty frame.");
                if(f.Action && (t.Screen!="combat_training" || !TutorialWorkspace.ActionEvents.Contains(t.Event)))
                    throw new InvalidDataException(t.Name+": this trigger cannot require a live action.");
                if(f.Action && f.Target!=(t.Event=="required_action"?"required_slot":"interaction"))
                    throw new InvalidDataException(t.Name+": interactive frames must use the server-selected control.");
                if(f.Layout.Panel is {Valid:false} || f.Layout.Focus is {Valid:false} || f.Layout.Parts.Any(p=>!p.Value.Valid || p.Key is not ("portrait" or "speaker" or "explanation" or "next" or "options")))
                    throw new InvalidDataException(t.Name+": a frame layout is outside its responsive bounds.");
                if(f.Action && f.Layout.Focus!=null)throw new InvalidDataException(t.Name+": required actions must follow their live target.");
                if(new[]{f.Layout.HighlightColor,f.Layout.DimColor,f.Layout.PanelFill,f.Layout.TextColor}.Any(c=>c!=null&&!System.Text.RegularExpressions.Regex.IsMatch(c,"^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$")) || f.Layout.BodyFont is {} font && (!double.IsFinite(font)||font<8||font>40))
                    throw new InvalidDataException(t.Name+": invalid frame appearance.");
            }
            if(t.Frames.Count(f=>f.Action)>1 || t.Frames.Take(Math.Max(0,t.Frames.Count-1)).Any(f=>f.Action))
                throw new InvalidDataException(t.Name+": put the action frame last.");
        }
    }
    internal void Write(string file){
        Validate();Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var tmp=file+".tmp";File.WriteAllText(tmp,JsonSerializer.Serialize(this,CombatLayout.Json));
        File.Move(tmp,file,true);
    }
}
internal sealed class TutorialGroup {
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Name {get;set;}="New tutorial";
    public string Screen {get;set;}="combat_training";
    public string Event {get;set;}="intro";
    public string ClassId {get;set;}="*";
    public string Mode {get;set;}="*";
    public int Step {get;set;}=-1;
    public string Move {get;set;}="";
    public bool Enabled {get;set;}=true;
    public bool ReplaceMatching {get;set;}
    public List<TutorialPage> Frames {get;set;}=[];
    public override string ToString()=> (Enabled?"":"[Off] ")+Name+" · "+Event;
}
internal sealed class TutorialPage {
    public string Target {get;set;}="target_health";
    public string Text {get;set;}="Explain the highlighted control.";
    public string Title {get;set;}="";
    public string Button {get;set;}="Next";
    public string Condition {get;set;}="";
    public bool Action {get;set;}
    public TutorialVisual Layout {get;set;}=new();
    public override string ToString()=> (Action?"Tap: ":"Next: ")+Target+" — "+(Text.Length>48?Text[..48]+"…":Text);
}
internal record TutorialRect(double X,double Y,double W,double H){
    internal Rect Resolve(Rect p)=>new(p.X+X*p.Width,p.Y+Y*p.Height,W*p.Width,H*p.Height);
    internal static TutorialRect From(Rect b,Rect p)=>new((b.X-p.X)/p.Width,(b.Y-p.Y)/p.Height,b.Width/p.Width,b.Height/p.Height);
    internal bool Valid=>double.IsFinite(X)&&double.IsFinite(Y)&&double.IsFinite(W)&&double.IsFinite(H)&&X>=0&&Y>=0&&W>0&&H>0&&X+W<=1.0001&&Y+H<=1.0001;
}
internal sealed class TutorialVisual {
    public TutorialRect? Panel {get;set;}
    public TutorialRect? Focus {get;set;}
    public Dictionary<string,TutorialRect> Parts {get;set;}=[];
    public string? HighlightColor {get;set;}
    public string? DimColor {get;set;}
    public string? PanelFill {get;set;}
    public string? TextColor {get;set;}
    public double? BodyFont {get;set;}
}
public partial class MainWindow {
    private const int TutorialEditorSection=13;
    private TutorialWorkspace? tutorialWorkspace;
    private FrameworkElement OpenTutorialEditor()=>tutorialWorkspace??=new TutorialWorkspace();
}
internal sealed partial class TutorialWorkspace : DockPanel {
    internal static readonly string[] Events=["intro","before_action","heavy_warning","required_action","first_cast","channeling","after_first_move","free_finish","ally_target","companion_target","tonic_target"];
    internal static readonly string[] ActionEvents=["required_action","ally_target","companion_target","tonic_target"];
    internal static readonly string[] Classes=["*","warrior","mage","hunter","priest","paladin","bard","necromancer","chloromancer","warlock","dark_knight"];
    internal static readonly string[] Modes=["*","guided","class"];
    internal static readonly string[] Targets=["header","player_health","target_health","resource","mechanic","companion","effects","enemy_cast","enemy_focus","incoming","grid","retreat","feedback","harmony","phrases","player_cast","warning","required_slot","last_slot","interaction","slot_0","slot_1","slot_2","slot_3","slot_4","slot_5","slot_6"];
    internal static readonly string[] Conditions=["","mana","focused","two_cinders","not_two_cinders","dot","opening","grace_full","grace_not_full","oath_full","oath_not_full","heavy","heavy_pet","heavy_player"];
    internal static readonly Dictionary<string,string> Bindings=new(){
        ["header"]="CombatHudHeader",["player_health"]="party.health",["target_health"]="enemy.health",
        ["resource"]="party.resource",["mechanic"]="party.classMechanic",["companion"]="party.classPet.panel",
        ["effects"]="enemy.effects",["enemy_cast"]="enemy.cast",["enemy_focus"]="enemy.focus",["incoming"]="CombatAttackAnnouncementView",
        ["grid"]="CombatEncounterActivity.buildAbilityButtons",["retreat"]="action.7",["feedback"]="stage.status",
        ["harmony"]="tutorial.harmony",["phrases"]="tutorial.phrases",["player_cast"]="party.cast",
        ["warning"]="CombatAttackAnnouncementView",["required_slot"]="action.0",["last_slot"]="action.5",["interaction"]="party.participant"
    };
}
