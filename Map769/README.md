# Map Editor 769

Install after Editor Workspace 768 on the GameServer PC. Extract this archive outside the checkout. In Windows PowerShell, run the preview first, then install during a break in play. The installer defaults to D:\IRLMMO\IRLMMO.GameServer.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-MapEditor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-MapEditor.ps1 -Apply -RebuildApi
~~~

The installer checks four source hashes, backs up changed files, builds and tests the API and admin projects, restarts both services and checks API readiness. Build or test failures restore the prior sources. A Docker or readiness failure after that point requires checking the deployment and printed backup path. No database migration or map publication is included.

Editor 0.91.0 can author Snowball Fight arenas from 12 to 64 tiles per side, independent team signs, custom team names and selected queue modes. Install 769 before publishing changed rules. Use Android Alpha 0.1.234 (767) and Windows 0.0.176 for these layouts. Existing unmodified Snowgrounds remains compatible. Arena artwork must be present in the village map. The existing seasonal attachment still targets one arena. After editing the arena, attach it again in Seasonal Events and save before publishing.

Verify on a test event with both clients. Try a named 37 by 26 arena with only Teams and Free-for-all enabled. Check the lobby, cover collision, timer, split signs, score updates, rejoin, results and return to the village. Then check the original Snowgrounds configuration. Seasonal membership and NPC queue selection are separate work.
