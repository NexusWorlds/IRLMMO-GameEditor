using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using IRLMMO.Activities;
using IRLMMO.Core.Dungeons;
using Xunit;

namespace IRLMMO.Tests;

public sealed class GuildProject759Tests
{
    [Fact]
    public void SmallGuildsCanBuildAloneOrAsynchronously()
    {
        var project=new GuildProjectRules();
        project.Validate();
        var locked=project.Goals(2);
        Assert.Equal(new[] {16,1,1,1,1},project.Goals(1));
        Assert.Equal(new[] {24,2,2,1,1},locked);
        Assert.Equal(project.Goals(120),project.Goals(500));
        var parts=new[]{0,0,0,0,1};
        Assert.Equal(0,project.Stage(parts,locked));
        parts[0]=1;
        Assert.Equal(1,project.Stage(parts,locked));
        parts[0]=12;
        Assert.Equal(2,project.Stage(parts,locked));
        parts[0]=24;
        for(int i=1;i<=3;i++){
            Assert.Equal(i+1,project.Stage(parts,locked));
            parts[i]=locked[i];
        }
        Assert.Equal(6,project.Stage(parts,locked));
        Assert.Equal(5,GuildProjectRules.Materials.Distinct().Count());
    }

    [Fact]
    public void ArtworkAndEncounterKeepTheirEdition()
    {
        var p=new GuildProjectRules();
        p.StageArt[2]="item.home.furniture.frostlight_sapling";
        p.Validate();
        var copy=JsonSerializer.Deserialize<GuildProjectRules>(JsonSerializer.Serialize(p,JsonSerializerOptions.Web),JsonSerializerOptions.Web)!;
        Assert.Equal(p.StageArt,copy.StageArt);
        Assert.Equal("enemy.boss.yeti",copy.Visual);
        var award=new TestDungeonCombat.GuildAttempt(Guid.NewGuid(),"frostlight:guild_snowman:2026:live",p.Trophy,p.VictoryTokens,p.DailyTokens,p.VictoryXp,false,p.TrophyArt);
        var roster=new[]{Guid.NewGuid(),Guid.NewGuid()};
        var fight=new TestDungeonCombat.Placement(p.Enemy,p.Level,1,1,1,1,1,null,Roster:roster,IsBoss:true,GuildRaid:award);
        var restored=TestDungeonCombat.Placement.Read(true,fight.Encode())!;
        Assert.Equal(award,restored.GuildRaid);
        Assert.Equal(roster,restored.Roster);
        Assert.Null(TestDungeonCombat.Placement.Read(true,(fight with { GuildRaid=null }).Encode())!.GuildRaid);
        p.StageArt[2]="../invalid";
        Assert.Throws<InvalidDataException>(p.Validate);
    }

    [Fact]
    public void GuardInvalidReadyWindowAndRewardAmounts()
    {
        Assert.Throws<InvalidDataException>(new GuildProjectRules{ReadySeconds=0}.Validate);
        Assert.Throws<InvalidDataException>(new GuildProjectRules{VictoryTokens=-1}.Validate);
        Assert.Throws<InvalidDataException>(new GuildProjectRules{Stages=[]}.Validate);
    }
}
