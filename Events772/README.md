# IRLMMO GameServer 772 | Adventure zone world events

Install on the GameServer PC over 771 (Arena Queues). Extract the whole ZIP together. Run from the extracted folder. Use a maintenance window for the API and portal restart. The default target is D:\IRLMMO\IRLMMO.GameServer.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-AdventureEvents.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-AdventureEvents.ps1 -Apply -RebuildApi
```

The first command only checks the source. The second backs up changed files, applies the patch, builds Release API and Admin, runs the selected server tests, rebuilds both Docker services and checks API readiness. A build or test failure restores the previous source. Deployment failures after those tests require inspection on the server. Startup adds adventure_event_receipts for durable reward deduplication and acknowledgement. Existing maps need no automatic POI placements.

Refresh Staff dashboard and look for Server 772 directly under its heading. The number comes from the running API through the authenticated staff session. An older or unreachable API shows version unavailable. For later releases update ServerBuild.Number in server/IRLMMO.Api/Endpoints/ServerBuild.cs when preparing the patch.

## Authoring

1. Use Editor 0.94.0 and sync with Server 772 for the live catalogue. Update Windows to 0.0.178 and Android to Alpha 0.1.236 (769) before publishing maps with POIs.
2. In Map Editor select Adventure Zone. Set difficulty per enemy. Preview levels from 1 to 50 without assigning a fixed level. Starting a shared fight locks its level to the initiating player's active class.
3. Under World event POIs choose + World Event POI. Set name, size (20 by 20 default, 12 by 12 minimum), enabled state, minimum players and frequency. Click the intended centre on the map. Leave an open approach and a connected clearing covering at least one third of the footprint. Keep other POIs, entrances, exits, gameplay objects and ordinary encounters outside it. Decoration reduces usable capacity.
4. All eligible events includes future naturally scheduled catalogue entries that fit. Select an explicit subset only to restrict the site. Overworld frequency uses each definition's cadence and chance. Half adds a second one-in-two roll. Every opportunity skips the chance check only. It does not start an event on demand. A site uses its own deterministic selection within the same UTC timing rules as the overworld.
5. First publish to staff testing. Check two instances during the same eligible window. Verify matching event choice and independent phase progress, fight and assist, expiry, and one phase credit per qualifying character across rooms. Check reward notifications on returning to outdoor polling. Ordinary combat rewards are separate. An empty room closing or an API restart clears its live wave state. The database retains paid phase receipts.

New definitions can use the existing phase, group, creature, timing, objective and reward policies. New mechanic types or artwork still require support in the corresponding game systems. No live map, season, draft or publication is changed by this installer.
