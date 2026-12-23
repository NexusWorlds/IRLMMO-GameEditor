# IRLMMO GameServer 775 | Personal adventure chests and sign-in build number

Install after Adventure Harvests 774. Extract the complete ZIP on the GameServer PC. Run these commands from the extracted folder in a restart window.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-AdventureChests.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-AdventureChests.ps1 -Apply -RebuildApi
```

The first command checks source compatibility. The second backs up replaced files, applies changes, builds API and Admin in Release, runs selected server tests and rebuilds both Docker services. Build or test failures restore prior source. Check deployment errors on the server PC. API startup creates adventure_chest_timers. The signed-out page under Staff sign in and the Staff dashboard should both show Server 775. The public build route returns the numeric build only. If the build request fails, the page displays Server version unavailable.

## Personal treasure

- Existing and new Adventure Zone chests are personal. The player who opens the chest gets a separate draw from the configured table, their gold and any eligible quest loot. Items use the existing inventory and mail delivery. No party roll is created.
- Editor 0.94.3 shows Chest respawn (seconds) in the chest inspector. The default is 1800 seconds, or 30 minutes. Positive values up to 86400 are measured separately for each character, map and chest placement. A timer already started stays on its original deadline. Moving rooms, changing parties and reconnecting do not bypass it. Setting 0 gives one opening per character per run.
- The default applies to existing published adventure maps without republishing. Publish a map to change its timer. The first opening after the upgrade starts the new personal timer. Prior shared openings do not have individual deadlines.
- Party objectives and puzzle triggers keep their shared first-opening behaviour. Standard dungeons, event maps, resource nodes and rescues retain their existing rules. No additional Android or Windows build is needed for this patch.

## Staff checks

Open the default portal view while signed out, then log in and compare both versions. Using a test adventure zone with a 60-second chest, have character A open it, then character B open it 15 seconds later. Verify only the opener receives loot, the second player can open it independently and no party roll appears. Re-enter with A before the timer expires. Check A can open it again after 60 seconds and B must wait another 15. Confirm a zero-timer chest remains open for the rest of the run and a regular dungeon chest retains its party rules.
