# Frozen Toy Factory • GameServer 779

Apply on the separate GameServer PC after Adventure Journal 778. Keep an up-to-date database backup. This source patch does not publish maps, edit the event calendar or install a client.

Extract this ZIP to a separate folder, open PowerShell in it and run the read-only preflight.

    .\Install-Factory.ps1

After a successful preview, run during the restart window.

    .\Install-Factory.ps1 -Apply -RebuildApi

The installer checks the 19 source files, saves previous versions beside the server checkout, builds API and Admin and runs filtered Release tests. A failed build or test restores the prior sources. A Docker failure after those checks requires manual review. Verify /health/ready and /server-build (779). An unexpected file version stops installation before writes. Reconcile that source before retrying. Do not bypass the hashes.

## Database and rewards

At API startup the existing season restore creates two receipt tables and registers Buttons and Buttons' Present from the existing Gingerbrute definitions. The database key pet.gingerbrute.buttons resolves to the already installed pet.gingerbrute on read. The LayerLab migration, original pet, art, trading pools and boss drops stay unchanged. The bound gift goes through ordinary loot delivery with overflow mail. Use it to redeem the companion. Neither pet requires the festival to stay enabled.

Every eligible human reaches the exit after the required fights on a published run. The configured payout goes to the existing Frostlight wallet with a dungeon_clear ledger entry once per character and run ID. The first-clear gift is per character and stable map ID, including across seasons. The wallet, inventory or mail, receipts and instance save commit together. A private staff run cannot issue either payout. For a map with tokens, the active public festival must include the map. A missing or disabled gift definition does not consume the first-clear gift receipt.

## Verification

1. In the main editor, check the Frozen Toy Factory draft, select Test for the map upload and keep the current Festival entry. Coordinate the public release with the event membership update. Public event publication checks require a Published map. Do not activate a test event over a running public event.
2. In a private test, bring a level 1 and a level 50, including a late join, and check class buttons and learned talents before and during combat. Check that assistants fill only available seats. Verify the three gates and rotations, a wipe, a reconnection and all twelve Journal pages. Confirm no first-clear credit.
3. On a staging server with a published instance and active festival, finish with two characters and verify 20 tokens each and one bound present each. Check a full bag, mail claim, retry, reconnect, a second run, and redemption while owning Gingerbrute. Check 40 total tokens per character after two runs and a single Buttons. Inspect balances and the dungeon_clear ledger rows. Close the event and verify no new entry and continued use of both pets.
