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
            if(job?.Preview is not {} data)return exports+"Run Prepare preview to compare artwork, audio and layouts with both builds.";
            return exports+"Last preview\n"+data.Summary("Android")+"\n"+data.Summary("Windows")+"\n"+data.Notes();
        }

        void Overview()
        {
            Title("Where do my changes go?","Your draft stays local until you choose a destination and confirm publication.");
            var groups=WorldReview.Build(owner.baseline,owner.working,owner.dungeonProject.Dungeons,owner.awards);
            var world=groups.Where(g=>g.Reason==null).ToList();
            var manual=groups.Where(g=>g.Reason!=null&&!g.Caption.EndsWith("dungeon-only records")).ToList();
            bool connected=owner.baseline.Source=="IRLMMO GameServer" && owner.baseline.AdditionalFields?.ContainsKey("worldRelease")==true;

            SyncStatus(world.Count,manual.Count,connected);

            StackPanel Section(string name,string color,string tint,string note)
            {
                var content=new StackPanel();
                content.Children.Add(Text(name,16,true,color));
                content.Children.Add(Text(note,13));
                body.Children.Add(new Border{Child=content,Background=Brush(tint),Padding=new Thickness(13,5,13,10),
                    BorderBrush=Brush(color),BorderThickness=new Thickness(4,0,0,0),Margin=new Thickness(0,10,0,0)});
                return content;
            }
            void Entries(StackPanel card,IEnumerable<string> lines)
            {
                var all=lines.ToArray();
                if(all.Length==0)return;
                var list=new StackPanel();
                foreach(var item in all)list.Children.Add(Text("•  "+item,13));
                card.Children.Add(new ScrollViewer{Content=list,MaxHeight=120,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            }

            var direct=Section("Direct to server","#126724","#DFF8E1",
                "With R4, create NPCs, quests, enemies and items. Add shop listings, change stats and restructure editor-created quests. Publish linked records together. No download is needed for assets already on both clients.");
            direct.Children.Add(Text(connected?$"{world.Count} record groups for server review":"Refresh a live snapshot in Publish world to check these candidates.",14,true));
            Entries(direct,world.Select(g=>RouteName(g)+"   ·   "+g.Edits.Length+" field"+(g.Edits.Length==1?"":"s")));
            direct.Children.Add(Buttons(
                ActionButton("Review server changes","Use your world code to review eligible fields and validate dependencies. Publishing affects every player.",()=>Select(3)),
                ActionButton("Send dungeons to Test","Choose a dungeon to open its editor. The map and its local actors use a separate dungeon code.",()=>Select(6))));
            if(groups.FirstOrDefault(g=>g.Caption.EndsWith("dungeon-only records")) is {} local)
                direct.Children.Add(Text(local.Caption+" travel with their map.",13));

            var packs=Section("Client packs   /   .irlpak","#265586","#E4EFFD",
                "Artwork, icons, avatar parts, music, sounds, UI layouts, radial menus and tutorials. Clients download compatible replacements at login.");
            var preview=job?.Preview;
            if(preview!=null)
            {
                var changed=preview.Files.Where(f=>f.Changed).ToArray();
                packs.Children.Add(Text($"{changed.Length} platform pack changes in the last preview",14,true));
                Entries(packs,changed.Select(f=>$"{f.Platform}   ·   {f.Name}   ·   {f.Bytes/1e6:N2} MB"));
                if(preview.Files.Any(f=>f.Baseline==null))
                    packs.Children.Add(Text("Missing baselines make some comparisons unavailable. Open Build setup.",13,true));
            }
            else
            {
                packs.Children.Add(Text(layouts.Count==0?"Run Prepare preview to compare project files with both app builds.":$"{layouts.Count} saved UI exports selected for the next preview",14,true));
                Entries(packs,layouts.Keys);
            }
            packs.Children.Add(Buttons(ActionButton("Review client packs","Prepare a preview, check download sizes and sign a combined Feed ZIP locally.",()=>Select(0)),
                ActionButton("Send a signed ZIP","Upload an existing Feed ZIP and validate it with a pack code before publication.",()=>Select(2))));
            var other=Section("Manual integration or app build","#864B0F","#FFF0D9",
                "Permanent deletions, custom game logic, raid mechanics and new client controls require integration. Backups and manual export instructions are here.");
            Entries(other,manual.Select(g=>RouteName(g)+"   ·   "+g.Reason));
            other.Children.Add(Buttons(ActionButton("Review manual work","See implementation targets, checks and backup exports. A JSON backup does not publish your draft.",()=>Select(5))));
            Step("When one change needs both","Changing Merrick’s hairstyle to an existing style goes straight to the server. For a replacement icon, publish and verify the pack first, then publish the item’s reference. A brand-new asset ID may require an app build.");
        }
    }
}
