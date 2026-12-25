# Dungeon Finder services / GameServer 780

Prerequisite is Frozen Toy Factory 779 on the separate GameServer PC. Check /server-build. Back up the database and use a restart window. Extract the archive to its own folder and run the following from PowerShell there. The first command is read-only.

    .\Install-Services.ps1
    .\Install-Services.ps1 -Apply -RebuildApi

The installer verifies nine files, backs up replaced sources, builds API and Admin and runs the existing Release test filter including DungeonFinderServiceTests. Source drift stops the preflight. Build or test failure restores source. Deployment errors after a successful build require manual review. Verify /health/ready and /server-build (780). Existing Finder state JSON carries return routes. There is no database migration. A restart invalidates outstanding NPC conversations. Reopen the guide to request a fresh offer.

## Stage content in Game Editor 0.99.0

Use Map Editor, open Frostlight Village, select Santa and open Selection > Dungeon Finder service. The destination, title, introduction and minimum level belong to the placed NPC. Edit the greeting in the linked NPC record. The source must be an Event or Adventure Zone and the destination must be an instanced Dungeon. Select No service to remove the assignment. Publish the dungeon with its seasonal membership and rewards, and the village with linked NPC changes through the normal test workflow. Coordinate access stages for both maps. The server archive does not deploy maps or change calendars.

## Multiplayer checks with Android 772 and Windows 0.0.181

1. Use an active test festival and eligible test accounts. Open Santa at level 1. Verify the workshop greeting, daily Idol quest, separate Snowball marshal and single destination. Confirm the ordinary Tavern lock still applies.
2. Try the wrong dungeon, an expired offer, a locked quest, a non-leader, an unavailable season, a split party and an oversized party. A scoped offer grants no access to the catalogue. All humans must be on the source map and ready. Only the leader queues. Non-leaders can save a preferred role.
3. Walk in the village, cancel and requeue. Test human ready checks, AI fill, matching with Tavern players, late join and a disconnect. Match only after consent. Cancel before taking a map portal. Combat, entering an arena or a changed party can end the queue.
4. Leave early and finish a second run. NPC entrants should return to their source map at its normal entry point, subject to current access. A closed source falls back to regular exit. Tavern entrants keep their normal exit. Check token and first-clear pet delivery on a published staging server. Test-only runs can suppress rewards.
