# Roaming Dungeon Finder / GameServer 781

Use the separate GameServer PC with build 780 installed. Back up the database before the restart. Extract this archive to its own folder. From PowerShell there, preview first, then install if verification succeeds.

    .\Install-Roaming.ps1
    .\Install-Roaming.ps1 -Apply -RebuildApi

The installer checks the seven files, backs up sources, builds API and Admin in Release, runs the filtered regression suite including DungeonFinder, and rebuilds the API and Admin containers. It checks readiness and /server-build for 781. Build and test failures restore patched source files. A Docker or health check failure after deployment needs manual review. If a source version differs, keep the guard in place and report the file name.

The service association moves to the existing Finder state JSON, including matching 780 registrations on load. No table or client changes. Already published guides need no map update. To change one, use NPCs > Services in Game Editor 0.100.0 and Save & Export the host maps. Arena configuration remains independent.

## Multiplayer check

1. Queue with Santa for the Factory. Confirm roles. Leave the village, let it empty, visit the guild hall, a house and the Tavern. Check the original timer, dungeon and confirmations. Try linked travel to the forest while still queued in a separate run.
2. Repeat from the Tavern Wanted Board with a regular dungeon. Walk away and leave the Tavern. Test a mixed Android and Windows party split between rooms.
3. Exercise combat lasting more than 90 seconds. Verify no forced transfer in combat, resumed matching on return and one transfer per player. Check explicit cancellation, genuine disconnect, changed party, closed festival and test access.
4. A match in a shared zone records that zone for return. Players who already left use the regular Finder route. Do not force a trip back to the original NPC.
