# Frostlight Festival

## Nell Snowcap and the Snowgrounds

Open the updated Default draft in the Dungeon Editor. Select Frostlight Village (frostlight_bellrunner) and check Nell Snowcap, Snowball Marshal, at (17, 20). She stands one tile east and two north of the entrance. Send only the village to Test. Changing that revision ends current village runs and temporarily takes it out of public play. Check the placement in the test release and publish the village in game. Re-enter through Social → Frostlight Festival for matchmaking. The existing Arena 744 R2 server, other two zones, attached arena and festival schedule can stay in place. A schedule-only publication cannot update NPC placements.

Her NPC record controls appearance, name, role and greeting. Keep definition ID adventure.frostlight_bellrunner.nell when moving or editing her. The regular NPC Services list leads to Snowball Fight. The two clients use the same snowgrounds_guide.json for the lesson and matchmaking choices. Players choose their mode before joining a match. The service checks the active event and availability. Standalone test runs can be used to inspect the placement. Check matchmaking in the festival instance.

## The Heart of Frostlight

Open **Frostlight-Daily.draft.json** in Editor 0.77.1 after saving your current draft. In Dungeon Editor, choose Frostlight Village. Santa stands at (17, 12) under the village fir. The NPC uses the newest Santa Hat, Top, Pants, Gloves and Boots in the shared LayerLab pack. In Quests, open **The Heart of Frostlight** to review the three conditions, inventory objective, daily schedule and idol reward. Santa and the quest are local to the village export. The editor can check placement and routes. Persistent inventory and daily claims run on the server.

Accept the daily from Santa, take the trail at (16, 4), open the three forest gifts described below and return through (24, 31). Santa takes one Winterberry Sprig, one Rimeglass Shard and one Solstice Ember and crafts one non-tradeable Frostlight Idol. He counts materials already in your bag. Excess materials stay there. The daily uses the existing per-character midnight UTC reset, separate from Bramble's rotation, with overflow mail enabled and no class level gate. The idol uses the Frozen Starlight inventory art. Save it for the future overworld encounter. No summon action is enabled yet.

Use **IRLMMO-Frostlight-Daily-731.zip** for this draft. Follow its README before sending maps to Test. Four world items are required, including **frostlight.idol**. Publish only missing records after refreshing the snapshot and reviewing the differences. Use Android 731 or newer for conversations on linked maps and Windows 0.0.141 or newer. The previous drafts and server handoffs below remain available for their respective prototypes.

## Frostlight Forest in Editor 0.77.1

Save the current draft, then choose **Open Draft** and load **Frostlight-Forest.draft.json**. In **Dungeon Editor**, select **Frostlight Village** and start **Playtest**. Travel north at **(16, 4)**. The return marker is at **(24, 31)** in the forest. The village market entrance remains at **(10, 11)**. Use Travel to keep progress. OUT ends the run.

The 49 × 37 forest has a suggested level range of 1–5. The two trails around Mirror Lake meet at the northern fir. The forest has its own public room with a soft limit of 20 and a hard limit of 30. Only the village is listed in Finder. Nine ordinary level 2–5 enemies use existing creature profiles. Four herbalism and four mining nodes require profession level 1 and each have three personal charges and a 120-second respawn.

| Reagent | How to unlock the gift | Claim at |
| --- | --- | --- |
| Winterberry Sprig (`frostlight.winterberry_sprig`) | Harvest either Winterberry patch in the west grove or defeat the Grove Snowfinch | (10, 9) |
| Rimeglass Shard (`frostlight.rimeglass_shard`) | Mine either seam in the east quarry or defeat the Quarry Beetle | (38, 9) |
| Solstice Ember (`frostlight.solstice_ember`) | Defeat the Snowmantle Bear at the northern fir | (24, 5) |

The normal minigames and gathering yields still apply. Open each gift for one guaranteed, non-tradeable reagent per eligible party member per run. Travel back and re-enter to check that the gifts stay claimed. There is no daily lockout in this sample. Use the daily draft above for Santa and idol creation. The community world boss remains future content.

### Preparing the server test

Keep the draft private on the editor PC. It includes an editor snapshot. Refresh it against the intended server and reconcile any conflicts. World review should show exactly three new material items for this sample. Preview just those three IDs and verify the item icons before authorizing a world publish. This is a separate live change even when using Test maps.

The three map exports in **IRLMMO-Frostlight-Forest-730.zip** require those items and the existing linked adventure server changes. The source patch is unchanged from **IRLMMO-Linked-Maps-Server-729.zip**. Skip source installation if it is already applied. Otherwise follow the server handoff on the separate GameServer PC. Upload the village, market and forest ZIPs individually at Test stage after checking existing map IDs. Use Android Alpha 0.1.197 (730) and Desktop 0.0.141 to check both routes, party travel, personal grants, cooldowns and reconnects.

### Resource artwork

Mining and herbalism use the shared 192 px resource_node_ore.png and resource_node_herb.png from Android. Automatic markers update on older maps in the new clients. Keep Asset ID empty to use that default in the editor. Custom marker art stays in place. For future replacements keep the dimensions and transparency, verify the media hash change, rebuild the editor and Android packs, sync the desktop content and re-export any maps that need the new embedded atlas.

## Linked village and market in Editor 0.77.0

Save your current draft first. Open **Frostlight-Linked.draft.json** in **Open Draft**, select **Dungeon Editor → Frostlight Village**, then **Playtest**. Walk near **10, 11**, west of the tree, and click the travel marker. In Frostlight Market click the marker at **14, 12** to return. The original village playtest and its collected parcels resume. The **OUT** tile still ends a map run. The paired travel markers move you between maps.

Open **Map → Linked maps → Map settings and links** to see both endpoints. Select a route to highlight the pair. Click one clear tile on each preview to create a two-way link. Leave all four neighbouring tiles clear for the rest of the party. Remove a route through this dialog so both markers are removed. Editing or undoing just one map can leave a broken pair. Validation reports it before export.

Each map can stay private or use public adventure rooms. Set both ends to the same access type. The sample village is the listed entrance with soft and hard limits of 30 and 50. The market is reachable through travel only and uses 20 and 35. The server keeps a party in one room, can use spare seats for friends or guildmates, and keeps rewards, combat and objectives separate between parties. The leader triggers travel. Private linked maps also require a matching access type.

Export each map separately. Use the matching server patch and updated clients before uploading the two format 10 ZIPs. Both maps must be at the same release stage and unlocked for the whole party. This sample reuses the standalone map IDs. Check for existing uploads before replacing a map. The two original drafts have been preserved.

## Festival boss direction

Keep the boss outdoors in the existing community world-boss system. A village NPC will offer a daily quest through the existing quest editor. Players gather or earn simple reagents across the seasonal adventure maps, then use the idol to summon the boss in the overworld. The entire community can join independently of the summoner's adventure room. The daily draft adds Santa and the idol hand-in. The boss encounter and its loot are still to be authored. The three parcels are test objectives.

## Frostlight Village

Open **Frostlight-Village.draft.json** using **Open Draft**, choose **Dungeon Editor → Frostlight Village**, then select **Playtest**. This standalone sample uses the editor's starter catalogue. Save your current draft first and switch back to it for normal world editing.

The Bellrunner leaves at first light. Find the baker's parcel by the cottage, the toymaker's parcel between the stalls and the skater's parcel on the frozen pond. Use WASD or the arrow keys to move. Click a parcel when you are within two tiles. Collect all three in any order, then walk onto **OUT** beside the sleigh on the north trail.

The parcels use the existing quest item pickups, fade transition and required objectives. No quest log entry, rewards, season dates or multiplayer rules are attached. Look under **Map → Reusable prefabs** for the fir and lamps, cottage and woodpile, sleigh landing and market stalls. The four prefabs are saved in this draft.

## Frostlight Market

Open `Frostlight-Market.draft.json` through Open Draft, then select Frostlight Market in Dungeon Editor. The sample uses an empty offline world snapshot. Return to your regular working draft for world edits or publishing. The Frostlight art is available there too.

## Paint a winter area

1. Choose **Frostlight** in the pack selector. The 64 and 128 pixel versions have identical frame positions. Use one resolution per map to keep exports small.
2. In **Tiles → Terrain**, choose **Powder snow**. Click **Select rectangle**, drag across the map, then click **Fill**. The default mix puts details on about 30% of cells. Click **Mix** to change the base tile, tick alternatives and adjust their frequency. Repeat Fill to shuffle the area.
3. Choose **Hearthstone path** and click **Smart path**. Pick a width in tiles above the tabs. Drag, turn and join paths. Use **Smart pond** for Frozen pond. The same brushes can fill selections, including areas narrower than three tiles. Shift-drag with these brushes to return painted cells to plain snow. Undo restores the exact previous tiles. The older rectangular Smart perimeter and individual Junctions pieces remain available.
4. **Hearthstone path** includes snowy paving variations. **Frozen pond** includes **Pond reflections** at a default mix of 35%. Each reflection occupies a complete 4 × 4 patch inside the shoreline, so a rectangular pond needs at least 6 × 6 tiles. The brush rounds up to whole patches. Choose **Mix** and set 0% to fill with plain ice. For an existing pond, refill the selection to change the mix. **Stamp set** is still available for hand placement. Ice is walkable in this study.
5. Choose **Village**, **Woodland** or **Festival**, select a piece and click **Place as object**. Click its top-left cell on the floor. Select and move it as one prop. The full rectangular footprint blocks movement by default, including transparent corners. Avoid covering entrances and exits.

## Scope

The pack uses the editor's Grassland base series under its own Frostlight pack name. Both PNGs are 16 by 16 sheets. The art index and family definitions in Source and App must stay in sync. The art paths are relative to the GameEditor art directory.

The preview is an offline DungeonCanvas playtest render. The green marker shows the starting player and OUT marks the exit. Houses and stalls are scenery. No shop, portal, quest, event schedule or multiplayer rules are attached.
