using System.Globalization;
using System.Windows;
using System.Windows.Media;
namespace IRLMMO.GameEditor;

internal sealed class GuildPreview
{
    internal static readonly string[] Views=["Guild overview","Guild roster","Guild perks","Guild management","Join guild","Create guild","Guild member","Guild message","Choose perk","Guild invitations","Find player","Confirm action","Guild history","Bank items","Bank gold","Bank donors","Bank log","Item transfer","Bank access","Bank rank"];
    internal static readonly string[] Examples=[..Views,"Member view","Officer view","Offline member","Perk cooldown","Ownership offered","Pending disband","No invitations","Search by code","Selected player","Deposit only","Member treasury","Transfer recovery","Older entries","Full vault","No item access","Maximum level","Two perk slots","Transfer pending","Disband warning"];
    static readonly string[] Names=["Rowan","Briar","Elowen","Fenn","Kael","Mira","Thorn","Sylvie","Alden","Aurora"];
    static readonly string[] Classes=["Warrior","Hunter","Priest","Bard","Mage","Paladin","Warlock","Chloromancer"];
    static readonly string[] Ranks=["All members","Officers and leader","Leader only"];
    static readonly string[] Perks=["Adventurer Wisdom","Master Artisan","Market Connections","Well Supplied"];
    static readonly string[] Effects=["+5% character XP","+3% quality chance","10% lower auction fees","5% lower service costs"];
    internal int Page,Index=2,Slot,Rule,Return,ActionIndex,BankRole;
    internal readonly GuildBankPreview Bank=new();
    internal bool MaxLevel;
    internal int GoldPage=>BankRole switch{1=>30,2=>34,_=>14};
    internal int ItemsPage=>BankRole==1?29:13;
    internal int Slots=>MaxLevel?2:1;
    internal int Gold=24680,Wallet=3480,Capacity=24;
    internal readonly int[] Access=[0,0,1];
    internal string Feedback="",Pending="disband",Prompt="Begin a cancellable 24-hour disband?",Label="Disband Guild";
    internal bool Officers,Sent=true,Incoming=true;
    internal int[] Active=[0,-1];
    internal double Progress=>MaxLevel?1:.68;
    readonly Dictionary<string,string> fields=[];
    string selected="";
    internal int View=>Page switch{20 or 21 or 24 or 25=>3,22=>6,23=>2,26=>4,27 or 28=>10,29=>13,30 or 31 or 33 or 34=>14,32=>16,35 or 38=>0,36=>2,37=>3,_=>Page};
    internal string Scene=>Views[View];
    internal GuildPreview(){Open(0);}
    internal void Open(int page,bool navigate=false){
        if(!navigate){
            BankRole=page switch{29 or 30=>1,34=>2,_=>0};
            MaxLevel=page is 35 or 36;
            Slot=0;
            if(page==17){
                var cell=Bank.ExampleStack;
                Bank.Prepare(cell,new(!cell.Vault,0),BankRole);
            }
            if(page==11){Pending="disband";Label="Disband Guild";Prompt="Begin a cancellable 24-hour disband?";Return=3;}
        }
        Bank.Inspecting=false;Page=page;fields.Clear();selected="";
        void put(string k,string v="")=>fields[k]=v;
        void member(string key,int i,int n){
            var role=n==0?"Owner":n==1?"Officer":"Member";
            var state=n==4?"Offline":n==6?"Live status hidden":"Online";
            put(key+"."+i);put(key+"Art."+i,Classes[n].ToLowerInvariant());
            put(key+"Name."+i,key=="member"?Names[n]+"   ·   "+role:role);
            put(key+"Info."+i,Classes[n]+"   ·   Level "+(50-n)+"   ·   "+state);
            if(key=="member")put(key+"Arrow."+i);
        }
        const string title="[GRN] Green Wardens";
        put("window");put("shade");put("title",Scene);put("subtitle",title);put("status",Feedback);put("exit");
        if(View<=3){
            put("title",title);put("subtitle",(page is 20 or 24?"Member":page==21?"Officer":"Owner")+"   ·   8/50 members");
            put("guildTabs");put("home","Guild");put("roster","Roster");put("perks","Perks");put("manage",page==24?"Manage •":"Manage");
            selected=new[]{"home","roster","perks","manage"}[View];
        }else if(View is >=13 and <=16){
            put("title","Guild Bank");put("bankTabs");
            if(BankRole!=2)put("items","Items");
            put("gold","Gold");put("donors","Top 10");if(BankRole==0){put("log","Log");put("manageAccess","Access");}
            selected=new[]{"items","gold","donors","log"}[View-13];
        }else if(View!=4)put("back",View switch{6=>"Back to roster",8=>"Back to perks",9 or 12=>"Back to management",10=>"Back to Guild",19=>"Back to access",_=>"Cancel"});
        if(View is 0 or 2){
            for(int i=0;i<Slots;i++){
                int perk=Active[i];
                put((View==0?"active.":"slot.")+i,"Slot "+(i+1)+"   ·   "+(perk<0?"No active perk":Perks[perk]+"\n"+Effects[perk]));
            }
        }
        switch(View){
            case 0:
                put("crestPanel");put("crest","hall");put("level",MaxLevel?"Level 20 / 20":"Level 16 / 20");put("xp",MaxLevel?"Maximum level":"81,600 / 120,000 XP");put("track");put("progress");put("lifetime","746,820 lifetime XP");
                if(page==38)put("warningHome","Disband scheduled Dec 16, 4:30 PM. Invitations and changes are frozen.");
                put("motdHeader","MESSAGE OF THE DAY");put("motd","Meet at the Guild Hall at 7 PM for Crystal Caves. Bring potions and leave room for loot!");
                put("editMotd","Edit message");put("activeHeader","ACTIVE PERKS");
                put("contribution","Eligible base XP adds 20% to Guild progress without reducing your XP."+(MaxLevel?"":" A second perk unlocks at level 20."));
                put("hallTip","Enter the Guild Hall from Social on the outdoor map.");break;
            case 1:
                put("rosterHint","One selected character per account");
                for(int i=0;i<8;i++)member("member",i,i);break;
            case 2:
                put("cooldown",page==23?"Changes available in 42m":"Select a slot to change its perk.");
                put("slotsTitle","ACTIVE PERKS   ·   "+Slots);put("catalogue","PERK CATALOGUE");
                for(int i=0;i<Perks.Length;i++)put("perk."+i,Perks[i]+"   ·   "+(i==Active[0]?"Slot 1":MaxLevel && i==Active[1]?"Slot 2":!MaxLevel && i==3?"Unlocks at level 18":"Rank 2")+"\n"+Effects[i]);
                put("unlocks","PERMANENT UNLOCKS");put("feature.0","Guild Housing   ·   Unlocked\nVisit your Guild Hall from the Social menu.");break;
            case 3:
                if(page is 3 or 21 or 37){
                    put("invite","Invite a player");if(Sent)put("pending","Pending invitations   ·   1");put("audit","Guild history");
                }
                if(page==37){put("transferNote","Ownership offered to "+Names[Index]+". Expires Dec 16, 7:00 PM.");put("cancelTransfer","Cancel transfer");}
                if(page==24){put("transferNote","Ownership offered to Elowen. Expires Dec 16, 7:00 PM.");put("acceptOwner","Accept ownership");put("declineOwner","Decline");}
                if(page==25){put("notice","Pending disband. Invitations and governance changes are frozen.");put("cancelDisband","Cancel pending disband");}
                else if(page is 3 or 37){put("notice","Transfer ownership to another member before leaving the Guild.");if(page==3)put("disband","Begin 24-hour disband");}
                else{put("notice","Guild membership applies to your account. Chat is available in the gameplay chat window.");put("leave","Leave Guild");}
                break;
            case 4:
                put("title","Guild");put("subtitle","Membership is shared across characters");put("create","Create a Guild");
                if(page==26 || !Incoming){put("incoming","INVITATIONS   ·   0");put("joinNote","No pending invitations.");}
                else{put("incoming","INVITATIONS   ·   1");put("request.0");put("requestName.0",title);put("requestNote.0","Rowan   ·   Expires Dec 16, 4:30 PM");put("requestAccept.0");put("requestDecline.0");}
                break;
            case 5:put("title","Create a Guild");put("subtitle","Choose a permanent name and tag");put("createHelp","Use a unique name with 3–30 characters and a tag with 2–5 letters or numbers.");put("guildName","Green Wardens");put("guildTag","GRN");put("createNow","Create Guild");break;
            case 6:
                if(page==22)Index=4;put("title",Names[Index]);member("profile",0,Index);put("joined","Joined Dec 7, 2026");
                if(Index!=0){
                    if(Index is not (4 or 6))put("tell","Send Tell");
                    if(Index==2)put("visit","Visit Home");
                    put("role",Index==1?"Demote to Member":"Promote to Officer");put("offer","Offer ownership");put("remove","Remove from Guild");
                }break;
            case 7:put("title","Message of the day");put("motdHelp","Visible to all members. Up to 240 characters.");put("detailsInput","Meet at the Guild Hall at 7 PM for Crystal Caves.");put("saveMotd","Save message");break;
            case 8:put("title","Perk slot "+(Slot+1));put("perkHelp","Changing a perk starts a one-hour cooldown for the Guild.");put("option.0","No active perk");
                for(int i=0;i<(MaxLevel?4:3);i++)if(!MaxLevel || i!=Active[1-Slot])put("option."+(i+1),Perks[i]+"   ·   "+Effects[i]+(Active[Slot]==i?"   ✓":""));break;
            case 9:put("title","Pending invitations");put("privateNote",Sent?"Recipient identities stay private.":"No pending invitations.");
                if(Sent){put("sent.0");put("sentName.0","Guild invitation");put("sentNote.0","Expires Dec 17, 3:00 PM");put("sentCancel.0");}break;
            case 10:put("nameMode");put("codeMode");selected=page==27?"codeMode":"nameMode";put("query",page==27?"4W2T78KH":"Ald");
                if(page==10){put("searchHelp","Choose a player.");put("match.0","Alden   ·   …8KH");}
                else{put("searchHelp",page==28?"Selected   ·   Alden":"Enter an eight-character social code.");put("send","Send Guild invitation");if(page==28)put("change","Change player");}break;
            case 11:put("title",Label);put("subtitle","Please confirm");put("warning",Prompt);put("confirm",Label);break;
            case 12:put("loadHistory","Reload history");put("event.0","Role changed   ·   Rowan → Briar\nDec 15, 1:20 PM");put("event.1","Member joined   ·   Elowen\nDec 7, 4:30 PM");put("event.2","Guild created   ·   Rowan\nDec 1, 6:40 PM");break;
            case 13:put("subtitle","Tap for details · Hold and drag to transfer");put("vaultTitle","Guild Bank · "+Bank.Used(true)+"/"+Capacity);put("bagTitle","Character Backpack · "+Bank.Used(false)+"/20");put("vaultGrid");put("bagGrid");
                if(page!=29)put("sort","Sort");put("status",page==29?"Guild Bank · Deposit only":"Guild Bank · Deposit and withdraw tradeable items");break;
            case 14:
                put("subtitle","Guild treasury");put("balances");put("vaultArt","hall");put("vaultBalance","Vault   "+Gold+"g");put("myBalance","Your gold   "+Wallet+"g");put("reloadGold","Check balances");
                put("capacity","STORAGE   ·   "+(page==33?80:Capacity)+" / 80 slots");
                put("goldPolicy",Officers?"The leader and officers can withdraw gold.":"Only the leader can withdraw gold.");
                if(page==31){put("bankAlert","Transaction status unknown. Check balances before retrying the same request.");put("retry","Retry same transaction");break;}
                put("amount","250");put("moneyButtons");put("donate","Donate");
                if(BankRole==0){
                    put("withdraw","Withdraw");put("toggleGold",Officers?"Limit withdrawals to leader":"Allow officer withdrawals");
                    if(page!=33 && Gold>=Cost && Capacity<80)put("expand","Add 4 slots   ·   "+Cost+"g");
                }
                put("upgrade",page==33 || Capacity>=80?"The vault is fully expanded.":"Each expansion adds four slots and doubles the next price.");break;
            case 15:
                put("title","Guild Bank");put("subtitle","Top 10 donors");put("donorTitle","LIFETIME GOLD DONATED");
                for(int i=0;i<10;i++){put("donor."+i);put("donorName."+i,(i+1)+".   "+Names[i]);put("donation."+i,(15340-1430*i)+"g");}
                put("reloadDonors","Reload donors");break;
            case 16:put("subtitle","Bank activity");put("latest","Latest entries");
                if(page==16){put("entry.0","Rowan   ·   Dec 15, 4:15 PM\nDeposited 8 × Copper Ingot");put("entry.1","Briar   ·   Dec 14, 7:20 PM\nDonated 500g\nVault balance   24680g");put("entry.2","Elowen   ·   Dec 13, 8:00 AM\nWithdrew 2 × Minor Mana Potion");put("older","Older entries");}
                else{put("newer","Newer entries");put("entry.0","Rowan   ·   Dec 10, 3:10 PM\nSpent 1000g on 4 more bank slots");}break;
            case 17:
                var stack=Bank.Selected?.Item;
                put("title",(Bank.Source.Vault?"Take ":"Store ")+(stack?.Name??"item"));put("subtitle","Guild Bank");
                put("range","Quantity   ·   1 to "+stack?.Quantity);put("quantity",stack?.Quantity.ToString()??"");
                put("moveItem","Confirm transfer");break;
            case 18:put("subtitle","Guild Hall   ·   Items");put("permissionHelp","Choose the lowest rank for each action. Gold withdrawals are managed separately on the Gold tab.");
                put("viewItems","View items   ·   "+Ranks[Access[0]]);put("depositItems","Deposit items   ·   "+Ranks[Access[1]]);put("withdrawItems","Withdraw items   ·   "+Ranks[Access[2]]);put("saveRules","Save permissions");break;
            case 19:put("title",new[]{"View items","Deposit items","Withdraw items"}[Rule]);put("subtitle","Guild Bank");put("rankHelp","Choose the lowest rank allowed.");
                for(int i=0;i<3;i++)put("rank."+i,Ranks[i]+(Access[Rule]==i?"   ✓":""));break;
        }
    }
    internal int Cost=>2000 << ((Capacity-24)/4);
    internal bool Show(string key)=>!key.StartsWith("guild.") || Value(key)!=null;
    internal string? Value(string key)=>fields.GetValueOrDefault(key[6..]);
    internal bool Enabled(string key)=>key switch{
        "guild.slot.0" or "guild.slot.1"=>Page!=23,
        "guild.withdraw"=>Gold>=250,
        "guild.donate"=>Wallet>=250,
        _ when key.StartsWith("guild.option.")=>RecipePreview.Index(key)-1!=Active[Slot],
        _ when key.StartsWith("guild.rank.")=>Rule==0 || RecipePreview.Index(key)>=Access[0],_=>true};
    internal LayerStyle Style(LayoutPart p,LayerStyle s)=>!Enabled(p.Binding)?s with{Opacity=.5}:p.Binding=="guild."+selected?s with{Fill="#564023",Stroke="#EBB953",Line=2}:s;
    internal static bool Action(string key)=>key.StartsWith("guild.") && key.Split('.')[1] is
        "exit" or "back" or "home" or "roster" or "perks" or "manage" or "editMotd" or "active" or "member" or "slot" or "invite" or "pending" or "audit" or
        "acceptOwner" or "declineOwner" or "cancelTransfer" or "cancelDisband" or "disband" or "leave" or "requestAccept" or "requestDecline" or "create" or "createNow" or
        "tell" or "visit" or "role" or "offer" or "remove" or "saveMotd" or "option" or "sentCancel" or "nameMode" or "codeMode" or "match" or "send" or "change" or
        "confirm" or "loadHistory" or "items" or "gold" or "donors" or "log" or "manageAccess" or "vaultGrid" or "bagGrid" or "sort" or "retry" or "donate" or "withdraw" or
        "expand" or "toggleGold" or "reloadGold" or "reloadDonors" or "latest" or "newer" or "older" or "moveItem" or "viewItems" or "depositItems" or "withdrawItems" or "saveRules" or "rank";
    internal void DrawGrid(DrawingContext dc,Rect box,Dictionary<string,ImageSource> art,bool vault){
        var width=box.Width/4;
        dc.PushClip(new RectangleGeometry(box));
        for(int i=0;i<12;i++){
            var r=new Rect(box.X+i%4*width+3,box.Y+i/4*width+3,Math.Max(1,width-6),Math.Max(1,width-6));
            if(r.Y>=box.Bottom)break;
            var stack=Bank.At(new(vault,i));
            dc.DrawRoundedRectangle(CombatCanvas.Brush("#191814"),new Pen(CombatCanvas.Brush(stack!=null?"#9D794A":"#5D5141"),1),r,7,7);
            void Caption(string s,double offset){
                var text=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),Math.Clamp(r.Width*.135,9,13),Brushes.White,1);
                dc.DrawText(text,new Point(r.X+(r.Width-text.Width)/2,r.Y+offset));
            }
            if(stack!=null && art.TryGetValue(stack.Icon,out var icon)){
                dc.DrawImage(icon,new Rect(r.X+r.Width*.15,r.Y+2,r.Width*.70,r.Height*.70));
                dc.DrawRectangle(CombatCanvas.Brush("#DF161715"),null,new Rect(r.X+1,r.Bottom-23,r.Width-2,22));
                Caption(stack.Item.Name,r.Height-21);
                if(stack.Item.Quantity>1)Caption("×"+stack.Item.Quantity,3);
            }else Caption((i+1).ToString(),r.Height/2-7);
        }
        dc.Pop();
    }
    private static readonly Lazy<List<LayoutPart>> defaults=new(()=>CombatLayout.Walk(CombatLayout.Open(System.IO.Path.Combine(AppContext.BaseDirectory,"Guild.editor.json")).Nodes).ToList());
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind){
        yield return new("","None · static");
        foreach(var p in defaults.Value.Where(p=>p.Kind==kind && p.Binding!="").DistinctBy(p=>p.Binding)){
            var key=p.Binding.Split('.');
            var label=System.Text.RegularExpressions.Regex.Replace(key[1],"[A-Z]"," $0");
            yield return new(p.Binding,"Guild · "+label+(key.Length==3?" "+(int.Parse(key[2])+1):""),p.Text);
        }
    }
}
