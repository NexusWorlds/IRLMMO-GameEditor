using IRLMMO.Authoring;
using IRLMMO.GameEditor;
using System.IO;

internal partial class SceneCheck
{
    static MapStory[] WorkshopStories(string id){
        const string book="Frozen Toy Factory";
        MapStory Page(int n,string title,string source,string cue,string text,string trigger="arrival",string target="")=>
            new("workshop_"+n,book,n,title,source,text,cue,trigger,target);
        return id switch{
            "00"=>[
                Page(1,"The mountain road","Frostpeak Approach · Trail marker","The mail sleigh stops here. Tiny tracks climb the pass.",
                    "Last stop for the mail sleigh. Beyond this post, every wish travels on foot.\n\nSomeone has knitted a little red sock for each of the marker’s four feet."),
                Page(2,"The undelivered letter","Frostpeak Approach · Snowbound envelope","A letter in the snow is addressed to a toy named Buttons.",
                    "Dear Buttons,\nI’ve outgrown my red train. Could you give it to someone who hasn’t got one? Leave the dent in the roof. That’s where it went to the moon.\n\nLove, Pip","area") with{X=8,Y=21,Width=4,Height=3},
                Page(3,"Why so high?","Frostpeak Approach · Gate inscription","The first stars touch this ridge long before the village.",
                    "We built the workshop here to catch the first light of winter. One drop gives a toy the courage to leave home. Ring the bell at dawn so the little ones know when to go. — The makers","open","gate")],
            "01"=>[
                Page(4,"A familiar dent","Toy Assembly Hall · Dispatch desk","Every red train has the same dent in its roof.",
                    "I watched a train roll past with a crescent knocked into its roof. Then another. Then twelve more. Each label bore the same careful handwriting. To someone who hasn’t got one."),
                Page(5,"The inspector","Toy Assembly Hall · A pencilled note","Buttons has crossed out the word ‘perfect’ on every ticket.",
                    "My job is to listen for the wish inside a toy. This morning every train said the same thing. Keep me. Keep me. Keep me.\n\nI pulled the stop lever. It started another belt. — Buttons","activated","a"),
                Page(6,"Return to sender","Toy Assembly Hall · Sorting chute","The outgoing chute bends back into the mountain.",
                    "Behind the gate the brass letters still spell VILLAGE. Underneath, a fresh groove turns every parcel towards the lower works. A trail of red thread follows it.","open","gate")],
            "02"=>[
                Page(7,"The night shift","Abandoned Production Floor · Time clock","The clock is punching cards for an empty room.",
                    "All the makers clocked out at midnight. One card keeps going through, once for every turn of the great wheel. The name on it is my own."),
                Page(8,"A wish in the gears","Abandoned Production Floor · Maintenance ledger","Violet ice has grown round a single folded wish.",
                    "Somebody fed a letter straight into the heart engine. Seven words in a child’s hand. I wish nobody ever had to leave.\n\nThe boiler went cold. Every lock turned at once.","area") with{X=26,Y=18,Width=5,Height=16},
                Page(9,"A small repair","Abandoned Production Floor · Loose thread","A red thread holds the emergency bell together.",
                    "A tiny paw has stitched the clapper back into the bell. There’s just enough thread left to pull it once. From the other side of the gate comes a very small sneeze.","open","gate")],
            "03"=>[
                Page(10,"The last inspector","Frozen Heart · Behind the steam pipes","“Mind the ice,” whispers Buttons. “It remembers your footsteps.”",
                    "Buttons is sitting on a spool, one paw pressed to a loose seam. “I wrote it,” he says. “Every winter I make a hundred friends and then I put them in boxes.”"),
                Page(11,"The first delivery","Frozen Heart · Inside the bell","Buttons asks what happens to a toy after it leaves.",
                    "I tell him about a train that once went to the moon. Buttons turns it over. Beneath the wheels are dozens of names, scratched in by dozens of small hands. He traces every one.","open","gate"),
                Page(12,"Room in the sleigh","Frozen Heart · At the open door","A little paw slips into your hand. “Can I come too?”",
                    "The bell rings once. Far down the mountain a red train whistles back. Buttons has made one change to the dispatch ledger. Beside his own name, in very small letters, he’s written ‘Out for delivery’.","complete")],
            _=>throw new InvalidDataException(id)
        };
    }

    static void JournalPreview(string folder){
        var doc=CombatLayout.Open(Path.Combine(folder,"Progress.editor.json"));
        var ui=new CombatCanvas{Clean=true,Roots=doc.Nodes,Art=doc.Decode()};
        foreach(string state in new[]{"Adventure Journal","Event Journal","Character progress","Account empty","Dungeon story","Dungeon guide","Dungeon rewards","Dungeon objective"}){
            Check(SheetCatalog.Known(state),"Missing scene "+state);
            foreach(var (w,h) in new[]{(320,640),(740,350),(768,1024)}){
                ui.Preview=new(State:state,Width:w,Height:h);
                ui.ResetScroll();ui.Compose();
                if(state.StartsWith("Dungeon ")){
                    if(state=="Dungeon objective")Check(ui.VisibleParts.Any(x=>x.Part.Id=="dungeonObjective"),state);
                    else Check(ui.VisibleParts.Any(x=>x.Part.Binding=="ui.actor")&&ui.VisibleParts.Any(x=>x.Part.Binding==(state=="Dungeon guide"?"ui.task":"ui.next")),state+" controls");
                    if(state=="Dungeon story")Check(ui.Caption(ui.VisibleParts.Single(x=>x.Part.Id=="guide_next"))=="Continue (5s)","story timer preview");
                    if(state=="Dungeon rewards")Check(ui.VisibleParts.All(x=>x.Part.Binding!="ui.skip"),state+" no skip");
                    Shot(ui,w,h,Path.Combine(folder,state.Replace(" ","")+w+".png"));
                    continue;
                }
                Check(ui.VisibleParts.Any(x=>x.Part.Binding==(state=="Event Journal"?"ui.back":"ui.adventures")),state+" controls");
                if(state=="Adventure Journal")Shot(ui,w,h,Path.Combine(folder,"Journal"+w+".png"));
            }
        }
        var roundtrip=Path.Combine(folder,"StoryRoundtrip.json");
        doc.Save(roundtrip);
        var guide=CombatLayout.Open(roundtrip).Nodes.First(x=>x.When=="Dungeon story");
        Check(guide.AutoAdvanceSeconds==5&&guide.Labels?["countdown"]=="{action} ({seconds}s)","story timer survives save");
        Check(guide.Guides?[0]?["portrait"]?.ToString()=="pet.gingerbrute"&&guide.Shade=="#99101B30","guide settings survive UI edit");
        Check(CombatLayout.Open(roundtrip).Nodes.Single(p=>p.When=="Dungeon rewards").Labels?["leave"]=="Leave","Live captions retained");
        WaypointChecks(folder);
        Console.WriteLine("PASS Progress editor register and compact, landscape and tablet layouts");
    }
}
