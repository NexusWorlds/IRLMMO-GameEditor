using IRLMMO.Authoring;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Villages;
using IRLMMO.Core.Combat;
using Xunit;

namespace IRLMMO.Tests;

public sealed class Festival788Tests
{
    [Fact]
    public void BrambleSendsPlayersToSantaForTokens()
    {
        var quest = WorldObjectiveCatalog.StarterDefinitions.Single(q => q.Key == WorldObjectiveCatalog.FestivalInvitationKey);
        Assert.Equal("npc.story.bramble.v1", quest.GrantNpcDefinitionId);
        Assert.Equal("adventure.frostlight_bellrunner.santa", quest.TurnInNpcDefinitionId);
        Assert.Equal(50, WorldObjectiveCatalog.InvitationTokens);
        Assert.Equal(0L, quest.RewardClassExperience);
        Assert.False(quest.CountsInventory);
        foreach (var word in new[] { "Social", "Festival", "Santa", "50 Frostlight tokens", "Market", "Merry", "Holly Stitch", "Pipkin", "carry over" })
            Assert.Contains(word, quest.Description);
        var reminder = ClassQuestNpcDialoguePolicy.BuildGrantResult(quest, "active", 0, 1, false);
        Assert.Contains("Social", reminder.SpeakerText);
        Assert.DoesNotContain(reminder.Choices, x => x.Id.EndsWith("_turn_in"));
    }

    [Fact]
    public void PresetIsValidAndEditionIsDurable(){
        var authored=Award.Validate(FestivalRules.Awards());
        Assert.Equal(11,authored.Count);
        Assert.Equal(10,authored.Count(a=>!string.IsNullOrWhiteSpace(a.Honor)));
        var first=FestivalRules.Merge(authored,"2026");
        var next=FestivalRules.Merge(authored,"2027");
        Assert.Equal(10,first.Select(a=>a.Key).Intersect(next.Select(a=>a.Key)).Count());
        Assert.Equal(9,first.Count(a=>FestivalRules.Activity(a.Key)));
        Assert.Equal(3L,first.Single(a=>a.Key.Contains(".spirit.")).Target);
        Assert.Contains(first,a=>a.Key.EndsWith(".2026"));
        Assert.Contains(next,a=>a.Key.EndsWith(".2027"));
        Assert.DoesNotContain(authored,a=>a.Key.EndsWith(".2026"));
    }
    [Fact]
    public void VancouverBoundaryAndCatchUp(){
        var monday=new DateTimeOffset(2027,1,4,7,0,0,TimeSpan.Zero);
        Assert.Equal(monday.AddDays(-7),FestivalRules.Start(monday.AddTicks(-1),true));
        Assert.Equal(monday.AddDays(-1),FestivalRules.Start(monday.AddTicks(-1),false));
        Assert.Equal(monday,FestivalRules.Start(monday,true));
        Assert.Equal(monday.AddDays(14),FestivalRules.Start(monday.AddDays(17),true));
        var calendar=new Frostlight.Calendar(true,true,monday,monday.AddDays(1));
        Assert.True(calendar.Open(monday));
        Assert.False(calendar.Open(monday.AddDays(1)));
    }
    [Fact]
    public void RoutesHaveOnePayoutPerCadence(){
        var rows=FestivalQuest.Defaults();
        FestivalQuest.Validate(rows);
        Assert.Equal(2,rows.GroupBy(q=>q.Cadence).Count());
        var daily=rows.Single(q=>q.Id=="sprigs");
        Assert.Equal(2L,FestivalRules.Progress(daily,["gather","tree","gather"]));
        Assert.Equal(3L,FestivalRules.Progress(daily,Enumerable.Repeat("gather",10)));
        daily.Tokens++;
        Assert.Throws<InvalidDataException>(()=>FestivalQuest.Validate(rows));
    }
    [Theory]
    [InlineData("lollipop")]
    [InlineData("crystal")]
    public void HolidayCompanionsAreOutsideExistingLootAndShops(string pet){
        var gift="festival_gift_"+pet;
        Assert.Equal(pet,WorldBossLootTable.CompanionForCage(gift,"consumable","pet_cage"));
        Assert.DoesNotContain(PlayerVillagePetMerchantPolicy.TestingOffers,o=>o.CompanionDefinitionId==pet);
        var ids=new[]{gift,LayerLabPetPacks.CageId(pet),CompanionItemCatalog.ItemDefinitionId(pet)};
        foreach(var key in new[]{"cinderback",HollowMarshalCombatPolicy.BossKey,AngelCombatPolicy.Key,Frostlight.Key}){
            var p=WorldBossLootTable.ProfileFor(key);
            Assert.Empty(p.Pets.Concat(p.StandardWeapons).Concat(p.AscendantWeapons).Intersect(ids));
            Assert.False(p.BonusRewards?.Any(r=>ids.Contains(r.ItemDefinitionId))==true);
        }
    }
}
