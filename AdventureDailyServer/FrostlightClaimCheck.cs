using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace IRLMMO.Tests;

// Run in its own test host via Test-Daily.ps1. The objective catalogue is process-wide.
public sealed partial class ObjectiveClaimServiceTests
{
    [Fact]
    public async Task FrostlightVillageDailyUsesInventoryAndResets()
    {
        var village=PublishedDungeonCatalog.Parse(File.ReadAllBytes(
            Environment.GetEnvironmentVariable("IRLMMO_DAILY_FIXTURE")!));
        village.Stage="Test";
        PublishedDungeonCatalog.Activate([village]);
        try
        {
            var layout=village.Layout;
            var q=layout.HandIn!;
            Assert.True(WorldObjectiveInventoryRequirementPolicy.UsesLiveInventoryProgress(q));
            Assert.Equal(3,WorldObjectiveInventoryRequirementPolicy.ResolveRequiredProgress(q));
            var reward=Assert.Single(WorldObjectiveItemRewardPolicy.Resolve(q));
            Assert.Equal("frostlight.idol",reward.ItemDefinitionId);
            Assert.Equal(1,reward.Quantity);
            var now=new DateTimeOffset(2026,12,21,23,57,0,TimeSpan.Zero);
            await using var db=new IrlmmoDbContext(new DbContextOptionsBuilder<IrlmmoDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
            var id=await SeedAsync(db,now);
            var items=WorldObjectiveInventoryRequirementPolicy.Resolve(q);
            foreach (var key in items.Select(i=>i.ItemDefinitionId).Append(reward.ItemDefinitionId))
                db.ItemDefinitions.Add(new ItemDefinitionEntity {Id=key,Name=key,Category="materials",
                    ItemType="crafting_material",IsTradeable=false,StackLimit=50,CreatedAt=now,UpdatedAt=now});
            void Give(string key,int quantity)=>db.InventoryItems.Add(new InventoryItemEntity{
                Id=Guid.NewGuid(),CharacterId=id,ItemDefinitionId=key,Quantity=quantity,ContainerType="inventory",
                BindingStatus="unbound",StackKey=key+":test",InstanceStats="{}",CreatedAt=now,UpdatedAt=now,RowVersion=1});
            Give(items[0].ItemDefinitionId,2);
            Give(items[1].ItemDefinitionId,1);
            await db.SaveChangesAsync();
            var progress=new ObjectiveProgressService(db);
            var claim=new ObjectiveClaimService(db,progress,new FixedTimeProvider(now.AddMinutes(1)),
                NullLogger<ObjectiveClaimService>.Instance);
            await using var services=new ServiceCollection().AddSingleton(progress).AddSingleton(claim).BuildServiceProvider();
            var run=new TestDungeonRun(layout);
            Task<string?> Act(string action)=>run.VisitGiver(services,id,action,now,default);
            Assert.Null(await Act("acceptQuest"));
            Assert.Equal(2,run.DailyView!.Count);
            Assert.NotNull(await Act("turnInQuest"));
            Give(items[2].ItemDefinitionId,1);
            await db.SaveChangesAsync();
            run=new TestDungeonRun(layout);
            Assert.Null(await Act("talk"));
            Assert.Equal(3,run.DailyView!.Count);
            Assert.Null(await Act("turnInQuest"));
            Assert.True(run.DailyView!.Claimed);
            Assert.Null(await Act("turnInQuest"));
            int Count(string key)=>db.InventoryItems.AsNoTracking().Where(i=>i.CharacterId==id&&
                i.ContainerType=="inventory"&&i.ItemDefinitionId==key).AsEnumerable().Sum(i=>(int)i.Quantity);
            Assert.Equal(1,Count(reward.ItemDefinitionId));
            Assert.Equal(1,Count(items[0].ItemDefinitionId));
            Assert.Equal(0,Count(items[1].ItemDefinitionId));
            Assert.Equal(0,Count(items[2].ItemDefinitionId));
            now=now.AddMinutes(3);
            Assert.Null(await Act("view"));
            Assert.False(run.DailyView!.Accepted);
            Assert.Null(await Act("acceptQuest"));
            Assert.Equal(1,run.DailyView!.Count);
        }
        finally { WorldObjectiveCatalog.RegisterDungeonQuests([]); }
    }
}
