# Seasonal Events 760

Install on the GameServer PC after Guild 759. Extract outside the checkout. From the extracted folder run the first command to check compatibility and the second to apply, build, test and restart the API and staff portal.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Seasons.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Seasons.ps1 -Apply -RebuildApi
~~~

The default checkout is D:\IRLMMO\IRLMMO.GameServer. The installer checks the source files and the main snapshot hook before writing. It creates a sibling backup. Source changes roll back on build or test failure. Deployment errors require checking both services. No data migration or event publication is required.

## Check the editor

1. In Editor 0.89.0 use Connect to server and Pull current content with a fresh portal connection key from a user with Manage dungeon releases. Check the count of synced events. Open Seasonal Events and choose Open synced event. Confirm the published Frostlight settings before changing anything.
2. For a running festival, use Guild project and Check published settings to diagnose access. Change the desired fields, then Sync settings. Preserve IDs and editions to retain progress. Verify in the game with a member of the selected audience. Existing construction keeps its original targets.
3. Start new event prepares a staff-only draft. Publish now sends the chosen season. Publishing and large artwork downloads can require a separate Dungeon testing code. Use a test environment when players are active. Confirm the calendar and audience on both Android and Desktop.
4. Test a different theme with a distinctive artwork replacement and dates outside Frostlight. Verify it appears only in the selected window and that it does not open Frostlight gameplay. The clients support a single outdoor pack at a time. Check that an overlapping publication is rejected.

The staff snapshot includes authorized seasonal data separately from the catalogue revision. The editor removes it before comparing world changes. If artwork would exceed the snapshot budget, the editor requests the extra archives through the existing release permission check. Weather and artwork work across themes. Frostlight uses its existing map releases and its own gameplay. No installer command publishes or changes a calendar.
