# Seasonal maps 770

Install on the GameServer PC after Map Editor 769. Use Game Editor 0.92.0 for the new assignments. Android Alpha 0.1.234 (767) and Windows 0.0.176 already send the Festival action and use the returned map. No client installation or database migration is required for this pass.

Extract outside the GameServer checkout. In Windows PowerShell, run the preview, then install during a break in play. The default checkout is D:\IRLMMO\IRLMMO.GameServer.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-SeasonMaps.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-SeasonMaps.ps1 -Apply -RebuildApi
~~~

The installer verifies existing sources, creates a backup, updates six files and adds three, builds API and Admin and runs the filtered server tests before the Docker rebuild. It restores sources if build or tests fail. Check Docker and the printed backup path if deployment or readiness fails. No event or map is published automatically. Existing Frostlight releases retain their entrance and map list. After saving a new map assignment, keep the 770 reader in place. Earlier servers cannot load the new seasonal archive format.

## Staff preview

1. Sync the editor catalogue. In Map Editor create or edit a shared Event or Adventure Zone. Give it clear arrival tiles and an exit. Add reciprocal routes with Linked maps if players will walk between maps. Connected releases must be at the same stage.
2. Open Seasonal Events, select the event and open Maps & entry. Check each map. Seasonal access uses the event window and staff setting. Permanent maps keep normal access, unlock requirements and release restrictions. Detaching a seasonal map reserves it in the closed state. Reattach it to use it again. Only permanent locations can be shared across events.
3. Choose the Festival entrance. This is independent of the normal finder entrance checkbox. A private dungeon uses matchmaking. Select a matching community marker for the Frostlight tree. Snowball Fight uses the existing village marshal and a separate attached arena. Keep the village attached while this service is active.
4. Use an enabled Staff only event. Review and opt into sending new or edited maps to Test if needed. The editor exports all selected changes first, sends changed maps in order, then applies the seasonal definition. A failed upload can leave earlier map releases on Test. Check their receipts and sync before retrying. Settings-only publication leaves existing map releases in place. Promote the maps before changing to Public.
5. Check Social → Festival on both clients, travel out and back, reconnect and try a non-staff account during preview. At closing, check that new entries and map actions are blocked, leaving is available and permanent maps remain accessible. Check that disabling an event preserves map authoring data. Check Community Tree interactions at the chosen marker during the active window.

The editor still uses the original village NPC for Snowball Fight and the original Santa and merchant bindings. Moving these services and reusable queues is separate work.
