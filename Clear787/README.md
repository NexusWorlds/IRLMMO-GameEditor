# IRLMMO GameServer 787 | Combat and clear rewards

## Installation on the GameServer PC

Start from the installed 786 escort patch. Finish active runs, take a current database backup, and extract the archive to a new folder outside the checkout. Open Windows PowerShell in the extracted folder. The default checkout is D:\IRLMMO\IRLMMO.GameServer.

    .\Install-ClearRewards.ps1
    .\Install-ClearRewards.ps1 -Apply -RebuildApi

The first command only checks source versions. Expect 13 changes from a matching 786 checkout or zero on 787. If it reports another version stop and keep the exact mismatch message. Run the second command after a clean check. It backs up changed source files, builds API and Admin, runs selected server tests and rebuilds both services. A build or test failure restores the source. If deployment fails inspect the reported backup and Compose logs. Wait for readiness and build 787 before replaying. The patch adds no database migration.

## Factory export and clients

Use Game Editor 0.102.2 on the development PC. The saved Factory should have 15 Elite placements, three Boss placements and ten encounters. Map Editor > Encounters > Edit encounter > Victory rewards controls the optional base XP override, tokens and personal item. Use Save & Export once for Frozen Toy Factory. Confirm a new Test revision in the server result. The previous ca8a89e9 revision lacks the new encounter terms. For Test and Pre-Release the linked public catalogue can remain unchanged. Publishing the Village, Sam's Town or festival settings is unnecessary for this test. Before public release the calendar must be active and the Factory must be in the server's Frostlight map plan.

Use Windows 0.0.188 or Android Alpha 0.1.246 (779) for automatic story playback. No new artwork or content pack is required. The installer does not update clients or publish maps. For other players distribute client builds through the usual release process.

## Verification

- Start a fresh Test party through Santa. Check a lower-level character boosted to 50, a genuine 50 and at least one guild member. Clear all seven Elite groups and three bosses. Review each personal combat result and compare balances. All ten wins should credit gold and tokens. The receipt shows tokens in Loot, deposited directly in the currency wallet. No bag slot is used for currency.
- Seven regular wins pay one token apiece. Each boss pays five and gives each eligible human a 25% personal roll. Captain Ratchet can drop a Hollybell wreath, the Remaker can drop Frostlight presents, and the Wish That Stayed can drop a Hanging star lantern. Existing drops remain. Bag overflow uses normal mail delivery.
- A successful final required objective awards a separate 20 tokens, clear gold (default 100) and the first eligible character clear awards Buttons' Present. Open the present to unlock the pet. Confirm 42 tokens total for a full run, no duplicate credit after polling or reconnecting and no second present on a repeat win. Failed earlier clears are not backfilled. No north exit is required for payment.
- Check Test and Pre-Release access and regular Published calendar and membership checks. Verify one credited human per reward, no assistant or withdrawal payments, no payment on defeat and no duplicate guild credit. Confirm party state and XP after relog.
- The highest authored difficulty applies once to base XP before player bonuses. The defaults are Easy 0.8, Medium 1, Hard 1.2, Elite 1.5, Nightmare 1.75 and Boss 2. Blank uses the existing base, zero disables the XP award. Ordinary world encounters keep their existing difficulty, contribution and rank rules. Adventure zones also use authored difficulty. Check world and guild bosses, adventure zone assists and ordinary nonseasonal dungeons.
- Guild credit uses the existing additional 20% of the adjusted base, before player bonuses, for eligible members. At actual class level 50 personal XP is zero and guild credit continues. Test a guild member at both levels and check the guild ledger. Guild construction and guild raid project rewards remain separate.
- Gameplay changes are server authoritative. The full server build, database checks and multiplayer verification are pending on the separate PC.
