# Frostlight seasonal sync 756

Requires the 754 R2 Workshop sources on the GameServer PC, Game Editor 0.86.0, Android Alpha 0.1.223 (756) or Desktop 0.0.165 for client allowance controls. The new portal page uses the same temporary code as dungeon uploads. It requires Manage dungeon releases. A catalogue connection key will not work.

## Install on the GameServer PC

Extract to a fresh folder outside the checkout. Run the commands there. The default checkout is D:\IRLMMO\IRLMMO.GameServer. Supply -ServerRoot for a different location.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Tree.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Tree.ps1 -Apply -Rebuild

The first run only checks source versions. The second backs up the affected files next to the checkout, builds the API and admin portal, runs the isolated project tests and selected server regressions, then rebuilds irlmmo-api and irlmmo-admin. Schedule the restart for a convenient time. Both services restart and prior upload codes may expire. The installer restores source files on a failed build or test. If Docker deployment fails after the checks, inspect both services. The readiness check covers the API. Verify the staff portal by syncing. No schema changes, database reset, map upload or festival publication are required.

## Read first

1. Obtain a fresh code in Dungeon Testing. Open Seasonal Events and Community project. A current code in the session is reused. Otherwise enter the HTTPS staff portal and code when prompted, or choose Sync from server.
2. Check the title, project ID, edition, audience and the timestamp above the form. The Spirit total, locked goal, contributor count and stage are for that journal. If the current publication has no project or the goal has not yet been set, verify the publication before creating anything.
3. Sync from server loads the entire published event including the schedule, links, arena, project rules and artwork. Save any pending edits to a separate local draft first. Refresh progress only reads the status and leaves the form alone. A failed sync is not evidence that the server is empty.
4. Publishing requires the current revision. A draft from an earlier editor has no revision. Load the published version before reapplying desired adjustments. Keep project ID, edition and staff/public audience unchanged to keep using the same journal. Changing those selects a separate journal. The current stored goal stays fixed. Leave map uploads unchecked when only changing event rules.

## Donation check

Verify two remaining tokens block a three-token decoration and allow up to two one-token bundles. Clear or remove a bundle to recover room. A stale or older client asking for more than the remaining allowance receives a rejection before items are consumed. The existing UTC reset, catch-up multiplier and explicitly zero-token offers remain unchanged.
