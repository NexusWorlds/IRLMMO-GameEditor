# Frostlight 737 for the GameServer PC

Install with Install-Frostlight.ps1 -Apply, then run Verify-Frostlight.ps1 on the GameServer PC. Rebuild the API only if verification passes. This package includes the 736 fixes and updates four API files from a 736 installation. Keep the existing season and database. Use Android Alpha 0.1.204 (737), Desktop 0.0.146 and Editor 0.78.4.

After deployment open Frostlight Festival.draft.json from the editor's main toolbar. Under Publish Frostlight, keep the event enabled for staff only and send all three maps to Test. Keep them together at the same stage. The Maps folder contains the same exports for individual upload. No separate season file upload is needed. Start a fresh visit after updating.

Check the north village road to Forest and the new east road to Market. Return via Forest south and Market west. The first landing is one cell inland, with up to four companions on adjacent cells. All nine hostiles allow Engage. Adventure zones allow a clear path from two tiles away, with the original automatic aggro range unchanged. Check depleted nodes disappear for the gathering player until available. The original three uses per visit and 120 second cooldown remain.

Merry uses the NPC merchant catalogue and trade review with one furnishing per order. Confirm insufficient funds, purchase, updated balance and mail overflow. Sale to Merry is disabled. The original transaction, duplicate order check, wallet version and inventory delivery stay on the server. Older clients can still use the previous dialogue choices.

## Previous 736 update

Keep the existing three maps and season publication. Install over 735 with Install-Frostlight.ps1 -Apply, run Verify-Frostlight.ps1, then rebuild the API only after verification passes. Use Android Alpha 0.1.203 (736), Desktop 0.0.145 and the existing Editor 0.78.3. No new migration or asset upload is needed for the update from 735.

A solo character can return to its own active Frostlight visit through Social after a reconnect. The server rechecks event visibility, staff login, party, release and map permissions. A different character, stage or revision cannot inherit the visit. Staff on an active schedule receive a short explanation for denied requests. The shortcut stays hidden when unavailable.

Test village to Forest and back, then Market and back. Tap the named sign within two tiles or choose Travel under Location. Presents are optional. Walk past the Forest sign onto the north edge before and after collecting the presents. The exit should offer directions and keep the player inside the adventure. Location still offers Leave Dungeon. Confirm Santa's accepted daily shows on both linked maps, updates after gathering and disappears on hand-in. The daily integration check now covers the four reciprocal routes, landing checks, the village exit and the linked tracker. Test a normal dungeon exit separately.

## Previous 735 visitor update

735 refreshes each dungeon participant's equipped appearance and active pets from the existing character presence profile. It changes only AdventureTravel.cs and TestDungeonEndpoints.cs on a 733 R2 installation. No changes to maps, release stages, the database migration or the season switch are needed for this update. Use Android 735 and Desktop 0.0.144 with Editor 0.78.3. Rebuild and deploy the API after verification. Check two different parties in the same village, then a premade crossing to the forest. Compare equipped gear, swaps, both pets and pet removal from both players' views.

## Previous 733 R2 migration fix

R2 fixes the startup failure 23514 on ck_item_definition_vendor_purchase_value. The three materials, idol and Pip have NULL purchase prices. On an existing 733 install only FrostlightMigration.cs changes. The runner rolls back a failed migration, so its ID stays the same. After installing and verifying, rebuild and recreate the API service from the deploy directory with docker compose up -d --build --no-deps irlmmo-api. Check for migration success and Application started in the API logs. Preserve the data volumes and migration history. No additional map uploads or client updates are needed for this fix.

The original 733 adds Social > Festival. On a 732 R2 checkout the installer changes only DungeonFinderEndpoints.cs. On 732 it also includes the R2 test fix for WorldBossLobbyTests.cs. Existing 732 maps and season data are unchanged. Preserve published settings and the current map releases. Deploy the updated API after verification.

The Social menu checks GET /api/game/dungeon-finder/festival on open. Solo players and eligible party leaders see Festival when the village is open and unlocked for the group. Choosing it sends the festival action to POST /api/game/dungeon-finder. The server checks access again and selects frostlight_bellrunner. The existing ready prompt, party limits, player availability, and adventure instance rules apply. Other finder requests still need the Wanted Board.

On staging, test a solo character away from the Tavern and a party with one member who declines. Confirm only the leader can initiate party travel. Check a locked party member hides the shortcut. Close the season while the menu is open and verify a click is refused. Check a normal queue from the same location still requires the board.

This is a source update for the separate IRLMMO.GameServer checkout. Use Editor 0.78.1, Android Alpha 0.1.200 (733) and Windows 0.0.143. Keep the festival closed until the server and player builds have been tested. The update includes the linked map and daily changes from 729 and 731 with the newer GitHub party and travel checks. Do not apply those older installers afterwards.

## Stage and verify

Extract the entire ZIP outside the server checkout. Start PowerShell in the extracted directory. The scripts default to D:\IRLMMO\IRLMMO.GameServer. Pass -ServerRoot with the checkout root if necessary.

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
.\Install-Frostlight.ps1
.\Install-Frostlight.ps1 -Apply
.\Verify-Frostlight.ps1
```

The first command checks the source without changing it. Application creates a sibling backup with Changes.json, preserves unrelated files, and checks each copied file. A conflicting revision stops preflight. Merge the specific file against its counterpart under Files and review any local changes. Keep the original backup. The final script runs the API build, an isolated test using the village package and exported season, and focused regression tests. It requires the server SDK and test dependencies.

Back up PostgreSQL and try a staging database first. The normal server startup migration registers the three reagents and idol if absent, Kragthorn, seven abilities, ten class rings, Pip, and token accounting. Check for ten frostlight_*_ring rows, the two currency constraints and 17 enabled item.home.furniture.frostlight_* records from Housing 727. Merry hides unavailable stock. Use the existing deployment process on the server PC. No script deploys services, starts a migration against a live database, releases maps or opens the event. Restore the backed-up files and remove only the newly added files listed as new in Changes.json to reverse the source change before deployment. After migration retain the currency tables and receipts. Never delete balances as part of a seasonal reset.

## One switch for the festival

1. Use your existing dungeon upload and release workflow for the three archives in Maps. Use the matching Frostlight-732 draft if editing in Game Editor. Refresh the editor snapshot before publishing other world edits. The migration creates the four items so do not send duplicate item creates. Keep village, forest and market on matching release stages.
2. In Seasonal Events open frostlight.season.json or use the Frostlight Festival preset. Save draft keeps a local copy. Export season creates an offline archive. Publish Frostlight sends the current definition to the existing staff portal using a Manage dungeon releases code and verifies the returned revision. The editor keeps the credential in memory only.
3. Set Enable event and Staff only for a private preview. Enter the village through Social > Festival with a verified tester, follow the forest trail, turn in three reagents to Santa and check the merchant. Check a regular account cannot see the zone, seasonal HUD or snow. Public world boss summoning remains locked in staff preview. Use an isolated staging server with public mode for the full raid test.
4. Release all three maps before public activation. Clear Staff only and publish. Optional UTC start is inclusive and end exclusive. Blank dates leave the switch in control. Clear Enable event and publish again to close the festival. No rebuild is required. Update dates and republish for next year. The same character wallet and owned items remain. The preset covers the fixed Frostlight activity set. Additional arbitrary links do not implement new mechanics.
5. All calendar changes are durable in authored_season_current and loaded at API startup. The current API process changes immediately. This version assumes one active API instance. Restart other replicas if applicable. Existing encounters and accepted loot can finish. Players in closed zones may leave. HUD and art follow client refresh and lease timing. Active season art is downloadable by content hash. The server enforces gameplay access independently.

## Staging acceptance

Confirm staff preview, public opening, disable, restart and reopen, including a zero balance, returning nonzero balance and ordinary gold. Verify outdoor snow on Android and Windows, indoor exclusion, expiration and reopening. Check party transfer, reconnect and closure inside each zone, no new access while closed, no further Santa turn-ins, purchases or summons, and no idol loss on rejected requests.

Summon on valid open ground with a Frostlight Idol. Use normal world boss staging. Check 10 and 25 credited humans separately, including assistants, retreat and defeat. Verify goat waves, escape, interrupts, the 5 percent health stop and 0 to 3 bells destroyed. Credited characters get gold and 25 tokens for the first UTC victory, then 10 per later fight. Repeat the same fight receipt and confirm no extra credit. Verify one party roll below 25 humans and two above the threshold, class-specific rings or a tradeable Pip cage, and a 5 percent personal antlers chance with enabled stock. Check a full bag sends purchases by mail. Retry the same confirmation and verify only one debit. Check service logs and database receipts before going live.
