# IRLMMO Arena Queues 771

Apply on the GameServer PC after Season Maps 770. Extract the ZIP and open PowerShell in the extracted folder.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ArenaQueues.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-ArenaQueues.ps1 -Apply -RebuildApi

Preview checks six exact source files. Apply backs up changed sources, builds the API and Admin, runs focused tests and restores the sources if those checks fail. The final switch rebuilds and restarts the API and Admin and checks readiness. Schedule a restart window. Startup creates authored_arena_queues if absent. It leaves the existing season and player records in place.

## First publication

1. Update clients to Android 768 and Windows 0.0.177. Until the first queue publication, existing season arenas still use the original flow.
2. Sync Game Editor 0.93.0. Open Map Editor → Arena queues. Check the existing Snowball Fight and Nell before replacing the catalogue. Add a second map to a queue, or create a separate queue. Maps in a queue need equal team sizes. A mode only rotates through maps supporting it.
3. Set NPC Editor → Arena. Place that NPC as interactable on a map. Publish new NPC records, then upload the host map to Test if the placement or tilesets changed. The host export includes arena tilesets. Use the normal map release workflow. For seasonal play include the host in Maps & entry and publish the event before the queue. The season controls the calendar and audience. Only Frostlight queues pay Frostlight tokens. Year-round and other events use exhibition scoring.
4. Review and publish all queues with a Manage dungeon releases upload code. This replaces NPC routing and arena layouts for all queues, including any public hosts. Test on staff-only hosts first. Current matches can finish. Waiting players rejoin. Keep using Arena queues for future arena updates.
5. On both clients check the NPC service, quest and shop options, out-of-range refusal, allowed modes, alternating maps over two matches, player return and reconnection. Check a second queue stays separate and closing a season blocks new admissions. Sync again and verify the draft is clean.

To disable all services, remove the queues and publish the empty catalogue. Unassigned maps remain in the local workspace. Keep a workspace recovery copy before removing a map from its last queue.
