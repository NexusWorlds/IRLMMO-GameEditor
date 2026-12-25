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
    public static readonly string[] Categories = ["General", "Frostlight", "Auction House", "Combat", "Companions", "Crafting", "Economy", "Gathering", "Guild", "Housing", "Mail", "Quests", "Social", "Village"];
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
    [JsonIgnore] public long Target => Requirements.Count==1 ? Requirements[0].Target : 1000;
    public long Progress(Func<string,long> value)
    {
        if(Requirements.Count==1)return Math.Max(0,value(Requirements[0].Statistic));
        var scores=Requirements.Select(g=>Math.Clamp(1000m*value(g.Statistic)/g.Target,0m,1000m));
        return (long)(Match=="OR"?scores.Max():scores.Average());
    }
    public static List<Award> Validate(List<Award> rows)
    {
        if(rows.Count>500)throw new InvalidDataException("Maximum 500 achievements.");
        var index=new Dictionary<string,Award>(StringComparer.Ordinal);
        foreach(var r in rows)
        {
            void Require(bool ok,string why){if(!ok)throw new InvalidDataException($"{r.Title} ({r.Key}) — {why}");}
            Require(Regex.IsMatch(r.Key,@"^achievement[.][a-z0-9_.-]{1,95}$") && index.TryAdd(r.Key,r),"Use a unique achievement.key in lowercase.");
            Require(new[]{r.Title,r.Description,r.Icon,r.Category}.All(x=>!string.IsNullOrWhiteSpace(x)) && r.Title.Length<=80,"Set title (up to 80), description, icon and category.");
            Require(Categories.Contains(r.Category),"Choose a category from the list.");
            Require(r.Scope is "character" or "account" && r.Match is "AND" or "OR","Choose scope and AND/OR.");
            Require(r.Requirements.Count is >=1 and <=16 && r.Requirements.Select(x=>x.Statistic).Distinct().Count()==r.Requirements.Count,"Use one to sixteen distinct counters.");
            foreach(var g in r.Requirements)
                Require(Statistics.ContainsKey(g.Statistic) && g.Target is >0 and <=1000000000000
                    && (r.Scope=="account" || !g.Statistic.StartsWith("stat.housing.") && !g.Statistic.StartsWith("stat.village.")),"Check statistic, scope and positive target. Housing and village are account only.");
            if(r.Requirements.Any(g=>g.Statistic.StartsWith(FestivalRules.Prefix)))
                Require(r.Scope=="character","Seasonal goals track one character.");
            if(r.Requirements.Any(g=>g.Statistic==FestivalRules.Stat("annual")))
                Require(r.Key.Length<=70&&r.Title.Length<=47&&r.Requirements.Count==1&&r.Target==1&&r.Prerequisites.Count==0&&
                    !rows.Any(other=>other.Prerequisites.Contains(r.Key)),"Annual badges need one action, a short key and no prerequisite links.");
            Require(string.IsNullOrEmpty(r.Honor)||r.Scope=="character"&&r.Honor.Length<=32&&r.Honor.All(c=>char.IsLetterOrDigit(c)||" \u2019'-".Contains(c)),"Use a character title of up to 32 letters and spaces.");
            Require(r.Gold is >=0 and <=1000000 && r.Quantity is >=1 and <=99,"Check gold (0–1,000,000) and item quantity (1–99).");
            Require(r.Prerequisites.Distinct().Count()==r.Prerequisites.Count,"Remove duplicate prerequisites.");
        }
        var sorted=new List<Award>();
        var path=new HashSet<string>();
        void Visit(Award r)
        {
            if(sorted.Contains(r))return;
            if(!path.Add(r.Key))throw new InvalidDataException("Circular prerequisite at "+r.Title);
            foreach(var k in r.Prerequisites)
            {
                if(!index.TryGetValue(k,out var other)||other.Scope!=r.Scope||r.Enabled&&!other.Enabled)
                    throw new InvalidDataException($"{r.Title} needs a valid prerequisite in the same scope ({k}).");
                Visit(other);
            }
            path.Remove(r.Key);
            sorted.Add(r);
        }
        foreach(var r in rows)Visit(r);
        return sorted;
    }
}
