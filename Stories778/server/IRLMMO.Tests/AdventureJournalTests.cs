using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Authoring;
using Xunit;

namespace IRLMMO.Tests;

public sealed class AdventureJournalTests
{
    static readonly MapStory Page=new("letter","Frostpeak",1,"The letter","Courier","A bell rings.","A sealed letter.","area","",2,1,4,3);

    [Fact]
    public void OnlyApprovedMapConditionsRevealAPage(){
        static bool Hit(MapStory page,int x,int y,bool complete=false)=>
            page.Matches(x,y,complete,id=>id=="lever",id=>id=="gate",id=>id=="guard");
        Assert.True(Hit(Page,2,1));Assert.True(Hit(Page,5,3));
        Assert.False(Hit(Page,1,2));Assert.False(Hit(Page,6,3));Assert.False(Hit(Page,3,4));
        Assert.True(Hit(Page with{Trigger="arrival"},0,0));
        Assert.True(Hit(Page with{Trigger="open",Target="gate"},0,0));
        Assert.False(Hit(Page with{Trigger="open",Target="lever"},0,0));
        Assert.True(Hit(Page with{Trigger="activated",Target="lever"},0,0));
        Assert.True(Hit(Page with{Trigger="defeated",Target="guard"},0,0));
        Assert.False(Hit(Page with{Trigger="complete"},0,0));
        Assert.True(Hit(Page with{Trigger="complete"},0,0,true));
    }

    [Fact]
    public void ValidateStoryExport(){
        void Check(params MapStory[] stories)=>MapStory.Validate(stories,8,8,true,_=>null);
        Check(Page);
        Assert.Throws<InvalidDataException>(()=>Check(Page,Page));
        Assert.Throws<InvalidDataException>(()=>Check(Page with{X=int.MaxValue}));
        Assert.Throws<InvalidDataException>(()=>Check(Page with{Trigger="complete"}));
        Assert.Throws<InvalidDataException>(()=>Check(Page with{Trigger="open",Target="missing"}));
        Assert.Throws<InvalidDataException>(()=>Check(Page with{Passage=new string('a',1201)}));
        var tiles=Enumerable.Range(0,8).SelectMany(x=>Enumerable.Range(0,8).Select(y=>new{cell=new{x,y},layer=0}));
        var layout=JsonSerializer.SerializeToUtf8Bytes(new{formatVersion=10,dungeon=new{
            id="test_wood",explorationEnabled=true,width=8,height=8,metersPerTile=2,tiles,
            zone=new{softCap=30,hardCap=50,entry=true},entrance=new{x=2,y=2},exit=new{x=0,y=2},
            rules=Array.Empty<object>(),rewards=Array.Empty<object>(),objects=Array.Empty<object>(),stories=new[]{Page}
        }},JsonSerializerOptions.Web);
        var map=TestDungeonLayout.ReadPackage(layout,"{\"definitions\":[]}"u8.ToArray());
        Assert.Equal(Page,Assert.Single(map.Map.Stories!));
    }
}
