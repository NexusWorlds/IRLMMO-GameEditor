using System.IO;
using System.Text.RegularExpressions;

namespace IRLMMO.Activities;

public sealed class ProjectSite
{
    public string Key {get;set;}="great_tree";
    public int X {get;set;}
    public int Y {get;set;}
    public int Width {get;set;}=6;
    public int Height {get;set;}=6;
    public int BaseWidth {get;set;}=4;
    public int BaseHeight {get;set;}=3;
    public int Range {get;set;}=3;
    public int Scale {get;set;}=100;
    public int Lift {get;set;}
    public int Left=>X+(Width-BaseWidth)/2;
    public int Top=>Y+Height-BaseHeight;
    public bool Blocks(int x,int y)=>x>=Left&&x<Left+BaseWidth&&y>=Top&&y<Top+BaseHeight;
    public bool Near(int x,int y)=>Math.Pow(x-Math.Clamp(x,Left,Left+BaseWidth-1),2)+
        Math.Pow(y-Math.Clamp(y,Top,Top+BaseHeight-1),2)<=Range*Range;
    public bool Valid(int w,int h)=>ProjectRules.KeyOk(Key)&&X>=0&&Y>=0&&Width is >=2 and <=16&&Height is >=2 and <=16&&
        X<=w-Width&&Y<=h-Height&&BaseWidth>=1&&BaseWidth<=Width&&BaseHeight>=1&&BaseHeight<=Height&&
        Range is >=1 and <=8&&Scale is >=50 and <=200&&Lift is >=-4 and <=4;
}

public sealed class Offering(string label,string material,int count,int spirit,int tokens)
{
    public string Label {get;set;}=label;
    public string Material {get;set;}=material;
    public int Count {get;set;}=count;
    public int Spirit {get;set;}=spirit;
    public int Tokens {get;set;}=tokens;
}
public sealed class ProjectRules
{
    public string Key {get;set;}="great_tree";
    public string Edition {get;set;}="2026";
    public string Title {get;set;}="Great Frostlight Tree";
    public DateTimeOffset CelebrationUtc {get;set;}=new(2026,12,25,8,0,0,TimeSpan.Zero);
    public int ActiveDays {get;set;}=14;
    public int PerAccount {get;set;}=1080;
    public int FixedGoal {get;set;}
    public int DailyTokens {get;set;}=30;
    public int CatchUp {get;set;}=2;
    public int Quest {get;set;}=20;
    public int Boss {get;set;}=30;
    public int Match {get;set;}=10;
    public int Win {get;set;}=3;
    public int DailySpirit {get;set;}=50;
    public int DailyGift {get;set;}=5;
    public int[] Personal {get;set;}=[25,75,150,300,500];
    public int[] Gifts {get;set;}=[5,10,15,20,30];
    public static readonly int[] Stages=[0,10,25,50,75,100];
    public static readonly string[] Allowed=["wild_herb","wild_fiber","iron_ore","copper_ingot","linen_thread","linen_cloth","copper_rivets","iron_bar","wool_cloth","silk_cloth"];
    public Offering[] Offers {get;set;}=[
        new("Winter greenery","wild_herb",10,10,1),new("Woven garland","wild_fiber",10,10,1),
        new("Bell fittings","iron_ore",10,10,1),new("Copper bells","copper_ingot",2,15,2),
        new("Festive ribbons","linen_thread",2,8,1),new("Tree skirt","linen_cloth",2,25,4)];
    public static bool KeyOk(string? s)=>s!=null&&Regex.IsMatch(s,@"\A[a-z0-9_]{1,32}\z");
    public void Validate(DateTimeOffset? start,DateTimeOffset? end){
        if(!KeyOk(Key)||!KeyOk(Edition)||string.IsNullOrWhiteSpace(Title)||Title.Length>48||
           start==null||end==null||CelebrationUtc<=start||CelebrationUtc>=end||CelebrationUtc.Offset!=TimeSpan.Zero)
            throw new InvalidDataException("Use a project ID and edition with lowercase letters, digits or underscores. Set a UTC celebration between the season start and end.");
        if(ActiveDays is <1 or >90||PerAccount is <1 or >100000||FixedGoal is <0 or >1000000000||
           DailyTokens is <0 or >500||CatchUp is <1 or >5||DailySpirit is <1 or >10000||
           new[]{Quest,Boss,Match,Win,DailyGift}.Any(v=>v is <0 or >250)||
           Personal is not {Length:5}||Gifts is not {Length:5}||Personal.Any(v=>v is <1 or >100000)||
           !Personal.SequenceEqual(Personal.Order())||Gifts.Any(v=>v is <1 or >500))
            throw new InvalidDataException("Check project rates, five ordered personal targets and five gift amounts.");
        if(Offers is not {Length:>=1 and <=10}||Offers.Any(o=>o==null||!Allowed.Contains(o.Material)||
           string.IsNullOrWhiteSpace(o.Label)||o.Label.Length>32||o.Count is <1 or >100||o.Spirit is <1 or >500||o.Tokens is <0 or >50)
           ||Offers.Select(x=>x.Material).Distinct().Count()!=Offers.Length)
            throw new InvalidDataException("Choose unique ordinary crafting materials, 1–100 per bundle, 1–500 Spirit and 0–50 tokens.");
    }
    public long Goal(int accounts)=>FixedGoal>0?FixedGoal:Math.Max(1L,accounts)*PerAccount;
    public int Percent(long total,long goal)=>(int)Math.Clamp(total*100/goal,0,100);
    public int Stage(long total,long goal,DateTimeOffset now)=>now>=CelebrationUtc?100:Stages.Last(t=>t<100&&t<=Percent(total,goal));
    public int Rate(DateTimeOffset now)=>now>=CelebrationUtc?CatchUp:1;
    public bool Earned(int tier,long personal,long total,long goal)=>
        personal>=Personal[tier]&&(tier==0||Percent(total,goal)>=Stages[tier+1]);
    public int Paid(int requested,int spent,DateTimeOffset now)=>Math.Clamp(requested,0,Math.Max(0,DailyTokens*Rate(now)-spent));
}
