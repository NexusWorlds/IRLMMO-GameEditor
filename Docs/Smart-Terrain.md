# Smart terrain in Game Editor 0.74.0

Open Dungeon Editor → Tiles and pick a pack, type and matching set. The buttons appear below the matching set.

- Right-click a map tile to pick up its matching set and brush. The editor checks the active layer first, then walls, floor overlay, floor, shadows and props. A right-click on a generated corner also selects its original material. If two shores share a plain water tile, the nearest distinctive bank or detail decides which set to use.
- Hold Ctrl at the start of a smart terrain drag to lock it to the first horizontal or vertical direction. Hold Shift as well to cut a straight section from a removable material.
- **Smart paint** scatters ground details. Choose a set for its standard mix, or Ctrl-click flat ground thumbnails to restrict the mix to those tiles. **Mix** opens the graphic picker. The circle picks the base tile. Tick any alternatives and set the percentage of cells that receive one. A single selected tile paints uniformly. Imported sheets also allow manual ground mixes.
- **Smart path**, **Smart pond**, **Smart border** and **Smart trim** follow a drag. Choose **Width (tiles)** above the tabs after activating the tool. Widths range from 1 to 32. An even brush extends one extra tile right and down. The outline follows the pointer. Start a new stroke over an existing path to branch, widen or connect it.
- **Select rectangle** lets you drag out an area. The Fill button then shows its dimensions. You can change sets before filling. The existing Tools → Select area command uses the same selection. Repeating Fill reshuffles details. Only the active terrain layer is replaced. Floor overlays require a floor underneath. Smart trim occupies the overlay inside the outline too, so use it before adding other overlay details.
- Shift-drag on supported path and pond sets returns matching cells to the configured base ground. Shift-drag on a smart overlay removes that material. Use Ctrl+Z for the exact previous state or Ctrl+Y to redo. One stroke or area fill is one undo step.
- Click an individual thumbnail for ordinary manual painting. Manual editing and the older stamp and rectangle tools do not automatically rebuild neighbouring edges.

- The **Tiles** tab also offers **Smart wall**, **Stretch span** and **Place as object** when supported. Drag along a stretchable set to repeat its middle section while keeping both ends. Stretched furniture, railings and market stalls remain single movable objects. Bridges keep their existing walkable overlay.
- The **Animate** checkbox controls new animated water placements. Animated water and fountains block movement like their static counterparts. Shift-drag restores the corresponding ground from the selected base palette. Smart shadows use the Shadows layer. Interior shadows draw above walls. Smart cliffs and panels occupy the Walls layer and leave smart walls and their faces intact.

## Starting points

| Pack | Matching set | Try this |
| --- | --- | --- |
| Frostlight | Powder snow, Hearthstone path, Frozen pond | Fill with snow, drag a three-tile road, then cross it with a one-tile path. |
| Grassland | Grass and clearings, Dark grass transition | Fill a lawn, then add irregular planting beds. |
| Frostlight | Pond reflections | Set Mix to 35% for whole reflections in 4 × 4 interior slots. The count rounds up. Choose 0% for plain ice. |
| Grassland | Sandy and grassy shorelines, static or animated | Paint a pond on sand or grass. The brush mixes compatible bank pieces and keeps flowers and rocks in the water. |
| Grassland | Rock faces, grassy cliff rim | Draw connected cliff shapes. Place steps and waterfalls separately. |
| Grassland | Timber bridges | Drag along the span on an existing floor to cross water. |
| Town | Fountain basin and paving, Fountain water shapes | Draw a still or animated basin and choose the mix of ripples and clear water. |
| Town | Market awning and counters | Stretch a stall horizontally. |
| Interior | Railings, railed stairs, bars, long draped table | Drag a counter or table to fit the room, then move it as one object. |
| Interior | Dark wood panels | Drag a panel on the wall layer. |
| Dungeon, Town, Interior, Grassland | Shadow edges and corners | Paint a shadow area. Shift-drag removes it. |
| Town | Cobbled square and corners, Mixed stone and grass path | Fill a plaza and drag a road with the same material to join automatically. |
| Dungeon | Plain purple trim, Carved purple trim | Fill the floor first, then fill an overlay selection to outline it. |
| Interior | Green rug | Drag a runner around a bend. |

Doorways, irregular roof sections, character-sized props, flame and waterfall sequences keep their original stamp, object, effect or manual controls. They lack interchangeable middle sections or complete terrain borders. A custom sheet supports manual ground mixes. Automatic connections require a matching set definition.

Smart connections use a single matching material, palette and resolution. For older three-by-three sets, the editor builds missing shapes from the same local art. Keep the dungeon-assets folder with your drafts. Exports bundle the artwork used by the map. Individual tiles are saved, so details stay fixed on reopening. Brush preferences are local to the current editing session. No new game or server format is required.

