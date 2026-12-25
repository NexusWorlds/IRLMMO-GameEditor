# IRLMMO | Story escort | GameServer 786

Install on a matching GameServer 785 checkout. If still on 784, install the 785 waypoint patch and confirm readiness first. This patch contains no database migration, reward changes or replacement map data.

1. Finish active runs and back up before restarting services. Extract this archive to a new folder outside the server source checkout. Open Windows PowerShell there. Default target is D:\IRLMMO\IRLMMO.GameServer.
2. Run the first command. Expect seven changes on 785, zero if already current. Stop if preflight reports a different source version. The second command backs up the changed files, installs, builds API and Admin, runs the regression selection including TestDungeonEscortTests, then rebuilds the API and Admin containers.

       .\Install-Escort.ps1
       .\Install-Escort.ps1 -Apply -RebuildApi

3. Wait for readiness and build 786 at /server-build. On a build/test failure the installer restores the files before deployment. For a deployment failure inspect Docker Compose and the printed backup location.
4. Use Game Editor 0.102.0. Select Frozen Toy Factory in Map Editor, open Map Info and find Storytelling. Click Add Buttons escort route once. Review the green path in Waypoints. Save & Export. Confirm the Maps and events result for Frozen Toy Factory. If manual handoff is configured, use the generated map handoff through your normal server import. Check the right release stage. No Village update, art publication or journal reset is required.
5. Use Windows 0.0.187 and Android Alpha 0.1.245 (778) on test devices. The new programs are required for routed movement. On a map without a published route, the old companion-following behavior remains. Other installations need the regular client distribution process.

## Verification

Use a fresh party through Santa. Expect one Buttons just up the pass and the party's normal companions. Stop and let the guide wait, then follow him to the snowbound letter. Split up at the levers. The story dialogue is party-wide when he reaches each speaking stop. Confirm combat pauses the escort, cards can be skipped and replayed and the server never lets him take the party through a locked gate. Test the other lever order on a new run. On the last win, check each player's reward dialogue before leaving. Walk out through the north gate for the last journal chapter. He stays beside the exit. These travel and dialogue conditions never gate the party's rewards.

No installation or live tests have been performed on the GameServer PC as part of packaging.
