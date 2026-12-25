# Frozen Toy Factory • Phase 6

Use **Map Editor → Frozen Toy Factory → Playtest** in the main Game Editor 0.98.0. The local working draft contains one editable 78 × 163 dungeon, four locations, three 11-tile-wide connectors, 18 enemies in ten encounters and twelve Journal pages. The first four sample maps and standalone copies are historical. The current map uses the existing workshop atlas. The village remains the festival entry. No content has been published.

The proposed 30-minute duration and combat balance await a timed multiplayer run. Five seats include a tank and a healer or support, with at most four assistants. Recommended levels are 1–50. Combat sync uses level 50 for class growth, development and enemy and assistant levels. Equipment, weapon damage and flat passive and temporary modifiers scale by (target level + 10) / (actual level + 10). Percentage bonuses keep their rates. Learned talents and loadouts use the player's own class. No character level or ability is granted.

| Location | Route and encounter |
| --- | --- |
| Frostpeak Approach | Read the trail marker and look for Pip's envelope west of the path. Clear the scouts and pull both levers. |
| Toy Assembly Hall | The west lever releases the winders. The east lever and their defeat unlock the inspection crew. Captain Ratchet alternates single hits with a volley and a heavier salute. |
| Abandoned Production Floor | Use the east lever and follow the sorters into the night shift. The west lever and both groups unlock the Remaker. The press vents heat and casts Emergency Repair every fourth action. |
| Frozen Heart | Use the east and west levers and defeat the two waves. The Wish That Stayed accelerates below 35% health. Open the last gate by defeating it and walk onto OUT. |

**Map settings** holds the sync level, repeat token amount and first-clear reward. **Encounters → Edit encounter** sets the previous group, switch, required completion and solo rotation. A released wave appears on the floor and uses normal aggro or manual engagement. Map playtest simulates wins and never grants items. Server combat executes the timed casts. Story cues and the Journal remain in the existing tools.

**Rewards** default to 20 Frostlight tokens per human reaching the exit on each eligible clear. Buttons' Present is awarded only on that character's first published clear. Open it to add Buttons. It uses the existing Gingerbrute animation and icon with distinct ownership. Test and Pre-Release runs do not award either. Review the pending seasonal edit and the two new item references after installing 779. Refresh server data before attempting to create world records already provided by the patch.

**Delivery** requires Adventure Journal 778 then Factory 779 on the GameServer PC. The client baselines stay Android Alpha 0.1.238 (771) and Windows 0.0.180. No new resource packs or shared UI definitions were needed. Check the installer README for the live test plan.

## Verification

Release build passed and the main working draft reopened. All six earlier maps, the snapshot baseline and the original working records compared equal after removing the additions. The normal export produced an archive with the atlas and linked records. The route simulator reached the exit. Each connection passed all eleven lanes. Missing wave access was checked before unlocking, and cycles were rejected. The server layout reader loaded the export with the 20-token value and distinct present. Isolated checks exercised 30 class and level combinations, three rotations, the pet alias, and SQLite receipt behavior including a repeated clear, rollback, two characters and two runs. Rehearsed installer preflight on the expected files, an already updated set and a modified source. The full API/Admin build, PostgreSQL transaction, mail redemption and live gameplay are pending on the GameServer PC.

The editable map and two draft items are also recorded in Factory.project.json and Factory.items.json for source control. The main draft is the working copy. The previous draft and editor files are backed up under Backups/BeforeFactory0980-20261223-140054.
