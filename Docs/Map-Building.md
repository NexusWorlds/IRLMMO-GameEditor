# Building maps in Game Editor 0.82.0

## Travel between maps

Use **Linked maps** to connect two separate places, such as a town and a mine. Each keeps its own layout. A two-way link creates a travel marker at each end. To combine terrain into one larger map, use **Map stitching**.

### Create a link

1. Put both maps in the same draft. **Pull maps** can bring existing releases into the project. Set an entrance on each map and paint walkable floor. The entrance is the starting point for the map. A link has its own arrival area.
2. In **Dungeon Editor**, open the first map and click **Linked maps** on the toolbar. Under **Access and player limits**, use the same access type for both maps. Check **Public adventure zone** on both for shared areas or leave it off on both for private dungeons. Choose **Apply settings** on each map you change. **List as entrance** controls which public zones can be starting points. A connected area can stay unlisted. Arena maps use matchmaking.
3. Click **+ New link**. Click the departure tile on the left. Pick the destination map on the right and click its return tile. A north trail can lead to a south entrance, but the edges do not have to match. The markers can also be indoors.
4. Look for **Clear arrival** on both sides. The ring marks the travel tile. Each party needs a clear centre tile plus its four neighbours. At an edge, the centre sits one tile inland. Avoid corners, exits, walls, blocking props, automatic triggers and enemy aggro. Keep each marker at least two steps from the map entrance. **Suggest safe tiles** previews nearby positions and leaves clear selections alone. Check that players can actually walk to the proposed tiles.
5. Choose **Create two-way link** once. Save the draft and **Validate** both maps. Use **Playtest** to walk up to the marker, click it and come back through the other marker. A party travels together when its leader uses a marker.
6. **Send to Test** and publish each changed map. A new pair or removal affects both maps. Moving only one marker normally changes just its map. A changed test release can end current runs and take a live map out of public play until you publish it again. Schedule-only updates leave map layouts unchanged.

### Move or repair a route

Choose the route in **Linked maps**. The list puts **Needs repair** first. Check the map names, coordinates and messages underneath each map. A problem on the destination side can prevent validation on the departure side. Click a replacement tile on the affected map or preview **Suggest safe tiles**. Check both sides, then choose **Repair link** or **Apply changes**. Save, test and publish the changed maps.

If a marker was deleted, select the surviving route and place the missing end. If a whole map is missing, load it into the same draft first. If both markers were removed, make a new link. **Remove link** asks for confirmation and removes the matched markers without deleting the maps. Undo and Redo group changes to both ends when the matching edit is next on both maps.

## Check and reuse maps

Open **Dungeon Editor → Map** to use these tools.

* **Show connectivity** colours floor tiles from the entrance, or the first clear tile if you have no entrance yet. Green is reachable now. Amber assumes gates can open and portals can unlock. Red marks isolated floor. Pink highlights doorways where opposite sides may be blocked. **Next issue** jumps to each problem. Test amber routes in Playtest to check the actual order of switches, fights and keys.
* **Automatic shadows** casts shadows below and to the right of walls and props. Choose the sources, then **Generate** for the map or a selection. **Update after edits on this map** follows changes until you switch maps or turn it off. **Clear** removes generated shadows and turns off automatic updates. Hand-painted shadows stay put.
* **Replace matching tiles** uses the destination chosen in **Tiles**. Click **Pick source**, then sample the old artwork on the map. Review the match count and preview before **Apply**. Sample a distinctive bank if several pond styles use the same water. **Exact frame only** matches one frame. **Selected rectangle only** limits the operation. Use Flood fill for a single connected patch.
* **Reusable prefabs** saves a named rectangle in your draft. Include both halves of tall walls and complete groups of linked objects. Select the saved thumbnail, choose **Stamp** and click the top-left corner of each new copy on any map in this draft. Press Esc to finish. Each copy has independent links. Deleting a saved prefab leaves placed copies intact.
* **Map stitching** builds a new map from two in the same draft. Choose the connector floor and optional wall style in **Build**. Open the first map, choose **Stitch maps** and select the second map, side, gap and clear width. Click either map to move its connection point. Create the map after checking the route. Both originals stay intact. The new map uses A's entrance, map settings and rewards, B's exit and a blank unlock quest. Both sections play in one instance. The scale must match and each combined dimension must fit within 1,024 tiles. Check objectives, then validate and playtest before exporting.

Open **Dungeon Editor → Build**. The artwork picker uses the same pack, palette and resolution as **Tiles**. Change resolution through **Tiles → Add art → Tile resolution**. Each completed action is one undo step. Ctrl+Z undoes it and Ctrl+Y restores it.

## Try a two-room dungeon

1. Choose **Dungeon** and **Smart room**. Pick a floor, wall style, trim and doorway side. Drag the outside rectangle in either direction. Try 12 × 10 tiles to leave enough floor for props. The status bar gives the minimum for the chosen walls.
2. Draw the second room on clear ground. Each room gets a name and a record under **Rooms**. You can rename it, set fog rules or playtest from there. A doorway is an open passage. Add a gate separately for a locked or scripted entrance. Packs without a matching doorway use an open gap.
3. Choose **Corridor**, set the walkable width and click a clear tile inside each room. Alternatively drag between both endpoints. The preview shows the route, including turns. Escape cancels a pending connection. The route can open smart walls and keeps existing room floors. It avoids placed objects, unrelated named rooms and impassable ground. Leave enough space at each end for the full width.
4. **Wall off empty space** adds side walls where the passage crosses bare map cells. Previously floored areas stay open. For an outdoor path, turn this off or use **Smart path** in Tiles.
5. Set the map entrance and exit with **Tools**. Validate and playtest the route.

## Flood fill

Pick the destination floor under **Build → Flood fill**. Click the material to replace. The fill follows connected tiles up, down, left and right. Different materials, walls and blocking objects stop it. A region of bare map cells can extend to the map edges. To limit the area, select a rectangle first and tick **Limit to selected rectangle** in Build.

For ponds, floor overlays or a custom mix, choose a matching set in **Tiles**, adjust **Mix** and click **Flood fill** there. The Tiles button fills the connected region without the Build rectangle limit. Use **Fill selection** for an entire rectangle irrespective of the materials inside it.

## Decoration brush

Choose **Decorate**, check one or more thumbnails and drag over walkable ground. Density is the chance of trying a placement at each new brush cell. Spacing reserves a margin around the entire sprite. Large props can extend past the brush edge, but their whole footprint must fit on the map. Existing objects and the entrance and exit are protected.

For Frostlight, choose Powder snow, enable **Only on the chosen floor**, then mix little spruces, winterberry bushes and snowy boulders. Try a brush width of 7, 15% density and 2 tiles of spacing. Turn off **Use each prop’s collision** to make new scenery walkable. Each result is a regular movable prop. Check narrow routes in Playtest after scattering blocking props.
