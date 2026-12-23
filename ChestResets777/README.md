# IRLMMO GameServer 777 | Chest resets and Vancouver time

Install over Personal Harvests 776 on the GameServer PC during a restart window. Extract the full ZIP and run from the extracted folder.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ChestResets.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ChestResets.ps1 -Apply -RebuildApi
```

The first command checks the source. The second backs up and applies changes, builds Release API and Admin, runs selected tests, rebuilds both Docker services and checks API readiness. Build or test failures restore the prior source. Inspect deployment failures on the GameServer PC. Confirm Server 777 on the signed-out or signed-in dashboard.

## Rules

Install Server 777 before publishing chest policies from Editor 0.95.0. Legacy adventure chests with zero seconds now reset at Vancouver midnight. New chests default to 1800 seconds. Existing positive timers continue. Once ever persists per character, map ID and chest placement ID. Retain the IDs to retain opening history. Existing deadlines are honored. Zero-timer openings before this update were never saved across runs and cannot be reconstructed. Dungeon party rules are unchanged.

Personal zone harvest quotas and seasonal project activity, guild wins and arena reward days follow Vancouver midnight. Cooldowns count elapsed seconds. Existing UTC schedules and stored reward receipts stay in place. The transition from UTC days can affect the current day's totals. Apply near Vancouver midnight when practical and verify the active season. The dashboard and login show Vancouver time at page load.

Smoke test two characters looting the same chest, moving to a different instance, then reconnecting. Check a daily chest just before and after local midnight. Confirm a once-ever chest stays closed and an active resource cooldown survives midnight. Check the saved season opens at the same instant before and after installation.
