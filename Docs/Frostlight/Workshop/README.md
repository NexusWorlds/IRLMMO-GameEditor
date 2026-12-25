**Current build**  Use the [Phase 6 guide](Phase-6.md) and the main editor. The separate samples below are archived.

# Frozen Toy Factory • Workshop pack

Game Editor 0.96.0 • Phase 4 • 64 px tiles

## Walk the four samples

Extract the ZIP into its own folder and open `Playtest/IRLMMO.GameEditor.exe`. This copy autosaves separately. In **Map Editor**, choose a map and select **Playtest**. Use WASD or arrow keys. Stand beside each red lever and click it. Either order opens the northern gate. Walk to OUT and stop playtest to choose the next sample.

| Map | Size in tiles | What to check |
| --- | --- | --- |
| [Frostpeak Approach](Previews/00-Frostpeak-Approach.png) | 35 × 31 | Follow the stone road between the drifts. The sealed letter and warning signs are visual story cues. |
| [Toy Assembly Hall](Previews/01-Toy-Assembly-Hall.png) | 41 × 32 | Walk the brass-trimmed aisle between the red feeders and green packing machines. |
| [Abandoned Production Floor](Previews/02-Abandoned-Production-Floor.png) | 53 × 39 | Follow the 16-tile-wide connector past the belt and piston samples. |
| [Frozen Heart](Previews/03-Frozen-Heart.png) | 45 × 37 | Try both routes around the pulsing engine. The side openings are for checking sight lines and scale. |

These are separate demonstration layouts. The mountain is an Event map. The interiors are Dungeon maps. Each main route, entrance and opened gate has at least eleven clear tiles across. The samples have no combat, rewards, automatic travel or live event assignments. Keep this demonstration copy offline.

For additions, use **Build → Corridor → Clear width in tiles** or **Map stitching → Clear width**. Both accept 1–16 tiles. Set 11 for the gates and 16 for a broad connecting hall. Allow space for the full width at each end and on bends.

## Build with the pack

1. Choose **Workshop** from the Map Editor art packs. Use **Build** for the floors, smart walls and decoration brush. The two ice brushes sit over the base floor. Erasing ice exposes that floor.
2. Under **Map → Reusable prefabs → Draft and built-in prefabs**, pick a Workshop entry. Click **Stamp**, place its top-left corner and press Esc when finished. The 14 presets include four 11-tile gate assemblies with paired switches. A stamp includes its floor. Check the replacement preview before placing it over existing artwork.
3. Use complete moving-line prefabs for the cargo. The horizontal machines include a crown one row above the belt. The red feeder and green packer cover the ends. Static display trains and gifts are also available. Save a selection under a new name to make your own version.
4. For single belt pieces, keep **Animate** checked on the first frame. Straight runs support four directions. Turns and junctions are visual tiles. Cargo follows the prepared straight runs only. Running, stopped, frozen, damaged and repaired variants are selectable artwork. The playtest does not simulate cargo routing, repairs or player transport.
5. Use **Seasonal Events → Maps & entry** to associate finished maps with the festival and select **Seasonal**. Keep the village as the shared festival entrance. The test entry used in offline validation is confined to the fixture.

## Packaging and art

The installed editor reads `MapPacks/Workshop.map-pack.json` and `art/Workshop/ToyWorkshop@64x64.png`. A map carries the referenced atlas through the normal authored map package on Android and Windows. The seasonal definition controls access. The optional village and housing texture archive and the combat resource pack are unchanged.

The atlas is 1024 × 4096 pixels. Preserve the 64 px grid and published indices when commissioning replacements. The five source sheets contain six 512 px cells each. The project artist register tracks temporary assets and animation timing. The catalogue and exports are reference copies. Do not replace the main editor's base catalogues with the demonstration catalogues.

## Reproduce offline

From the editor repository run `dotnet run --project SceneCheck/SceneCheck.csproj -c Release -- --toy-workshop Docs/Frostlight/Workshop`. This rebuilds the reference catalogue, samples, captures and offline exports. Copy the reviewed manifest to `Source/MapPacks` and its matching PNG to `art/Workshop` before a new editor build. The generator leaves installed workspaces alone.
