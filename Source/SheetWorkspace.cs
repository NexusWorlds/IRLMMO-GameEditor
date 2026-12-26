using System.Windows.Controls;
namespace IRLMMO.GameEditor;

internal static class SheetCatalog
{
    internal static readonly string[] Ids=["Adventurers","Gallery","Moderation","Progress","Finder","Notices","Windows","AccountPrompts","ServicePrompts","WorldPrompts","SocialPrompts","AdventurePrompts","Housing","Mercenaries","AuctionHouse","Projects"];
    internal static readonly string[][] Views=[["Choose adventurer","Empty roster","Customize character · Face","Customize character · Hair","Create adventurer · Face","Create adventurer · Hair","Change class","Loading adventurers","Adventurer error"],
["Enemy animations","Pet animations"],
["Report queue","Moderation case","Staff operations"],
["Character progress","Account progress","Character empty","Account empty","Loading progress","Offline progress","Error progress","About progress","Event Journal","Adventure Journal","Dungeon story","Dungeon guide","Dungeon rewards","Dungeon objective","Achievements"],
["Wanted Board","Dungeon role","Dungeon unavailable","World boss board","Boss finder · outside","Boss finder · waiting","Boss finder · grouped","Boss finder · confirm","Boss finder · ready","Boss finder · staged","Dungeon queue","Dungeon release","World Boss staging","Dungeon confirmation"],
["Notice · SOCIAL","Notice · PARTY","Notice · GUILD","Notice · TRADE","Notice · REVIVAL","Notice · SAFETY","Notice · SYSTEM","Notice · ACHIEVEMENT","Notice · BOSS","Notice · READY","Bottom message","Class level up","Profession level up","Phase change · Slime Bloom","Phase change · Bone Rising"],
["Window · Settings","Window · Mailbox","Window · Trade","Window · HomeServices","Window · VisitorAccess","Window · DungeonCompletion","Window · WorldEventReward","Window · PatchNotes","Window · MovingStorage","Window · Party","Window · Social","Window · Guild","Window · WalkingSummary","Window · HomeCrafting","Window · ObjectiveJournal","Window · Privacy","Window · General","Window · Sounds","Window · Mail detail","Window · Compose","Window · Form controls","Appearance studio"],
["Prompt · Apply Enforcement","Prompt · Change Password","Prompt · Change Staff Role","Prompt · Character Deletion","Prompt · Class not changed","Prompt · Class not changed 2","Prompt · Class not changed 3","Prompt · Class Progression","Prompt · Class Progression 2","Prompt · Class Switch","Prompt · Class Switch 2","Prompt · Class Switch 3","Prompt · Confirm Authenticator","Prompt · Continue to Discord?","Prompt · Create System Announcement","Prompt · Disable admin for this session","Prompt · Disable Authenticator MFA?","Prompt · Empty Slot Dialog","Prompt · Empty Slot Dialog 2","Prompt · Enable Authenticator MFA","Prompt · Final confirmation","Prompt · Generate New Recovery Codes","Prompt · Invalidate Account Sessions","Prompt · Item Dialog","Prompt · Item Dialog 2","Prompt · Log out all devices?","Prompt · Remove Message","Prompt · Restore Sheet And Show Switch Message","Prompt · Restore Sheet And Show Switch Message 2","Prompt · Restore Sheet And Show Switch Message 3","Prompt · Review Staff Roles","Prompt · Revoke Enforcement","Prompt · Revoke session?","Prompt · Save Recovery Codes","Prompt · Session ended","Prompt · Staff Action","Prompt · Staff Role State","Prompt · Unlink Discord?","Prompt · Update Report Status","Prompt · Verify MFA","Prompt · Verify this staff action","Account & sessions","Account security fields"],
["Prompt · Alchemy Unavailable","Prompt · Auction Filters","Prompt · Auction House unavailable","Prompt · Blacksmithing Unavailable","Prompt · Bootstrap","Prompt · Bramble’s Relocation Seed","Prompt · Buyout Quote","Prompt · Cancel","Prompt · Chat Report Dialog","Prompt · Choose Buy Quantity","Prompt · Confirm 2","Prompt · Confirm Permanent Location","Prompt · Craft","Prompt · Craft Result","Prompt · Crafting Unavailable","Prompt · Delete mail?","Prompt · Direct Station","Prompt · Filter Selector","Prompt · Forge Unavailable","Prompt · Furnishing Dialog","Prompt · Furnishings You Can View","Prompt · Housing Management","Prompt · Leatherworking Unavailable","Prompt · Leave","Prompt · Occupants","Prompt · Permanently Upgrade Home?","Prompt · Place Your Home","Prompt · Quantity Picker","Prompt · Tailoring Unavailable","Prompt · Village Movement","Prompt · Village Site Prompt","Prompt · Visitable Home Dialog","Prompt · Your Home","Prompt · Your Player Village"],
["Prompt · Cannot discard","Prompt · Choose Ring Slot","Prompt · Class Companion Rename Dialog","Prompt · Compare Equipment","Prompt · Comparison unavailable","Prompt · Consumable used","Prompt · Fight Stats","Prompt · Final Discard Confirmation","Prompt · Important item warning","Prompt · Item Details","Prompt · Label","Prompt · Live GPS diagnostics","Prompt · Nearby-player diagnostics","Prompt · Ritual Summon Confirmation","Prompt · Sell Confirmation","Prompt · Use Consumable","Prompt · World Buffs","Prompt · World Event Status","Prompt · Veilkeeper Lantern"],
["Prompt · Actions","Prompt · Add Action","Prompt · Cancel Trade?","Prompt · Chat Report Dialog 2","Prompt · Classic Block Confirmation","Prompt · Confirm","Prompt · Confirm 3","Prompt · Confirm 4","Prompt · Confirm 5","Prompt · Create","Prompt · Edit","Prompt · Edit Guild Message of the Day","Prompt · Edit Quantity","Prompt · Filter chat","Prompt · Guild Bank · Item Access","Prompt · Launch","Prompt · Open","Prompt · Perk Dialog","Prompt · Remote Report Dialog","Prompt · Remote Report Dialog 2","Prompt · Report a problem","Prompt · Report a problem 2","Prompt · Report Nearby Player","Prompt · Report Nearby Player 2","Prompt · Send Channel","Prompt · Show"],
["Prompt · Add AI Player","Prompt · Bard Phrasebook","Prompt · Choose Mode","Prompt · Combat slot required","Prompt · Create Dungeon Entrance Details Prompt","Prompt · Create Dungeon Zone Mapping Result Prompt","Prompt · Dungeon Ready","Prompt · Group loot","Prompt · Inspect","Prompt · Label 2","Prompt · Leave World Boss","Prompt · Leave World Boss?","Prompt · Loadout not changed","Prompt · Loadout refresh required","Prompt · Loadout saved — refresh required","Prompt · Outcome Modal","Prompt · Reserved utility slot","Prompt · Reset Active Class Talents","Prompt · Retreat","Prompt · Retreat from combat?","Prompt · Select","Prompt · Slot Picker","Prompt · Staff Options","Prompt · Summon a World Boss","Prompt · Test Dungeon","Prompt · Training options","Prompt · Training paused","Prompt · Victory","Prompt · Wanted Board","Prompt · World Boss Ritual Recipes","Prompt · Reset Tutorials","Combat tutorial coach","Snowgrounds · Lobby","Snowgrounds · Match","Snowgrounds · Results"],
["Shared Storage","Wardrobe","Weapons Rack","Jewelry Stand","Shared Storage · Item details","Wardrobe · Item details","Weapons Rack · Item details","Jewelry Stand · Item details","Prompt · Storage quantity","Fine placement"],
["Hire mercenary","Mercenary contracts","Confirm contract"],
["Auction browse","Auction sell","Auction listings","Auction filters","Auction options","Auction own","Auction history","Auction empty","Auction bag","Auction single","Auction quote"],["Project Tree","Project Donate","Project Present","Project Standings","Project Guide","Project Review","Guild courtyard"]];
    internal static bool Known(string state)=>Views.Any(v=>v.Contains(state)) ||
        state is "Project Gifts" or "Project Leaders" or "Project Guild" or "Project Journal";
    private static readonly Dictionary<string,List<LayoutPart>> cache=new();
    internal static IEnumerable<CombatBindings.Choice> Choices(string id,string kind){
        yield return new("","None · static");
        if(!cache.TryGetValue(id,out var all))
            cache[id]=all=CombatLayout.Walk(CombatLayout.Open(System.IO.Path.Combine(AppContext.BaseDirectory,id+".editor.json")).Nodes).ToList();
        foreach(var p in all.Where(p=>p.Kind==kind && p.Binding!="").DistinctBy(p=>p.Binding))
            yield return new(p.Binding,id+" · "+p.Name,p.Text);
    }
}
public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private readonly int sheetIndex;
        private bool sheetUi=>sheetIndex>=0;
        public void ShowDungeonLayouts()=>scenes.SelectedItem="Dungeon story";
        private WrapPanel SheetTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=SheetCatalog.Views[sheetIndex];
            scenes.SelectedIndex=0;
            scenes.MaxDropDownHeight=440;
            scenes.SelectionChanged+=(_,_)=>{
                if(scenes.SelectedIndex<0)return;
                canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;canvas.ResetScroll();
                canvas.Preview=canvas.Preview with{State=(string)scenes.SelectedItem};
                Refresh(true);
                Status("Offline sample · "+canvas.Preview.State);
            };
            if(ScreenName=="Progress"){
                Button Jump(string name,string scene)=>Btn(name,"Edit "+scene+" in Progress",()=>scenes.SelectedItem=scene);
                return Row(Label("View"),scenes,Jump("Story","Dungeon story"),Jump("Guide","Dungeon guide"),
                    Jump("Rewards","Dungeon rewards"),Jump("Objective","Dungeon objective"),Jump("Journal","Adventure Journal"));
            }
            if(ScreenName=="Mercenaries")
                return Row(Label("View"),scenes,Btn("Mercenary settings","Edit prices, terms, names, hair and dialogue",()=>new MercenarySettingsWindow{Owner=owner}.ShowDialog()));
            return Row(Label("View"),scenes,Label("Offline preview"));
        }
        private int lastProgress;
        private void SheetAction(string key){
            if(ScreenName=="Progress"&&scenes.SelectedItem is string state&&state.StartsWith("Dungeon ")){
                if(state=="Dungeon story"&&key is "ui.next" or "ui.skip")scenes.SelectedItem="Dungeon guide";
                else if(state=="Dungeon guide"&&key=="ui.frame")ShowDungeonLayouts();
                else if(state=="Dungeon rewards"&&key=="ui.next")scenes.SelectedItem="Dungeon guide";
                return;
            }
            if(ScreenName=="Projects"){if(key.StartsWith("ui.tab")&&int.TryParse(key[6..],out var n))scenes.SelectedIndex=n;else if(key=="ui.action"&&scenes.SelectedIndex==1)scenes.SelectedIndex=5;else if(key=="ui.close")scenes.SelectedIndex=0;return;}
            if(ScreenName=="Mercenaries"){
                scenes.SelectedIndex=key switch{
                    "ui.contracts"=>1, "ui.hire" or "ui.renew" or "ui.all" or "ui.maximum"=>2,
                    "ui.cancel" or "ui.accept"=>1, "ui.close"=>0,
                    _ when key.StartsWith("ui.dismiss")=>2, _=>scenes.SelectedIndex};
                return;
            }
            if(ScreenName=="AuctionHouse"){
                scenes.SelectedIndex=key switch{
                    "ui.browseTab" or "ui.close"=>0,"ui.sellTab"=>8,"ui.mineTab"=>2,"ui.filters"=>3,
                    "ui.review"=>10,"ui.create"=>2,"ui.picked"=>8,"ui.slot0" or "ui.slot1" or "ui.slot2" or "ui.slot3"=>1,
                    "ui.category" or "ui.rarity" or "ui.materialType" or "ui.professionCategory" or "ui.minimumTier" or "ui.maximumTier"=>4,
                    _=>scenes.SelectedIndex};
                return;
            }
            if(ScreenName=="Housing"){
                var current=scenes.SelectedIndex;
                if(key=="ui.back" || key=="ui.close" || key=="ui.positive" || key=="ui.negative")scenes.SelectedIndex=current%4;
                else if(current<4 && (key.StartsWith("ui.vaultSlot") || key.StartsWith("ui.bagSlot") || key=="ui.itemIcon" || key=="ui.badge"))scenes.SelectedIndex=current+4;
                return;
            }
            if(ScreenName=="Progress" && scenes.SelectedIndex<4)lastProgress=scenes.SelectedIndex;
            var next=key switch{
                "ui.adventures" when ScreenName=="Progress"=>9,
                "ui.events" when ScreenName=="Progress"=>8,
                "ui.refresh" when ScreenName=="Progress"&&scenes.SelectedIndex==9=>9,
                "ui.about" when ScreenName=="Progress"=>7,
                "ui.refresh" or "ui.retry" or "ui.back" when ScreenName=="Progress"=>lastProgress,
                "ui.retry" when ScreenName=="Adventurers"=>0,
                "ui.customize"=>2,"ui.create"=>4,"ui.face"=>scenes.SelectedIndex/2*2,
                "ui.hair"=>scenes.SelectedIndex/2*2+1,"ui.save" or "ui.createHero"=>0,
                "ui.operations"=>2,"ui.caseAction"=>1,"ui.accountStats"=>1,"ui.characterStats"=>0,
                "ui.bossBoard"=>3,"ui.dungeonBoard"=>0,"ui.finder"=>4,"ui.join"=>5,
                "ui.move"=>6,"ui.start"=>7,"ui.ready"=>8,"ui.decline"=>6,"ui.leave"=>0,
                "ui.queue"=>10,"ui.next" or "ui.previous"=>1-scenes.SelectedIndex,_=>-1
            };
            if(next>=0 && next<scenes.Items.Count)scenes.SelectedIndex=next;
            else Status("Offline preview · "+key.Split('.').Last());
        }
    }
}

