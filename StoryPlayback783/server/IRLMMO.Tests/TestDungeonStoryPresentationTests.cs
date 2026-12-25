using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using IRLMMO.Api.Endpoints;
using Xunit;

namespace IRLMMO.Tests;

public sealed class TestDungeonStoryPresentationTests
{
    [Fact]
    public void PublicEntryCarriesNarrativeAndVisibleActorLinksOnly()
    {
        const string json = """
        {"formatVersion":7,"assets":[],"dungeon":{
          "id":"pass","name":"High Pass","width":8,"height":8,"metersPerTile":2,
          "entrance":{"x":1,"y":1},"exit":{"x":5,"y":2},"tiles":[],
          "objects":[{"id":"teddy","kind":0,"cell":{"x":2,"y":2},"encounterId":"guard","attackMultiplier":12},
                     {"id":"lever","kind":3,"cell":{"x":2,"y":3}}],
          "stories":[{"id":"first","book":"Trip","order":1,"trigger":"arrival","title":"The trail","cue":"Tracks","passage":"Snow","source":"Road","reward":200},
                     {"id":"second","book":"Trip","order":2,"trigger":"activated","target":"lever","passage":"Steam"}],
          "rules":[{"sourceId":"lever"}],"encounters":[{"id":"guard","gold":900}]}}
        """;
        var input=new DungeonPackage(json,"{\"definitions\":[]}",new Dictionary<string,byte[]>());
        var shown=DungeonPresentation.For(input)!;
        var map=JsonNode.Parse(shown.DungeonJson)!["dungeon"]!;
        Assert.Equal("pass",map["id"]!.ToString());
        Assert.Equal(2,map["stories"]!.AsArray().Count);
        Assert.Equal("Snow",map["stories"]![0]!["passage"]!.ToString());
        Assert.Equal("lever",map["stories"]![1]!["target"]!.ToString());
        Assert.Single(map["objects"]!.AsArray());
        Assert.Equal("guard",map["objects"]![0]!["encounterId"]!.ToString());
        foreach(string field in new[]{"attackMultiplier","reward","rules","encounters","gold"})
            Assert.DoesNotContain(field,shown.DungeonJson);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(shown.DungeonJson))).ToLowerInvariant(),
            DungeonPresentation.Fingerprint(input,""));
        Assert.Equal(json,input.DungeonJson);
    }
}
