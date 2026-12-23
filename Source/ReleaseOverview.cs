using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    sealed partial class ReleaseCentre
    {
        static string RouteName(WorldGroup group)
        {
            var caption=group.Caption;
            int split=caption.IndexOf(" / ",StringComparison.Ordinal);
            if(split<0)return caption;
            var type=caption[..split].Replace('_',' ');
            return char.ToUpperInvariant(type[0])+type[1..]+"  ·  "+caption[(split+3)..];
        }

        public string PackSummary()
        {
            var exports=layouts.Count==0?"":string.Join(Environment.NewLine,layouts.Keys)+"\n";
            if(job?.Preview is not {} data)return exports+"Save & Export checks artwork, audio and layouts for both builds.";
            return exports+"Last preview\n"+data.Summary("Android")+"\n"+data.Summary("Windows")+"\n"+data.Notes();
        }

        void Overview()
        {
            Title("Save & Export","Save your workspace and send supported edits to the server. Server changes affect players. Map replacements go to Test.");
            var groups=WorldReview.Build(owner.baseline,owner.working,owner.dungeonProject.Dungeons,owner.awards);
            var changes=owner.State.Changes(owner.dungeonProject).ToList();
            var direct=groups.Where(g=>g.Reason==null).Select(RouteName).Concat(changes).ToList();
            var manual=groups.Where(g=>g.Reason!=null&&!g.Caption.EndsWith("dungeon-only records")).Select(RouteName).ToList();
            Bar(ActionButton("Save & Export","Use the same action as the main toolbar.",()=>owner.SaveExportClick(this,new()),true,!Busy));
            void Summary(string heading,string hint,List<string> items){
                Step(heading,hint);
                if(items.Count>0)body.Children.Add(Text(string.Join("\n",items.Take(8))+(items.Count>8?$"\n+ {items.Count-8} more":""),13));
            }
            Summary("Client packs",@"Changed packs go to Z:\_Patches. Publish the signed ZIP using Release Manager.",layouts.Keys.ToList());
            Summary("Server",direct.Count==0?"No world or map settings pending. Map-only records travel with their maps.":"The editor checks permissions and confirms each server receipt.",direct);
            Summary("Manual handoff",manual.Count==0?"You will only be asked to save a file if manual work is needed.":"Save one file and give it to ChatGPT for integration.",manual);
            if(owner.lastExport.Length>0)Callout("Last Save & Export",owner.lastExport);
        }
    }
}
