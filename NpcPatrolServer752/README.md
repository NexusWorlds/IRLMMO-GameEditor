# Instance Say and patrols 752

Install on the GameServer PC after NPC patrols 751. Close open test runs and extract into a separate folder. Open PowerShell in the extracted folder. For a read-only preview use

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-NpcPatrol.ps1

To apply and rebuild the API use

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-NpcPatrol.ps1 -Apply -RebuildApi

The default server root is D:\IRLMMO\IRLMMO.GameServer. Add -ServerRoot with the actual location if needed. The installer checks the source versions, backs up changed originals, builds the API, runs the 25 isolated checks and the filtered server tests, then rebuilds the API container. Wait for “GameServer API is ready. NPC patrols 752 installed.” No database migration. If a build or test fails it restores changed sources. After a Docker failure retain the backup and check deployment manually. Changes.json in the backup identifies new files. Restarting the API interrupts active sessions.

## Authoring

Use Desktop 0.0.161, Android Alpha 0.1.219 (752) and Editor 0.84.0. Publish a test map before releasing new patrols. Older builds do not understand pursuit or varied walking speed.

- Local / Say uses the normal indoor safety and visibility settings. Each active adventure room, private dungeon and playing match has a separate chat history. A shared village can contain multiple finder groups. The queue stays in the village. Existing homes, guild halls, taverns and outdoor channels retain their rules. The first capability refresh can take a few seconds.
- NPC Editor > Local speech stores one remark per line and a 5 to 600 second interval. An existing record defaults to 35 seconds. An NPC starts after 2 to 5 seconds of active room time. Remarks reach players within six tiles and line of sight. Opening dialogue pauses speech and movement until the last viewer closes. A lost dialogue expires after 20 seconds.
- Dungeon Editor > select the actor > Waypoints. Add stops with + Waypoint, then Done. At 1x the actor walks one tile per second. The speed beside each stop controls the approach. Reverse reuses each speed on the way back. Loop has a separate return speed. Existing paths remain at 1x.
- For a group choose an Aggro or engage encounter and assign each hostile, non-blocking enemy through Fight together in. Place members near one another on connected floor. Pick the leader and set one route. The other members use independent steering. A solo enemy can patrol without an encounter. A defeat rule group is separate from a combat encounter.
- Each patrol member uses its own aggro radius and line of sight. Detection starts pursuit. Auto-combat starts within 1.35 tiles. Losing the target or reaching the chase timeout sends the patrol back to its route. Encounter, defeat and respawn rules stay with the existing dungeon and adventure systems.
- Save, validate and publish every affected map. Seasonal publication must include the maps. A schedule change cannot update lines, speed or enemy routes. The server patch alone enables instance Say and the new NPC speech delivery on maps that already contain their lines.

## Live checks

Test with two people in the same room and one in a different instance. Check Say, map crossings, privacy settings, dialogue, speech intervals and the radar. Stand still in a patrol's path and verify the group approaches before combat. Check a wall and an abandoned spawn, then defeat the group or retreat. Watch a sharp reversal on both clients and verify the companions do not rotate with the leader.
