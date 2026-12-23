using IRLMMO.Activities;
using System.Text.Json;
int passed=0;
void Check(bool condition,string name){
    if(!condition)throw new Exception("Failed: "+name);
    passed++;
}
var r=new ProjectRules();
var at=r.CelebrationUtc;var start=at.AddDays(-20);var end=at.AddDays(8);var early=at.AddTicks(-1);
r.Validate(start,end);
foreach(var (people,goal) in new[]{(0,1080),(1,1080),(2,2160),(10,10800),(500,540000)})
    Check(r.Goal(people)==goal,"scale "+people);
r.FixedGoal=1000;
Check(r.Goal(22)==1000,"fixed staff test");
foreach(var (spirit,stage) in new[]{(0,0),(99,0),(100,10),(249,10),(250,25),(499,25),(500,50),(749,50),(750,75),(999,75),(1000,75),(9000,75)}){
    Check(r.Stage(spirit,1000,early)==stage,"early at "+spirit);
    Check(r.Stage(spirit,1000,at)==100,"celebration at "+spirit);
}
Check(r.Percent(2531,1000)==100,"bank the overflow");
Check(!r.Earned(0,0,1000,1000),"no idle gifts");
Check(!r.Earned(0,24,0,1000),"personal minimum");
Check(r.Earned(0,25,0,1000),"guarantee despite shortfall");
for(int i=1;i<5;i++){
    Check(!r.Earned(i,r.Personal[i]-1,1000,1000),"personal threshold "+i);
    Check(!r.Earned(i,r.Personal[i],10*ProjectRules.Stages[i+1]-1,1000),"community threshold "+i);
    Check(r.Earned(i,500,1000,1000),"late arrival "+i);
}
Check(r.Rate(early)==1&&r.Rate(at)==2,"catch up");
Check(r.Paid(6,28,early)==2&&r.Paid(6,30,early)==0&&r.Paid(6,30,at)==6,"cap");
var site=new ProjectSite{X=15,Y=7,Width=4,Height=5,Scale=120};
Check(site.Valid(34,24)&&site.Blocks(15,9)&&site.Blocks(18,11),"base");
Check(!site.Blocks(15,8)&&!site.Blocks(15,12),"canopy and Santa");
Check(site.Near(17,12)&&!site.Near(23,11),"interaction range");
site.Width=10;site.Height=10;Check(site.Valid(50,40)&&!site.Valid(20,16),"expanded map");
void Invalid(Action a){
    try{a();}catch(InvalidDataException){passed++;return;}
    throw new Exception("Invalid configuration accepted");
}
Invalid(()=>r.Validate(null,end));Invalid(()=>r.Validate(start,at));
Invalid(()=>r.Validate(at,end));
var copy=JsonSerializer.Deserialize<ProjectRules>(JsonSerializer.Serialize(r,JsonSerializerOptions.Web),JsonSerializerOptions.Web)!;
copy.Validate(start,end);
Check(copy.Offers[0].Material=="frostlight_bell_wreath"&&copy.CelebrationUtc==at,"wire round trip");
Check(TreeRecipe.All.Length==4&&TreeRecipe.All.Select(x=>x.Skill).Distinct().Count()==4,"four crafts");
Check(TreeRecipe.All.Select(x=>x.Recipe).Distinct().Count()==4,"distinct recipe ids");
Check(TreeRecipe.All.Select(x=>x.Icon).Distinct().Count()==4,"distinct icons");
foreach(var craft in TreeRecipe.All){
    var line=copy.Offers.Single(o=>o.Material==craft.Product);
    Check(TreeRecipe.Find(line.Material)==craft,"hand in the product");
    Check(craft.Recipe.StartsWith("recipe.season.")&&craft.Product!=craft.First&&craft.Product!=craft.Second,"seasonal output");
    Check(craft.A>0&&craft.B>0&&craft.First!=craft.Second,"ordinary ingredients");
    Check(line.Count==1&&line.Spirit==craft.Spirit&&line.Tokens==craft.Tokens,"single hand-in");
    Check(!craft.Product.StartsWith("item.home.")&&TreeRecipe.ItemName(line.Material)==line.Label,"not a house item");
    Check(line.Spirit*copy.Rate(at)==2*line.Spirit,"catch-up reward");
}
var legacy=new ProjectRules{Offers=[new("Fiber","wild_fiber",10,10,1),new("Copper","copper_ingot",2,15,2)]};
Check(legacy.AddWorkshop()&&legacy.Offers.Length==6,"append to prior config");
Check(!legacy.AddWorkshop()&&legacy.Offers.Last().Count==2,"retain custom costs and avoid duplicates");
legacy.Validate(start,end);
Check(TreeRecipe.Find("copper_ingot")==null,"materials never count as decorations");
Check(copy.Offers.All(o=>o.Material!="copper_ingot"&&o.Material!="linen_thread"&&o.Material!="linen_cloth"),"no shortcut with intermediate products");
foreach(string item in new[]{"frostlight.idol","frostlight.winterberry_sprig","frostlight.solstice_ember","frostlight.rimeglass_shard","frostlight","wild_fiber"}){
    copy.Offers[0].Material=item;Invalid(()=>copy.Validate(start,end));
}
Console.WriteLine($"{passed} community project assertions passed.");
