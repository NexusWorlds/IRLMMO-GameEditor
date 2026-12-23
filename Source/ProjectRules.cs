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
// Output IDs are distinct from permanent furniture, ingredients and festival currency.
public sealed record TreeRecipe(string Code,string Title,string Skill,string Station,string StationName,
    string Tool,string First,int A,string Second,int B,int Spirit,int Tokens){
    public string Product=>"frostlight_"+Code;
    public string Recipe=>"recipe.season.frostlight."+Code+".v1";
    public string Name=>"Frostlight "+Title;
    public string Icon=>"inventory.frostlight."+Code;
    public Offering Bundle()=>new(Name,Product,1,Spirit,Tokens);
    public static readonly TreeRecipe[] All=[
        new("bell_wreath","Bell Wreath","blacksmithing","blacksmith_anvil","Anvil","blacksmith_hammer","copper_ingot",2,"wild_herb",2,25,3),
        new("garland","Garland","tailoring","tailoring_workbench","Tailoring","tailoring_kit","linen_thread",2,"wild_fiber",4,20,3),
        new("stockings","Stockings","leatherworking","leatherworking_tanning","Tanning","leatherworking_knife","rough_leather",2,"linen_cloth",1,30,4),
        new("lights","Lights","alchemy","alchemy","Alchemy","alchemy_kit","herbal_extract",2,"creature_essence",1,25,3)];
    public static TreeRecipe? Find(string product)=>Array.Find(All,r=>r.Product==product);
    public static string ItemName(string item)=>Find(item)?.Name??item switch{
        "rough_leather"=>"Rough Hide","herbal_extract"=>"Verdant Herbal Extract",
        _=>System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(item.Replace('_',' '))};
}
public sealed class ProjectRules
{
    public string Key {get;set;}="great_tree";
    public string Edition {get;set;}="2026";
    public string Title {get;set;}="Great Frostlight Tree";
    public DateTimeOffset CelebrationUtc {get;set;}=new(2026,12,25,7,0,0,TimeSpan.Zero);
    public FestivalStyle Festival {get;set;}=new();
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
    public static readonly string[] Allowed=["wild_herb","wild_fiber","iron_ore","copper_ingot","linen_thread","linen_cloth","copper_rivets","iron_bar","wool_cloth","silk_cloth",..TreeRecipe.All.Select(r=>r.Product)];
    public Offering[] Offers {get;set;}=[
        ..TreeRecipe.All.Select(x=>x.Bundle()),
        new("Wild Herbs","wild_herb",10,10,1),new("Wild Fiber","wild_fiber",10,10,1),
        new("Iron Ore","iron_ore",10,10,1)];
    public bool AddWorkshop(){
        var missing=TreeRecipe.All.Where(x=>!Offers.Any(o=>o.Material==x.Product)).ToArray();
        if(missing.Length==0||Offers.Length+missing.Length>10)return false;
        Offers=[..missing.Select(x=>x.Bundle()),..Offers];
        return true;
    }
    public static bool KeyOk(string? s)=>s!=null&&Regex.IsMatch(s,@"\A[a-z0-9_]{1,32}\z");
    public void Validate(DateTimeOffset? start,DateTimeOffset? end){
        (Festival??throw new InvalidDataException("Missing festival style.")).Validate();
        if(!KeyOk(Key)||!KeyOk(Edition)||string.IsNullOrWhiteSpace(Title)||Title.Length>48||
           start==null||end==null||CelebrationUtc<=start||CelebrationUtc>=end||CelebrationUtc.Offset!=TimeSpan.Zero)
            throw new InvalidDataException("Use a project ID and edition with lowercase letters, digits or underscores. Set a celebration in Vancouver time between the season start and end.");
        if(ActiveDays is <1 or >90||PerAccount is <1 or >100000||FixedGoal is <0 or >1000000000||
           DailyTokens is <0 or >500||CatchUp is <1 or >5||DailySpirit is <1 or >10000||
           new[]{Quest,Boss,Match,Win,DailyGift}.Any(v=>v is <0 or >250)||
           Personal is not {Length:5}||Gifts is not {Length:5}||Personal.Any(v=>v is <1 or >100000)||
           !Personal.SequenceEqual(Personal.Order())||Gifts.Any(v=>v is <1 or >500))
            throw new InvalidDataException("Check project rates, five ordered personal targets and five gift amounts.");
        if(Offers is not {Length:>=1 and <=10}||Offers.Any(o=>o==null||!Allowed.Contains(o.Material)||
           string.IsNullOrWhiteSpace(o.Label)||o.Label.Length>32||o.Count is <1 or >100||o.Spirit is <1 or >500||o.Tokens is <0 or >50)
           ||Offers.Select(x=>x.Material).Distinct().Count()!=Offers.Length)
            throw new InvalidDataException("Choose unique materials or festival decorations, 1–100 per bundle, 1–500 Spirit and 0–50 tokens.");
    }
    public long Goal(int accounts)=>FixedGoal>0?FixedGoal:Math.Max(1L,accounts)*PerAccount;
    public int Percent(long total,long goal)=>(int)Math.Clamp(total*100/goal,0,100);
    public int Stage(long total,long goal,DateTimeOffset now)=>now>=CelebrationUtc?100:Stages.Last(t=>t<100&&t<=Percent(total,goal));
    public int Rate(DateTimeOffset now)=>now>=CelebrationUtc?CatchUp:1;
    public bool Earned(int tier,long personal,long total,long goal)=>
        personal>=Personal[tier]&&(tier==0||Percent(total,goal)>=Stages[tier+1]);
    public int Paid(int requested,int spent,DateTimeOffset now)=>Math.Clamp(requested,0,Math.Max(0,DailyTokens*Rate(now)-spent));
}

public sealed class FestivalStyle
{
    public static readonly string[] Art=["tree","bell_wreath","garland","stockings","lights","gifts","star","pine"];
    public static readonly string[] Icons=["tree","basket","trophy","star","gifts","bell_wreath","stockings"];
    public string Heading {get;set;}="The Frostlight Festival";
    public string[] Headlines {get;set;}=["A village waits for a song","The first boughs are dressed","The bells are waking","A thousand little lights","Only the star remains","Ready for the big night","Let the celebration begin!"];
    public string[] Stories {get;set;}=[
        "Kragthorn silenced the bells. Bring a decoration, join a snowball fight or rally your friends to bring the music back to Frostlight Village.",
        "A ribbon here, a garland there. Every gift from your workshop brings a little more colour to our tree.",
        "Hear that? A bell is ringing again! Hang your handiwork beside the wreath and help the village answer it.",
        "Lanterns glow between the branches. Gather your guild and challenge Kragthorn while the village strings the last lights.",
        "The square is filling with parcels. A little more Spirit will make this a night to remember.",
        "You did it! The village is saving the star for the lighting ceremony. There is still time to earn your own surprises.",
        "The star is shining! Come dance beneath the branches. Look for a parcel with your name on it and keep earning Spirit until the farewell."];
    public string[] Pictures {get;set;}=["tree","tree","tree","tree","tree","tree","tree"];
    public string[] Navigation {get;set;}=["Festival","Donate","Standings"];
    public string[] Symbols {get;set;}=["tree","basket","trophy"];
    public string[] Dates {get;set;}=["Festival opens","Tree lighting","Celebration","Farewell"];
    public string Invitation {get;set;}="You're invited!";
    public string Players {get;set;}="Frostlight champions";
    public string Guilds {get;set;}="Guilds of Frostlight";
    public string Guide {get;set;}="How to earn Spirit";
    public string GiftTag {get;set;}="For {name}";
    public string GiftNote {get;set;}="With love from Frostlight Village";
    public string Parcel {get;set;}="gifts";
    public string Trim {get;set;}="garland";
    public string Background {get;set;}="#10243C";
    public string Gold {get;set;}="#FFD78A";
    public string Ribbon {get;set;}="#922E45";
    public string Paper {get;set;}="#FFE6B3";
    public int Snow {get;set;}=26;
    public int Sparkles {get;set;}=18;
    public int GiftScale {get;set;}=100;
    public int GiftOffset {get;set;}=0;
    public int RevealMs {get;set;}=1700;
    public int Index(int percent,bool lit)=>lit?6:percent>=100?5:percent>=75?4:percent>=50?3:percent>=25?2:percent>=10?1:0;
    public void Validate(){
        static bool Text(string? t,int n)=>!string.IsNullOrWhiteSpace(t)&&t.Length<=n&&!t.Any(char.IsControl);
        static bool Set(string[]? v,int n,int max)=>v?.Length==n&&v.All(s=>Text(s,max));
        if(!Set(Headlines,7,56)||!Set(Stories,7,300)||!Set(Pictures,7,16)||Pictures.Any(x=>!Art.Contains(x))||
           !Set(Navigation,3,16)||!Set(Symbols,3,16)||Symbols.Any(x=>!Icons.Contains(x))||!Set(Dates,4,30)||
           !Set([Heading,Invitation,Players,Guilds,Guide,GiftTag,GiftNote],7,65)||!GiftTag.Contains("{name}")||
           !Art.Contains(Trim)||!Art.Contains(Parcel)||Parcel=="tree"||Trim=="tree"||
           new[]{Background,Gold,Ribbon,Paper}.Any(v=>v==null||!Regex.IsMatch(v,@"\A#[A-Fa-f0-9]{6}\z"))||
           Snow is <0 or >60||Sparkles is <0 or >48||GiftScale is <65 or >150||GiftOffset is <-30 or >30||RevealMs is <600 or >4000)
            throw new InvalidDataException("Check the festival invitation, artwork, colors, gift name tag and effect ranges.");
    }
}
