# IRLMMO GameServer 776 | Personal adventure-zone harvests

Install over Adventure Chests 775 on the GameServer PC during a restart window. Extract the full ZIP and run from the extracted folder.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-PersonalHarvests.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-PersonalHarvests.ps1 -Apply -RebuildApi
```

The first command checks the source. The second backs up and applies changes, builds Release API and Admin, runs selected tests, rebuilds both Docker services and checks API readiness. Build or test failures restore the prior source. Inspect deployment failures on the GameServer PC. Confirm Server 776 on the signed-out or signed-in dashboard. API startup creates adventure_harvest_timers.

## Rules

Personal mining and herbalism nodes on Adventure Zone maps track each character, map ID and node placement ID. A successful reward and its cooldown and daily count are committed together. Moving rooms, changing parties or starting a new run keeps the deadline and personal quota. Returning to the same placement on a different day uses a fresh count. The cooldown remains in effect until the full configured delay has passed.

A harvest limit of 0 remains unlimited, with a cooldown after each success. A positive personal limit resets daily at 00:00 UTC. Shared nodes retain their party limits per run. Standard dungeons, event maps and chests are unchanged. Existing maps do not need republishing. Editor 0.94.4 explains the schedule and previews the reset using midnight as the start of its simulated day.

Tracking begins with 776. Existing saved run claims remain effective in their run. Previous runs have no complete cross-run harvest history to import. A deleted and replaced placement with a new ID is a new resource.

## Staff check

Use a test adventure zone with one personal node set to two harvests and a short cooldown. Gather once and start a fresh run. The node must stay unavailable until the first cooldown ends. A second character can still harvest it. After the second successful gather, start another run and confirm the node stays depleted for that character until the UTC reset. If a cooldown crosses midnight, the node must wait out the remaining time. Verify an unlimited node still returns and a normal dungeon node retains its original limit.
