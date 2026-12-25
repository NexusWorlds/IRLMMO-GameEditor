# IRLMMO artist asset register

**Started 23 December 2026** · Android 770 · Windows 0.0.179 · Game Editor 0.95.1

Use this register to hand temporary project art to the artist. New art and audio created by the assistant are temporary by default. Record each new file when created, even if it is a concept that never ships. Keep the original entry when the artist delivers a replacement.

The initial inventory covers 83 images and one sound from selected project folders. File presence and image dimensions were checked locally. This is a partial backfill. A source sheet can contain many designs and an exported file can represent one view of a design. File counts do not estimate illustration count or prove live use.

## Replacement decisions

| Status | Artist action |
| --- | --- |
| Temporary | Prepare replacement artwork. Record the new source and review date before retiring the placeholder. |
| Verify | Confirm origin, current use and replacement scope with Geoff. This row does not attribute authorship. |
| Reference | Consult the original source or crop guide. Count only the artwork still used. |
| Reused | Retain the existing licensed or supplied asset. Record any separate assistant-created overlay on its own line. |
| Planned | No file exists yet. Record the source and each output when produced. |
| Replaced | Record the artist, new source, date and verification on both clients. Retain the old file path for history. |

## Frozen Toy Factory

Two temporary scene concepts were created on 23 December 2026 using the existing `IRLMMO.GameEditor/art/Frostlight/Frostlight@64x64.png` atlas as the visual reference. The interior is now prototyped in the [workshop sample](Frostlight/WorkshopPrototype/README.md). Everything below remains separate from the deployed content.

| ID | Status | Intended use | Handoff notes |
| --- | --- | --- | --- |
| TF-01 | Temporary | [Frostpeak approach and workshop exterior](Frostlight/TF-01-Frostpeak-Approach-POC.png) | Keep the bridge and entrance aligned. Split the facade, doors, cliffs, waterfall, sleigh, tracks and crate into separate pieces. Give the crate closed, glowing and open states. |
| TF-02 | Temporary | [Toy Assembly Hall](Frostlight/TF-02-Toy-Assembly-Hall-POC.png) | Keep the central aisle open. Separate the gear inlay, red gate, wall kit, furnace, benches, presses, levers, belts and cargo. Make snow and ice optional overlays for indoor reuse. |
| TF-03 | Temporary | Machinery and conveyors | Eight frames per belt part at 95 ms, east and south. Preserve solid footprints, 3 × 3 press bases and the two lever states. Cargo is static. |
| TF-04 | Temporary | Rime ice and frozen presses | The ice covers oak without changing collision. Match the warm and frozen 3 × 3 press footprint. Full restoration remains planned. |
| TF-05 | Reused | Buttons | Existing LayerLab Gingerbrute, visual key `pet.gingerbrute`. Preserve idle, walk, attack and emote. No new actor artwork. |
| TF-06 | Reused | Combat actors | Select from existing LayerLab assets only. Record final keys once selected. No new combat artwork commissioned. |

### Workshop prototype files

Paths relative to `IRLMMO.GameEditor/Docs/Frostlight/WorkshopPrototype`. All images were created on 23 December 2026. The generated PNGs are temporary, and the playtest captures are layout references.

| ID | File | Size | Handoff |
| --- | --- | --- | --- |
| TF-03-A | [Machines.png](Frostlight/WorkshopPrototype/Sources/Machines.png) | 1536 × 1024 | Six transparent 512 px cells. Press, furnace, gate, toy bench, presents, frozen press. Generated from TF-02. |
| TF-03-B | [Details.png](Frostlight/WorkshopPrototype/Sources/Details.png) | 1536 × 1024 | Same grid. Train, lantern, crest, switch, garland, crystals. Generated from TF-02. |
| TF-03-C | [ToyWorkshop@64x64.png](Frostlight/WorkshopPrototype/Catalogue/ToyWorkshop@64x64.png) | 1024 × 2112 | Temporary 16 × 33 atlas. Combines the two sheets with procedural planks, walls, pipe, gear inlay, ice, shadows and animation. Keep the indices in dungeon-tile-families.json synchronized. |
| TF-03-D | TF-03-C cells 400 to 433 | 64 x 64 per cell | Temporary feeder and packer housings. Four eight-frame gear cycles at 100 ms. Anchor on the outer conveyor cell. Eastbound machines add one crown tile above. Preserve the opaque casing at the outer six pixels and leave the inner opening clear. |
| TF-04-A | [01-Toy-Assembly-Hall.png](Frostlight/WorkshopPrototype/Previews/01-Toy-Assembly-Hall.png) | 1508 × 1252 | Reference for the four assembly lines and lever spacing. |
| TF-04-B | [02-Bentwood-Works.png](Frostlight/WorkshopPrototype/Previews/02-Bentwood-Works.png) | 1764 × 1380 | Reference for inner corners, service gaps and vertical belts. |
| TF-04-C | [03-Rimeglass-Annex.png](Frostlight/WorkshopPrototype/Previews/03-Rimeglass-Annex.png) | 1636 × 1252 | Reference for side passages and ice trim. |
| TF-04-D | [04-Long-Run.png](Frostlight/WorkshopPrototype/Previews/04-Long-Run.png) | 2340 × 612 | Reference for long wall runs and repeated plank grain. |
| TF-04-E | [05-Conveyor-Detail.png](Frostlight/WorkshopPrototype/Previews/05-Conveyor-Detail.png) | 744 x 464 | R4 editor detail at native scale. Keep the rollers hidden on vertical belts and the cargo clear of the front edge on horizontal belts. |
| TF-04-F | [06-Conveyor-Motion.gif](Frostlight/WorkshopPrototype/Previews/06-Conveyor-Motion.gif) | 744 x 464 | Editor playtest sample. 96 frames at 50 ms per frame. One 4.8-second loop shows eastbound trains and gifts plus southbound trains. |

## Frozen Toy Factory • Phase 4

All entries below are temporary art or review captures dated 23 December 2026. The installed editor reads the atlas in art/Workshop. The package includes copies of TF-03-A and TF-03-B with the three new sheets. Keep the transparent six-slot grids when commissioning replacements.

| ID | File | Size | Contents and replacement guidance |
| --- | --- | --- | --- |
| TF-05-A | [Production.png](Frostlight/Workshop/Sources/Production.png) | 1536 × 1024 | Generated from TF-03-A. Toy shelves, wrapping bench, ribbon dispenser, crates, boiler and console. |
| TF-05-B | [Corruption.png](Frostlight/Workshop/Sources/Corruption.png) | 1536 × 1024 | Generated from TF-03-A. Damaged press, fallen shelf, broken toy, heart engine, chained gate and corrupted gears. Keep the heart centered. |
| TF-05-C | [Approach.png](Frostlight/Workshop/Sources/Approach.png) | 1536 × 1024 | Generated from TF-03-A. Mountain gate, crag, danger sign, window, journal and hopper. |
| TF-05-D | [ToyWorkshop@64x64.png](../art/Workshop/ToyWorkshop@64x64.png) | 1024 × 4096 | 16 × 64 atlas. Prior TF-03 art plus snow, metal, stone, corrupted ice, gate wings, aisle trim, belts and pistons from WorkshopExpansion.cs. Match [Workshop.map-pack.json](../Source/MapPacks/Workshop.map-pack.json). |
| TF-06-A | [00-Frostpeak-Approach.png](Frostlight/Workshop/Previews/00-Frostpeak-Approach.png) | 2276 × 2020 | Event map review. |
| TF-06-B | [01-Toy-Assembly-Hall.png](Frostlight/Workshop/Previews/01-Toy-Assembly-Hall.png) | 2660 × 2084 | Upper workshop review. |
| TF-06-C | [02-Abandoned-Production-Floor.png](Frostlight/Workshop/Previews/02-Abandoned-Production-Floor.png) | 3428 × 2532 | Connecting hall and production lanes. |
| TF-06-D | [03-Frozen-Heart.png](Frostlight/Workshop/Previews/03-Frozen-Heart.png) | 2916 × 2404 | Engine and two side routes. |
| TF-06-E | [04-Long-Run.png](Frostlight/Workshop/Previews/04-Long-Run.png) | 2340 × 612 | Smart wall reference. |
| TF-06-F | [05-Conveyor-Detail.png](Frostlight/Workshop/Previews/05-Conveyor-Detail.png) | 744 × 464 | Machine placement detail. |
| TF-06-G | [06-Conveyor-Motion.gif](Frostlight/Workshop/Previews/06-Conveyor-Motion.gif) | 744 × 464 | 96 frames at 50 ms. Check the overlap on both axes. |

TF-05-D uses top-left anchors. Preserve the visual overhang above horizontal belt drives. Gear drives, corners, junctions, pistons and repaired belts use eight frames at 100 ms. Straight treads advance four pixels every 50 ms. Cargo cycles take 32 or 48 frames. Four center tiles pulse together on the heart engine over ten frames at 135 ms. Ice transitions use 47 normalized masks per surface.

## Replacement notes

- **FL-01** · The two resolutions share a 16 × 16 grid. Preserve tile order, transparency, edge joins and multi-tile silhouettes. Compare both sizes in the Map Editor before export.
- **FL-02 and VI-01** · Pair seasonal and ordinary versions by building suffix. Match ground contact, visual scale and door position. Check seasonal overrides as well as the packaged fallback. Old crop manifests may describe previous versions.
- **FL-03 and VI-02** · Confirm each prop in context. Festival prop 0 is also referenced by the Snowball Fight lobby. Keep village placements clear of NPCs.
- **FL-04 and HO-01** · Check the cuts in `Source/CottageFurniture.cs` and related furniture definitions. Include rotations, wall perspectives and attachment points where applicable. Keep earned furniture available outside the season.
- **FL-05** · Check the background separately from the material and bell icons. Verify the sound's creator and rights before scheduling a new recording.
- **MA-01** · The editor builds a two-cell atlas from the Android images. Ore goes first, herb second. Each cell is 192 × 192. Check the editor, both maps and both minimaps.
- **PO-01** · The profession source is documented as generated in `VILLAGE_PROFESSION_BUILDING_ART_CROP_MANIFEST.json`. Compare the current outputs with the manifest before commissioning replacement crops. Do not assume an older source still matches a current file.

## File inventory

Paths start at `D:\_Projects\IRLMMO`. Sizes are width × height in pixels. The baselines inspected were Android `3f5a0a0` and Game Editor `7f3cddf`. Check the current files before replacing art.

### FL-01 · Frostlight terrain and village atlases

| ID | File | Size | Status |
| --- | --- | --- | --- |
| FL-01-01 | `IRLMMO.GameEditor/art/Frostlight/Frostlight@128x128.png` | 2048x2048 | Temporary |
| FL-01-02 | `IRLMMO.GameEditor/art/Frostlight/Frostlight@64x64.png` | 1024x1024 | Temporary |

### FL-02 · Snow-covered village buildings

| ID | File | Size | Status |
| --- | --- | --- | --- |
| FL-02-01 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_alchemy_v1.webp` | 388x383 | Temporary |
| FL-02-02 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_auction_house_v1.webp` | 400x372 | Temporary |
| FL-02-03 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_basic_equipment_v1.webp` | 392x367 | Temporary |
| FL-02-04 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_blacksmith_v1.webp` | 386x368 | Temporary |
| FL-02-05 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_furniture_v1.webp` | 414x344 | Temporary |
| FL-02-06 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_general_goods_v1.webp` | 388x354 | Temporary |
| FL-02-07 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_home_starter_v1.webp` | 417x378 | Temporary |
| FL-02-08 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_leatherworking_v1.webp` | 385x370 | Temporary |
| FL-02-09 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_profession_hall_v1.webp` | 451x380 | Temporary |
| FL-02-10 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_residence_01_v1.webp` | 354x365 | Temporary |
| FL-02-11 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_residence_02_v1.webp` | 397x385 | Temporary |
| FL-02-12 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_residence_03_v1.webp` | 401x374 | Temporary |
| FL-02-13 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_residence_04_v1.webp` | 390x350 | Temporary |
| FL-02-14 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_residence_05_v1.webp` | 407x361 | Temporary |
| FL-02-15 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_residence_06_v1.webp` | 408x386 | Temporary |
| FL-02-16 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_residence_07_v1.webp` | 409x387 | Temporary |
| FL-02-17 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_tailor_v1.webp` | 388x376 | Temporary |

### FL-03 · Festival props

| ID | File | Size | Status |
| --- | --- | --- | --- |
| FL-03-01 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_prop_0.webp` | 256x320 | Temporary |
| FL-03-02 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_prop_1.webp` | 128x128 | Temporary |
| FL-03-03 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_prop_2.webp` | 64x64 | Temporary |
| FL-03-04 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_prop_3.webp` | 64x128 | Temporary |
| FL-03-05 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_prop_4.webp` | 64x64 | Temporary |
| FL-03-06 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_frostlight_prop_5.webp` | 128x128 | Temporary |

### FL-04 · Seasonal furniture sheets

| ID | File | Size | Status |
| --- | --- | --- | --- |
| FL-04-01 | `IRLMMO.GameEditor/Source/frostlightFloor.png` | 1254x1254 | Verify |
| FL-04-02 | `IRLMMO.GameEditor/Source/frostlightWall.png` | 1254x1254 | Verify |
| FL-04-03 | `IRLMMO.GameEditor/Source/winterSides.png` | 1254x1254 | Verify |

### FL-05 · Festival background, icons and audio

| ID | File | Size | Status |
| --- | --- | --- | --- |
| FL-05-01 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/combat_battleback_frostlight.png` | 887x1774 | Verify |
| FL-05-02 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/icon_frostlight_bell.png` | 192x192 | Verify |
| FL-05-03 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/icon_material_frostlight_frame.png` | 128x128 | Verify |
| FL-05-04 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/icon_material_frostlight_hat.png` | 128x128 | Verify |
| FL-05-05 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/icon_material_frostlight_heart.png` | 128x128 | Verify |
| FL-05-06 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/icon_material_frostlight_scarf.png` | 128x128 | Verify |
| FL-05-07 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/icon_material_frostlight_snow.png` | 128x128 | Verify |
| FL-05-08 | `IRLMMO.Android/app/src/main/res/raw/ritual_frostlight.wav` | audio | Verify |

### VI-01 · Regular village buildings

| ID | File | Size | Status |
| --- | --- | --- | --- |
| VI-01-01 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_alchemy_v1.webp` | 379x378 | Verify |
| VI-01-02 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_auction_house_v1.webp` | 395x366 | Verify |
| VI-01-03 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_basic_equipment_v1.webp` | 387x343 | Verify |
| VI-01-04 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_blacksmith_v1.webp` | 373x356 | Verify |
| VI-01-05 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_furniture_v1.webp` | 404x324 | Verify |
| VI-01-06 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_general_goods_v1.webp` | 376x350 | Verify |
| VI-01-07 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_home_starter_v1.webp` | 408x373 | Verify |
| VI-01-08 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_leatherworking_v1.webp` | 382x351 | Verify |
| VI-01-09 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_profession_hall_v1.webp` | 433x374 | Verify |
| VI-01-10 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_residence_01_v1.webp` | 328x357 | Verify |
| VI-01-11 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_residence_02_v1.webp` | 384x377 | Verify |
| VI-01-12 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_residence_03_v1.webp` | 389x372 | Verify |
| VI-01-13 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_residence_04_v1.webp` | 384x339 | Verify |
| VI-01-14 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_residence_05_v1.webp` | 397x352 | Verify |
| VI-01-15 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_residence_06_v1.webp` | 396x374 | Verify |
| VI-01-16 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_residence_07_v1.webp` | 393x379 | Verify |
| VI-01-17 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/village_building_tailor_v1.webp` | 380x357 | Verify |

### VI-02 · Regular village props

| ID | File | Size | Status |
| --- | --- | --- | --- |
| VI-02-01 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_village_prop_0.webp` | 160x143 | Temporary |
| VI-02-02 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_village_prop_1.webp` | 160x150 | Temporary |
| VI-02-03 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_village_prop_2.webp` | 156x160 | Temporary |
| VI-02-04 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_village_prop_3.webp` | 86x160 | Temporary |
| VI-02-05 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_village_prop_4.webp` | 160x117 | Temporary |
| VI-02-06 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/fantasy_village_prop_5.webp` | 142x160 | Temporary |

### MA-01 · Gathering nodes

| ID | File | Size | Status |
| --- | --- | --- | --- |
| MA-01-01 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/resource_node_herb.png` | 192x192 | Temporary |
| MA-01-02 | `IRLMMO.Android/app/src/main/res/drawable-nodpi/resource_node_ore.png` | 192x192 | Temporary |

### HO-01 · Housing and guild hall source sheets

| ID | File | Size | Status |
| --- | --- | --- | --- |
| HO-01-01 | `IRLMMO.GameEditor/Source/artisanA.png` | 1254x1254 | Verify |
| HO-01-02 | `IRLMMO.GameEditor/Source/artisanB.png` | 1254x1254 | Verify |
| HO-01-03 | `IRLMMO.GameEditor/Source/chairSheet.png` | 1254x1254 | Verify |
| HO-01-04 | `IRLMMO.GameEditor/Source/cottageTurns.png` | 1254x1254 | Verify |
| HO-01-05 | `IRLMMO.GameEditor/Source/crystalSheet.png` | 1254x1254 | Verify |
| HO-01-06 | `IRLMMO.GameEditor/Source/gardenSides.png` | 1254x1254 | Verify |
| HO-01-07 | `IRLMMO.GameEditor/Source/GuildFurnishings.png` | 1254x1254 | Verify |
| HO-01-08 | `IRLMMO.GameEditor/Source/hallSides.png` | 1254x1254 | Verify |
| HO-01-09 | `IRLMMO.GameEditor/Source/homeSides.png` | 1254x1254 | Verify |
| HO-01-10 | `IRLMMO.GameEditor/Source/homesteadA.png` | 1254x1254 | Verify |
| HO-01-11 | `IRLMMO.GameEditor/Source/homesteadB.png` | 1254x1254 | Verify |
| HO-01-12 | `IRLMMO.GameEditor/Source/lampParts.png` | 1254x1254 | Verify |
| HO-01-13 | `IRLMMO.GameEditor/Source/magicSides.png` | 1254x1254 | Verify |
| HO-01-14 | `IRLMMO.GameEditor/Source/RoyalFurnishings.png` | 1254x1254 | Verify |
| HO-01-15 | `IRLMMO.GameEditor/Source/royalSides.png` | 1254x1254 | Verify |
| HO-01-16 | `IRLMMO.GameEditor/Source/stoolSheet.png` | 1254x1254 | Verify |
| HO-01-17 | `IRLMMO.GameEditor/Source/tabletop.png` | 1254x1254 | Verify |
| HO-01-18 | `IRLMMO.GameEditor/Source/weaverRugs.png` | 1263x1246 | Verify |
| HO-01-19 | `IRLMMO.GameEditor/Source/workshopTurns.png` | 1254x1254 | Verify |

### PO-01 · Archived source sheets and references

| ID | File | Size | Status |
| --- | --- | --- | --- |
| PO-01-01 | `IRLMMO.Android/docs/art_sources/frostlight/Village-739.png` | 900x880 | Reference |
| PO-01-02 | `IRLMMO.Android/docs/art_sources/phase_6_7d_5/village_building_sheet_homes_source_v1.png` | 1536x1024 | Reference |
| PO-01-03 | `IRLMMO.Android/docs/art_sources/phase_6_7d_5/village_building_sheet_services_source_v1.png` | 1536x1024 | Reference |
| PO-01-04 | `IRLMMO.Android/docs/art_sources/phase_9_12b_1/village_profession_buildings_generated_source_v1.png` | 1536x1024 | Temporary source |

## New work and replacement history

Use permanent IDs when appending. For animation, include frame size, count, timing and anchor. For sound, record duration, loop points and format. If a source appears in several packs, list the derived files under the same ID. Update the inventory status when a replacement has been reviewed.

| Date | ID | Creator and origin | Source and outputs | In-game use and technical notes | Status and verification |
| --- | --- | --- | --- | --- | --- |
| 2026-12-23 | Initial inventory | Mixed historical sources | See inventory above | Local file and image size check | Authorship and deployment remain open where marked Verify |
| 2026-12-23 | TF-01 | Assistant image generation using FL-01 | `IRLMMO.GameEditor/Docs/Frostlight/TF-01-Frostpeak-Approach-POC.png` | 1536 × 1024 RGB PNG, static exterior concept. Star and cog motif marks the entrance. | Temporary. File decoded and dimensions verified. Awaiting visual review. |
| 2026-12-23 | TF-02 | Assistant image generation using FL-01 | `IRLMMO.GameEditor/Docs/Frostlight/TF-02-Toy-Assembly-Hall-POC.png` | 1536 × 1024 RGB PNG, static interior concept. Working and frozen machinery share a silhouette. | Temporary. File decoded and dimensions verified. Awaiting visual review. |
| 2026-12-23 | TF-03-A to TF-04-D | Assistant image generation, procedural tiles and editor captures | Workshop prototype files above | Three maps, six prefabs. Source layout in SceneCheck/WorkshopArt.cs and SceneCheck/ToyWorkshop.cs. | Native editor playtest verified offline. No client or server release. |
| 2026-12-23 | TF-03-C, TF-04-A through C, TF-04-E | Assistant revision in SceneCheck using the existing prop sheets | Workshop atlas and R2 editor captures | 64 px belts, eight frames per 760 ms. Vertical rails hide rollers. Cargo cells 86 to 89 include contact shadows and sit within the belt surface. | Temporary. Clearance checks and offline editor playtests passed in all three rooms. |
| 2026-12-23 | TF-03-C, TF-04-A through C, TF-04-E and F | Assistant animation of existing Workshop props in SceneCheck | R3 atlas, map captures and GIF | 64 px. Treads advance every 50 ms in 16 steps. Train and gift shadows follow the deck anchors in cells 86 to 89. Moving strips use 32 or 48 frames. Replace the original sheets and rebuild to keep the slices aligned. | Temporary. Checked full cycles for rail clearance and tested the room gates offline. |
| 2026-12-23 | TF-03-C and D, TF-04-A through C, TF-04-E and F | Assistant procedural casings and editor captures | R4 atlas and Workshop previews | Red feeder and green packer mask a continuous moving load. Separate gear frames and crowns come from WorkshopArt.Housing. | Temporary. Seven working lines checked for fully opaque travel and covered ends. Reopened all three rooms in the isolated editor. |
| 2026-12-23 | TF-05-A through TF-06-G | Assistant image generation, procedural artwork and editor captures | Phase 4 files above | Workshop pack in Game Editor 0.96.0. | Temporary. Local editor and Windows package checks passed. Android device review and live testing remain open. |

## Phase 5 • Adventure Journal

No new illustrations, combat art, avatars, pets or audio. The journal uses the existing Progress layout and its panel and text styles.

| File | Purpose | Artist action |
| --- | --- | --- |
| [Adventure-Journal-Windows.png](Frostlight/Workshop/Adventure-Journal-Windows.png) | Cropped Windows 0.0.180 offline capture with example story rows. The playtest ZIP contains the same capture. | Reference only. No replacement asset. |
| IRLMMO.Desktop/Client/bin/Release/net9.0-windows/smoke-adventure-journal.png and smoke-adventure-journal-empty.png | Generated full-screen Release fixtures | Recreate with the desktop self-test. |
| Journal320.png, Journal740.png and Journal768.png | Temporary UI Editor preview captures in the isolated test folder | Recreate with the workshop editor check. |

## Phase 6 • Frozen Toy Factory

No new image files, combat art, animation frames or pet atlas entries. The merged map reuses ToyWorkshop@64x64.png. Buttons has independent ownership and shares pet.gingerbrute and companion.pet.gingerbrute. Replacing that shared sprite also affects Gingerbrute. For unique future artwork, change the Buttons mapping only.

| Placement | Reused LayerLab visuals |
| --- | --- |
| Snowbound Teddy and Wind-up Scout | enemy.bear.white, enemy.beetle.ice |
| Winders, clamps, inspectors and Captain Ratchet | enemy.beetle.iron, enemy.crab.iron, enemy.dragonfly.bot, enemy.skeleton.soldier |
| Sorters, furnace and the Remaker | enemy.crab.iron, enemy.fly.iron, enemy.fairy.lamp, enemy.beetle.ice, enemy.beetle.iron |
| Threads, echoes and the Wish That Stayed | enemy.jellyfish.ice, enemy.bear.white, enemy.fairy.lamp, enemy.octopus.ice |
