using System.IO;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace IRLMMO.Authoring;

public sealed class PartyPolicy
{
    public string Type { get; set; } = "Adventure Zone";
    public int Minimum { get; set; } = 1;
    public int Maximum { get; set; } = 5;
    public int Tanks { get; set; }
    public int Healers { get; set; }
    public int Support { get; set; }
    public int Damage { get; set; }
    public int HealerOrSupport { get; set; }
    public int MaxAssistants { get; set; } = 4;
    public bool AllowLateJoin { get; set; } = true;
    public static PartyPolicy Hard() => new() {Type="Hard",Minimum=5,Tanks=1,Healers=1,Support=1,Damage=2};
    public static PartyPolicy Casual() => new() {Type="Casual",Minimum=3,Tanks=1,HealerOrSupport=1};
    public string? Error() =>
        string.IsNullOrWhiteSpace(Type) || Type.Length > 32 || Type != Type.Trim() || Type.Equals("Any",StringComparison.OrdinalIgnoreCase)
            ? "Enter a dungeon type of up to 32 characters. Any is reserved for the filter."
        : Minimum < 1 || Maximum > 5 || Minimum > Maximum ? "Use 1 to 5 seats, with minimum at or below maximum."
        : MaxAssistants is < 0 or > 4 ? "Allow 0 to 4 AI seats. A human leader is always required."
        : new[]{Tanks,Healers,Support,Damage,HealerOrSupport}.Any(n=>n is < 0 or > 5)
          || Tanks+Healers+Support+Damage+HealerOrSupport > Minimum ? "Required roles must fit the minimum party." : null;
    public string Summary() => string.Join(" · ",new[]{Type, $"{Minimum}–{Maximum} seats",
        Tanks>0?$"{Tanks} tank":null, Healers>0?$"{Healers} healer":null, Support>0?$"{Support} support":null,
        Damage>0?$"{Damage} DPS":null, HealerOrSupport>0?$"{HealerOrSupport} healer/support":null,
        MaxAssistants==0?"No AI":$"AI ≤ {Math.Min(Maximum-1,MaxAssistants)}"}.Where(x=>x!=null));
}

public sealed class Goal
{
    public string Statistic { get; set; } = "stat.combat.enemies_defeated.v1";
    public long Target { get; set; } = 1;
}

public sealed class Award
{
    public static readonly string[] Categories = ["General", "Frostlight", "Auction House", "Combat", "Companions", "Crafting", "Dungeons", "Economy", "Exploration", "Gathering", "Guild", "Housing", "Mail", "Quests", "Social", "Village"];
    public static readonly Dictionary<string,string> Statistics = new()
    {
        ["stat.combat.enemies_defeated.v1"] = "Enemies Defeated",
        ["stat.quest.completed.v1"] = "Quests Completed",
        ["stat.economy.gold_earned.v1"] = "Gold Earned",
        ["stat.gathering.resources_collected.v1"] = "Resources Gathered",
        ["stat.crafting.items_crafted.v1"] = "Items Crafted",
        ["stat.trade.completed.v1"] = "Trades Completed",
        ["stat.mail.claims_completed.v1"] = "Mail Claims",
        ["stat.auction.purchases.v1"] = "Auction Purchases",
        ["stat.auction.sales.v1"] = "Auction Sales",
        ["stat.housing.homes_placed.v1"] = "Homes Placed",
        ["stat.village.founded.v1"] = "Villages Founded",
        ["stat.companion.owned.v1"] = "Companions Owned",
        ["stat.party.sessions_joined.v1"] = "Party Sessions Joined",
        ["stat.guild.experience_contributed.v1"] = "Guild XP Contributed",
        ["stat.combat.deaths.v1"] = "Deaths",
        ["stat.general.time_played_seconds.v1"] = "Time Played (seconds)",
        ["stat.dungeon.clears.v1"] = "Dungeons Cleared",
        ["stat.dungeon.maps.v1"] = "Distinct Dungeons",
        ["stat.dungeon.flawless.v1"] = "Flawless Clears",
        ["stat.dungeon.cooperative.v1"] = "Cooperative Clears",
        ["stat.exploration.zones.v1"] = "Adventure Areas Visited",
        ["stat.exploration.chests.v1"] = "Unique Chest Locations",
        ["stat.exploration.events.v1"] = "Adventure Events",
        ["stat.quest.journal.v1"] = "Story Pages",
        ["stat.housing.decorated.v1"] = "Home Decorated",
        ["stat.housing.visited.v1"] = "Guest Visit",
    };
    static Award(){
        foreach(var (activity,label) in FestivalRules.Labels)
            Statistics[FestivalRules.Stat(activity)]="Festival · "+label;
    }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? Honor {get;set;}
    public string Key { get; set; } = "";
    public string Title { get; set; } = "New achievement";
    public string Category { get; set; } = "General";
    public string Description { get; set; } = "";
    public string Scope { get; set; } = "character";
    public string Icon { get; set; } = "achievement.default.v1";
    public int Order { get; set; }
    public bool Hidden { get; set; }
    public bool Enabled { get; set; } = true;
    public string Match { get; set; } = "AND";
    public List<Goal> Requirements { get; set; } = [new()];
    public List<string> Prerequisites { get; set; } = [];
    public int Gold { get; set; }
    public string ItemId { get; set; } = "";
    public int Quantity { get; set; } = 1;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Linked { get; set; }
    // Zero means all selected. One means any one. Larger values set a fixed quota.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public int MinimumLinked {get;set;}
    // Absent on pre-801 records. Explicitly choose the policy on new mail rewards.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public bool? MailOnFirstSync {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? MailSubject {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? MailBody {get;set;}
    [JsonIgnore] public string SubjectText => string.IsNullOrWhiteSpace(MailSubject)?Title:MailSubject.Trim();
    [JsonIgnore] public string BodyText => string.IsNullOrWhiteSpace(MailBody)?"You earned this achievement. Claim your reward here.":MailBody.Trim();
    [JsonIgnore] public IReadOnlyList<string> Links => Linked ?? (IReadOnlyList<string>)Array.Empty<string>();
    [JsonIgnore] public int Needed => MinimumLinked==0?Links.Count:MinimumLinked;
    [JsonIgnore] public bool HasMail => Gold>0||ItemId.Length>0;
    [JsonIgnore] public bool Seasonal => Category=="Frostlight"||Requirements.Any(g=>g.Statistic.StartsWith(FestivalRules.Prefix));
    [JsonIgnore] public long Target => Requirements.Count==0?Needed:
        Requirements.Count==1 && Links.Count==0?Requirements[0].Target:1000;
    public long Progress(Func<string,long> value) => Progress(value,_=>false);
    public long Progress(Func<string,long> value,Func<string,bool> earned)
    {
        var count=Links.Count(earned);
        if(Requirements.Count==0)return Math.Min(Needed,count);
        if(Requirements.Count==1 && Links.Count==0)return Math.Max(0,value(Requirements[0].Statistic));
        var scores=Requirements.Select(g=>Math.Clamp(1000m*value(g.Statistic)/g.Target,0m,1000m));
        decimal stats=Match=="OR"?scores.Max():scores.Average();
        // Each group must finish. Prevent rounding up the last fractional unit.
        if(Links.Count==0)return (long)stats;
        decimal linked=1000m*Math.Min(count,Needed)/Needed;
        return stats>=1000 && linked>=1000?1000:Math.Min(999,(long)((stats+linked)/2));
    }

    // Keep the editor and runtime defaults in one source. Published edits, including
    // disabled records, win. Do not bootstrap a different world's custom catalogue.
    public static List<Award> WithExpansion(IEnumerable<Award> source)
    {
        var rows=source.ToList();
        if(!rows.Any(a=>a.Key=="achievement.combat.first_victory.v1"))return rows;
        var byKey=rows.ToDictionary(a=>a.Key);
        void Add(string id,string title,string category,string description,string statistic,long target,
            string? honor=null,int gold=0,string item="",int quantity=1,string scope="character",
            string[]? links=null,int minimum=0,bool enabled=true)
        {
            var key="achievement."+id+".v1";
            if(byKey.ContainsKey(key))return;
            if(links!=null && links.Any(k=>!byKey.TryGetValue(k,out var child)||enabled&&!child.Enabled||
                child.Hidden||child.Scope!=scope||child.Seasonal))return;
            if(honor!=null && rows.Any(a=>string.Equals(a.Honor,honor,StringComparison.OrdinalIgnoreCase)))return;
            var addition=new Award{Key=key,Enabled=enabled,Title=title,Description=description,Category=category,Scope=scope,
                Order=200+byKey.Count,Honor=honor,Gold=gold,ItemId=item,Quantity=quantity,
                MailOnFirstSync=gold>0||item!=""?false:null,Linked=links?.ToList(),MinimumLinked=minimum,
                Requirements=links==null?[new(){Statistic="stat."+statistic+".v1",Target=target}]:[]};
            rows.Add(addition);
            byKey.Add(key,addition);
        }
        Add("combat.hundred","Battle Tested","Combat","Defeat 100 enemies in eligible combat.","combat.enemies_defeated",100,item:"healing_tonic_ii",quantity:3);
        Add("combat.five_hundred","Front Line","Combat","Defeat 500 enemies in eligible combat.","combat.enemies_defeated",500);
        Add("combat.thousand","A Thousand Victories","Combat","Defeat 1,000 enemies in eligible combat.","combat.enemies_defeated",1000,"Vanguard");
        Add("combat.seasoned","Seasoned Adventurer","Combat","Earn any three of these four achievements.","",0,"The Seasoned",minimum:3,
            links:["achievement.combat.twenty_five_victories.v1","achievement.quest.ten_completed.v1","achievement.gathering.twenty_five_items.v1","achievement.crafting.ten_items.v1"]);
        Add("quest.twenty_five","A Familiar Face","Quests","Complete and claim 25 quests.","quest.completed",25);
        Add("quest.fifty","Always Happy to Help","Quests","Complete and claim 50 quests.","quest.completed",50,gold:100);
        Add("gathering.hundred","Full Basket","Gathering","Gather 100 resource items.","gathering.resources_collected",100);
        Add("gathering.five_hundred","Stocking the Workshop","Gathering","Gather 500 resource items.","gathering.resources_collected",500);
        Add("crafting.fifty","Finding a Rhythm","Crafting","Craft 50 output items.","crafting.items_crafted",50);
        Add("crafting.two_fifty","Made by Hand","Crafting","Craft 250 output items.","crafting.items_crafted",250,"Artisan");
        Add("crafting.field_to_forge","From Field to Forge","Crafting","Earn both gathering and crafting milestones.","",0,item:"copper_ingot",quantity:5,
            links:["achievement.gathering.twenty_five_items.v1","achievement.crafting.ten_items.v1"]);
        Add("auction.first_sale","First Sale","Auction House","Complete your first Auction House sale.","auction.sales",1);
        Add("economy.fifty_thousand","Building a Fortune","Economy","Earn 50,000 lifetime gold credits.","economy.gold_earned",50000,scope:"account");
        Add("auction.market_regular","Market Regular","Auction House","Buy and sell through the Auction House.","",0,"Merchant",
            links:["achievement.auction.first_purchase.v1","achievement.auction.first_sale.v1"]);
        Add("companion.first","In Good Company","Companions","Own a durable companion.","companion.owned",1);
        Add("companion.ten","Room for More","Companions","Own 10 durable companions.","companion.owned",10,"Companion Keeper");
        Add("party.first","Joining Forces","Social","Join or create a party session.","party.sessions_joined",1);
        Add("guild.ten_thousand","Guild Pillar","Guild","Contribute 10,000 Guild XP through eligible rewards.","guild.experience_contributed",10000,scope:"account");
        Add("village.pillars","Pillars of the Realm","Village","Earn any three of these account achievements.","",0,scope:"account",minimum:3,
            links:["achievement.housing.home_placed.v1","achievement.village.founded.v1","achievement.guild.one_thousand_contributed.v1","achievement.economy.ten_thousand_gold.v1"]);
        Add("dungeon.first","Into the Depths","Dungeons","Help win a fight and clear a dungeon.","dungeon.clears",1);
        Add("dungeon.ten","Return to the Depths","Dungeons","Help win a fight in each of 10 dungeon clears.","dungeon.clears",10);
        Add("dungeon.variety","A Change of Scenery","Dungeons","Clear three different dungeon maps.","dungeon.maps",3,enabled:false);
        Add("dungeon.safe","Everyone Comes Home","Dungeons","Take part from the first battle to the clear without a player or hired ally falling.","dungeon.flawless",1);
        Add("dungeon.delver","Dungeon Delver","Dungeons","Earn all three dungeon milestones.","",0,"Delver",
            links:["achievement.dungeon.ten.v1","achievement.dungeon.variety.v1","achievement.dungeon.safe.v1"],enabled:false);
        Add("exploration.path","Off the Beaten Path","Exploration","Visit three different adventure areas. Returning to the same map counts once.","exploration.zones",3);
        Add("exploration.look","Look Closer","Exploration","Open 10 different adventure chests. A reset does not count twice.","exploration.chests",10,enabled:false);
        Add("exploration.timing","Right Place, Right Time","Exploration","Earn a phase reward in three different adventure world events.","exploration.events",3,enabled:false);
        Add("exploration.trail","Trailblazer","Exploration","Earn all three exploration milestones.","",0,"Trailblazer",
            links:["achievement.exploration.path.v1","achievement.exploration.look.v1","achievement.exploration.timing.v1"],enabled:false);
        Add("quest.diary","Dear Diary","Quests","Discover your first permanent Adventure Journal page.","quest.journal",1);
        Add("quest.legend","Local Legend","Quests","Earn both quest and story milestones.","",0,"Local Legend",
            links:["achievement.quest.fifty.v1","achievement.quest.diary.v1"]);
        Add("social.together","Better Together","Social","Win a fight together and clear a dungeon with another player.","dungeon.cooperative",1);
        Add("social.ally","A Reliable Ally","Social","Clear 10 dungeons with another player. Both must contribute in the same victory.","dungeon.cooperative",10,"Stalwart Ally");
        Add("housing.decorate","Making It Home","Housing","Place a furnishing in your own home.","housing.decorated",1,scope:"account");
        Add("housing.neighbour","Good Neighbour","Housing","Visit a home belonging to another account.","housing.visited",1,scope:"account");
        return rows;
    }
    public static List<Award> Validate(List<Award> rows)
    {
        if(rows.Count>500)throw new InvalidDataException("Maximum 500 achievements.");
        var honors=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var index=new Dictionary<string,Award>(StringComparer.Ordinal);
        foreach(var r in rows)
        {
            void Require(bool ok,string why){if(!ok)throw new InvalidDataException($"{r.Title} ({r.Key}) — {why}");}
            if(r==null||r.Key==null||r.Requirements==null||r.Prerequisites==null||r.ItemId==null||
                r.Requirements.Any(g=>g==null||string.IsNullOrWhiteSpace(g.Statistic))||
                r.Links.Concat(r.Prerequisites).Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Incomplete achievement rule.");
            Require(Regex.IsMatch(r.Key,@"^achievement[.][a-z0-9_.-]{1,95}$") && index.TryAdd(r.Key,r),"Use a unique achievement.key in lowercase.");
            Require(new[]{r.Title,r.Description,r.Icon,r.Category}.All(x=>!string.IsNullOrWhiteSpace(x)) && r.Title.Length<=80,"Set title (up to 80), description, icon and category.");
            Require(Categories.Contains(r.Category),"Choose a category from the list.");
            Require(r.Scope is "character" or "account" && r.Match is "AND" or "OR","Choose scope and AND/OR.");
            Require((r.Requirements.Count>0||r.Links.Count>0) && r.Requirements.Count<=16 && r.Requirements.Select(x=>x.Statistic).Distinct().Count()==r.Requirements.Count,"Add a statistic or a completed achievement. Use up to sixteen distinct counters.");
            Require(r.MinimumLinked>=0 && r.MinimumLinked<=r.Links.Count && r.Links.Count<=32,
                "Choose a valid number of linked achievements, up to 32.");
            Require(r.Links.Concat(r.Prerequisites).Distinct().Count()==r.Links.Count+r.Prerequisites.Count,
                "Use each linked achievement once, either as a goal or a prerequisite.");
            Require(r.Title==r.Title.Trim() && r.Description.Length<=2000 && r.Icon.Length<=180,"Check name, description and icon.");
            Require(string.IsNullOrEmpty(r.Honor)||r.Honor==r.Honor.Trim() && !r.Honor.Equals("off",StringComparison.OrdinalIgnoreCase)
                && honors.Add(r.Honor),"Choose a unique title without extra spaces. Off is reserved.");
            foreach(var g in r.Requirements)
                Require((r.Scope=="character" || !(g.Statistic.StartsWith("stat.dungeon.")||g.Statistic.StartsWith("stat.exploration.")||g.Statistic=="stat.quest.journal.v1")) &&
                    Statistics.ContainsKey(g.Statistic) && g.Target is >0 and <=1000000000000
                    && (r.Scope=="account" || !g.Statistic.StartsWith("stat.housing.") && !g.Statistic.StartsWith("stat.village.")),"Check statistic, scope and positive target. Housing and village use Account. Dungeons, exploration and journal pages use Character.");
            if(r.Requirements.Any(g=>g.Statistic.StartsWith(FestivalRules.Prefix)))
                Require(r.Scope=="character","Seasonal goals track one character.");
            if(r.Requirements.Any(g=>g.Statistic==FestivalRules.Stat("annual")))
                Require(r.Key.Length<=70&&r.Title.Length<=47&&r.Requirements.Count==1&&r.Target==1&&r.Links.Count==0&&r.Prerequisites.Count==0&&
                    !rows.Any(other=>other.Prerequisites.Contains(r.Key)||other.Links.Contains(r.Key)),"Annual badges need one action, a short key and no prerequisite links.");
            Require(string.IsNullOrEmpty(r.Honor)||r.Scope=="character"&&r.Honor.Length<=32&&r.Honor.All(c=>char.IsLetterOrDigit(c)||" \u2019'-".Contains(c)),"Use a character title of up to 32 letters and spaces.");
            Require(r.SubjectText.Length<=80 && !r.SubjectText.Any(char.IsControl),
                "Mail subject must fit on one line of up to 80 characters.");
            Require(r.BodyText.Length<=1000 && !r.BodyText.Any(c=>char.IsControl(c) && c!='\n' && c!='\r' && c!='\t'),
                "Use up to 1,000 characters of plain text in the mail message.");
            Require(r.Gold is >=0 and <=1000000 && r.Quantity is >=1 and <=99,"Check gold (0–1,000,000) and item quantity (1–99).");
            Require(r.Prerequisites.Distinct().Count()==r.Prerequisites.Count,"Remove duplicate prerequisites.");
        }
        var sorted=new List<Award>();
        var path=new HashSet<string>();
        void Visit(Award r)
        {
            if(sorted.Contains(r))return;
            if(!path.Add(r.Key))throw new InvalidDataException("Circular prerequisite at "+r.Title);
            foreach(var k in r.Prerequisites.Concat(r.Links))
            {
                if(!index.TryGetValue(k,out var other)||other.Scope!=r.Scope||r.Enabled&&!other.Enabled)
                    throw new InvalidDataException($"{r.Title} needs a valid prerequisite in the same scope ({k}).");
                if(other.Hidden && !r.Hidden)throw new InvalidDataException(r.Title+" would reveal a hidden achievement.");
                if(!r.Seasonal && other.Seasonal)throw new InvalidDataException(r.Title+" cannot require a seasonal achievement.");
                Visit(other);
            }
            if(r.Requirements.Any(g=>g.Statistic==FestivalRules.Stat("spirit")))
                foreach(var activity in rows.Where(a=>FestivalRules.Activity(a.Key)&&a.Enabled&&a.Scope==r.Scope))Visit(activity);
            path.Remove(r.Key);
            sorted.Add(r);
        }
        foreach(var r in rows)Visit(r);
        return sorted;
    }
}
