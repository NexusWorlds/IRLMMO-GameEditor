namespace IRLMMO.Api.Endpoints;

// One schedule per room. The finder gate serializes refresh, combat resolution and entry.
internal sealed partial class AdventureEnemies
{
    private readonly Dictionary<string, DateTimeOffset> waiting = new(StringComparer.Ordinal);
    private DateTimeOffset nextReturn = DateTimeOffset.MaxValue;
    internal bool Waiting(string id) => waiting.ContainsKey(id);
    internal IEnumerable<string> Hidden => waiting.Keys;

    internal void Victory(TestDungeonLayout layout, Guid encounter, DateTimeOffset finished)
    {
        if (layout.RespawnDelays is not { } delays) return;
        // Only the active combat can schedule a return. Late assist responses cannot restart
        // an expired timer or hide the next generation. Event waves have no authored delay.
        foreach (var (id, tag) in active)
        {
            if (tag.Fight.EncounterId != encounter || !delays.TryGetValue(id, out int seconds)) continue;
            var due = seconds == 0 ? DateTimeOffset.MaxValue : finished.AddSeconds(seconds);
            if (waiting.TryAdd(id, due) && due < nextReturn) nextReturn = due;
        }
    }

    internal void ReturnDue(TestDungeonLayout layout, DateTimeOffset now)
    {
        if (now < nextReturn) return;
        nextReturn = DateTimeOffset.MaxValue;
        foreach (var (id, due) in waiting.ToArray())
        {
            if (due == DateTimeOffset.MaxValue || due > now)
            {
                if (due < nextReturn) nextReturn = due;
                continue;
            }
            waiting.Remove(id);
            // Forget the last chase location and resume the authored route at its start.
            var actor = layout.Map.Objects.FirstOrDefault(o => o.Id == id);
            if (actor != null) EnemyPatrol.ResetSpawn(this, actor.PatrolLeader ?? id);
        }
    }
}

internal sealed partial class TestDungeonRun
{
    // Defeated remains the party's historical objective and quest credit.
    private bool LockedWave(string id)=>layout.WaveByEnemy.TryGetValue(id,out var wave)&&
        (wave.AfterSwitch!=null&&!progress.Activated.Contains(wave.AfterSwitch)||
         wave.AfterEncounter!=null&&!Won(wave.AfterEncounter));
    internal bool EnemyGone(string id) => LockedWave(id) || (
        RoomEnemies != null && layout.RespawnDelays?.ContainsKey(id) == true
            ? RoomEnemies.Waiting(id) : Defeated.Contains(id));

    internal string[] HiddenEnemies()
    {
        if(layout.WaveByEnemy.Count!=0)return Defeated.Concat(layout.WaveByEnemy.Keys.Where(LockedWave)).Distinct().ToArray();
        if (layout.RespawnDelays is not { } delays || RoomEnemies == null) return Defeated.ToArray();
        if (Defeated.Count == 0) return RoomEnemies.Hidden.ToArray();
        return Defeated.Where(id => !delays.ContainsKey(id)).Concat(RoomEnemies.Hidden).ToArray();
    }

    internal void EnemyVictory(Guid encounter, DateTimeOffset? finished, DateTimeOffset now)
    {
        RoomEnemies?.Victory(layout, encounter, finished ?? now);
        RoomEnemies?.ReturnDue(layout, now);
    }
}
