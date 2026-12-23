# Seasonal Events in 0.78.0

Open Seasonal Events and select Frostlight Festival. The preset starts disabled and staff-only. Publish Frostlight uses the existing staff portal upload code with Manage dungeon releases. It updates the schedule, visibility, outdoor pack and the fixed set of linked activities together. Save draft and Export season remain local. The 732 server package and all three updated maps are required. See FrostlightServer/README.md for setup and staging checks.

Clear Enable event and publish to close access. Existing items and character balances remain. Staff preview blocks community summons. Use the same event ID each year and update any dates. Other presets are local drafts.

## Earlier seasonal preview

Editor 0.68.0, Android 720 and Windows 0.0.129 implement a local authoring and outdoor rendering experiment. Server support is proposed. No calendar or activity is live.

## Try Christmas in the editor

1. Open Seasonal Events under Asset Library. Choose Christmas and New event. Leave the event disabled and staff only.
2. Select the outdoor areas where snow should fall. Snowfall and artwork are independent. Set the slider to zero to keep just the artwork.
3. On Seasonal artwork, select Snow on all missing. It preserves any existing replacements. Compare the two previews, then use Import PNG for hand-painted replacements or Use original to remove a change. The generator works from the Android project art. Keep proportions and transparent areas intact.
4. Under Activities & rewards, link IDs for existing content. The quest, NPC, enemy, vendor and item catalogues provide suggestions. Enter the server's actual boss or vendor ID when it differs. A link is a reference only. It does not create a playable encounter, minigame or loot rule.
5. Save draft writes a separate .season.json with embedded images. Reopen through Open draft. Export season writes a .season.zip to disk. Neither action sends anything to the server. The normal world save and Release Centre do not include these drafts.

## Proposed contract for the server team

The import ZIP contains definition.json and one uppercase SHA-256 named .irlseason file. Validate both before accepting a revision. The outer JSON has schema 1, id, title, enabled, staffOnly, startsUtc, endsUtc, links (kind and id), sha256 and bytes. The ID matches [a-z][a-z0-9_]{0,47}. Timestamps may independently be null. Start is inclusive and end exclusive. Use UTC and require end after start. Schedule edits leave an unchanged pack hash intact.

The inner ZIP contains scene.json with schema 1, the matching id, snow from 0 to 100, and world, home and guild booleans for snowfall. Optional art/{key}.png entries use the 20 base names in SeasonDefinition.Keys. Use a maximum 32 MiB for the pack and its uncompressed total, 4 KiB for metadata, 8 MiB and 2048 pixels per side per PNG, 8 million pixels overall. Reject duplicate and unrecognized entries, invalid images, paths and mismatches. Keep earned gear, pets, cosmetics and their icons permanently available. Music and minigame media are outside this first format.

Proposed admin controls include import, staff preview, enable or disable and calendar changes. Validate links against actual content. Keep gameplay availability, access, inventory grants, unique boss rules, quest completion and rewards server-authoritative. Resolve overlaps on the server. This prototype renders one visual season at a time. Define completion grace periods before linking live gameplay.

An authenticated GET /api/game/seasonal-events/current with Cache-Control no-store returns {"active":null} or the following shape. Use the actual digest and byte count.

```json
{"active":{"id":"christmas","sha256":"<64 uppercase hex characters>","bytes":7442095,"leaseSeconds":360}}
```

Return only eligible, currently active events. Use whole seconds remaining capped at 600, inactive when less than one second remains. Clients refresh after 180 seconds or when their lease ends, whichever comes first. Manual disabling can take up to a refresh interval online. If the status service is unavailable the last good scene expires at the lease deadline. A client that was closed can clear its cache when it next enters the world.

Serve immutable public scenery at HTTPS GET /content/seasons/{SHA256}.irlseason on the same origin, without redirects or authentication. The authenticated status endpoint supplies the trusted hash. Do not embed private information in downloadable art. Staff-only visibility controls presentation, not confidentiality. Clients stream to a temporary file, verify size and hash, validate and decode off the UI thread and use only an accepted scene. Bad packs fall back to core art. Inactive status prunes the dedicated seasonal cache. No core pack or saved reward is removed.

## Verification still needed

Test a real device and Windows side by side with a staging server. Check a staff and a regular account, a scheduled start and end with both clients open, a manual disable, an interrupted transfer, reconnect, reuse after restart, yard and interior transitions, base art recovery and cache use. Confirm holiday content ownership and policies separately before publishing.
