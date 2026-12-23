# Frostlight daily and village NPC

This is a private source and map handoff for the separate GameServer PC. The existing objective services own the daily reset, bag progress, turn-in, transaction, claim replay and overflow mail. The new adapter connects a placed village NPC to those services. The server checks the approved map, NPC, daily schedule and item exchange before registering the objective, including during authorized Test runs. Those runs can award real items. Use test characters. No new database schema, client UI, crafting profession or world boss is included.

## Source and test order

Extract outside the server checkout. Follow the checkout's instructions and review the source changes first. If the 729 linked-map code is already installed, skip the Linked729 folder. Otherwise use its installer and allocator check before the daily adapter. Ignore the previous map upload instructions in prior releases. Use only the Maps folder in this handoff.

Run the following from the extracted root on the GameServer PC with the 729 source present.

```powershell
$root = 'D:\IRLMMO\IRLMMO.GameServer'
.\Daily\Install-Daily.ps1 -ServerRoot $root
```

The check verifies the four source baselines after 729 and checks for an existing AdventureHandIn.cs. If a baseline differs, review Edits.json against that checkout before merging. After reviewing a successful check, run the following to apply the source changes and test.

```powershell
.\Daily\Install-Daily.ps1 -ServerRoot $root -Apply
git -C $root diff --check
dotnet build "$root\server\IRLMMO.Api\IRLMMO.Api.csproj" -c Release
.\Daily\Test-Daily.ps1 -ServerRoot $root
```

The isolated test temporarily adds one test file, loads the actual village ZIP and exercises the real objective services against the existing in-memory fixture. Confirm one test ran and passed. Run the usual server suite including source size, world publishing, Finder, objectives and dungeon releases. The installer updates source and backs it up without deploying. Use the normal server deployment process only after review and testing. To reverse the adapter, first withdraw the daily map and restore the previous village package while the adapter is active. Restore the four source backups and remove the added AdventureHandIn.cs. Preserve player inventory and history.

## Editor and Test release

Keep Frostlight-Daily.draft.json on the editor PC. Save current edits first, open this draft, refresh the server snapshot and reconcile changes. Review the four item IDs below. Publish only missing items to the intended server after approving the preview. If the three forest materials already exist, verify them and add just the idol. Item publication changes the world catalogue even for Test maps. Santa and his daily travel with the village package. Do not create a separate world NPC or a duplicate world quest.

- frostlight.winterberry_sprig
- frostlight.rimeglass_shard
- frostlight.solstice_ember
- frostlight.idol

Use the three ZIPs in Maps individually at Test stage. Check existing IDs before replacing any prior Test revisions. The listed entry is frostlight_bellrunner. The other maps are frostlight_market_preview and frostlight_forest. Match stages for all three. Use Android Alpha 0.1.198 (731) and Windows 0.0.141 with matching avatar packs. Android 730 lacks the linked-map token for NPC dialogue.

## Acceptance checks

1. Enter with a Windows leader and an Android party member. Each should see Santa beneath the fir at (17, 12) in the full Santa set. Talk and close without accepting. Then have only one player accept The Heart of Frostlight. Confirm independent quest state.
2. Enter the forest at (16, 4). Try harvesting and the guard alternative on separate runs. Open the west and east gifts, then the northern gift after the Snowmantle Bear. Return through (24, 31). Verify the player who waited to accept can use already-collected items.
3. Check two matching items plus a duplicate of one leave the quest incomplete. Bring one of each. Verify exactly one of each is consumed and one Frostlight Idol is awarded. Check excess stacks, overflow mail, a replay after a lost response, another visit that day and the next midnight UTC reset. Test with both characters and reconnect on each map.
4. Test an out-of-range request, travel while a dialogue is open, and loss of Test permission. No stale or unauthorised request should grant a quest or consume items. Check performance on a low-memory phone.
5. Confirm the idol is a keepsake until overworld summon support is added. The boss stays out of the village and forest.

Local verification used actual map exports and server scheduling and item policies with mock database and service calls. The full GameServer build, in-memory claim test, live database, two-client session and deployment remain for the separate machine.
