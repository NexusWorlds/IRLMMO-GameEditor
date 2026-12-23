# Furniture & Decorations • Editor 0.71.1

Open **Furniture & Decorations** in the Game Editor. The first visit opens the Starter Cottage with a mix of original and new furniture. Connect the local Android project in Asset Library for the house, yard, Guild Hall and reference art. The sample room never writes to a player's property.

## Cottage collection

![Wall decorations in the Starter Cottage](Furniture-0.71.1/wall-cottage.png)

Preview [Simple](Furniture-0.70.0/Simple.png) and [Artisan](Furniture-0.70.0/Artisan.png) rooms. Compare [original furniture views](Furniture-0.70.0/heritage.png), [new furniture views](Furniture-0.70.0/tiers.png) and [rugs and hangings](Furniture-0.70.0/flat.png). The [sample server export](Furniture-0.70.0/Furniture.server.json) matches the bundled designs. Export again after editing a draft.

There are 75 editable designs and 7 original references. On opening an older library, the workshop adds missing designs from this expansion in memory and keeps matching IDs, edits and room layouts. Save a draft to retain this update. Removing a design after saving the upgrade will keep it removed.

| Filter | What to look for |
| --- | --- |
| Simple collection | Eight plain pieces, including a bench, shelves and a storage trunk, plus three everyday rugs |
| Artisan collection | Eight mid-tier pieces, including a settee, writing desk and pendulum clock, plus six patterned rugs |
| Frostlight collection | A sleigh, potted fir and footstool plus nine new wall designs alongside existing Frostlight items |
| Wall decor category | Two wreaths, a stag plaque, two light strings, greenery, stockings, a star lantern and a tapestry |
| Originals collection | The original chair, table, bed, wardrobe, weapons rack and jewelry stand use four views. The original woven rug keeps its free rotation. |

Choose **Wall decor**, then **Place copy**. Turn on **Footprints** to see the wall guides. Drag the picture itself along the back wall, down to the right wing or onto either side. The arrows switch to another facing with room for the entire piece. For long light strings try the [Expanded Cottage](Furniture-0.71.1/wall-expanded.png). The [Great Hall](Furniture-0.71.1/wall-hall.png) and the other five indoor guild rooms also have guides. Yards have none.

![Festival lights on the left wall and crystal lights on the right](Furniture-0.71.1/wall-lights.png)

Android 725 and Windows 0.0.134 align the hooks along each side wall for Festival lights, Crystal lights and Evergreen garland. Copies and colour variants keep this behaviour when their ID uses the original ID followed by an underscore and a suffix. Other wall art stays upright. Existing rooms need no changes.

Assign **Wall decor** to custom art to use the same automatic perspective. The design uses a single front image, indoor eligibility and a 10 cm deep floor decoration footprint. Set **Wall height** from 95 to 135 cm. The centre setting of 115 follows the height of each wall. The light tab controls the glow separately. Older samples snap in memory when the room opens. Pick up or resize an item if the room has no free space for it. Save the draft to keep changes. Existing player placements only move when edited.

Use Android 724 and Windows 0.0.133 or newer with the matching interiors pack. The six original designs keep their existing item IDs as visual overrides. The old rug stays on its original art path. The server export still contains just the 75 editable definitions. Do not regrant the six original items. See the [server validation notes](Furniture-0.71.0/WallPlacement.md) before staging. Seasonal decorations remain available year-round.

## Try a design

![Lantern in four diagonal views](Furniture-0.69.0/lamp-views.png)

See the [Starter Cottage](Furniture-0.69.0/furniture-lamp.png), [Great Hall](Furniture-0.69.0/furniture-hall.png), [base designs](Furniture-0.69.0/furniture-faces.png) and [starter definitions](Furniture-0.69.0/Furniture.server.json).

1. Click the Sunkeeper lantern in the room. Click each of the four thumbnails above Design. Its views face front right, back right, back left and front left. Each quarter turn changes the visible arm and lantern depth while the base stays put. The stored rotation remains 0, 90, 180 or 270 degrees.
2. Double-click a design or use **Place copy**. Drag to move it on a 5 cm grid. Drag empty space to pan. Use the wheel or the slider to zoom. **Fit** resets the view. **Pick up** removes the selected sample only. The room selector also offers yards, the expanded cottage and Guild Hall rooms.
3. Turn on **Footprints** and **Grid**. The editor flags overlapping solid items, blocked access, incompatible locations and out-of-bounds footprints. Floor decorations may overlap furniture. Actual placement depends on the server.
4. Use **Design** for visual dimensions, lift, rotation and the separate collision footprint. Match the width of an original for scale. Upright keeps a single image vertical. Rotate turns a flat sprite in 15° steps. Directional chooses an upright sprite at each quarter turn. Side images take their width from their aspect ratio at the design height, capped at twice the front width.
5. Click a fabric or trim colour in the large preview. Adjust the range under **Colours** and choose a new colour. Preview it in the room, then create one variant or all eight. A variant gets its own ID and art for each populated facing. Set prices and links separately for each variant.
6. **Rules** holds the placement scope, indoor or outdoor eligibility, layer and optional vendor and recipe links. Links do not create a recipe or open a shop.

## Find and organise furniture

Under **Design**, choose a **Category** or type a new one. Use **Collection** for the theme. A chair can belong to Seating and Frostlight at the same time. Category names stay with the editor draft. Older drafts receive suggestions based on the original item IDs.

Combine a search with category, collection, location and feature filters on the left. **Current room type** checks eligibility for the room you are viewing. **Placed in this room** lists designs already present there. **Lights with glow** includes any design with an active glow, even a fountain. **Lighting** also finds lamps you have switched off. **Reset** clears filters without altering a design or placement.

## Adjust brightness

Open **Light**, choose a glow, then drag **Brightness** or use a preset. The preview and room update together. Off removes the halo and keeps the painted image. 100% is the original strength. 200% doubles the pulse up to full opacity. The setting applies to all copies of the design. Duplicate a design for an independently lit version.

Save the draft and stage client art to include edited brightness in the next reviewed pack. Android 722 and Windows 0.0.131 read the optional brightnessPercent value. The default is omitted to keep existing media unchanged. No extra server field is needed.

## Import and save

Choose **New PNG** for the front. Select each of the other slots and use **Import PNG** under Design. Keep the camera, canvas proportions, base pivot and visual height consistent. Each PNG may be up to 1024 × 1024 and 3 MiB. Missing side images fall back to the front. The seven original items are read-only scale references. Duplicate one to customise a copy.

**Save draft** writes all designs, their art and the sample rooms together under Furniture/Library.furniture.json by default. **Save as** creates a separate library. Use **Open** to return to that library. Preserve item IDs after a design ships.

## Release and server handoff

- **Stage client art** replaces the complete local Android furniture catalogue and saves the previous JSON files under Furniture/Backups. It writes a catalogue and 16 content-addressed sprite pages. Review the media index and checksum, build Android and sync the same sources into Windows. Ship with compatible client versions starting at Android 721 and Windows 0.0.130. The new keys belong to the permanent interiors pack so seasonal rewards can stay on display year-round. Staging does not publish a feed.
- **Export server** writes schema 1 with a furnishings array. Use the exported item ID as itemDefinitionId and iconKey. The file contains definitions and no artwork, room placements or grants. Validate unique IDs, rules, links and pricing before import. Treat blank vendor and recipe IDs as unassigned. Map scope to furnitureScope in snapshots and include placementEligibility, layerType, footprintWidthCm and footprintDepthCm in both JSON and realtime paths.
- The server owns grants, inventory, crafting, vendor offers, guild permissions, protected areas and collisions. Validate 5 cm placement steps, quarter turns for directional assets and the existing 15° steps for flat or upright items. Keep old placements compatible. Previewing large guild pieces does not grant members editing rights.
- First test on staging with a furnished cottage, a yard and a guild room. Place a lantern, rotate it four times, reconnect from both clients and compare position, outline, icon and direction. Verify that storage, mail, doorways, picking up and moving between rooms still work. Stacking objects on tables remains outside this pass.
