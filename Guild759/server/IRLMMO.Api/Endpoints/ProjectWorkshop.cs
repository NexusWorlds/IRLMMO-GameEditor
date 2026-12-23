using IRLMMO.Activities;
using IRLMMO.Core.Entities;
using IRLMMO.Infrastructure.Crafting;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal sealed class ProjectWorkshop(IHttpContextAccessor http):ISeasonalRecipeSource
{
    public async Task<string[]> AvailableAsync(IrlmmoDbContext db,Guid userId,DateTimeOffset now,CancellationToken ct)
    {
        var project=ProjectService.Open(now);
        if((project==null && GuildSite.Open==null) || http.HttpContext?.User is not {} user ||
           !await SeasonPublication.Visible(user,db,userId,now,ct)) return [];
        return (project?.Rules.Offers??[]).Select(o=>TreeRecipe.Find(o.Material)).OfType<TreeRecipe>()
            .Concat(GuildSite.Open==null?Array.Empty<TreeRecipe>():GuildProjectRules.Recipes).Select(x=>x.Recipe).ToArray();
    }

    // Install once. Editor tuning made after the first sync survives API restarts.
    // Outputs stay valid inventory items when recipes are hidden at closing.
    internal static async Task Seed(IrlmmoDbContext db,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7542120)",ct);
        var now=DateTimeOffset.UtcNow;
        if(!await db.ItemDefinitions.AnyAsync(i=>i.Id=="frostlight_packed_snow",ct)){
            var snow=Item(GuildProjectRules.Recipes[0],now);
            snow.Id="frostlight_packed_snow";snow.Name="Packed Snow";snow.IconKey="inventory.frostlight.snow";
            snow.Description="Fresh snow from the festival courtyard. Take it to the star or trade it to another builder.";
            db.ItemDefinitions.Add(snow);
            await db.SaveChangesAsync(ct);
        }
        foreach(var x in TreeRecipe.All.Concat(GuildProjectRules.Recipes))
        {
            if(!await db.ItemDefinitions.AnyAsync(i=>i.Id==x.Product,ct)){
                db.ItemDefinitions.Add(Item(x,now));
                await db.SaveChangesAsync(ct);
            }
            if(await db.RecipeDefinitions.AnyAsync(r=>r.Id==x.Recipe,ct)) continue;
            db.RecipeDefinitions.Add(Definition(x,now));
            await db.SaveChangesAsync(ct);
            foreach(var line in Ingredients(x))db.RecipeIngredientLines.Add(line);
            db.RecipeOutputLines.Add(Output(x));
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    internal static ItemDefinitionEntity Item(TreeRecipe x,DateTimeOffset now)=>new(){
        Id=x.Product,Name=x.Name,Description=GuildProjectRules.Recipes.Contains(x)?"A tradeable part for the guild courtyard.":"A handmade decoration. Carry it to the Great Frostlight Tree in Frostlight Village and choose Donate.",
        IconKey=x.Icon,ItemType="crafting_material",Category="materials",StackLimit=99,
        BindingRule="unbound",IsTradeable=true,VendorPurchaseValue=null,VendorResaleBasisPoints=0,
        IsEnabled=true,CreatedAt=now,UpdatedAt=now
    };
    internal static RecipeDefinitionEntity Definition(TreeRecipe x,DateTimeOffset now)=>new(){
        Id=x.Recipe,Name=x.Name,Description=GuildProjectRules.Recipes.Contains(x)?"Craft a tradeable guild construction part.":"Make one "+x.Name+" for your bag. Take it to the Great Frostlight Tree to earn Spirit and tokens.",
        ProfessionId=x.Skill,RequiredToolCategory=x.Tool,ServiceDefinitionKey="home.station."+x.Station+".v1",
        RequiredProfessionLevel=1,RequiredToolTier=1,MinimumStationTier=1,RecipeTier=1,
        BaseProfessionExperience=12,LearningSourceType="quest_reward",LearningSourceKey="season.frostlight.workshop",
        IsStarter=false,IsEnabled=true,CreatedAt=now,UpdatedAt=now
    };
    internal static RecipeIngredientLineEntity[] Ingredients(TreeRecipe x)=>[
        new(){Id=Guid.NewGuid(),RecipeDefinitionId=x.Recipe,LineNumber=1,ItemDefinitionId=x.First,QuantityPerCraft=x.A},
        new(){Id=Guid.NewGuid(),RecipeDefinitionId=x.Recipe,LineNumber=2,ItemDefinitionId=x.Second,QuantityPerCraft=x.B}];
    internal static RecipeOutputLineEntity Output(TreeRecipe x)=>new(){
        Id=Guid.NewGuid(),RecipeDefinitionId=x.Recipe,LineNumber=1,ItemDefinitionId=x.Product,QuantityPerCraft=1
    };
}
