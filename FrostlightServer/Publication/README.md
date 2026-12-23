# Frostlight publication 738.2

For the GameServer PC with Frostlight 737, Dungeon Sync 738 and Adventure Sweep 738.1. Extract the package to a new folder. In that folder run the following in PowerShell during a break in play. The API rebuild disconnects active sessions.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Update-FrostlightPublication.ps1 -Apply -RebuildApi
~~~

Omit both switches for a source preview. Use only -Apply to install and verify without restarting. The installer checks the source and backs up changed files. Verification reads the three saved releases using the PostgreSQL container and checks the actual archives in an isolated test process. It stops before deployment if one is missing, unpublished, damaged or missing required content. A failed check leaves installed source available for diagnosis and the running API unchanged.

The patch does not publish maps, spend items, change the audience or migrate data. Public schedules require three published adventure maps, the village daily and Merry. A stale in-memory stage can only be refreshed for the identical saved revision. The idol now explains staff previews.

After API startup get a fresh Manage dungeon releases code. In Seasonal Events select Frostlight Festival, enable it, clear Staff only and use Publish Frostlight followed by Apply for everyone. Confirm the receipt says Public. Do not send the maps back to Test. On a conflict, the message identifies the specific blocker and the schedule stays unchanged.
