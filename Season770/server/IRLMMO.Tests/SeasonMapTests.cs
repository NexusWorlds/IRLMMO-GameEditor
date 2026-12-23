using System.IO;
using System.Text.Json;
using IRLMMO.Activities;
using IRLMMO.Api.Endpoints;
using Xunit;

namespace IRLMMO.Tests;

public sealed class SeasonMapTests
{
    [Fact]
    public void PublicPermanentAndStaffAccess()
    {
        var plan=new SeasonMapPlan([new("new_entry"),new("permanent",true)],"new_entry");
        plan.Validate(true);
        Assert.True(plan.Allows("new_entry",true,false,false));
        Assert.False(plan.Allows("new_entry",false,false,true));
        Assert.False(plan.Allows("new_entry",true,true,false));
        Assert.True(plan.Allows("new_entry",true,true,true));
        Assert.True(plan.Allows("permanent",false,true,false));
        Assert.True(plan.Allows("unrelated",false,false,false));
        Assert.NotNull(plan.CheckLayout("new_entry",false));
        Assert.Null(plan.CheckLayout("new_entry",true));
    }

    [Fact]
    public void SelectedMapsAndClosedLocationsSurviveRoundTrip()
    {
        var initial=SeasonMapPlan.Defaults("frostlight");
        var plan=initial.Replace([new("courtyard",true),new("extra")],"courtyard","extra",initial);
        var saved=JsonSerializer.Serialize(plan,JsonSerializerOptions.Web);
        var copy=JsonSerializer.Deserialize<SeasonMapPlan>(saved,JsonSerializerOptions.Web)!;
        copy.Validate(true);
        Assert.Equal("extra",copy.ProjectMap);
        Assert.Equal("courtyard",copy.Entry);
        Assert.False(copy.Allows("frostlight_forest",true,false,true));
        Assert.True(copy.Allows("courtyard",false,true,false));
        Assert.Null(copy.Conflict(new([new("courtyard",true)],"courtyard")));
        Assert.NotNull(copy.Conflict(new([new("extra")],"extra")));
        Assert.NotNull(copy.Conflict(initial));
    }

    [Fact]
    public void InvalidLocationsFailBeforePublication()
    {
        Assert.Throws<InvalidDataException>(()=>new SeasonMapPlan([new("a")],null).Validate(true));
        Assert.Throws<InvalidDataException>(()=>new SeasonMapPlan([new("a")],"b").Validate(true));
        Assert.Throws<InvalidDataException>(()=>new SeasonMapPlan([new("a"),new("A")],"a").Validate(true));
        Assert.Throws<InvalidDataException>(()=>new SeasonMapPlan([new("a")],"a","b").Validate(true));
        Assert.Throws<InvalidDataException>(()=>new SeasonMapPlan([new("a")],"a",null,["a"]).Validate(true));
        SeasonMapPlan.Defaults("custom").Validate(true);
    }
}
