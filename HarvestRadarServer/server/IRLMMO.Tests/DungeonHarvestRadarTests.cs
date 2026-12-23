using IRLMMO.Api.Endpoints;
using IRLMMO.Authoring;
using System.Text.Json;

namespace IRLMMO.Tests;

public sealed class DungeonHarvestRadarTests
{
    private static TestDungeonLayout Map(int fog=0)
    {
        var tiles=Enumerable.Range(0,56).SelectMany(x=>Enumerable.Range(0,8).Select(y=>new{cell=new{x,y},layer=0}));
        object Node(string id,int x,int y,string profession="mining",bool personal=false) =>
            new {id,kind=10,cell=new{x,y},interactable=true,prize=new DungeonPrize{
                Profession=profession,Personal=personal,Level=40,Charges=2,Respawn=600,Lines=[new(){Item="test"}]}};
        var nodes=new List<object>{Node("ore",3,2),Node("fern",2,3,"herbalism",true),
            Node("limit",52,2),Node("beyond",53,2),Node("skin",1,2,"skinning")};
        for(int x=4;x<16;x++)nodes.Add(Node("plant"+x,x,2,"herbalism"));
        var data=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=9,dungeon=new{
            width=56,height=8,metersPerTile=10,explorationEnabled=true,fogRadius=fog,tiles,
            entrance=new{x=2,y=2},exit=new{x=0,y=2},objects=nodes,rules=Array.Empty<object>(),rewards=Array.Empty<object>()
        }});
        return TestDungeonLayout.ReadPackage(data,"{\"definitions\":[]}"u8.ToArray());
    }

    [Fact]
    public void CooldownsRespectOwnershipAndCharges()
    {
        var map=Map(1);
        var party=new AuthoredDungeonProgress(map);
        var a=new TestDungeonRun(map,party){Viewer=Guid.NewGuid()};
        var b=new TestDungeonRun(map,party){Viewer=Guid.NewGuid()};
        var start=DateTimeOffset.UtcNow;
        void Tick(int ms){
            a.UpdateExploration(start.AddMilliseconds(ms),[a,b]);
            b.UpdateExploration(start.AddMilliseconds(ms),[a,b]);
        }
        Tick(0);
        Assert.Null(a.HarvestContacts());
        a.SetRadarAccess(["mining","skinning"],[]);
        b.SetRadarAccess(["herbalism","mining"],[]);
        Assert.Equal("copper_ore_vein",a.HarvestContacts()!.Single().Value.ResourceDefinitionId);
        a.SetRadarAccess(["mining","herbalism"],[]);
        Assert.Equal(2,a.HarvestContacts()!.Count);
        Assert.True(a.Claim(map.Markers["fern"]));
        Assert.True(a.Claim(map.Markers["ore"]));
        Assert.Empty(a.HarvestContacts()!);
        Assert.Equal("wild_herb_patch",b.HarvestContacts()!.Single().Value.ResourceDefinitionId);
        Tick(599999);
        Assert.Empty(a.HarvestContacts()!);
        Tick(600000);
        Assert.Equal(2,a.HarvestContacts()!.Count);
        Assert.True(b.Claim(map.Markers["ore"]));
        Tick(1200000);
        Assert.False(a.HarvestContacts()!.ContainsKey("ore"));
    }

    [Fact]
    public void RangeAndFocusMatchOverworld()
    {
        var map=Map();
        var run=new TestDungeonRun(map);
        run.UpdateExploration(DateTimeOffset.UtcNow,[run]);
        run.SetRadarAccess(["mining"],[]);
        var ore=run.HarvestContacts()!;
        Assert.True(ore["limit"].OutsideRadar);
        Assert.False(ore.ContainsKey("beyond"));
        run.SetRadarAccess(["mining","herbalism"],["copper_ore_vein"]);
        Assert.True(run.HarvestContacts()!["ore"].ObjectiveTarget);
        Assert.True(run.Claim(map.Markers["ore"]));
        var contacts=run.HarvestContacts()!;
        Assert.Equal(11,contacts.Count);
        Assert.True(contacts["limit"].ObjectiveTarget);
        Assert.False(contacts.ContainsKey("ore"));
    }
}
