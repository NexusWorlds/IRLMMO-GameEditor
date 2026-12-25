# IRLMMO conditional waypoints | GameServer 785

Requires GameServer 784 on the separate server PC. If the server reports 782 or 783, install the previous 784 patch and verify readiness first. No database migration, economy changes, reward replay, map overrides or seasonal activation changes are included.

1. Finish active runs, make a backup and schedule a restart. Extract this archive to a separate directory outside the checkout. Open Windows PowerShell in that extracted directory. The default checkout is D:\IRLMMO\IRLMMO.GameServer.
2. Preview using the first command. Expect eight changes on stock 784, zero on matching 785. Stop if a digest differs. The second command backs up source files, applies the changes, builds API and Admin, runs filtered regression tests and rebuilds both Docker services. A build or test failure restores patched sources before deployment. For a deployment failure inspect Docker Compose and the printed backup directory before retrying.

       .\Install-Waypoints.ps1
       .\Install-Waypoints.ps1 -Apply -RebuildApi

3. Wait for readiness and the installed build 785 message. Confirm /server-build reports 785. The patch has only been exercised in a local fixture harness. The server PC is required for full integration tests and deployment.
4. Use Android Alpha 0.1.244 (777) and Desktop 0.0.186 for interpolation at stops and the new shared Progress layouts. Use Game Editor 0.101.0. Old maps retain their behavior without re-export. Only publish maps you change after installing the patch. Check the Maps and events confirmation in Save & Export.

## Authoring

Select a non-blocking NPC or hostile patrol leader in Map Editor and choose Waypoints. Add a route. Expand Wait before leaving at Start or another point. Set Wait seconds to 1 through 3600 for a timed pause. Zero disables the timer. All selected conditions must hold together. Time starts on arrival, and departure is evaluated on the next authoritative update after the conditions are satisfied. Switch, gate, enemy, encounter, player distance and tile entry are optional. An actual player entering the tile counts even before the actor arrives. A fresh crossing is required on the next visit. Unlock once for this run bypasses the whole wait on later visits, including reverse legs. A waiting enemy retains its normal detection and pursuit. In shared adventure zones the room owns the trigger history.

## Live check

Use a test route with a three-second start, a marked floor trigger, then a five-second one-time stop. With one player on each client, have one step across before the guide gets there. Verify both see the same stop and that the return trip requires a fresh step. Talk to the guide, close dialogue, and confirm synchronized movement. Repeat with a hostile patrol and approach it while waiting. It must pursue and fight on contact. Repeat in a second instance to verify isolation.
