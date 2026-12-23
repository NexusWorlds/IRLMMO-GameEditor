# Frostlight Snowgrounds 744 R2

## Upgrade from 744

R2 restores the public Frostlight Village ID in the map sent to Android 744 and Desktop 0.0.154. Both clients require that ID and the server availability flag to display Snowball Fight. The API continues to withhold other map IDs. On an existing 744 installation the preview should list only DungeonPresentation.cs.

Leave the village before restarting the API. Follow the Server PC instructions below. Wait for "GameServer API is ready. Arena 744 R2 installed." Re-enter Frostlight Village to receive the updated map and open Location. Snowball Fight should be above Map when the festival and attached arena are active. An existing publication with the arena attached needs no further editor action. The setup instructions below are for new or changed arenas.

This version sends the Dungeon Editor map once at round start. It recognizes the pinned original checkout and the 742, 742 R2, 743 and 744 sources. It preserves the corrected Amount ledger query and existing Kragthorn rewards. No database migration. Use Android 744 or Windows 0.0.154 and Game Editor 0.81.1 for the new 1v1 button. Builds before Android 743 and Windows 0.0.153 cannot join an authored match.

Targets NexusWorlds/IRLMMO-Server main at 5de7f36e48a7bfa3eb47dd616f63a73f56617072 and the .NET 10 SDK. One API process owns active rounds. Do not deploy to multiple replicas without shared routing and ownership. Avoid API restarts during live rounds. Unfinished matches are in memory.

## Server PC

Extract the complete package outside the repository. In PowerShell in the extracted folder, preview first.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-Arena.ps1

Apply during a maintenance window. This builds the API, runs the simulation and relevant server tests, then rebuilds only the API container and checks readiness.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-Arena.ps1 -Apply -RebuildApi

The default checkout is D:\IRLMMO\IRLMMO.GameServer. Use -ServerRoot to override it. Source hashes ignore line endings and trailing whitespace. Preview reports nine source changes on the pinned version and one on 744. Existing wallet and boss source are checked without changing the boss payout. An unexpected source stops the install before writing. A build or test failure restores this run's changes. For rollback after deployment use the printed backup beside the checkout. Restore each existing file in Changes.json from that backup and remove only entries marked New after checking for later edits. Rebuild the API after rollback. If a deployment fails, check deploy logs and readiness before reopening play.

## 1v1 Duel

Choose 1v1 Duel alone to enter public matchmaking. With two humans in a party, both choose 1v1 Duel for a private match. An unmatched party member waits for their partner. Larger parties must choose a different mode. The server puts one human at the middle spawn on each side. The score signs display abbreviated player names. The ordinary timer and sudden death apply. Each hit scores, including on a frozen opponent. Automatic thaw takes at most four seconds. Leaving forfeits, with a 15-second grace period for a lost connection.

The ordinary capped Frostlight Token rewards apply. Both players must throw at least once and the recipient must meet the usual participation requirements. Party practice still pays no tokens.

## Enable and verify

1. In the existing content draft, use Dungeon Editor → + Snowgrounds. This creates an editable 32 × 24 map using the Frostlight 64 px atlas. Use the Arena inspector to place blue and red spawns, snowball piles, gift barricades, scoreboards and clocks. The three types of sign can be moved or repeated independently. The outer ring is closed. Signs block movement and throws. The ordinary entrance and exit serve only the local walk test. Save the content draft.
2. Open the current Frostlight draft in Seasonal Events. Preserve dates, audience, linked content and graphics. Choose Attach arena map and select your map. This takes a snapshot. Repeat after editing. Save the season and publish Frostlight through the staff flow. Leave the three map upload unchecked. Use the existing village with its Frostlight 64 px atlas. Do not send the arena to Dungeon Testing. An old .arena.json file has no artwork and cannot replace this step. Detach the arena and republish to remove just the activity. Do the first test in staff preview without interrupting public play.
3. In Frostlight Village open Location → Snowball Fight. Each human chooses a mode. For a two-device test make a party first, travel together and choose Party practice on both devices. This is unranked and pays no tokens. Regular teams need at least four humans, free-for-all three. Guild matches use two same-size parties of 2–5 from distinct guilds. Guild challenges and bot fill are not implemented.
4. Stand near a pile and tap. Movement or an enemy hit interrupts the 850 ms pickup. Simultaneous collectors cannot both receive it. Move with the joystick or WASD and tap or click to throw. Check scoreboard, control exclusion, directional arrows, blocked shots, collapsing walls and rebuilding. The third hit freezes. Confirm further hits score without extending the freeze. A stationary teammate can thaw a player in 1.5 s. Recovery gives a short shield. Throwing or collecting ends it.
5. In a rewarded match play for at least half the scheduled duration and throw or rescue in at least six different 10-second periods for a default 180-second match. Check the results and reopen the wallet. A qualifying first win pays 9 tokens, later wins 4 and later losses 2, capped at 25 per UTC day. Check repeated settlement, disconnection, the next UTC day, idle players and caps. Kragthorn has an independent 25/10 rule. No inventory items are created for ammunition.
6. Check a 15-second reconnect by selecting the same mode after losing the connection. Verify a festival shutdown stops new queues and allows connected rounds to finish. Leave the village when the event is closed. Play again while enabled. Confirm ordinary dungeon taps, combat and adventure travel after leaving.

## Local evidence

The installer keeps the original 46 simulation checks from 744. Separately, the 744 R2 offline test checked 12 menu cases using the Desktop 0.0.154 release with three Frostlight map exports. The old response reproduced the missing menu row. With R2, the menu offered Snowball Fight only in the village when enabled. The client loaded the Snowgrounds test layout using the village artwork. Production authorization, PostgreSQL balances, the .NET 10 API build, deployment, real mobile controls and cross-device latency require the separate environment. No server installation or season publication was performed here.
