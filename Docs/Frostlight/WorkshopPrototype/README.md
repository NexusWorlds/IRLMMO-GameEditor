# Frozen Toy Factory · Workshop prototype

Game Editor 0.95.1 · local playtest · 64 px cells · conveyor revision 4

## Play the rooms

Open the copy of IRLMMO.GameEditor.exe in **Playtest-R4**. If using the ZIP, extract it into a new directory first. Keep this folder separate from the main editor installation. It contains its own sample workspace and its own Workshop catalogue.

1. Open **Map Editor**, choose **Toy Assembly Hall**, **Bentwood Works** or **Rimeglass Annex**, and click **Playtest**.
2. Walk with WASD or the arrow keys. The turquoise marker is the editor's test player. Stand beside each red lever and click it. Both are required and either order works.
3. Walk through the opened north gate to **OUT**. Stop playtest to switch rooms or edit a layout.

The side openings in the annex are walkable entry points for layout review. Only the south spawn and north exit are registered for this local test. No other maps, travel services or combat encounters are linked.

## Edit the sample

Vertical runs show the top belt between two rails. Horizontal runs expose a row of rollers along the front. Stamp the complete eastbound toy, eastbound gift or southbound toy prefab for a moving line. The train and present stamps in the tile palette are static display pieces. Keep the full prefab together when copying it so the neighboring tiles stay in phase.

The Workshop pack has a Honey oak floor, Timber and stone smart walls, Rime ice overlay, equipment stamps and wall details. The ice brush adapts to eight neighbors. Shift-drag in terrain mode to remove ice and expose the planks. Use the six saved prefabs to reuse complete belt runs, production lines and the inlaid gear. Cargo and arrows advance four pixels per 50 ms, one tile every 0.8 seconds. Trains arrive every two tiles on horizontal runs. Presents and southbound trains arrive every three tiles. The red feeder and green packer are animated props. The toys pass behind each casing at full opacity. Keep both machines anchored to the outer belt cells. The horizontal machine crowns occupy the row above the belt in a prefab. Belts remain solid. Cargo is decorative and has no collision or pickup interaction. The empty line beside the frozen press still runs without cargo.

The local copy autosaves its own edits. For this demonstration leave the server disconnected and avoid Save & Export. Opening or restoring the sample in the primary editor could replace its current workspace. Extract a fresh copy to reset the demo.

## Review files

- **Previews** contains three editor captures at 64 px, a 48-cell stress test at 48 px and a conveyor detail at native resolution, plus a 4.8-second animated GIF recorded from the playtest canvases.
- **Catalogue** contains the proposed workshop-only sheet and family definitions. The two catalogues are standalone samples. Do not overwrite the production catalogues.
- **Exports** contains one editor export per map. These are local review files.
- **Sources** contains two temporary transparent prop sheets. The artist register tracks replacements.
- **Workshop.project.json** records the standalone map and prefab model. **Verification.txt** records playtest and export checks.

## Reproduce the fixture

From the Game Editor repository with .NET 9 Desktop on Windows, build SceneCheck in Release and run the command below. The fixture uses the bundled starter snapshot and its own local artwork cache. It regenerates catalogue, maps, verification, previews and sample data in the prototype folder. It leaves the installed editor and the playtest folders untouched.

```powershell
dotnet run --project SceneCheck/SceneCheck.csproj -c Release -- --toy-workshop Docs/Frostlight/WorkshopPrototype
```

## Artist notes

TF-03-D uses cells 400 to 433 of the Workshop atlas. The four drive wheels each use eight 64 px frames at 100 ms per frame. The last two cells are the upper sections of the horizontal machines. When replacing the temporary art, keep the outer six pixels of the cargo channel opaque in every frame. Check the moving preview for the height of the opening above the front rollers.
