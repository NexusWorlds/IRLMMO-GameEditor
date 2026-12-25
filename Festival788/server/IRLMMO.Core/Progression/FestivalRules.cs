using System.IO;
using System.Text.Json.Serialization;

namespace IRLMMO.Authoring;

public sealed class FestivalQuest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Cadence { get; set; } = "Daily";
    public string Activity { get; set; } = "gather";
    public int Count { get; set; } = 1;
    public int Tokens { get; set; } = 5;
    public static readonly Dictionary<string,string> Actions = new(){
        ["gather"]="Gather from Forest nodes", ["tree"]="Donate to the Tree",
        ["match"]="Finish eligible Snowball matches", ["factory"]="Clear the Factory",
        ["build"]="Deliver Snowman materials", ["boss"]="Defeat Kragthorn", ["yeti"]="Defeat the Yeti"
    };
    public static FestivalQuest[] Defaults()=>[
        new(){Id="sprigs",Name="Forest Forager",Count=3},
        new(){Id="boughs",Name="Trim the Tree",Activity="tree"},
        new(){Id="rally",Name="Snow Day",Activity="match"},
        new(){Id="workshop",Name="Overtime",Activity="factory",Count=2,Cadence="Weekly",Tokens=15},
        new(){Id="crew",Name="Snow Crew",Activity="build",Cadence="Weekly",Tokens=15},
        new(){Id="trail",Name="Winter Trails",Count=10,Cadence="Weekly",Tokens=15}
    ];
    public static void Validate(FestivalQuest[] rows){
        var ids=new HashSet<string>();
        if(rows.Length>12)throw new InvalidDataException("Allow at most 12 festival quests.");
        foreach(var q in rows){
            if(q==null||!System.Text.RegularExpressions.Regex.IsMatch(q.Id??"",@"\A[a-z0-9_]{1,24}\z")||
               !ids.Add(q.Id!)||string.IsNullOrWhiteSpace(q.Name)||q.Name.Length>36||q.Name.Any(char.IsControl)||
               q.Cadence is not ("Daily" or "Weekly")||q.Activity==null||!Actions.ContainsKey(q.Activity)||
               q.Count is <1 or >100||q.Tokens is <1 or >100)
                throw new InvalidDataException("Use unique quest IDs, short names, a known activity, and 1–100 actions and tokens.");
        }
        foreach(var group in rows.GroupBy(q=>q.Cadence))
            if(group.Select(q=>q.Tokens).Distinct().Count()!=1 || group.Select(q=>q.Activity).Distinct().Count()!=group.Count())
                throw new InvalidDataException("Use distinct activities and the same payout for choices in each reset group.");
    }
}

public static class FestivalRules
{
    public const string Prefix="stat.festival.";
    public static string Stat(string activity)=>Prefix+activity+".v1";
    public static readonly Dictionary<string,string> Labels=new(){
        ["visit"]="Village visits (days)", ["tree"]="Tree donations",["factory"]="Factory clears",
        ["buttons"]="Buttons owned",["win"]="Snowball wins",["boss"]="Kragthorn victories",
        ["build"]="Snowman deliveries",["yeti"]="Yeti victories",["gather"]="Forest gathers",
        ["match"]="Snowball matches",["spirit"]="Distinct festival achievements",["annual"]="Annual participation"
    };
    public static List<Award> Awards(){
        var result=new List<Award>();
        void Add(string kind,string name,string text,string title,long target=1){
            result.Add(new Award{Key="achievement.frostlight."+kind+".v1",Title=name,
                Category="Frostlight",Description=text,Honor=title,Order=500+result.Count,
                Requirements=[new(){Statistic=Stat(kind),Target=target}]});
        }
        Add("visit","Welcome to Frostlight","Visit Frostlight Village.","Festival Guest");
        Add("tree","A Little Brighter","Donate a bundle to the Tree.","Lightbringer");
        Add("factory","Some Assembly Required","Clear the Frozen Toy Factory.","Toy Inspector");
        Add("buttons","A Friend for Life","Welcome Buttons as a pet.","Friend of Buttons");
        Add("win","Snowball Champion","Win 3 eligible Snowball matches.","Snowball Champion",3);
        Add("boss","Winter’s Bane","Defeat Kragthorn.","Winter’s Bane");
        Add("build","Do You Want to Build a Snowman?","Deliver guild Snowman materials.","Snow Architect");
        Add("yeti","Abominable","Help defeat the guild Yeti.","Yeti Slayer");
        Add("gather","Among the Pines","Gather from 5 Forest nodes.","Winter Forager",5);
        Add("spirit","The Spirit of Frostlight","Earn 3 different activity awards.","Spirit of Frostlight",3);
        Add("annual","Frostlight","Take part in a festival activity.","");
        return result;
    }
    public static bool Activity(string key)=>key.StartsWith("achievement.frostlight.",StringComparison.Ordinal)
        && key is not ("achievement.frostlight.spirit.v1" or "achievement.frostlight.annual.v1")
        && !key.StartsWith("achievement.frostlight.annual.",StringComparison.Ordinal);
    // Expand a template to a new permanent key. Old definitions stay in the catalogue.
    public static List<Award> Merge(IEnumerable<Award> authored,string edition){
        var rows=authored.ToList();
        foreach(var a in Awards())if(!rows.Any(x=>x.Key==a.Key))rows.Add(a);
        var result=new List<Award>();
        foreach(var a in rows){
            if(a.Requirements.Any(g=>g.Statistic==Stat("annual"))){
                if(edition=="")continue;
                var copy=System.Text.Json.JsonSerializer.Deserialize<Award>(System.Text.Json.JsonSerializer.Serialize(a))!;
                copy.Key+="."+edition;
                copy.Title+=" "+edition;
                result.Add(copy);
            }else result.Add(a);
        }
        return result.OrderBy(a=>a.Requirements.Any(g=>g.Statistic==Stat("spirit"))).ToList();
    }
    public static DateTimeOffset Start(DateTimeOffset now,bool weekly)=>
        VancouverClock.Midnight(now,weekly?-(((int)VancouverClock.Local(now).DayOfWeek+6)%7):0);
    public static long Progress(FestivalQuest quest,IEnumerable<string> receipts)=>
        Math.Min(quest.Count,receipts.LongCount(k=>k==quest.Activity));
}
