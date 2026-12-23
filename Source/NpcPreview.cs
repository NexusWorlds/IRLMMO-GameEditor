namespace IRLMMO.GameEditor;

// One set of view templates for every speaker. Only the sample data changes.
internal sealed class NpcPreview
{
    internal static readonly string[] Views=["NPC dialogue","Vendor","Trade review","Recipe training","NPC status"];
    internal static readonly string[] Examples=["Greeting","Quest in progress","Quest reward","Bramble","Buy","Sell","Review purchase","Review sale","Recipe trainer","Loading","Retry","Guest vendor","Companions","Floor plans","Quest offer","Bramble reward","Relocation Seed","Insufficient Gold","Furniture","Merrick - Adamantium discovery","Dorran - Adamantium quest","Merrick - Adamantium story","Dorran - Quest offer","Dorran - Ring reward"];
    internal record Item(string Name,string Art,int Price,int Cap,string Note,string Details);
    private readonly Item[] stock=[
        new("Empty Potion Bottle","bottle",3,20,"Alchemy","A small glass bottle for brewing potions."),
        new("Sword Hilt","hilt",12,20,"Weapon component","A fitted grip for forging swords."),
        new("Minor Mana Potion","mana",25,5,"Consumable","Restores mana when used."),
        new("Iron Fittings","fittings",8,10,"Component","Metal fittings used in reinforced equipment."),
        new("Iron Lineholder Sword","sword",490,1,"Warrior","An iron blade with a reinforced guard."),
        new("Iron Lineholder Shield","shield",180,1,"Warrior","A shield with an iron rim.")];
    private readonly Item[] bag=[
        new("Copper Ingot","copper",4,12,"12 available","A refined bar of copper."),
        new("Coarsehide Binding","binding",7,6,"6 available","Treated leather strips."),
        new("Iron Bar","bar",10,3,"3 available","A refined iron bar.")];
    internal int Page,Quantity=1,Index,Shop=4,Gold=324,Vendor=4;
    internal string Feedback="";
    internal bool Learned;
    internal bool Selling=>Shop==5;
    internal Item[] Rows=>Shop switch{
        5=>bag,16=>[new("Relocation Seed","home",100,1,"Relocation","Plant outdoors to preview a new site for your Home and Village.")],18=>[new("Oak Table","home",32,10,"Furnishing","A simple table for your Home.")],12=>[new("Mini Bramble","bramble",120,1,"Companion","The companion enters your bag. Equip it to change your active pet.")],
        13 or 11=>[new("Garden Cottage","home",250,1,Shop==11?"Browse only":"Floor plan","Unlocks this plan for your account. Your current layout stays active.")],
        _=>stock};
    internal Item Selected=>Rows[Index];
    internal int Limit=>Shop==11?0:Selling?Selected.Cap:Math.Min(Selected.Cap,Gold/Selected.Price);
    internal int Total=>Quantity*Selected.Price;
    internal string Scene=>Views[Page switch {4 or 5 or 11 or 12 or 13 or 18=>1,6 or 7 or 16 or 17=>2,8=>3,9 or 10=>4,_=>0}];
    internal void Open(int page,int index=0){
        if(page is 4 or 11 or 12 or 13 or 18)Vendor=Shop=page;
        if(page==16)Shop=16;
        if(page==17){Vendor=Shop=4;index=4;}
        if(page==6 && (Shop==5 || Shop==11 || Shop==16))Shop=4;
        if(page is 5 or 7)Shop=5;
        Index=index;Page=page;Quantity=1;
    }
    internal void Trade(){
        Feedback=(Selling?"Sold ":"Bought ")+Selected.Name+" × "+Quantity+" for "+Total+" Gold.";
        Gold+=Selling?Total:-Total;
        if(Selling)bag[Index]=Selected with{Cap=Selected.Cap-Quantity};
    }
    internal static bool Action(string key)=>key.StartsWith("npc.") && key.Split('.')[1] is
        "exit" or "back" or "shop" or "trainer" or "quest" or "active" or "choice" or "buy" or "sell" or "row"
        or "minus" or "plus" or "five" or "max" or "confirm" or "learn" or "retry";
    internal bool Show(string key)=>!key.StartsWith("npc.") || Value(key)!=null;
    internal string? Value(string key){
        var i=RecipePreview.Index(key);
        var row=Rows.ElementAtOrDefault(i);
        var speaker=Page is 19 or 21?"Merrick Copperkeg":Page is 20 or 22 or 23?"Dorran Emberforge":Page is 3 or 15 or 16?"Bramble":Scene is "Vendor" or "Trade review"
            ? Vendor switch {12=>"Hilda Nadir",11 or 13 or 18=>"Furniture Merchant",_=>"Rowan Smith"}:"Rowan Smith";
        return key.Split('.')[1] switch{
            "name"=>speaker,"role"=>Scene switch{
                "Vendor"=>Vendor switch {11=>"Guest browsing",12=>"Companion Keeper",13 or 18=>"Housing",_=>"General goods"},
                "Trade review"=>Selling?"Confirm sale":"Confirm purchase","Recipe training"=>"Blacksmithing   ·   Level 16",
                "NPC status"=>"Conversation",_=>Page is 19 or 21?"Bartender":Page is 20 or 22 or 23?"Master Blacksmith":Page is 3 or 15?"Nature Guide":"Lighthold   ·   Merchant"},
            "portrait"=>Page==3?"bramble":"actor","speaker" when Page is 0 or 3 or 19 or 20=>"",
            "greeting"=>Page==19?"A warm seat and a cold drink. What brings you in?":Page==20?"Merrick sent you, did he? Let me see what that metal is worth.":Page==3?"Your village has taken root. What would you like to do next?":"Welcome back, Alex. I have fresh supplies and a little work if you're heading out.",
            "speech" when Page==22=>"Bring me one Adamantium Ingot and I will forge an Everbound ring for you.",
            "speech" when Page==23=>"Wear it well. Its strength will grow with yours.",
            "speech" when Page==21=>"Well, I know that metal. Seek out Dorran Emberforge at his roadside workshop.",
            "speech" when Page==14=>"There is a spare seat at the tavern. Find the bartender and ask about the wanted board.",
            "speech" when Page==1=>"The forge is running low. Bring me five iron bars and I’ll make it worth your while.",
            "speech" when Page==2=>"Just in time! With this iron I can get the forge running again.",
            "objective" when Page==1=>"Iron for the Forge    ·    Tracked","progress" when Page==1=>"3 of 5 iron bars   ·   In progress",
            "track" or "fill" when Page==1=>"",
            "rewardLabel" when Page==23=>"QUEST COMPLETE","reward" when Page==23=>"Ring of Adamantium x 1",
            "rewardLabel" when Page==15=>"FOUNDING QUEST COMPLETE","reward" when Page==15=>"Mini Bramble is waiting in your bag.",
            "rewardLabel" when Page==2=>"QUEST COMPLETE","reward" when Page==2=>"Iron for the Forge\n+120 class XP    ·    Sword Hilt × 2",
            "questsTitle" when Page==20=>"AVAILABLE QUESTS","quest" when Page==20 && i==0=>"!    The Unyielding Metal",
            "questsTitle" when Page==0=>"AVAILABLE QUESTS","quest" when Page==0 && i==0=>"!    A Seat at the Tavern",
            "activeTitle" when Page==0=>"ACTIVE QUESTS","active" when Page==0 && i<2=>i==0?"Iron for the Forge   ·   Active":"?    The Last Delivery   ·   Ready",
            "serviceTitle" when Page is 0 or 3=>"SERVICES","shop" when Page==0=>"Browse goods","trainer" when Page==0=>"Train recipes",
            "choice" when Page==19 && i<2=>i==0?"I am looking to explore some dungeons":"Show fragments to Merrick",
            "choice" when Page==22 && i<2=>i==0?"Accept quest":"Maybe later",
            "choice" when Page==14 && i<2=>i==0?"Accept quest":"Maybe later",
            "choice" when Page==0 && i==0=>"Tell me about the forge",
            "choice" when Page==3 && i<2=>i==0?"Claim Mini Bramble":"Relocation Seed",
            "back" when Page is not (0 or 3 or 9 or 10 or 14 or 15)=>Scene=="Trade review"?"Cancel":"Back to NPC",
            "balance"=>$"{Gold} Gold     ·     8 bag slots open",
            "message" when Page==9=>"Opening the shop…","message" when Page==10=>"The connection was interrupted. Try loading the conversation again.",
            "message" when Feedback!=""=>Feedback,"retry" when Page==10=>"Try again",
            "row" when row!=null && (!Selling || row.Cap>0)=>"", "icon"=>row?.Art,"item"=>row?.Name,"note"=>Selling && row!=null?row.Cap+" available":row?.Note,"price" when row!=null=>row.Price+" G",
            "productArt"=>Selected.Art,"productName"=>Selected.Name,"unit"=>Selected.Price+" Gold each",
            "description"=>Selected.Details,"terms"=>Shop==16?"12-hour cooldown after each move.":Selling?"Only eligible items in your bag can be sold.":"8 bag slots open",
            "alert" when Limit==0=>"You need more Gold for this item.",
            "amount"=>Quantity.ToString(),"limit"=>"Quantity     ·     Max "+Limit,
            "total"=>(Selling?"You receive ":"You pay ")+Total+" Gold",
            "remaining"=>$"{Gold} Gold    →    {Gold+(Selling?Total:-Total)} Gold",
            "confirm"=>Limit==0?"Need Gold":(Selling?"Sell":"Buy")+" × "+Quantity,
            "recipe" when i<3=>new[]{"Copper Plate","Iron Fittings","Steel Guard"}[i],
            "requirements" when i<3=>new[]{"Tier 1   ·   Requires level 3","Tier 2   ·   Requires level 13","Tier 3   ·   Requires level 24"}[i],
            "learn" when i<3=>i==0 || i==1 && Learned?"Learned":i==1?"Train recipe":"Requires level 24",
            "exit" or "buy" or "sell" or "minus" or "plus" or "five" or "max"=>"",_=>null
        };
    }
    internal bool Enabled(string k)=>k switch{
        "npc.minus"=>Quantity>1,"npc.plus" or "npc.five" or "npc.max"=>Quantity<Limit,
        "npc.confirm"=>Limit>0,"npc.sell"=>Shop!=11,
        _ when k.StartsWith("npc.learn.")=>Value(k)=="Train recipe",
        _ when k.StartsWith("npc.row.")=>Shop!=11,_=>true};
    internal LayerStyle Style(LayoutPart p,LayerStyle s){
        if(!Enabled(p.Binding))return s with{Opacity=.5};
        if(p.Binding==(Selling?"npc.sell":"npc.buy"))return s with{Fill="#564023",Stroke="#EBB953",Line=2};
        return s;
    }
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind){
        yield return new("","None · static");
        var single=kind switch{
            "Text"=>"name role exit greeting speech objective progress rewardLabel reward questsTitle activeTitle serviceTitle shop trainer back balance message retry buy sell productName unit description terms alert amount limit total remaining minus plus five max confirm",
            "Panel"=>"speaker track fill","Image"=>"portrait productArt",_=>""};
        foreach(var k in single.Split(' ',StringSplitOptions.RemoveEmptyEntries))
            yield return new("npc."+k,"NPC · "+k,k switch{"exit"=>"×","buy"=>"Buy","sell"=>"Sell","minus"=>"−","plus"=>"+","five"=>"+5","max"=>"Max",_=>"{value}"});
        foreach(var (keys,n) in new[]{("quest active",4),("choice recipe requirements learn",6),("row item icon note price",8)})
            foreach(var k in keys.Split(' '))if(kind==(k=="row"?"Panel":k=="icon"?"Image":"Text"))
                for(int i=0;i<n;i++)yield return new($"npc.{k}.{i}",k+" "+(i+1),"{value}");
    }
}
