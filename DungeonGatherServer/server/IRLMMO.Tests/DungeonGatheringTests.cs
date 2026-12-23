using IRLMMO.Core.Crafting;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Data.Migrations;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using IRLMMO.Api.Endpoints;

namespace IRLMMO.Tests;

public sealed class DungeonGatheringTests
{
    [Fact]
    public void ChargeIdentityAndNodeSettings()
    {
        var run=Guid.NewGuid();
        var key=DungeonGathering.Spawn(run,"ore",0);
        Assert.Equal(key,DungeonGathering.Spawn(run,"ore",0));
        Assert.NotEqual(key,DungeonGathering.Spawn(run,"ore",1));
        Assert.NotEqual(key,DungeonGathering.Spawn(run,"fern",0));
        Assert.NotEqual(key,DungeonGathering.Spawn(Guid.NewGuid(),"ore",0));
        var node=new IRLMMO.Authoring.DungeonPrize{Profession="mining"};
        Assert.Null(node.Error(true));
        Assert.Null((node with {Profession="herbalism"}).Error(true));
        Assert.NotNull(node.Error(false));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    public async Task LevelAndPerformanceApplyWithoutAWorldSpawn(int level)
    {
        await using var db = CreateDatabase();
        var now = new DateTimeOffset(2026, 8, 13, 20, 0, 0, TimeSpan.Zero);
        var userId = Guid.NewGuid();
        var characterId = Guid.NewGuid();
        db.DomainUsers.Add(new UserEntity { Id = userId, DisplayName = "Tester", AccountStatus = "active", CreatedAt = now, UpdatedAt = now });
        db.ClassDefinitions.Add(new ClassDefinitionEntity { Id = "warrior", Name = "Warrior", IsStartingClass = true, IsEnabled = true });
        db.Characters.Add(new CharacterEntity { Id = characterId, UserId = userId, Name = "Rowan", CurrentClassId = "warrior", Status = "active", CreatedAt = now, UpdatedAt = now });
        db.CharacterClasses.Add(new CharacterClassEntity { Id = Guid.NewGuid(), CharacterId = characterId, ClassId = "warrior", Level = 1, Experience = 0, UnlockedAt = now, LastPlayedAt = now });
        db.ProfessionDefinitions.Add(new ProfessionDefinitionEntity
        {
            Id = ProfessionCatalog.Mining,
            Name = "Mining",
            Description = "Gather ore",
            Category = "gathering",
            UnlockObjectiveDefinitionKey = WorldObjectiveCatalog.MiningBeginningsKey,
            UnlockNpcDefinitionId = "field_miner",
            BasicToolItemDefinitionId = ProfessionCatalog.BasicPickaxeItemDefinitionId,
            ToolCategory = ProfessionCatalog.PickaxeToolCategory,
            MaximumLevel = ProgressionPolicy.MaximumLevel,
            IsEnabled = true,
            CreatedAt = now,
            UpdatedAt = now
        });
        db.CharacterProfessions.Add(new CharacterProfessionEntity
        {
            Id = Guid.NewGuid(), CharacterId = characterId, ProfessionId = ProfessionCatalog.Mining,
            Level = level, Experience = ProgressionPolicy.ProfessionTotalExperienceForLevel(level),
            UnlockObjectiveDefinitionKey = WorldObjectiveCatalog.MiningBeginningsKey,
            UnlockSourceType = "objective_claim", UnlockedAt = now, LastProgressedAt = now, RowVersion = 1
        });
        db.ProfessionLevelThresholds.AddRange(Enumerable.Range(1, ProgressionPolicy.MaximumLevel).Select(level =>
            new ProfessionLevelThresholdEntity { Level = level, TotalExperienceRequired = ProgressionPolicy.ProfessionTotalExperienceForLevel(level), Tier = ProgressionPolicy.TierForLevel(level) }));

        foreach (var (id, name, category) in new[]
        {
            ("copper_ore", "Copper Ore", "ore"),
            (GenericGatheringCatalog.IronOreItemDefinitionId, "Iron Ore", "ore"),
            (GenericGatheringCatalog.CoalItemDefinitionId, "Coal", "fuel")
        })
        {
            db.ItemDefinitions.Add(new ItemDefinitionEntity
            {
                Id = id, Name = name, ItemType = "crafting_material", Category = category,
                IconKey = $"inventory.material.{id}", Rarity = "common", StackLimit = 99,
                BindingRule = "unbound", IsTradeable = true, IsEnabled = true, CreatedAt = now, UpdatedAt = now
            });
        }
        db.ItemDefinitions.Add(new ItemDefinitionEntity
        {
            Id = ProfessionCatalog.BasicPickaxeItemDefinitionId, Name = "Basic Pickaxe", ItemType = "profession_tool", Category = "profession_tool",
            IconKey = "inventory.tool.pickaxe.basic", ProfessionToolCategory = ProfessionCatalog.PickaxeToolCategory,
            ProfessionToolTier = 1, Rarity = "common", StackLimit = 1, BindingRule = "character_bound",
            IsTradeable = false, IsEnabled = true, CreatedAt = now, UpdatedAt = now
        });
        db.InventoryItems.Add(new InventoryItemEntity
        {
            Id = Guid.NewGuid(), CharacterId = characterId, ItemDefinitionId = ProfessionCatalog.BasicPickaxeItemDefinitionId,
            Quantity = 1, ContainerType = "inventory", ContainerSlot = 0, BindingStatus = "character_bound",
            StackKey = ProfessionCatalog.BasicPickaxeItemDefinitionId, CreatedAt = now, UpdatedAt = now
        });
        db.ResourceDefinitions.Add(new ResourceDefinitionEntity
        {
            Id = GenericGatheringCatalog.OreDepositResourceDefinitionId, Name = "Ore Deposit", Description = "Generic ore",
            MarkerAssetKey = "resource.copper_ore_vein.v1", InteractionRadiusMeters = 25, CooldownSeconds = 600,
            RewardItemDefinitionId = "copper_ore", RewardQuantity = 1, ProfessionId = ProfessionCatalog.Mining,
            RequiredProfessionLevel = 1, RequiredToolCategory = ProfessionCatalog.PickaxeToolCategory, RequiredToolTier = 1,
            NodeTier = 1, ProfessionExperienceReward = 20,
            YieldProfileJson = """[{"itemDefinitionId":"copper_ore","minimumQuantity":1,"maximumQuantity":1,"chanceBasisPoints":10000,"minimumProfessionLevel":1},{"itemDefinitionId":"iron_ore","minimumQuantity":1,"maximumQuantity":1,"chanceBasisPoints":10000,"minimumProfessionLevel":11},{"itemDefinitionId":"coal","minimumQuantity":1,"maximumQuantity":1,"chanceBasisPoints":10000,"minimumProfessionLevel":11}]""",
            IsEnabled = true, CreatedAt = now, UpdatedAt = now
        });
        await db.SaveChangesAsync();

        var capacity = new InventoryCapacityAuthority(db);
        var service = new ResourceRewardService(
            db,
            new ObjectiveProgressService(db),
            new InventoryItemMutationAuthority(db, capacity),
            new FixedTimeProvider(now),
            NullLogger<ResourceRewardService>.Instance);
        var spawn = DungeonGathering.Spawn(Guid.NewGuid(),"mine",0);
        int claims=0;
        Task Save() {claims++;return Task.CompletedTask;}
        var request=new ResourceRewardGrantRequest(characterId,spawn,Guid.NewGuid(),now);
        Assert.False((await service.GrantDungeonAsync(request,GenericGatheringCatalog.OreDepositResourceDefinitionId,1,12,Save,default)).Success);
        var strike=new ProfessionInteractionStroke("raise_then_strike",[new(.5,.64,0),new(.5,.24,180),new(.5,.74,380)]);
        var score=MiningInteractionScoringPolicy.Score(new([strike,strike,strike]));
        request=request with {InteractionScore=score};
        Assert.False((await service.GrantDungeonAsync(request,GenericGatheringCatalog.OreDepositResourceDefinitionId,21,12,Save,default)).Success);
        Assert.Equal(0,claims);
        async Task<ResourceRewardGrantOutcome> Collect()=>await service.GrantDungeonAsync(request,GenericGatheringCatalog.OreDepositResourceDefinitionId,1,12,Save,default);
        var result=await Collect();
        Assert.True(result.Success,result.Message);
        var reward=result.Reward!;
        Assert.Equal(now.AddSeconds(12),reward.AvailableAt);
        Assert.Equal(0L,reward.ClassExperienceAwarded);
        Assert.Equal(score.Score,reward.InteractionScore!.Score);
        Assert.True(reward.ProfessionProgression!.BonusExperienceAwarded>0);
        var lines=reward.YieldItems!.ToDictionary(item=>item.ItemDefinitionId,item=>item.QuantityAwarded);
        Assert.InRange(lines["copper_ore"],1,2);
        Assert.Equal(level>=11,lines.ContainsKey("iron_ore"));
        Assert.Equal(level>=11,lines.ContainsKey("coal"));
        var replay=await Collect();
        Assert.True(replay.IsReplay);
        Assert.Equal(reward.RewardEventId,replay.Reward!.RewardEventId);
        Assert.Equal(1,claims);
        Assert.Single(db.GameplayRewardEvents);
        Assert.Empty(db.CharacterResourceStates);
        Assert.Empty(db.ResourceSpawns);
    }

    private static IrlmmoDbContext CreateDatabase() => new(
        new DbContextOptionsBuilder<IrlmmoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
