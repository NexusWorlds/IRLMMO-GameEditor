# Guild Raid 765

Use on the GameServer PC with Courtyard 761 installed. Extract outside the server checkout. In PowerShell, from the extracted folder, run

~~~powershell
.\Install-GuildRaid.ps1
~~~

That checks the source files without changing them. To apply the patch, run the tests and rebuild the API, run

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-GuildRaid.ps1 -Apply -RebuildApi
~~~

Wait for "GameServer API is ready. Guild Raid 765 installed." The API restart briefly disconnects players. This update preserves the current project, contributions, trophies, season and editor settings. There is no migration or republish. Omit -RebuildApi to apply and test source only. Pass -ServerRoot if the checkout differs from D:\IRLMMO\IRLMMO.GameServer.

The installer verifies both files and backs up existing source beside the checkout. If compilation or tests fail, it restores the original source before deployment. It requires the PostgreSQL query translation test to run, then runs the guild, combat, seasonal and related regressions. If deployment itself fails, inspect the Docker output and the backup path before restarting. No database rollback is needed.

## Verification

Use Desktop 0.0.173 and Android Alpha 0.1.232 (765). Open the completed Snowman at the star on both devices. Ready one player. Both Raid tabs should display the same deadline within rounding and network delay. Join later on the second device. The original timer continues. Leave on one and confirm the other sees the count drop. At expiry Awaken should disappear. Ready again and choose Awaken before expiry. Both ready players should enter one Yeti encounter. The guard still rejects players already in another live fight. Older clients can still read seconds, but need updating for a ticking display.

The server change replaces the failed combat eligibility filter with explicit database collection predicates. It also sends the reply time and shared ready deadline in Unix milliseconds. It leaves boss behavior, scaling, loot and other events alone.
