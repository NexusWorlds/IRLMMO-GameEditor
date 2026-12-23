# Adventure zone respawns | GameServer 773

Install after Adventure Events 772 on the GameServer PC. Extract the whole ZIP. Run from its folder during a restart window.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-AdventureRespawns.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-AdventureRespawns.ps1 -Apply -RebuildApi
```

The first command checks the expected files without writing. The second backs up replaced files, applies the changes, builds the API and portal, runs selected server tests, redeploys both services and checks API readiness. Build or test failure restores the prior source. Deployment errors require inspection on this PC. Confirm Server 773 on the staff dashboard.

## Settings

- Existing and new Adventure Zone enemies default to 300 seconds. Existing publications do not need to be uploaded again to use the default.
- In Editor 0.94.1 select the enemy in Map Editor. Set Respawn (seconds) from 1 to 86400, or 0 to keep the enemy defeated for the rest of this instance.
- Members of a linked encounter share Encounter respawn (seconds). Change it on any member or on the encounter. The solo setting is retained in the editor if a member is later unlinked. Publish the map to use edits.
- On victory, everyone in the room sees the same cooldown. The clock uses combat closure time. Returning patrols restart at their authored route. Other instances retain their own timers. Closing a room removes its timers. Quest credit and completed objectives are separate from current enemy visibility.
- Dungeons, event maps, arenas, scheduled world-event waves and other interactables retain their existing rules. No schema changes or new client builds for this patch. Use the clients from 772.

## Staff test

Set one patrol encounter to 15 seconds, one solo enemy to 0, and leave one solo enemy at 300. With two parties in the same room, defeat each group and verify that both parties see the same disappearance and return. Check another instance independently. Confirm the patrol restarts at its original position, the 0 stays down, the 300 returns after five minutes and an earlier objective stays credited. A non-victory must not start a cooldown.
