**Current build**  Use the [Phase 6 guide](Phase-6.md) and the main editor. The separate samples below are archived.

# Adventure Journal • Game Editor 0.97.0

## Walk the story

Open the separate Playtest copy and choose **Map Editor**. Use the map picker in the order below. Each layout is independent. Select **Playtest**, walk with the arrow keys or WASD and click a lever from beside it. The status line announces discoveries. Select **Journal** on the playtest toolbar to read them. A playtest remembers its visited linked maps until stopped. It never writes to a player’s archive.

| Map | What to try |
| --- | --- |
| Frostpeak Approach | Follow the road. Walk beside the sealed letter at (9, 22), west of the starting point. Pull both levers. |
| Toy Assembly Hall | Read the dispatch note. Use the west lever and the east lever in either order. |
| Abandoned Production Floor | Cross the wide connecting hall, then open the north gate. |
| Frozen Heart | Take either route around the engine, open the gate and stand on OUT. |

The sample contains twelve editable pages. The rooms still have no enemies or travel links. The last page previews an ending. It grants no pet or other reward. Leave this sample offline.

## Write a story

1. Open a dungeon, adventure zone or event map. In **Map → Storytelling → + Story page**, select a journal book or type a new name. Use the same spelling across maps. Give each page its own reading order. This sorts discovered pages and does not block out-of-order exploration.
2. Write a title, a place or speaker, a short discovery line and the full journal text. The discovery line appears briefly during play. The journal text can include paragraphs and up to 1,200 characters.
3. Choose a trigger. For an area, set its width and height then click its centre on the map. Gold outlines appear only while editing. For switches, gates and enemies, select a placement. For a final dungeon entry use **Dungeon complete**. Shared zones do not have a dungeon completion trigger.
4. Use **Move** to reposition an area, **Edit** to keep its identity, or **Copy** for a new page. Validate after changing objects. Map stitching remaps the second map’s object references and offsets the areas. A stitched map has one arrival and one exit. Review arrival and completion pages after combining rooms.
5. Playtest and check the journal. Use the regular Save & Export process when ready. Assign seasonal availability in Seasonal Events. Keep server 778 and the two new clients together when publishing stories. Test a private revision before making it public.

## Reading and persistence

In **Stats & achievements**, select **Journal**. Refresh to update the current character. Character and Account stay available. The separate **Event Journal** still shows festival rankings and contributions. In the UI Editor, the Progress document includes the Adventure Journal scene, the tab buttons and the page and book templates. The editor shows empty and filled examples together so both can be edited.

The server checks the character’s arrival, position and completion. Switch, gate and enemy conditions read the current instance state. Each character can receive a page once per map and staff/public scope. A late arrival can see an already-open gate. Discovered text is archived as written at first discovery, including after seasonal closure. Editing a page affects future discoveries. No locked page list, client reward logic or new combat assets are included.
