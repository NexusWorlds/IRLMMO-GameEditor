# Great Frostlight Tree • GameServer 753

This patch follows Instance Patrols 752. The clients are Android Alpha 0.1.220 (753) and Desktop 0.0.162. Use Game Editor 0.85.0. No zone or event is published by the installer. It does not include a replacement draft.

## Server PC

Extract outside the server checkout. The default checkout is D:\IRLMMO\IRLMMO.GameServer. From the extracted folder, preview first.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Tree.ps1

If the preview reports unexpected source, preserve that checkout and check its patch history before installing. The installer expects 752 plus the unchanged lifetime progress endpoint. It checks all ten target files before writing. Already installed versions are skipped. Install and rebuild on the GameServer PC with the normal .NET 10 SDK and Docker environment.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Tree.ps1 -Apply -RebuildApi

Expect the API build, 62 rules checks, filtered server tests and finally “GameServer API is ready. Great Frostlight Tree 753 installed.” Source is backed up beside the server checkout. A build or test failure restores the changed sources. A Docker or readiness failure happens after that step. Inspect deploy logs before retrying. Startup creates season_projects and season_project_entries and two indexes in PostgreSQL. Preserve these records during rollback. Inventory, wallet, mail and grant transactions are real even in staff preview. Rolling back source does not undo them.

## Authoring

1. Open your own village in Dungeon Editor. Use Project → Convert Frostlight fir to replace the scenery. If the old fir is gone, place the project on a clear area. For the larger village start with 8×8, a 4×3 blocking base, a clear approach on every side and extra room above the crown. The marker is invisible to players. Preview all stages and check Santa, portals, patrol paths and camera framing. Resize before final placement or translate the selected area with the marker. Validate, save and upload the changed village. Keep the forest and market links intact.
2. Open your existing Seasonal Events draft to preserve its Snowgrounds attachment. Choose Community project → Add Great Frostlight Tree. Match the map project ID. Check the existing start and end times. Empty dates default to December 5 at 08:00 UTC through January 2 at 08:00 UTC, end exclusive. The default celebration begins December 25 at 08:00 UTC, midnight in Vancouver. Set the year and edition deliberately. Use a fresh edition for a fresh run. Keep the same edition for ordinary schedule adjustments and avoid moving the celebration once it has started.
3. Publish the changed village before enabling the matching project. A schedule-only publish cannot move the marker. Verify the uploaded map revision. The other linked zones must still pass the usual publication checks. Use Staff only and dedicated characters for a rehearsal. Publication replaces the current season configuration. Staff and public have distinct progress and scene receipts, but share normal inventory and wallets. An edition change does not erase the previous run or cancel its scheduled payouts.

## Rules to check

The first activation saves a fixed goal of 1,080 Spirit per distinct recently active account, including staff, with a one-account minimum. The default window is 14 days. A positive override replaces that calculation when an edition starts. Later joins never raise its goal. Spirit follows each character. The guild board retains the credit assigned when the contribution was recorded. No guild membership is required.

Normal inventory bundles grant Spirit and 1–4 tokens apiece with a default cap of 30 donation tokens per UTC day. Check the preview before confirming. Santa's claimed daily grants 20 Spirit, a credited Kragthorn victory 30, and eligible Snowgrounds rounds 10 plus 3 for winning. The project refreshes approximately every eight seconds. The quest and victory hooks read persisted receipts from activation onward. Boss combat tuning is unchanged.

The tree changes at 10%, 25%, 50% and 75%. Early completion waits for the celebration. Each visitor gets a six-second camera move showing unseen changes, with a single twenty-second finale at celebration even on a shortfall. Credit for viewing is saved per character and edition after playback. The celebration doubles Spirit and the daily donation token cap. Gifts open then. The first needs 25 personal Spirit. The remaining four require 75 / 150 / 300 / 500 personal Spirit and 25 / 50 / 75 / 100 percent of the actual goal. A shortfall never fabricates community credit. Keep contributing during catch-up. There is also a five-token gift for each celebration UTC day with 50 Spirit. A rejected duplicate furniture grant adds five tokens instead. At scheduled close the server attempts outstanding earned deliveries with overflow mail and retries on failure. Check the Event Journal in character statistics after closure.

## Two-client rehearsal

Use a new staff edition with a 100-point override, an active start, a celebration a few minutes ahead and an end after it. Enter through Festival. Visit with character A, leave and earn 10 Spirit on B. Return with A and watch the pull-in. Re-enter twice, then use A on the other platform. The scene should stay acknowledged. Leave A out through two more milestones and check one catch-up sequence. Interrupt a viewing and verify it can finish on return. Check that player coordinates never change. Confirm a mixed bundle, inventory loss, daily cap, individual and guild standings. Retry a request and confirm a single debit. Check a no-credit visitor receives no gift. Test early completion and a shortfall in separate editions. Verify the clock gate, missed lighting, later eligibility, one-time claims, full bags, automatic closing delivery, retained tokens and an unchanged Kragthorn fight. Check the API log for project update errors before and after restart.

The shared project schema, marker and panels are reusable. Frostlight is the first wired provider. A different holiday still needs its own art, activity hooks, wallet and reward catalog. Guild construction and the Frozen Toy Factory are separate future work.
