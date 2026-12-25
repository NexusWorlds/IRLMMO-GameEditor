# GameServer 784 | Approach and clear rewards

For the separate GameServer PC with 782 or 783 installed. Includes the 783 story projection. No map, schedule, artwork, migration, permissions or live account edits are packaged.

1. Finish active runs. Have your normal database backup available. Extract into its own directory outside the checkout. Open PowerShell in the extracted directory.
2. Run the read-only preview. Expect 10 changes from 782, 8 from 783 or zero if already patched. Stop on any mismatched file.

       .\Install-Approach.ps1

3. During the restart window run the installation.

       .\Install-Approach.ps1 -Apply -RebuildApi

The default checkout is D:\IRLMMO\IRLMMO.GameServer. The installer backs up changed sources beside the checkout, builds API and Admin, runs filtered Release tests and rebuilds the API and Admin containers. Require the ready message and build 784. Build and test failures restore source. If deployment fails after those checks, inspect the compose logs before retrying. For manual rollback restore the files in Changes.json from the backup and remove only the newly added files listed with no prior digest, then rebuild. Rolling back code does not reverse paid rewards.

4. Use Windows 0.0.185 or Android Alpha 0.1.243 (776). The existing Frostlight event must be open with the Factory included. The current export has ten required fights, 20 tokens and Buttons' Present. No Save & Export or stage promotion is required. Start a fresh run through Santa. Direct tests and Finder runs at Test, Pre-Release and Published award actual permanent items. All stages share the per-character first-clear receipt. Use a separate test character to preserve a first public unlock.

5. Test a stationary enemy, a waypoint group, the left Assembly lever and The Remaker. Check that pursuit is visible before contact, that the story resumes after combat, and that weapons, level sync and normal rewards still work. A triggered stationary wave prefers clear ground inside aggro near the player, falling back to the original position if there is no safe candidate. Explicit assists still join an existing fight.
6. After the last requirement check the modal, gold, currency history and inventory on each human. Try an immediate Leave on another client. The reward is committed before exit or dialogue. Check the north exit for the final scene. Use the bound present from inventory, or retrieve it from mail if full. Repeat for currencies only. No backfill for runs already gone. Test another authored dungeon and an adventure-zone respawn. Overworld GPS and separate encounter services are outside this patch.

SeasonalClearGold defaults to 100 for dungeons paying Frostlight tokens. Optional API setting Dungeons__SeasonalClearGold accepts 0 through 1000000. No setting is required. The per-run token receipt guards both currencies. On maps with no required objectives, reaching the exit remains the completion signal. Event membership and schedule checks remain in place. Existing staff permission checks still control entry.

For a missing delivery, check the API build and the corresponding database rows by character, map and run in dungeon_token_clears and dungeon_first_clears. Verify the enabled item world_boss_pet_cage_buttons and companion buttons. Never delete receipts to retry a clear.
