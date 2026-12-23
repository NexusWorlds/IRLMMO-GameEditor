using IRLMMO.Api.Endpoints;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Row = IRLMMO.Api.Endpoints.SeasonPublication.ReleaseRow;

namespace IRLMMO.Tests;

public sealed class FrostlightPublicationTests
{
    [Fact]
    public void ReleaseQueryUsesOnlyMapMetadata()
    {
        using var db = new IrlmmoDbContext(new DbContextOptionsBuilder<IrlmmoDbContext>()
            .UseNpgsql("Host=localhost;Database=translation_only", o => o.UseNetTopologySuite()).Options);
        var sql = SeasonPublication.Releases(db).ToQueryString();
        Assert.Contains("FOR SHARE",sql);
        Assert.DoesNotContain("archive",sql);
    }

    [Fact]
    public void CheckExactSavedMapsAndStaleStages()
    {
        var file=Environment.GetEnvironmentVariable("IRLMMO_FROSTLIGHT_RELEASES");
        if(string.IsNullOrEmpty(file))return;
        var maps=new List<PublishedDungeon>();
        var rows=new List<Row>();
        foreach(var line in File.ReadLines(file)){
            var fields=line.Split('|');
            Assert.Equal(4,fields.Length);
            var map=PublishedDungeonCatalog.Parse(Convert.FromBase64String(fields[3]));
            Assert.Equal(fields[0],map.Id);
            Assert.Equal(fields[2],map.Revision);
            maps.Add(map);
            rows.Add(new Row{Id=fields[0],Stage=fields[1],Revision=fields[2]});
        }
        var refresh=new List<(PublishedDungeon Map,string Stage)>();
        string? Validate(bool staff=false){
            refresh.Clear();
            return SeasonPublication.CheckMaps(maps,rows,staff,refresh);
        }
        var error=Validate();
        Assert.True(error==null,error);
        Assert.Equal(3,refresh.Count);
        Assert.All(refresh,x=>Assert.Equal("Published",x.Stage));
        foreach(var row in rows){
            foreach(var stage in new[]{"Test","Pre-Release"}){
                row.Stage=stage;
                Assert.Contains(stage,Validate()!);
                Assert.Empty(refresh);
                Assert.Null(Validate(true));
            }
            row.Stage="Published";
            var revision=row.Revision;
            row.Revision="different";
            Assert.Contains(row.Id,Validate()!);
            Assert.Empty(refresh);
            row.Revision=revision;
        }
        foreach(var map in maps)map.Stage="Published";
        Assert.Null(Validate());
        Assert.Empty(refresh);
        rows.RemoveAt(0);
        Assert.NotNull(Validate());
    }
}
