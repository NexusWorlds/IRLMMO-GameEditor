using IRLMMO.Authoring;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Progression;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Progression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace IRLMMO.Tests;

public sealed class EditorAwardMailTests
{
    [Fact]
    public async Task RepeatedSnapshotDoesNotDuplicateAchievementMail()
    {
        await using var db = CreateDb();
        var userId = Guid.NewGuid();
        var characterId = Guid.NewGuid();
        var rewardId = Guid.NewGuid();
        var user = new UserEntity
        {
            Id = userId,
            DisplayName = "Tester",
            EmailHash = "hash",
            AccountStatus = "active",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        var character = new CharacterEntity
        {
            Id = characterId,
            UserId = userId,
            Name = "Hero",
            CurrentClassId = "warrior",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Status = "active"
        };
        db.DomainUsers.Add(user);
        db.Characters.Add(character);
        db.LifetimeStatisticDefinitions.Add(new LifetimeStatisticDefinitionEntity
        {
            Key = LifetimeStatisticKeys.EnemiesDefeated,
            Name = "Enemies Defeated",
            Description = "Eligible victories.",
            Category = "Combat",
            Unit = "count",
            Scope = LifetimeProgressionScope.Both,
            DisplayOrder = 10,
            IsEnabled = true
        });

        db.ItemDefinitions.Add(new ItemDefinitionEntity{Id="ore",Name="Ore",StackLimit=5,IsEnabled=true});
        db.GameplayRewardEvents.Add(new GameplayRewardEventEntity
        {
            Id = rewardId,
            CharacterId = characterId,
            SourceType = "combat_session",
            SourceId = Guid.NewGuid().ToString("D"),
            ClientActionId = Guid.NewGuid(),
            ItemDefinitionId = "loot",
            ItemQuantity = 1,
            ClassId = "warrior",
            ClassExperienceAwarded = 10,
            ResultSnapshot = "{}",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();


        var service=new LifetimeProgressionService(db,TimeProvider.System,NullLogger<LifetimeProgressionService>.Instance)
        {
            CatalogueOverride=Award.Validate([
                new(){Key="achievement.second",Description="Second",Prerequisites=["achievement.first"],Gold=10,ItemId="ore",Quantity=2},
                new(){Key="achievement.first",Description="First"},
                new(){Key="achievement.hidden",Description="Secret",Hidden=true,Requirements=[new(){Target=2}]}
            ])
        };
        var context=new AuthenticatedCharacterContext(userId,Guid.NewGuid(),user,character);
        await service.GetSnapshotAsync(context);
        var view=await service.GetSnapshotAsync(context);
        Assert.Equal(2,view.CharacterAchievements.Count(a=>a.IsCompleted));
        Assert.Equal("Hidden Achievement",view.CharacterAchievements.Single(a=>!a.IsVisible).Name);
        Assert.Equal(10L,(await db.PlayerMailMessages.SingleAsync()).GoldAmount);
        Assert.Equal(2,(await db.PlayerMailItemAttachments.SingleAsync()).Quantity);
        Assert.Equal("mail_escrow",(await db.InventoryItems.SingleAsync()).ContainerType);
    }

    private static IrlmmoDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<IrlmmoDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new IrlmmoDbContext(options);
    }
}
