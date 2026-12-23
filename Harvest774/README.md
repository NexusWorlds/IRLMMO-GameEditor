# Renewable adventure resources | GameServer 774

Install after Adventure Respawns 773 on the GameServer PC. Extract the entire ZIP and run from that folder during a restart window.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-AdventureHarvests.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-AdventureHarvests.ps1 -Apply -RebuildApi
```

The first command verifies the expected source. The second backs up replaced files, applies changes, builds the API and portal, runs selected server tests including the harvest regressions, redeploys both services and checks API readiness. Build or test failure restores the prior source. Deployment failures require inspection on the GameServer PC. Confirm Server 774 on the staff dashboard.

## Map Editor 0.94.2

- Existing and new Adventure Zone mining and herbalism nodes renew indefinitely by default. The server automatically uses existing positive respawn delays. Where a zone node had no delay or zero delay it uses 120 seconds to prevent immediate repeat gathering. Existing published maps need no re-upload for this behaviour.
- Select a resource in the inspector. Harvest limit 0 means unlimited. Set 1 to 1000 for a finite supply per run. Respawn delay is in seconds, up to 86400. A delay of 0 uses the two-minute default. Publish custom settings to apply them.
- Personal harvests keep separate timers and limits for each gatherer. Shared nodes use the party's timer and limit. Different parties retain separate resource claims. The existing random pool, profession, gathering minigame, reward and replay checks still apply. Finite dungeon and event-map nodes, chests and rescues retain their rules.
- No client build or database change is required beyond the clients used with 772.

## Staff test

In a test adventure zone, set a personal node and a shared node to a 10-second delay and limit 0. Complete at least four harvests on each. Check that the node and radar marker return when ready, the minigame still grants rewards once per successful action and a second party member can gather the personal node during the first player's cooldown. Set a third node to a limit of two and verify it stays depleted after two successes. Verify a normal dungeon node still has its original cap.
