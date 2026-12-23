# Editor Workspace 768

Install on the GameServer PC after Guild Raid 767. This updates two staff download endpoints. No database migration, content publication or game client update is needed. The installer verifies the two existing source files, creates a backup, builds, runs server regression tests, rebuilds the API and admin services and checks API readiness. Schedule the restart outside active play.

Extract outside the checkout. Run the following from the extracted folder in Windows PowerShell.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Workspace.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Workspace.ps1 -Apply -RebuildApi
~~~

The default checkout is D:\IRLMMO\IRLMMO.GameServer. A source mismatch stops the installer before any write. Build or test failure restores the original source. If deployment fails after the build, check both services before retrying.

## Verify with Editor 0.90.0

1. Create a new staff portal connection key as a user with Manage dungeon releases. Use Connect to server and Pull current content. Keep using your trusted LAN portal or HTTPS.
2. Check Review changes. Verify the expected Test, Pre-Release and Published maps. An attached arena is reconstructed from the published season. Legacy maps absent from the server remain clearly labelled as local only. This includes an arena if the season currently has none attached.
3. Open each map, then close and reopen the editor. Check that viewing a map did not create pending changes. The editor starts from the cached workspace until a new staff connection verifies the server state.
4. Check seasonal settings. Sync is read-only and does not attach an arena, change a release stage, enable an event or publish any content.

The staff snapshot grants release managers a separate ten-minute read credential. The editor uses it in memory for current map archives and deferred seasonal packs. Uploads continue to require the existing publication credentials.
