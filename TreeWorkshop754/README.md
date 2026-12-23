# Frostlight Workshop • server 754 R2

This revision restores the character unlock join for ordinary recipes and queries the active festival offers separately. All previous regression tests remain enabled. If the first 754 installer stopped at Server regression tests failed, use this package from a fresh folder. Its predecessor restored the earlier sources on failure. No client, editor or map update is needed for this correction.

Use Android Alpha 0.1.221 (754), Windows 0.0.163 and Game Editor 0.85.1. The installer supports an unmodified 752 or 753 server and includes the tree changes from 753. Skip the older installer if you already have 752. The client and editor changes do not publish any live content.

## Install on the separate GameServer PC

Extract outside the checkout. The default checkout is D:\IRLMMO\IRLMMO.GameServer. Preview the changes from the extracted directory first.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Tree.ps1

Expect 13 changes on 752, 8 on 753, one on the original 754 and zero on 754 R2. If a source version differs, stop and reconcile it before applying. Use the same extracted directory to install.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Tree.ps1 -Apply -RebuildApi

The installer backs up sources, builds the API, runs 93 rules checks and the relevant server tests, then rebuilds the API container and checks readiness. Source rollback applies to build and test failures. Check Docker logs after service or readiness errors. Look for "Festival workshop recipe catalogue ready" in the API log. A seed failure is logged and retried after a minute. The API readiness check alone does not prove seeding succeeded.

The PostgreSQL update adds a decoration breakdown to project receipts and inserts four missing item and recipe definitions with their ingredient and output rows in one transaction. Existing recipe tuning survives restart. Keep those rows and player inventory during rollback. A source rollback cannot reverse player transactions.

## Enable the recipes

1. Open the same Seasonal Events draft in Editor 0.85.1. Keep your current project key and edition. In Community project choose Add missing decoration hand-ins on a 753 project. This preserves the earlier donation rows, including any custom amounts. The older rows labelled Woven garland and Copper bells still consume their original materials. The new rows beginning with Frostlight consume only finished decorations. New projects start with the four finished decorations and three gathering options.
2. Save and publish the updated season. Use Staff only for testing and dedicated test characters. If the matching marker is already on the uploaded village revision, the project change only needs a season update. Upload any unsent map changes first. Preserve the existing arena attachment.
3. Sync the server catalogue to see the new items and recipes. Use Recipes to tune supported inputs and XP. Keep each output ID matched to the seasonal hand-in. The recipe becomes available at its usual home station while the matching offer is active and the player has event access. The normal skill, station, tool, inventory, material reservation and minigame checks still apply. No permanent recipe unlock or account-wide project credit is granted.
4. Use the Festival Decorations group in the station recipe book. Each craft gives one stackable, tradeable decoration in the bag. Recipes grant normal profession XP. Only an explicit tree donation grants Spirit, guild credit and tokens. Hand-ins draw from the bag. The tree never consumes matching household furniture. Unused decorations stay in inventory after closing.

| Decoration | Station | Default ingredients | Spirit | Tokens |
| --- | --- | --- | ---: | ---: |
| Bell Wreath | Blacksmith anvil | 2 Copper Ingots and 2 Wild Herbs | 25 | 3 |
| Garland | Tailoring workbench | 2 Linen Thread and 4 Wild Fiber | 20 | 3 |
| Stockings | Tanning station | 2 Rough Hides and 1 Linen Cloth | 30 | 4 |
| Lights | Alchemy station | 2 Verdant Herbal Extracts and 1 Creature Essence | 25 | 3 |

Default prices apply before the celebration and daily token limit. For a fresh staff rehearsal, craft two of one decoration, confirm two in your bag and unchanged Spirit, then select just one at the tree. Back out of Review. Both items should remain. Confirm once, check one remains and compare the donation, wallet, personal and guild totals on Android and Windows. Check the Journal for your delivered quantity. Also check a full bag, inadequate materials, a normal nonseasonal recipe, closed season access, staff access, an interrupted submission, and a restart. Reopening the same edition must keep its contributions and seen stages.

## Tree setup and celebration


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
