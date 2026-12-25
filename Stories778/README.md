# Adventure Journal • GameServer 778

Use the separate GameServer PC with Chest Resets 777 installed. This archive contains eight source files and a version-checked installer. It does not publish a map or open a season.

Extract to a separate directory, open PowerShell there and preview the changes.

    .\Install-AdventureJournal.ps1

After the read-only preflight passes, install on the server PC during a suitable restart window.

    .\Install-AdventureJournal.ps1 -Apply -RebuildApi

The default root is D:\IRLMMO\IRLMMO.GameServer. Use -ServerRoot to override. The installer checks prior source digests, backs up affected files, builds API and Admin, runs the filtered tests including AdventureJournalTests and then uses the existing Compose deployment and readiness checks. A failed build or test restores the changed sources. After a deployment problem, inspect the service logs and the backup before retrying. Verify /server-build reports 778.

Startup creates adventure_journal if absent. Rows retain a character’s first discovered text by map, page and staff/public scope. Removing the map does not erase the record. Rollback to 777 can leave this table in place. GET /api/game/lifetime-progress?journal=true includes earned pages when present. Background polling omits the query. Accepted run snapshots can include a one-time storyNotice. Lost responses may miss the brief notice. Reopen the journal to read the stored entry.

For an authorized test, use a staff-only map revision. Enter with two characters and let only one walk up to the letter. Check their different journals, open the gate together, reconnect, change platform and confirm no duplicate. Check staff separation, seasonal closure, the Event Journal and achievement acknowledgements. A switch, open gate or defeat tests the shared current state, so a late joiner may discover it too. Arrival, area and exit conditions follow the individual. No currency, XP, combat, pet or item awards are attached to stories.
