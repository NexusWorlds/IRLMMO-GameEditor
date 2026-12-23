using System.Text.Json;
using IRLMMO.Api.Endpoints;
using IRLMMO.Core.Gameplay;
using Cell = IRLMMO.Api.Endpoints.TestDungeonLayout.Cell;

namespace IRLMMO.Tests;

public sealed class TestDungeonRevisionTests
{
    [Fact]
    public void RevisionUsesOneGatedListingAndPrivateLoot()
    {
        var d = PublishedDungeonCatalog.TestDungeon;
        Assert.Equal("Test", d.Stage);
        Assert.False(d.Allows(false,true));
        Assert.True(d.Allows(true,false));
        Assert.False(d.CanChange($"{d.Revision}|Test|Published", false, out _));
        Assert.False(d.CanChange("old|Test|Published", true, out _));
        Assert.True(d.CanChange($"{d.Revision}|Test|Pre-Release", true, out _));
        var preview=d with { Stage="Pre-Release" };
        Assert.False(preview.Allows(false,true));
        Assert.False(preview.CanChange($"{d.Revision}|Test|Published",true,out _));
        Assert.True(preview.CanChange($"{d.Revision}|Pre-Release|Published",true,out _));
        var live=d with { Stage="Published",UnlockQuestId="" };
        Assert.True(live.Allows(false,false));
        Assert.False((live with { UnlockQuestId="quest" }).Allows(true,false));
        Assert.Equal(1, PublishedDungeonCatalog.Replace([live],d).Length);
        Assert.Equal("kill_bob", d.Layout.Quest.Id);
        Assert.Equal(2, d.Layout.HarvestNodes.Length);
        Assert.NotNull(d.Package);
        var view = DungeonPresentation.For(d.Package)!;
        Assert.False(view.DungeonJson.Contains("blacksteel_fittings"));
        Assert.False(view.DungeonJson.Contains("mana_potion_ix"));
        Assert.True(view.Assets.Count > 0);
        Assert.False(DungeonPresentation.Fingerprint(d.Package, "") == d.Layout.Sha256);
        var roster = Enumerable.Range(0, 5).ToDictionary(i => Guid.NewGuid(), i => new DungeonFinderCharacter($"Player {i}", "{}"));
        var group = new DungeonFinderInstance(d, roster) { Leader = roster.Keys.First() };
        foreach (var member in roster.Keys) Assert.NotNull(group.Enter(member));
        Assert.Equal(5, group.Arrived.Values.Select(r => r.Position).Distinct().Count());
    }

    [Fact]
    public void TestDungeonRouteIncludesReturnTripSwitchBobAndQuestChest()
    {
        var layout = PublishedDungeonCatalog.TestDungeon.Layout;
        var run = new TestDungeonRun(layout) { Viewer = Guid.NewGuid() };
        var now = DateTimeOffset.UtcNow;
        void Tick(int ms = 300) => run.UpdateExploration(now = now.AddMilliseconds(ms), [run]);
        void Walk(int x, int y)
        {
            while (run.Position != new Cell(x, y))
            {
                int dx = Math.Sign(x - run.Position.X);
                int dy = dx == 0 ? Math.Sign(y - run.Position.Y) : 0;
                if (!run.Step(dx, dy, now)) throw new InvalidOperationException($"Blocked at {run.Position} moving {dx},{dy}");
                Tick();
                if (run.Position == new Cell(50, 31) && x == 59 && y == 37) break;
            }
        }
        string Id(string name) => layout.Map.Objects.Single(o => o.Name == name).Id;
        bool ChestVisible() => JsonSerializer.Serialize(run.ExplorationState()).Contains(Id("Chest"));
        Tick();
        Assert.Equal(new Cell(51, 37), run.Position);
        Walk(59, 37);
        Assert.Equal(new Cell(50, 31), run.Position);
        Assert.True(run.Use(Id("Landing")));
        Assert.Equal(new Cell(59, 37), run.Position);
        Walk(51, 35);
        run.AcceptQuest();
        Assert.False(run.TryTurnInQuest());
        Assert.False(run.Open.Contains(Id("Gate")));
        Walk(51, 33);
        Walk(55, 32);
        Tick(1200);
        Assert.True(run.Open.Contains(Id("Gate")));
        Walk(55, 27);
        Walk(52, 26);
        run.CombatPlacements = [Id("Bob")];
        run.ResolveCombat(true);
        Tick(1500);
        Assert.True(run.Open.Contains(Id("Exit Gate")));
        Walk(52, 25);
        Walk(59, 25);
        Assert.False(ChestVisible());
        Walk(54, 27);
        Walk(55, 33);
        Walk(51, 34);
        Assert.True(run.TryTurnInQuest());
        Walk(51, 33);
        Walk(55, 27);
        Walk(54, 25);
        Walk(59, 25);
        Assert.True(ChestVisible());
        Walk(54, 27);
        Walk(55, 39);
        Assert.True(run.Completed);
    }
}
