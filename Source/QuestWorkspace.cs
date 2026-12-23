using System.Windows.Controls;
namespace IRLMMO.GameEditor;

internal static partial class WindowViews
{
    internal static readonly string[] Quests = ["Active quests","Completed quests","Quest details"];
}

internal sealed class QuestPreview
{
    internal record Entry(string Name,string Story,string Progress,string People,string Rewards,bool Ready=false);
    internal readonly List<Entry> Active=[
        new("A Seat at the Tavern","Mira wants you to meet the tavern keeper and find out who has been posting notices on the wanted board.","Speak with the tavern keeper   0 / 1","Quest giver  ·  Mira Holt\nSpeak with  ·  Tavern keeper","250 class XP   •   15 gold"),
        new("The Hollow Marshal","Gather the offerings for Bramble’s ritual. Bring the full set back to Bramble.","Chromite   1 / 1\nBrightroot   0 / 1\nGraveiron   1 / 1\nMoonleaf   0 / 1","Quest giver and turn-in  ·  Bramble","1 ritual token"),
        new("First Steps","Walk the village trail and return to the crossroads.","Walk 500 metres   500 / 500","Quest giver  ·  Mira Holt","100 class XP   •   5 gold",true),
        new("Under the Old Bridge","Clear the path to the old bridge.","Defeat slimes   3 / 8","Quest giver  ·  Mira Holt","120 class XP"),
        new("A Light in the Dark","Bring a lantern to the cave entrance.","Find a lantern   0 / 1","Turn in to  ·  Bramble","30 gold"),
        new("What Answers the Call","Use the stone to complete the final trial.","Complete the trial   0 / 1","Quest giver  ·  Veilkeeper","Unlock Warlock"),
        new("A New Beginning","Find a place for your home.","Plant a home seed   0 / 1","Quest giver  ·  Bramble","100 class XP"),
        new("Call of the Wild","Follow the tracks back to the den.","Find the den   0 / 1","Quest giver  ·  Hunter mentor","150 class XP"),
        new("The Long Road","Travel between the two villages.","Walk 2 kilometres   1 / 2","Quest giver  ·  Mira Holt","30 gold"),
        new("Beneath the Mountain","Search for ore in the foothills.","Collect ore   4 / 8","Quest giver  ·  Blacksmith","80 class XP"),
        new("Into the Depths","Explore the underground ruins.","Enter the ruins   0 / 1","Quest giver  ·  Bramble","100 class XP"),
        new("A Final Offering","Gather the last offering.","Collect moonleaf   0 / 1","Quest giver  ·  Bramble","10 gold")
    ];
    internal readonly List<Entry> Completed=[
        new("Welcome to the Village","Introduce yourself to the villagers.","Meet Mira Holt   1 / 1","Quest giver  ·  Bramble\nTurn in to  ·  Mira Holt","50 class XP   •   10 gold"),
        new("The First Harvest","Collect the herbs requested by Bramble.","Gather herbs   3 / 3","Quest giver and turn-in  ·  Bramble","80 class XP")
    ];
    internal int Page;
    internal Entry Selected;
    internal readonly HashSet<Entry> Tracked=[];
    internal List<Entry> Rows=>Page==0?Active:Completed;
    internal QuestPreview(){Selected=Active[0];Tracked.Add(Selected);Tracked.Add(Active[3]);}
    internal static int Index(string key)=>int.TryParse(key.Split('.').Last(),out var i)?i:-1;
    internal static bool Action(string key)=>key is "quest.back" or "quest.exit" or "quest.action" ||
        key.StartsWith("quest.tab.") || key.StartsWith("quest.open.") || key.StartsWith("quest.track.");
    internal bool Show(string key){
        if(key=="quest.empty")return Rows.Count==0;
        if(key=="quest.action")return Page==0 && Selected.Ready;
        if(key=="quest.caption" || key.StartsWith("quest.track."))return Page==0;
        return !key.StartsWith("quest.row.") || Index(key)<Rows.Count;
    }
    internal string? Value(string key){
        var item=Rows.ElementAtOrDefault(Index(key));
        return key switch{
            "quest.caption"=>"Track",
            "quest.title"=>Selected.Name,"quest.story"=>Selected.Story,"quest.people"=>Selected.People,
            "quest.progress"=>Selected.Progress,"quest.rewards"=>Selected.Rewards,
            "quest.status"=>Page==1?"Completed":Selected.Ready?"Ready to claim":"Active",
            "quest.action"=>"Claim reward","quest.empty"=>Page==0?"No active quests.":"No completed quests.",
            _ when key.StartsWith("quest.open.")=>item?.Name,
            _ when key.StartsWith("quest.track.")=>item!=null && Tracked.Contains(item)?"☑":"☐",
            _=>null
        };
    }
    internal LayerStyle Style(LayoutPart p,LayerStyle style){
        if(p.Binding=="quest.tab."+Page)return style with{Fill="#564023",Stroke="#EBB953",Line=2};
        if(p.Binding.StartsWith("quest.track.") && Value(p.Binding)=="☐")
            return style with{Ink=Tracked.Count>=5?"#837767":"#CEB997"};
        return style;
    }
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind){
        yield return new("","None · static");
        if(kind=="Text"){
            foreach(var name in new[]{"caption","title","status","story","progress","people","rewards","empty"})
                yield return new("quest."+name,"Quest · "+name,"{value}");
            for(int i=0;i<12;i++){
                yield return new("quest.open."+i,"Title · "+(i+1),"{value}");
                yield return new("quest.track."+i,"Track · "+(i+1),"{value}");
            }
        }
        if(kind=="Panel")for(int i=0;i<12;i++)yield return new("quest.row."+i,"Quest row "+(i+1));
        if(kind is "Panel" or "Text"){
            foreach(var (id,name) in new[]{("tab.0","Active"),("tab.1","Completed"),("exit","✕"),("back","✕"),("action","{value}")})
                yield return new("quest."+id,"Quest action · "+id,name);
        }
    }
}

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private QuestPreview Journal=>canvas.Preview.Journal!;
        private bool syncingQuests;
        private WrapPanel QuestTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=WindowViews.Quests;scenes.SelectedIndex=0;
            scenes.SelectionChanged+=(_,_)=>{if(!syncingQuests && scenes.SelectedIndex>=0)OpenQuest(scenes.SelectedIndex);};
            return Row(Label("View"),scenes,Btn("Reset sample","Restore sample quests and tracking.",()=>{
                canvas.Preview=canvas.Preview with{Journal=new QuestPreview()}; OpenQuest(0);
            }),Options(["Text 100%","Text 115%","Text 130%"],0,"Font scale",i=>Sim(canvas.Preview with{FontScale=new[]{1,1.15,1.3}[i]})));
        }
        private void OpenQuest(int page){
            if(page<2){Journal.Page=page;if(Journal.Rows.Count>0)Journal.Selected=Journal.Rows[0];}
            canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;
            canvas.Preview=canvas.Preview with{State=WindowViews.Quests[page]};
            syncingQuests=true; scenes.SelectedIndex=page; syncingQuests=false;
            canvas.ResetScroll();Refresh(true);
            Status("Offline preview · "+Journal.Tracked.Count+" / 5 tracked");
        }
        private void QuestAction(string key){
            var j=Journal;
            var i=QuestPreview.Index(key);
            if(key=="quest.exit"){Status("Close quest log in game.");return;}
            if(key=="quest.back"){OpenQuest(j.Page);return;}
            if(key=="quest.action" && j.Selected.Ready && j.Active.Remove(j.Selected)){
                j.Tracked.Remove(j.Selected);j.Completed.Insert(0,j.Selected);OpenQuest(1);return;
            }
            if(key.StartsWith("quest.tab.") && i is 0 or 1){OpenQuest(i);return;}
            if(j.Rows.ElementAtOrDefault(i) is not {} item)return;
            if(key.StartsWith("quest.open.")){j.Selected=item;OpenQuest(2);}
            if(key.StartsWith("quest.track.") && j.Page==0){
                if(!j.Tracked.Remove(item)){
                    if(j.Tracked.Count>=5){Status("Uncheck another quest first. You can track five quests.");return;}
                    j.Tracked.Add(item);
                }
                Refresh(false);Status("Offline preview · "+j.Tracked.Count+" / 5 tracked");
            }
        }
    }
}
