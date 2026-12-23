using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Tests;

public sealed class PublishedDungeonCatalogTests
{
    [Fact]
    public void PublishedDungeonsHaveValidQuestGatesAndWalkableEntrances()
    {
        var entries = PublishedDungeonCatalog.All;
        Assert.NotEmpty(entries);
        Assert.Equal(entries.Count, entries.Select(entry => entry.Id).Distinct().Count());
        foreach (var entry in entries)
        {
            if (!string.IsNullOrEmpty(entry.UnlockQuestId))
                Assert.True(WorldObjectiveCatalog.TryGet(entry.UnlockQuestId, out _));
            else
                Assert.Equal(!entry.Private, entry.Allows(false, false));
            var opening = new TestDungeonRun(entry.Layout);
            Assert.True(entry.Layout.CanWalk(entry.Layout.Map.Entrance, opening.Open));
        }
    }
}
