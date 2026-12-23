# Guild Raid 767

Install over Guild Raid 766 R3 on the GameServer PC. Extract outside the server checkout. From the extracted folder run

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-GuildRaid.ps1 -Apply -RebuildApi
~~~

Omit both switches for a read-only preview. Use -ServerRoot for an alternate checkout. The installer preserves the other migration registrations and checks both new files. It saves source backups next to the checkout, builds and tests the server, restores source on build or test failure and rebuilds only the API. This will briefly disconnect players. A Docker or startup failure requires checking the API logs. Do not undo a recorded database migration by editing the migration history.

Wait for "GameServer API is ready. Guild Raid 767 installed." The normal migration runner registers enemy_frostlight_bloom at API startup, preserves any existing entry and checks every guardian cast ID. PostgreSQL rejected the sixth cast, Packing Snow, because the original Frostlight content used this ID for healing events without registering it for committed actions. The original migration and the foreign key remain unchanged. There are no changes to boss power, ability timings, seasonal progress or rewards.

After a server timeout, start a new ready check at the courtyard star when available. Keep the Yeti above 18% long enough to see Packing Snow. Check both clients receive subsequent actions, then victory or retreat and return to the courtyard. No event republish or Android update is required.
