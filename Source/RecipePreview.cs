namespace IRLMMO.GameEditor;

// Illustrative stock for trying filters and quantities without consuming items.
internal sealed class RecipePreview
{
    internal static readonly string[] Views=["Recipe book","Recipe details"];
    internal record Material(string Name,string Art,int Each,int Bag,int Stored);
    internal record Recipe(string Name,string Art,string Type,string Class,int Tier,int Level,int Xp,int Yield,params Material[] Inputs);
    private static readonly Material iron=new("Iron Bar","bar",2,10,8),hide=new("Coarsehide Binding","binding",2,12,6),
        copper=new("Copper Ingot","copper",3,16,10),steel=new("Steel Bar","steel",3,2,9),
        fittings=new("Iron Fittings","fittings",1,7,5),hilt=new("Sword Hilt","hilt",1,6,10);
    private static readonly Recipe[] All=[
        new("Copper Reinforcement Plate","plate","Components","Shared",1,5,14,2,copper),
        new("Copper Forsworn Sabatons","boots","Feet","Dark Knight",1,8,17,1,copper,hide),
        new("Iron Forsworn Greathelm","head","Head","Dark Knight",2,15,24,1,iron,fittings,hide),
        new("Iron Wardkeeper Breastplate","chest","Chest","Paladin",2,16,28,1,iron,hide),
        new("Copper Forsworn Axe","axe","Weapons","Dark Knight",1,8,18,1,copper,hide),
        new("Iron Lineholder Sword","sword","Weapons","Warrior",2,19,37,1,iron,fittings,hide,hilt),
        new("Steel Justicar Mace","mace","Weapons","Paladin",3,25,44,1,steel,hide),
        new("Iron Lineholder Shield","shield","Shields","Warrior",2,18,32,1,iron,hide),
        new("Iron Defensive Ring","ring","Rings","Shared",2,14,24,1,iron,fittings)
    ];
    internal readonly string[] Types=["All types",..All.Select(r=>r.Type).Distinct()];
    internal readonly string[] Classes=["All classes","Dark Knight","Paladin","Warrior","Shared"];
    internal readonly string[] Tiers=["All tiers","Copper","Iron","Steel"];
    internal readonly string[] Sources=["Character Bag","Shared Storage","Bag, then Shared Storage"];
    internal int Type,Tier,Class,Tab,Source;
    internal string Search="";
    internal Recipe Selected=All[5];
    internal int Quantity=1;
    internal Recipe[] Rows=>All.Where(r=>(Type==0 || Types[Type]==r.Type) && (Class==0 || Classes[Class]==r.Class)
        && (Tier==0 || Tier==r.Tier) && (Tab==0 || Tab==1==(Max(r)>0))
        && Search.Split(' ',StringSplitOptions.RemoveEmptyEntries).All(word=>
            $"{r.Name} {r.Type} {r.Class} {string.Join(" ",r.Inputs.Select(m=>m.Name))}".Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
    private int Have(Material m)=>Source==0?m.Bag:Source==1?m.Stored:m.Bag+m.Stored;
    private int Max(Recipe r)=>Math.Min(20,r.Inputs.Min(m=>Have(m)/m.Each));
    internal int Limit=>Max(Selected);
    internal void Choose(int n)=>Quantity=Math.Clamp(n,1,Math.Max(1,Limit));
    internal static int Index(string key)=>int.TryParse(key.Split('.').Last(),out var i)?i:-1;
    internal static bool Action(string k)=>k.StartsWith("craft.row.") || k.StartsWith("craft.tab.") ||
        k is "craft.type" or "craft.tier" or "craft.class" or "craft.source" or "craft.reset" or "craft.find"
        or "craft.minus" or "craft.plus" or "craft.five" or "craft.max" or "craft.start" or "craft.back" or "craft.exit";
    internal bool Show(string key){
        if(!key.StartsWith("craft."))return true;
        int i=Index(key);
        return key.Split('.')[1] switch{
            "group"=>i>=0 && i<Rows.Length && (i==0 || Rows[i-1].Type!=Rows[i].Type),
            "row"=>i>=0 && i<Rows.Length,"empty"=>Rows.Length==0,
            "material"=>i>=0 && i<Selected.Inputs.Length,"product"=>i==0,_=>true};
    }
    internal string? Value(string key){
        int i=Index(key);
        var r=Rows.ElementAtOrDefault(i);
        var m=Selected.Inputs.ElementAtOrDefault(i);
        return key.Split('.')[1] switch{
            "station"=>"Blacksmith’s Anvil","profession"=>"Station tier 3   •   Skill 29",
            "find"=>Search==""?"Search recipes or ingredients":Search,
            "class"=>Classes[Class]+"   ▾","type"=>Types[Type]+"   ▾","tier"=>Tiers[Tier]+"   ▾",
            "source"=>Sources[Source]+"   ▾","count"=>$"{Rows.Length} / {All.Length} recipes",
            "group"=>r?.Type.ToUpperInvariant(),"name"=>r?.Name,"icon"=>r?.Art,
            "skill"=>$"T{r?.Tier}  ·  {r?.Class}  ·  Lv {r?.Level}",
            "ready"=>r!=null && Max(r)>0?"Ready × "+Max(r):"Missing materials",
            "empty"=>"No matching recipes. Reset the filters.",
            "primary"=>Selected.Art,"title"=>Selected.Name,"info"=>$"Tier {Selected.Tier}   ·   Skill 29 / {Selected.Level}   ·   {Selected.Class}",
            "description"=>$"Create {Selected.Name} at the anvil using your blacksmith hammer.",
            "status"=>(Limit>0?"Ready to craft":"Missing materials")+"   ·   Blacksmith hammer T1",
            "materials"=>"MATERIALS    ·    "+Sources[Source],"materialName"=>m?.Name,"materialIcon"=>m?.Art,
            "materialCost" when m!=null=>$"Need {m.Each*Quantity}   ·   Have {Have(m)}"+(m.Each*Quantity>Have(m)?"   ·   Short "+(m.Each*Quantity-Have(m)):""),
            "productName"=>Selected.Name,"productIcon"=>Selected.Art,"productCost"=>$"× {Selected.Yield*Quantity}   ·   bind on equip",
            "bonus"=>$"Base profession XP   +{Selected.Xp*Quantity}\nHQ chance 12%   ·   base 10% + Guild 2%",
            "minus"=>"−","quantity"=>Quantity.ToString(),"plus"=>"+","five"=>"+5","max"=>"Max",
            "limit"=>"Quantity     •     Max "+Limit,"start"=>Limit>0?"Craft × "+Quantity:"Missing materials",
            _=>null
        };
    }
    internal LayerStyle Style(LayoutPart p,LayerStyle s){
        var k=p.Binding;
        if(k=="craft.tab."+Tab)return s with{Fill="#564023",Stroke="#EBB953",Line=2};
        if(k=="craft.minus" && Quantity==1 || (k is "craft.plus" or "craft.five" or "craft.max") && Quantity>=Limit
            || k=="craft.start" && Limit==0)return s with{Opacity=.5};
        if(k.StartsWith("craft.ready.") && Value(k)=="Missing materials" || k=="craft.status" && Limit==0
            || k.StartsWith("craft.materialCost.") && Value(k)?.Contains("Short")==true)return s with{Ink="#FFB391"};
        return s;
    }
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind){
        yield return new("","None · static");
        if(kind=="Text"){
            foreach(var key in "station profession find type tier class source count empty title info description status materials bonus minus quantity plus five max limit start".Split(' '))
                yield return new("craft."+key,"Crafting · "+key,"{value}");
            foreach(var (key,name) in new[]{("exit","✕"),("back","✕"),("reset","Reset"),("tab.0","All"),("tab.1","Craftable"),("tab.2","Unavailable")})
                yield return new("craft."+key,"Action · "+key,name);
        }
        if(kind=="Image")yield return new("craft.primary","Selected output");
        foreach(var (prefix,n) in new[]{("row",12),("material",7),("product",2)}){
            for(int i=0;i<n;i++){
                if(kind=="Panel")yield return new($"craft.{prefix}.{i}",prefix+" "+(i+1));
                if(kind=="Image")yield return new("craft."+(prefix=="row"?"icon":prefix+"Icon")+"."+i,prefix+" icon "+(i+1));
                if(kind=="Text")foreach(var field in prefix=="row"?new[]{"group","name","skill","ready"}:new[]{prefix+"Name",prefix+"Cost"})
                    yield return new($"craft.{field}.{i}",field+" "+(i+1),"{value}");
            }
        }
    }
}
