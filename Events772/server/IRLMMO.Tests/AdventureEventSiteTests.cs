using System;
using System.IO;
using System.Linq;
using IRLMMO.Activities;
using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Gameplay;
using Xunit;

namespace IRLMMO.Tests;

public sealed class AdventureEventSiteTests
{
    [Fact]
    public void NewCatalogueEntryFitsWithoutMapChanges()
    {
        var site=new ZoneEventSite("site","Meadow",1,1,12,12,Frequency:"always");
        var basis=MinorWorldEventCatalog.All.First(e=>e.NaturalSchedulingEnabled);
        var future=basis with{EventDefinitionId="test.future",Key="future",DisplayName="Future"};
        var open=site.Clearing(16,16,(x,y)=>x!=5||y==4);
        var time=new DateTimeOffset(2026,12,23,0,0,0,TimeSpan.Zero);
        var a=ZoneOpportunity.Choose("map",site,open.Length,time,[future])!;
        var b=ZoneOpportunity.Choose("map",site,open.Length,time.AddSeconds(1),[future])!;
        Assert.Equal(future.EventDefinitionId,a.Definition.EventDefinitionId);
        Assert.Equal(a.Id,b.Id);
        Assert.Null(ZoneOpportunity.Choose("map",site with{Events=[basis.EventDefinitionId]},open.Length,time,[future]));
        Assert.Null(ZoneOpportunity.Choose("map",site with{Enabled=false},open.Length,time,[future]));
        foreach(var phase in future.Phases){
            var groups=a.Position(phase,open);
            Assert.Equal(phase.ResolveGroupSizes(future.EventDefinitionId,a.Seed).ToArray(),groups.Select(g=>g.Length).ToArray());
            var cells=groups.SelectMany(g=>g).ToArray();
            Assert.Equal(cells.Length,cells.Distinct().Count());
            Assert.All(cells,c=>Assert.Contains(c,open));
        }
    }
    [Fact]
    public void InvalidFootprintsAreRejected()
    {
        var site=new ZoneEventSite("a","Clearing",1,1);
        Assert.Equal(20,site.Width);
        Assert.Equal(20,site.Height);
        Assert.Throws<InvalidDataException>(()=>ZoneEventSite.Validate([site with{Width=11}],32,32,50));
        Assert.Throws<InvalidDataException>(()=>ZoneEventSite.Validate([site,site with{Id="b"}],32,32,50));
        Assert.Throws<InvalidDataException>(()=>site.Clearing(32,32,site.Contains));
    }
}
