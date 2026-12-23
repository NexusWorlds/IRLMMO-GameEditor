# Automatic Snowman and guild courtyard / server 761

This cumulative patch accepts Guild 759 or Seasonal Events 760. It includes the main editor sync and seasonal publishing changes from 760. Use it on the GameServer PC. Keep the published season in place. No placement, new season, republishing, or starter donation is required.

Extract outside the server checkout. From the extracted folder, run the first command for a read-only preview and the second to apply, test and restart both services.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Courtyard.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Courtyard.ps1 -Apply -RebuildApi
~~~

The default checkout is D:\IRLMMO\IRLMMO.GameServer. Preflight checks the source files and locates the authenticated editor snapshot. The installer saves a sibling backup and restores source on a build or test failure. Deployment failures require inspecting both services. The installer leaves published archives and database progress unchanged.

## What to expect

- When Frostlight opens, eligible guilds see the first mound on the centre star. Older enabled Frostlight archives with no guild block use the Tree edition when compatible, then the UTC start year, then 2026 for an undated legacy run. Configured editions, art, completed stages and trophies are retained. Sites with no donations remain unlocked until the first real delivery.
- Staff-only seasons still require a staff role, MFA and Dungeon Testing permission. Disabled, future and expired seasons remain closed. Other seasonal events do not create a Snowman.
- On Desktop 0.0.168 or Android Alpha 0.1.228, check Social > Guild Hall. Keep Edit Mode off to interact with the mound. Owners and officers with server permission in unlocked halls can edit other furnishings. Temporary yards and members stay read-only.
- Use Game Editor 0.89.1 and Connect to server > Pull current content to see the effective project on older publications. A new event is unnecessary. Check Guild project > Check published settings for the schedule and audience.
- Verify an owner and ordinary member in an unlocked hall. Check the selected character's roster status, enter and finish editing, verify the centre circle remains protected, and confirm a second guild sees its independent stage. Test an edit longer than the lease renewal interval. No live server was modified during packaging.
