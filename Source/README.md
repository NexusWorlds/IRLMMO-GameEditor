# IRLMMO Game Editor 0.13.9

## Finding World Bosses

In **Enemies**, set **Rank** to **World Boss Raid**, or search for **Cinderback**
or **Hollow Marshal**. The catalogue displays each raid name.
The underlying creature name remains visible in **Profile** and is searchable.

## Sync after applying changes

Export produces a changes file for review. After applying a patch on the
GameServer, use **Connect to server > Pull current content**. The Editor compares
the saved draft with the fresh snapshot. Changes already reflected in the
snapshot disappear from the next content export. Compatible edits carry
forward. If both changed the same value differently, the new draft uses the
server record and the previous draft keeps the proposal for review.

New NPCs and non-world-spawning enemies placed only in a dungeon travel with
the dungeon ZIP. They do not appear as additions in the general content export.
Changes to existing server actors still appear in **Review changes**.

## Enemy presets

In **Enemies > Stats**, choose a **Difficulty template** and select **Apply template**.
Templates use the enemy's existing level curve and archetype as the baseline.
Use **Advanced settings** to adjust the applied encounter multipliers. Pull a server
snapshot to see the level and raid-size previews.

| Template | Encounter | Starting group | Health multiplier |
| --- | --- | --- | ---: |
| Roadside | Regular world encounter | 1 player | 1× |
| Vanguard Elite | World Event or World Dungeon enemy | 3–5 players | 3.2× |
| Dreadlord | World Event Boss | 3–5 players | 6× |
| Nightmare | World Dungeon Boss | 3–5 players | 8× |
| Cataclysm | Instanced Dungeon Boss | 5 players | 11× |
| Worldbreaker | World Boss | 10+ fighters, level 48+ | 30,000 HP + 25,000 HP per fighter |

The smaller tiers are starting values for playtesting. Worldbreaker uses the
Marshal's roster health curve, including 280,000 HP at ten fighters. The encounter
template keeps existing level, rank, combat role, loot, and spawn settings.

For a dungeon playtest, select an enemy placement and use **Stat template >
Apply to placement**. This writes the placement's existing difficulty and
advanced multipliers. The Worldbreaker template lives in the creature editor
because its health depends on a raid roster.

In **Enemies > Abilities**, select a category and **Add preset**. The list
combines built-ins, enemy abilities from the baseline snapshot, and new drafts.
Beasts open on Melee. Select **All** to browse the full list.

Open **Advanced > Mechanics Editor** to add preset rules for elites, event or
dungeon bosses, and world bosses. A preset adds any linked ability or phase it
needs. Summon presets ask which creature to spawn. Adjust the rules before
saving and exporting the changes.

Creature stat drafts, ability assignments and mechanic rules use the
change-set export and server review workflow. The **Server rules** tab continues
to show descriptions of the encounter rules published by the server.

## Enemy loot

In **Enemies → Loot**, choose **Group Roll** or **Everyone** for each item drop.
Group Roll is the default for new drops and existing drafts. The drop chance is
checked once per row. On success, the rolled quantity goes to one eligible player
with Group Roll or to every eligible player with Everyone. Use **Required quest**
for quest items that should only drop for players with a particular quest active.
Those drops are personal, regardless of the distribution setting.

For Cinderback and the Hollow Marshal, pull a fresh Staff Portal snapshot.
Each boss's **Loot** tab shows the standard and Ascendant weapon pools, the pet
cage pool, weapon chance, gold and distribution. Export edits through the normal
content changes flow to apply the reviewed settings on the server.

## Dungeons

In the **Dungeon** inspector, enter the Wanted Board description and choose an
**Unlock Quest**. The quest must already be published to the GameServer. Every
member must turn it in before the dungeon appears for their party. The recommended
level range appears on the Wanted Board. A blank Unlock Quest keeps the dungeon
private. Export the dungeon as a ZIP for the GameServer installer.

Use **Undo** and **Redo** above the map or press **Ctrl+Z** and **Ctrl+Y** (**Ctrl+Shift+Z** also redoes). A brush drag, smart wall stroke, or stamp is one edit. Each dungeon keeps its own last 50 edits in the open draft, and text fields keep their usual typing shortcuts.

Open **Dungeons** to create a blank map or load **Gate Workshop**, a small layout with a working lever and gate. Each map supports up to 256 by 256 tiles. The Dungeon tab sets tile size, the recommended level range and party size, a target run time, and fixed gold, XP, and item rewards. The recommended range will guide players while higher-level characters can still enter.

Choose a map and click **Delete dungeon** to remove it from the current draft. The confirmation names the selected dungeon and defaults to **Cancel**.

- **State artwork and transition** is available on gates, switches and props. Assign closed and open sprites, or use an instant swap, a slide, or a frame sequence. Preview open and close on the map. On blocking gates, **Walkable after opening (%)** controls when the collision is released.
- In **Rules**, choose **Player walks onto object** to make a pressure plate or another step trigger. Pick a walkable placement and an action. The rule repeats on re-entry and stays quiet while a player moves within the same footprint.
- Use the **Vertical offset** slider in **Animated objects** before placement or in **Selection** afterward. It adjusts the artwork in 0.01-tile steps from one tile up to one tile down. **Looping flame** starts at **½ tile down**. Adjusting a placed flame updates the map as you drag.
- **Validate** checks progression and can identify a gate that blocks access to its own switch or an encounter the simulation could not clear. While playtesting, **Jump to…** moves to an entrance, checkpoint or named room and saves the current run state there. Stepping onto a checkpoint also saves the run. **Restart checkpoint** restores that state and **Rule log** shows the rules that fired or waited for a prerequisite.
- Open **Rooms** and drag to select a map rectangle. Name the selection and jump to it later, or copy or move the area as one undoable edit. Copies include layered tiles, complete placements and rules wholly within the selection. Moving keeps existing links and moves any entrance or exit in the selection. Room labels stay in the draft.
- Placement validation reports the failing tile and layer. If you painted room floor artwork on **Walls**, select just the interior with **Rooms → Select area by dragging**, then choose **Move Walls tiles to Floor**. This keeps the artwork and uses the Floor layer's collision. Undo reverses the move.

- Choose Floor, Walls, or Props. Pick a tile on the **Tiles** tab and paint with one of three brush sizes. Use **−**, **+**, or the mouse wheel to zoom the map. **Fit map** shows the full layout. Drag with the middle mouse button to pan.
- Choose **Thumbnail size** on the **Tiles** tab to change the tile grid. A separate preview shows the selected tile. Drag the divider beside the palette for more room. Use the **Tools** tab for entrances, exits, and object placements.
- Floor is walkable by default. Wall and prop tiles block movement by default. Select a tile on its layer to change **Blocks movement** or restore the layer default. **Show tile collision** highlights blocking tiles.
- The tile picker packs adjacent atlas pieces together in the sidebar. Turn on **Source layout** to see the original spacing. **Expand picker** fits the window to the full current tileset and displays neighboring tiles edge to edge. Drag across tiles from any matching set and click **Use selection** to make them a stamp. Click a single tile to return to normal painting.
- **Artwork** lists the base colors. Find matching shadows and effects under **Type**, or use the **Animated objects** tab for complete effects. Change the image resolution from **Add art → Tile resolution**.
- **Town** includes the front-facing stone wall brush, adjustable cobbles, pavement and fountain basins, plus assembled wells, stalls and lamps.
- **Grassland** includes fences, dirt, shoreline and cliff perimeters, and stretchable timber bridges. Paint terrain first, then choose a direction in Woodwork and use **Stretch span**. The bridge deck sits over the terrain and carries movement across water.
- Choose **Shadows** while browsing a pack's main artwork. It uses the shadow sheet for that pack and resolution and paints on the separate nonblocking Shadows layer.
- **Dungeon** includes the assembled north and south stone doorways, stairs and props, and adjustable inlays and pits. Border-only decorations leave their centres clear.
- The Tiles tab organizes all 48 Dungeon, Grassland, Interior, and Town sheets by pack, artwork, type, and matching set. The local editor reads the four packs from its art folder or your project art folder. On another computer, use Add art → Locate art packs to point the editor to your licensed copies. For new standalone images or tilesets, use Add art → Import. Custom imports are copied into dungeon-assets.
- Use Stamp set on an assembled family to preview it and place the pattern from its upper-left tile. Pick any thumbnail to return to single-tile painting. In matching wall families such as Capped stone perimeter, choose Smart wall and drag. The dungeon stone and Town Interior timber brushes place both rows of the wall with matching inside and outside corners. In the Interior pack, choose Walls, then Timber beams and room corners for full-size walls or Wood trim perimeter for the thin inset edging. Erasing either half of a smart wall segment removes that segment and updates nearby pieces. Opening a map updates older smart stone walls and keeps manually placed tiles.
- Use the **Animated objects** tab to place looping fire, water, waterfalls, and fountains as props. Each part of an assembled effect stays synchronized when you move the prop. The fire, water, waterfall, and fountain sheets also contain looping tiles. Keep Animate selected and paint or stamp the effect. Turn Animate off for a single frame. Animated tiles and props play in the editor. The dungeon export stores their exact atlas indices, frame order, and duration for the game importer.
- In the Interior pack, choose **Green rug → Smart perimeter** and drag a rectangle. The brush picks the four corners, repeats the sides and fills the centre. Place it over existing floor. The rug is stored on the Floor overlay layer with walkable collision by default.
- Under **Doorways**, choose North, South, East or West wall doorway and click **Stamp set**. The six tiles paint on the Walls layer, and the centre gets a walkable threshold.
- Choose a matching set under **Stairs and railings**, **Bar counters** or **Furniture**. **Place as object** places the art as one prop. Use the Selection tab to move the assembly or toggle its collision. Railed stairs and bar returns use the arrangements from the supplied sample.
- Use the Enemy, NPC, and Quest pickers to search existing content by name or ID, or create a draft record. Open the linked record from the inspector to open its full editor. Place switches, gates, props, and checkpoints from the toolbar.
- Select an enemy to set its placement name, fixed level, difficulty, scale, aggro, and starting disposition. The preview applies the synced level curve, the difficulty preset, and then your advanced overrides. If the snapshot lacks the selected level, the editor shows available source stats and labels them accordingly. The red ring shows the aggro radius.
- Copy a selected enemy with **Ctrl+C** and place an independent copy with **Ctrl+V** and a click. **Save as dungeon preset** adds that setup to the enemy picker for the current dungeon. Presets stay in the draft. Each copy can have its own name and encounter.
- On the map, use **Select** and **Ctrl+click** to pick enemy placements, then open **+ Encounter**. The **Encounters** tab can also pick members by name. Pulling a hostile member normally starts a fight with all living hostile members. Choose **Dungeon rule only** for an encounter triggered by a switch, a dialogue reply, or another event.
- In **Rules**, use **Start encounter** to launch a fight and **Encounter defeated** to react after every member is defeated. Existing individual defeat and defeat-group rules are available. Rules can also open, close, or toggle a gate, move a prop, or change disposition.
- Validate checks map bounds, collision at the entrance and exit, art, references, rule targets and an estimated route. Playtest from the entrance, or select a checkpoint before starting there. Use arrows or WASD and click a nearby object to interact. Resolve fight simulates a victory so you can test progression.
- Export dungeon packages the map, rules, placements, rewards, linked records, used artwork, and integration instructions. Authored layouts and the preview are editor features. The game and server need an importer and runtime support to run these packages with the regular 2D UI and combat system.

## Server cache, drafts, and combat stats

Install the matching Staff Portal update before pulling enemy ability effects and encounter rules.
The editor keeps the last complete response in App\cache\server-snapshot.json
and shows the last successful sync time in the footer. Use **Open cached
content** from the connection window when offline.

Drafts autosave in App\drafts by default, with the current record's pending
changes saved separately so **Revert** still works. The latest draft opens
at startup. Use **Save draft as** for another draft. A pull of a different
revision opens a new draft when the active one contains game edits.

In **Enemies & Bosses → Stats**, edit the six level 1 attributes in the
**Draft** column. Derived combat stats and the chart update as you type.
**Late-game growth** multiplies the natural attribute gains at level 50
and keeps level 1 steady. The chart compares the current snapshot and
your draft with whole-number axis labels, or percentages for mitigation. Direct overrides and raid health inputs are under
**Advanced settings**. Hover over any advanced field for its inputs and units. Use **Export changes** to prepare changes for
application to the game.

## Start the editor

1. Extract the full ZIP into a fresh folder under your IRLMMO project folder. Keep your existing .draft.json files.
2. Run App\IRLMMO.GameEditor.exe. The app uses the 64-bit .NET Desktop Runtime 9 or a compatible newer runtime.
3. Open Field Herbalist and choose Dialogue Editor, or open Herbal Beginnings under Quests and choose Advanced Quest Editor. Open Furniture Merchant → Shop to follow an offer to its item and choose an icon.

## Work on the canvas

- Click a bubble to edit it in the Inspector. Drag the body of a bubble to move it.
- Drag from the right dot of one bubble to the left dot of another. You can also click an output dot and then click the destination bubble. Press Esc to cancel a connection.
- Drag empty space or use the middle mouse button to pan. Scroll to zoom. Use Fit to frame the whole graph and Tidy to rearrange the bubbles.
- In Dialogue, add NPC lines and player replies. Select an NPC line and press Set start to make it the entry. Play opens the conversation preview. Select a reply to open a linked quest or disconnect its destination.
- In Quests, add conditions, objectives, and rewards. Select a bubble to set its fields and review or disconnect outgoing links. Check flow highlights missing connections and invalid paths.

## Story dialogue and private storyboard

- Open **Dialogue Editor** in the sidebar for scenes that stand on their own. Create a new dialogue, choose **New character introduction**, **Major event**, or **Manual**, then open the dialogue graph. Major events use a stable event key. Add story lines with speaker names, connect player replies, choose a start, and preview the scene. Save the record to include it in change exports.
- Open **Storyboard** and add story beats, quests, NPC dialogues, or story dialogues. Drag connectors to plan relationships and progression. Select a dialogue card to link to a specific line, or use the scene's entry line. Use the open link button to jump to the content.
- **Save draft** keeps your storyboard cards, links, and layout in the draft. Change exports include the authored story dialogues. They exclude the storyboard and its planning notes. Story dialogue triggers are authored data for server and client integration.

## Work with NPCs and quests

NPCs and Quests use the same edit-card and catalogue layout as Items & Equipment. Search matches within the record name, ID, or description.

- For NPCs, narrow the catalogue by **Type** and **Mentor**. The Profile tab lets you set those labels explicitly. The Placement tab accepts an area, a landmark or scene anchor, instructions, and optional GPS or local X/Y pairs. You can add several entries for the same NPC.
- For quests, narrow the catalogue by **Quest type**, **Class**, and **Profession**. Existing class requirements and class or profession unlock rewards can supply those filters. Use the Details, Requirements, Objectives, and Rewards tabs to edit the quest.
- Open **Dialogue Editor** or **Advanced Quest Editor** to work on a graph in a separate window. Close the graph window and use **Save** on the card to apply the staged changes to the working draft.
- Placement instructions and coordinates are included in the exported NPC record. They can be resolved against the server's world data during integration.

## Work with items

Items & Equipment has an edit card on the left and a sortable item catalogue on the right. Search matches any part of an item's name, ID, or description as you type. The Category and Equipment slot filters can be combined with search.

- **Save** applies the current item's edits to the working draft.
- **Revert** restores the current item's last saved values. For a new item, it discards the unsaved entry.
- **New Item** opens a blank item card. The item appears in the catalogue after you save it.
- **Save draft** writes the full working draft to disk, including the changes for the currently open record.

## Choose icons

The icon picker shows thumbnails from your local IRLMMO.Android project's drawable files. The editor looks for that project alongside this one and can also prompt you to locate it. If an item's type suggests a category such as weapons, the picker starts there. Switch to All icons at any time. Search filters as you type, and double-clicking a thumbnail applies it.

The LayerLab outfit preview uses the local Android project's avatar assets. Open Appearance → Locate Android project if necessary. The preview shows a static pose. In Appearance, use the arrows on either side of a selection to cycle through the options. Hold an arrow to move through several options, or open the dropdown to jump directly to one.

## Work with enemies and bosses

Open **Enemies & Bosses**. Use the NPC-style split view to edit a record on the left and search or filter the catalogue by rank, faction, and disposition on the right.

- **Profile** contains identity, rank, faction, disposition, and profile keys.
- **Appearance** browses local Android creature sprite keys and shows the first frame of the selected pose.
- **Stats** and **Placement** cover combat values, optional scaling, world spawn settings, and placement instructions.
- **Abilities** defines targeting, telegraphs, timing in milliseconds, priority, and effects. **Loot** links drops to item records and tracks XP and gold.
- **Mechanics Editor** opens phases and ordered When / If / Do rules. Referenced ability and phase IDs are checked when saving and exporting.

Enemy changes export as **enemy** records for game integration. The archived starter entries show existing names and asset keys. Server combat policies still determine the active encounter behavior.

## Connect through the Staff Portal

Choose Connect to server, open the Staff Portal, and create a one-time key on the Game Editor connection page. Paste the key and pull current content. A new key is needed for each refresh. Save any current draft edits before switching to the new server baseline.

## Drafts, snapshots, and exports

Save draft keeps your content edits and bubble positions. Drafts from 0.1.0 can still be opened. Open snapshot reads the version 1 JSON structure shown in Source\starter-content.json. The built-in snapshot comes from archived source.

Review changes checks content before export. An exported .changes.json file carries before-and-after values, authored quest connections, and source locations. Canvas coordinates stay in the draft. Quest connections are authoring data for review and integration. Live GameServer sync and execution of custom quest connections require server integration.

## Build from source

From the extracted folder, run this with the .NET 9 SDK:

dotnet build .\Source\IRLMMO.GameEditor.csproj -c Release

## NPC dialogue

Edit **Greeting** on the NPC card under **Profile**. Open **Dialogue Editor**
to view and edit conversation graphs. For NPCs with published chapters,
use the chapter selector to choose the graph. Chapter edits can be saved to
the current draft when closing the dialogue window.

## Export handoffs

Open the record's instructions for the changed field paths, scope,
destination, and verification step. Server targets include the file and
symbol plus database identifiers where available. Instructions marked
review flag fields that still need a runtime implementation decision.
