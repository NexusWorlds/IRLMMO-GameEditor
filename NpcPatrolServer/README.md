# NPC patrols and local speech 751

Install on the GameServer PC running Arena 744 or 744 R2. The package includes the R2 village projection. The preview and apply steps verify the source files before writing. Extract all the files to a separate directory, open PowerShell there and run

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-NpcPatrol.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-NpcPatrol.ps1 -Apply -RebuildApi

The default checkout is D:\IRLMMO\IRLMMO.GameServer. Add -ServerRoot with your checkout path if needed. The installer saves a backup and runs the API build, clock simulation and filtered server tests before rebuilding the API container. It restores changed sources on build or test failure. Keep the backup until you have checked the deployment. A Docker failure after the tests requires manual recovery. Wait for “GameServer API is ready. NPC patrols 751 installed.” Existing maps keep their original behaviour. No database migration or new admin permissions.

## Authoring

Use Editor 0.83.0, Android 751 and Windows 0.0.160. For a new caroler use an ordinary talkable NPC, give her a greeting and costume, then open Local speech. Put one original line per row, apply the NPC changes and save the draft. The NPC will speak on authored maps on which you place her. A stationary NPC can speak too.

In the Dungeon Editor place the NPC on open floor. Leave Object blocks movement off. Select her and open Waypoints. Her starting cell is point 1. Choose + Waypoint and click additional stops. Click Done. Reverse retraces the path. Loop closes it from the last stop to the start. The numbered points show the order. The green path follows connected walkable tiles. Avoid gates. Use Up, Down and Remove to revise the stops. Validate before exporting. A route allows 48 extra stops and 512 steps including its return, and a map allows 32 moving or speaking NPCs. Publish the changed map through its normal release workflow. Seasonal maps must be included in the event's full map publication. Schedule-only updates leave the old map installed.

Talk pauses this instance until the last listener closes the conversation. Each open dialogue renews every seven seconds. If the client disconnects, its hold expires after 20 seconds. Patrols start over on room restart. Nearby speech uses a shuffled rotation, six-tile line of sight and the local chat filter. It sends no player chat messages. This version has authored lines only.

## Tavern

NPC Editor > Merrick Copperkeg > Local speech contains the five original groups and mercenary exchanges. Save tavern lines separately from the draft. To publish changes, export Mercenaries.json, compare the hire terms against the deployed file, copy the approved file to server/IRLMMO.Core/Party/Mercenaries.json, then rebuild the API. This installer leaves that settings file unchanged. Until a custom file is deployed both clients use the built-in lines. Client-side fog takes effect independently.

## Live checks

Use two clients in one room. Talk halfway along a leg, open conversation on both, then close each in turn. Confirm she stays at the same spot until the last close and resumes without returning to point 1. Repeat in an independent instance. Check local chat filtering, the speech bubble, interaction range, the radar and the return route.
