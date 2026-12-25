using IRLMMO.Api.Endpoints;
using Xunit;

namespace IRLMMO.Tests;

public sealed class DungeonFinderServiceTests
{
    [Fact]
    public void GuideOffersOnlyItsDestinationAndChecksEveryActiveClass()
    {
        var guide=new TestDungeonLayout.FinderLink("north","Workshop","Will you help?");
        Assert.True(guide.Valid("village"));
        Assert.True(guide.Accepts("north",[1,25,50]));
        Assert.False(guide.Accepts("other",[50]));
        Assert.False(guide.Accepts(null,[50]));
        Assert.False(guide.Accepts("north",[]));
        Assert.False((guide with { MinimumLevel=10 }).Accepts("north",[50,9]));
        Assert.True((guide with { MinimumLevel=10 }).Accepts("north",[10,50]));
        Assert.False(guide.Valid("north"));
        Assert.False((guide with { MinimumLevel=0 }).Valid("village"));
        Assert.False((guide with { MinimumLevel=51 }).Valid("village"));
        Assert.False((guide with { Introduction=" " }).Valid("village"));
    }
}
