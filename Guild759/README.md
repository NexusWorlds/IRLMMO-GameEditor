# Great Guild Snowman • GameServer 759

## Installation on the GameServer PC

Use the checkout at D:\IRLMMO\IRLMMO.GameServer, including Festival 758. The installer checks the 23 affected existing source files against 0daee0b and adds four files including the regression tests. CRLF and LF are equivalent. It accepts a previously applied 759. Extract the archive outside the checkout. Run in that extracted folder.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Guild.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Guild.ps1 -Apply -RebuildApi
```

The first command only verifies the package and installed source. The second backs up changed source in a sibling Guild759-Backup directory, builds the API, runs selected server tests, rebuilds the API container and polls readiness. A failed source build or test restores the backup. If compose or readiness fails, check the deployment and logs before proceeding. Deployment does not revert the database. The API creates four guild season tables on startup. No manual SQL is required. The workshop seeds the four recipes, four components and packed snow if absent.

## Enabling the courtyard

1. Use Editor 0.88.0 with Android Alpha 0.1.226 (759) and Windows 0.0.167. The actor archive is larger than the previous clients' limit. Keep the updated archive paired with these clients.
2. In Seasonal Events use Sync from server after saving local edits. Keep the current festival, village, Tree, arena, map links and UTC dates. Guild project is optional. Choose Add Great Guild Snowman. Preview requirements, check the edition and guardian, and save. The existing Boss Monsters 1 Yeti is the default. The 15 new visuals are available for authoring. No extra world encounters are enabled.
3. Use a staff test publication before general release. The festival audience covers the entire publication, including the Tree. Changing a public season to staff only hides it for ordinary players. Use a separate test environment if the public festival is running. Staff and live project keys, progress and trophies are separate. Test characters still spend inventory and earn real XP and tokens. Keep IDs and edition stable during play. Increment the edition for a new annual run.
4. Sync Recipes after the API has seeded. Test home crafting using the anvil, tailoring workbench, tanning station and alchemy station. Materials are unbound and tradeable. The client layout is Projects > Guild courtyard in the graphical UI editor.
5. Open Social > Guild Hall and approach the central courtyard star. Members below the housing unlock get a temporary yard when enabled. Guild bank and interior access still require the normal unlock. Existing furnishings are preserved. Move any pre-existing centre obstructions manually. New placement reserves the circle year round.

## Rules and staff verification

- Test two active accounts in one guild and a second guild. The first delivery locks 24 packed snow, two frames, two scarves, one hat and one heart for two accounts. The default window is 14 days, capped at 120 accounts. The solo target is 16 snow and one of each part. A player may pack two snow every two minutes at the star. Confirm each transfer. Race two deliveries for the final part. Only the accepted amount should leave inventory. Check direct trade and auction.
- A first builder earns 10 tokens per account per edition. Grant guild XP through the existing progression authority. Check successful gathering, workshop crafting, Tree donations, Snowgrounds, dungeon objects, clears, boss and delivery credits. Verify a duplicate request gives no second reward.
- Test a solo run, a mixed-level group, more than five humans, a disconnect and a wipe. Ready at the star and refresh the group before awakening within the 30-second window. Anyone ready may launch. Participants keep their learned builds and equipment. The target level is 50 and health scales by ready fighters. Check the animated Yeti, barrage, adds, breakable freeze, raid damage, healing, final frenzy and courtyard return. A wipe leaves construction complete.
- After victory allow a worker cycle for settlement. The first qualifying victory grants 25 tokens per account per edition. A later UTC day pays five once. A contributing human must be present at the finish. The guild earns one permanent trophy per edition. An officer or owner can display live trophies on any of four plinths after housing unlocks. Staff trophies stay in test storage. A low-level guild receives a leader notification by mail. The trophy belongs to the guild even if the leader changes.
- Close the event. Check withdrawal of guest access and recipes, persistence of trophies and normal hall entry. Check the existing Tree, gifts, journal and Kragthorn independently.

## Verification boundary

Source checks, editor export, mock storage and combat checks, installer preflight and simulated rollback were run away from the server. The full server build, PostgreSQL execution, live combat, housing reconnect and cross-device testing require the GameServer PC. Stage art and trophy art use the shared furniture catalogue. The site, targets, audience, raid and trophy records are reusable by edition. The workshop products, built-in winter stages, token wallet and Yeti mechanics are specific to this first festival.
