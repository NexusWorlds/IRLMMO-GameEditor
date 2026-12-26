# IRLMMO Game Editor 0.108.0

The editor shell, controls, tables and UI previews use the website's navy gradient and gold trim. WebsiteTheme.cs is shared with Windows 0.0.212 and mirrors Android Alpha 0.1.267 (800). Stock swatches are translated during rendering. Explicit colors outside the standard palette remain editable. Existing drafts do not need re-export. Progress now lists Achievements and Housing lists Fine placement.

For offline verification build SceneCheck in Release and run SceneCheck.exe --website-theme with a scratch output directory. The check loads the sheet collections and renders the workspace, form controls and several preview scenes.

## Adventure Journal (0.97.0)

Use **Map Editor → Map → Storytelling** on dungeons, adventure zones and event maps. The [Adventure Journal guide](Docs/Frostlight/Workshop/Adventure-Journal.md) covers authoring, playtest, the four workshop samples and the Progress layout. Use GameServer 778, Android 771 and Windows 0.0.180 for story maps. The schema and installer live under Stories778. Keep the MapStory.cs copies identical.

The [Workshop pack](Docs/Frostlight/Workshop/README.md) adds four example maps, built-in prefabs, animated machinery and seasonal terrain. Select **Workshop** in Map Editor. Built-in stamps and draft prefabs share the existing **Reusable prefabs** controls. A placed copy belongs to the draft. The bundled definitions stay separate.

Choose **Dungeon Editor > Linked maps** to create or fix a two-way route between separate maps. **How to link maps** walks through placement, access, testing and publication. See [Building maps](Docs/Map-Building.md) for the full guide.

Open **Dungeon Editor → Map** for automatic shadows, replacement previews, reusable prefabs, connectivity checks and map stitching. **Build** contains the room, corridor, flood fill and decoration tools. See [Map-Building.md](Docs/Map-Building.md) for a two-room walkthrough and details on reusing selections and joining maps. The editor's globe compass carries a silver gear.

## Colour picker and rotation

Drag the rainbow strip to choose a hue, then drag across the colour field for saturation and up for brightness. At the white or black edges, move into the field to see the chosen hue. Arrow keys adjust saturation and brightness. Page Up and Page Down adjust hue. Hold Shift for larger steps. Swatches, hex codes and the equipment tint RGB sliders stay in sync.

In **Animated effects**, move the effect by dragging the variation, then set **Rotation** between −180° and +180°. Positive angles turn clockwise in the original facing. The mirrored view also mirrors the effect. Arrow keys adjust one degree. **Reset angle** leaves position and colour intact. Rotation has no visible effect on a circular glow.

For weapon fire, adjust **Fire length** from 10% to 200% to fit the burning edge without changing flame height. This uses a single visible weapon attachment with a distinct grip. Other shapes use the point effect. On **Right hand 18**, pick **Axe edge** for a starting point that preserves your tint. Check different poses before saving. This is a straight flame line with character-relative offsets. It cannot trace the exact curve of a blade.

![Axe edge preset and colour picker](Docs/Axe-Edge.png)

## Animated effects and weapon coatings

![Alchemist's fire on a LayerLab sword with an example 30-minute bonus](Docs/Alchemists-Fire.png)

In **Items & Equipment → Details → Visual effects & colours**, select **Animated effects**. Choose fire, frost, lightning, smoke, sparkles, glow, orbit or a motion trail. Drag in the animated variation to move an effect. The sliders also control placement, size, speed, opacity and density. Turn the actor and compare Idle, Walk and Attack1. Check Draw behind the character for a back layer. A single effect can accompany each equipment tint. A glow is a soft halo. Trails follow the moving attachment. Offsets use fixed axes in the character's facing direction. Large effects can extend beyond a portrait or combat frame.

To draft an alchemist's weapon oil, create an item with type **consumable**, open **Weapon coating**, and try a fire effect on the sample sword. In **Potion bonus** choose none for a cosmetic, or choose fire, frost or lightning and set extra damage per eligible hit. Use the one-point buttons for precise changes. Choose a duration of 1–240 minutes. Visual presets keep the damage and duration you selected separately. Apply and save the draft. In **Recipes**, create or edit an Alchemy recipe and set that item as its output. No recipe, weapon or shop offer is created automatically. The sample sword only demonstrates placement.

- For a LayerLab NPC, open **Animated effects** in the outfit preview. This edits the NPC draft.
- For a pet, enemy or boss, select its visual asset in the Asset Library and use **Animated effects**. This changes **every use of the shared key** in the Android creature catalogue after confirmation. The editor checks for concurrent changes and saves a backup under %LOCALAPPDATA%\IRLMMO\GameEditor\visual-backups. Sync Windows and rebuild both clients. This is a client asset update outside Publish world.
- Actor previews animate the effect over a still image. Check placement during actual gameplay. Actor effects exclude the equipment motion trail.
- The server capability flags and examples are in Equipment-Profiles-Server-Handoff.md. Keep drafts until support is available. Neither client grants bonus damage or consumes a potion locally. Player use, timer UI, shop entitlements and live gameplay require further integration.

## Visual effects and colours

In Items & Equipment → Details, use Choose worn art on a compatible armour piece or weapon. Once the item has a style, open **Visual effects & colours**. To experiment without editing an item, open Asset Library → LayerLab → View on avatar on an equipment layer and open the same tool. The workshop saves local presets only.

- Compare the original and variation, turn, zoom and switch the backdrop. Animation uses Java and the sibling Windows project's synced avatar pack. Pause shows a static Android atlas rendering at peak tint. If the renderer is missing, rebuild Windows with Sync-Content and restart the dialog. The isolated artwork and item cards always use the Android source atlas.
- Select Main or the second part when available. Sleeves, trouser legs and helmet rear pieces depend on the particular style. Set RGB, click a swatch or type a six-digit hex colour. The second part follows the main colour until you choose a different tint. White preserves the original pixels. Tint multiplies the source colours and cannot brighten dark artwork or isolate metal trim.
- Adjust strength, pulse depth and cycle length. The pulse varies tint strength over time. Name and save a local copy to reuse the settings. Presets are independent copies under %LOCALAPPDATA%\IRLMMO\GameEditor\equipment-presets.json. Deleting a preset leaves items alone.
- **Apply to item** updates the working record. Save the item normally. **Remove effects** keeps its base style. **Clear style** removes the whole override. Inventory icons, stats and original artwork stay unchanged.
- Publishing profiles requires the new server capability described in Equipment-Profiles-Server-Handoff.md. R5 supports the old plain styles. Keep custom effects in drafts until the server is ready. No new texture or client pack is needed for a profile that uses an existing style in a supported build.

Run the SceneCheck Release executable with `--gear` and the Android project directory as its next argument from a scratch directory. It writes comparison screenshots and temporary fixtures there. Use Update-Editor0651.cmd to install this local Release build if needed.

## Worn equipment and the LayerLab library

Open **Items & Equipment → Details**. The sample character and separate layer thumbnails use the item's server avatarOverrides. A style value of zero selects the first numbered skin. An item can set several layers. The icon picker only changes the inventory artwork. A blank assignment does not infer a style from the item name or icon. Use **Where used** to see other items and NPCs sharing each style. The preview is static.

1. For a new record, choose the item type and equipment slot first. Use **Choose worn art** on armour and weapons. Head, face, back, chest, hands, legs, feet, main hand and off hand have layers. Waist, pet, ring and necklace slots have none.
2. The picker only displays compatible layers. **Unused gear** allows NPC-only styles. **No item or NPC** hides all referenced or reserved styles. Select artwork to try it on. Use **Show layer only** for an isolated view. **Use this style** confirms the selection. Cancel leaves the original assignment untouched.
3. One item assigns one layer. Main-hand weapons can use either hand for artwork, including left-hand books. Another equipped off-hand item can replace the left-hand layer in display order. **Clear style** restores the underlying appearance while leaving the inventory icon and stats alone. After changing a slot, replace or clear an incompatible layer.
4. Save the item, then open **Release Centre → Publish world**. Equipment Visuals R5 is required once on top of World Creation R4. Until the API is deployed and its snapshot refreshed, worn artwork stays draft-only. Other R4 records are still eligible. With R5, select the item, preview and confirm. This changes every copy of that definition at the next equipment refresh. Existing packaged layers use a direct server update. Publish and verify any replacement art first.
5. Use a private test item to compare the equipped, unequipped and cleared appearance in both clients. History reverses the assignment on existing items. Rolling back item creation disables its ID to preserve inventory history.

Open **Asset Library → LayerLab** to see individual skins, including hair, faces and clothing. **View on avatar** shows the layer on a sample character and lets you copy its exact skin ID. **Unused gear** restricts results to equipment with no item assignment. NPC-only use is labelled. Choose **Usage → Unused by items and NPCs** for gear unreferenced by either group. These counts cover the open draft, including disabled records. Players' personal appearances and game code outside the draft are outside this search. Reserve promising layers to remove them from unused results.

## Release overview

- **Server snapshot** shows the revision in your open document. Refresh the snapshot in Publish world before editing against a newer server. Confirmed publications on this PC are recorded separately.
- **Build setup** checks 13 pack names and hashes per platform plus the original Android documents archive. Check-Play-Release.cmd calls the companion editor automatically after the Play checks pass. Run it with PowerShell 7 available and the three projects side by side. For a missing editor or archive, use Read Play bundle with the original signed AAB. A conflicting list requires the original file or a new build number.
- **Prepare content** previews an isolated copy of both clients. The local Windows test list is for diagnosis only. New-WindowsUpdate.ps1 records the production list. Signing requires the original lists for both targets. Keep archived builds and their lists together.
- **Transfer & verify** checks the active feed and public routes using a pack code. The overview remembers the last observation for this portal. It cannot see which devices have installed the downloads. Uploads retry interrupted blocks twice using the server's saved position. After an uncertain publication check Live status before retrying.
- **Publish world** checks references to linked creations, item icons, NPC styles and enemy art. Prepare a fresh preview first to compare selected art with the frozen inputs. Missing artwork and stale input files block the affected selection. An unverified distribution is called out at confirmation. For new artwork publish and verify client packs before enabling world records that need them.


## Create records in Publish world

1. Install World Creation R4 once on the GameServer PC. Extract this package outside the checkout. Run Install-and-test.cmd with .NET SDK 10. The installer accepts World Publishing R2 or R3, checks all changed files before writing, backs up affected sources, builds the API and Admin, and runs the server test suite. It does not deploy. Stop on any failure.
2. After all tests pass, deploy the API with your usual process. Open Game Editor 0.61.0 and refresh the server snapshot. Look for **Create world records** in Release Centre → Publish world. You need the existing Publish world content permission and a current staff publishing code.
3. Save a new item, NPC and enemy first. Use existing icons, avatar layers and enemy art. Unused project artwork can be selected. Preview checks the project pack inputs. For newly imported art, prepare, publish and verify the affected client packs before publishing the references. Server publishing sends no artwork.
4. Add a quest with a description, an offer NPC, a turn-in NPC and one progress objective. You can choose the same NPC twice. Use collectItem for a single hand-in, inventory_items with hasItem requirements for several, defeatEnemy for a specific enemy, combat_victory for any eligible win, resource_definition for gathering, or crafting_recipe for crafting. Hand-in items are consumed. You can require another completed quest and gate on levels. Use item rewards and XP. Check Daily or Weekly rotation groups carefully.
5. Add a shop listing or enemy drop if needed. Under Publish world select all linked records and enter a release note. Preview checks references and conflicts. Confirm only when ready for the live world. Save creates a local draft. Preview does not publish.
6. Verify the refreshed records. Test with a staff character in a newly generated world cell. Verify appearance, offer, acquisition, objective progress and turn-in. Eligible enemies are weighted random spawns. NPCs are generated by the world, without a fixed coordinate. Dungeon-only actors and missions still go through Send to Test.

### Scope and rollback

R4 can replace a quest structure created with this feature. Existing bundled quests keep their original gameplay structure. Restructuring a live quest may affect active journals. Previous rewards and progress are not reset. Use reviewed changes on a test server before changing active quests.

Use ordinary archetypes and profiles for new enemies. New equipment is unrestricted by class. Custom actions, class unlocks, scripted dialogue branches, special boss logic, new code and permanent deletions still require integration.

To retire a shop listing, clear Listed. Review rollback acts on the latest release. New NPCs, items, enemies and individual listings are disabled and new quest offers are withdrawn. IDs remain reserved for player history. Existing player rewards are not revoked. Reversing a linked release can make a retired NPC or item unavailable for an active quest. Check active quests first.

## Field colours

A short coloured line beside an editable field or under a table cell shows how to release a change. Hover or focus the field for the destination. Green means Publish world or Send to Test, blue means a client pack and amber means manual integration. Filters and preview controls can be unmarked.

A split green and amber marker means this field supports direct publishing but another change on the record requires manual integration. Hover for the reason. Undo that edit to see which fields can publish directly again. Selecting an existing asset key and shipping new artwork are separate steps. Check Release overview before publishing.

The dots beside each section show common release destinations. Green means direct to server, blue means client packs and amber means manual integration. Hover for examples. Content Audit and Storyboard stay local. Use Release overview to check your actual edits before publishing.

A Light Beyond the Veil recognises the server-provided Veilkeeper in both quest pickers, validation and Content Audit.

## Release Centre

Choose **Releases** in the header or **Release Centre** in the sidebar. Hover over a control for instructions, including disabled actions. **Page guide** at the top of each editor gives the first step, checks and delivery route. A saved world draft is local.

**Release overview** groups draft records by destination and lists selected UI exports. After **Prepare preview** it also shows the changed pack names and sizes for each target. **Review changes** uses the same grouping.

- **Direct to server** covers supported world records and dungeon uploads. Only the map editor uses the Send to Test workflow. Changing an NPC to a hairstyle already in the clients only needs Publish world.
- **Client packs** covers compatible replacements such as icons, layouts, music and sounds. Under Pack sources, look up UI exports and differences. Use Build setup to record original release packs and Prepare content to compare the files.
- **Manual integration or app build** covers unsupported structures, new code, new client IDs and backup exports. Publishing a content pack cannot add behavior to an installed app.

For a change spanning both, publish compatible artwork first and check the downloads before you publish any world records using the artwork. The pack and world approvals are independent.

### Choose the delivery route

| Change | Where to go | What reaches players |
| --- | --- | --- |
| Supported screen, radial menu or tutorial | Save the runtime JSON, then open Prepare content | Client layout and its supported artwork |
| Artwork, effects, audio, icons or character visuals | Prepare content from the Android and Desktop projects | The changed packs required by the two builds |
| NPC, dialogue, enemy, quest, item, recipe, class, achievement or setting | Publish world | Confirm the server preview for supported changes. Use Individual exports for other fields |
| Authored map | Dungeon Editor → Send to Test | The server supplies the current filtered map on entry |
| New behavior or control binding | Build and distribute compatible applications first | Application code goes through the app release process |

### Publish world content directly

1. Install World Publishing once on the GameServer PC. Deploy API and Admin together, API first. The Owner can publish and can enable **Publish world content** for the Administrator role under **Roles**. This permission applies to everyone assigned that role. Dungeon testing is independent.
2. In the Staff Portal open **Editor snapshot**. Use **Create publishing code** after MFA. The code lasts ten minutes and replaces your previous code. Use HTTPS or a trusted private connection. Keep the code private. A read-only connection key cannot publish.
3. Open **Releases → Publish world**. Paste the code and choose **Refresh snapshot** before editing. Refresh clears the box, so paste the same code again while it is valid. The older draft is kept when a refresh reconciles edits. If a record changed on both sides, check the sync report and previous draft.
4. Save your edits. Return to **Publish world**, expand the records, tick only the changes you want and write a short release note. **Select eligible** leaves achievements unchecked because that choice replaces the whole catalogue. Choose **Preview on server** and review the changes. Cancel leaves the server unchanged. Confirming affects all players and refreshes your snapshot.
5. Check the result in a fresh game interaction. **History** shows the last 25 releases. After a timeout, check history before trying again. **Review rollback** previews the reverse of the latest release. Confirmation creates a new release. New achievements are disabled, and previously granted rewards and player progress remain intact.

Direct publishing covers supported fields of existing NPCs, shops, published dialogue, items, regular enemies and loot, recipes, world quests, classes, stored abilities and talents, plus the achievement catalogue and selected XP, gold and level band settings. Some definitions are supplied by server code. The server can decline a field without a stored row. The entire selection is checked together, with a maximum of 1,000 fields and 4 MiB per review.

Use **Individual exports** for permanent deletions, changed dialogue branches, dedicated boss mechanics and unsupported structural edits. Use **Send to Test** for dungeon packages. Use **Prepare content** for artwork, sounds, UI and other client assets. Publish required client assets before referencing them in the world.

### First use for each app version

1. Keep IRLMMO.Android, IRLMMO.Desktop and IRLMMO.GameEditor in the same workspace on the build PC. Have PowerShell 7, Node.js, a JDK and FFmpeg available. Build Android at least once for the rendering dependencies.
2. In **Build setup**, check the versions. For Android, choose **Read Play bundle** and select the exact release AAB sent to Play. The editor checks the package name and version, records the bundled pack hashes and archives the original filtered documents. It cannot check the Play rollout status. Existing records with different contents are protected.
3. For a new Windows build, use **Copy build command** and run that command in PowerShell 7. The Windows app release workflow records the pack list. For an already distributed build, restore its original baseline from the build archive. Never substitute a baseline from another build.
4. Check that the two app builds are available to the intended audience. Leave the original signing keys under their original Windows account on the build PC. Only trusted public keys belong on the server.

### Prepare a content update

1. Make and save changes. Saved designer layouts and exported radial menus and tutorials are offered automatically during the current session. Confirm their names and target platforms. If you saved during a build, changed projects or reopened the editor, use **Add UI exports**. Use **Remove** to go back to the project version. This keeps the saved file.
2. Include earlier layout changes you still need. Each publication replaces both platforms’ active overrides. Select **Transfer & verify → All releases** and select older JSON files from the previous release’s **UI exports** folder when needed.
3. Choose **Prepare preview**. The editor works on temporary copies and runs the existing pack builders, UI checks and cross-platform comparisons. You can preview with a missing baseline. **No baseline** means the download size is unknown. **Bundled** uses the copy in the installed app. **Update** includes the pack in the download. The estimated totals compare against the original app, so devices with cached content may download less.
4. Expand **Inspect all packs and sizes**. Check changes and any platform that would revert to its bundled packs. Open **Build details** to copy errors. Rebuild the preview after changing source files. Signing uses the reviewed snapshot.
5. Add optional notes and choose **Generate release**. Confirm the versions and pack list. The build PC signs both manifests, checks every transfer piece, then writes a new folder under Documents → IRLMMO → Releases. The generated pack list and notes are local. The Feed subfolder contains the intact signed ZIP.

### Transfer and verify

1. Install Client Pack Publishing on the GameServer PC over World Publishing R2. After the installer succeeds, deploy API and Admin, recreating both containers. Release Manager still controls the trusted public keys, Windows app release and app version rules.
2. In the Staff Portal, Owners can enable **Roles → Administrator → Publish client packs** separately from world publishing. Under **Editor snapshot**, choose **Create pack code** after MFA. It lasts 15 minutes and replaces the previous pack code.
3. Use **Transfer & verify** in the editor. The newest generated Feed ZIP is selected automatically. You can also choose a previously generated combined ZIP. Use HTTPS or a trusted private network. Paste the pack code and select **Upload & validate**. Resume a broken connection with the same file and account. Staged files expire after 45 minutes of inactivity. Discard staged clears your copy.
4. Check the Android build, Windows version, revision, downloads and any restoration of bundled content. Confirm distribution before choosing **Publish client packs**. Cancel leaves the previous client feed live.
5. After publication the editor verifies both manifests and downloads each referenced piece through the server API. Recheck with **Live status** and **Verify downloads** after any interruption. Test both clients through the public connection and log in twice to check caching.
6. For a rollback prepare the previous content and sign a newer revision. To remove all overrides use **Generate bundled restore** after a preview that matches both original baselines. You can still transfer a Feed ZIP manually through Release Manager → Game content. Avoid concurrent publishers.

### Dungeon testing portal

Install IRLMMO-Dungeon-Releases-Server-R2.zip on the GameServer PC and deploy both API and Admin after the builds and tests succeed. R2 includes the earlier dungeon release patch. An Owner can grant **Dungeon testing** and **Manage dungeon releases** in the existing **Roles** form. Management includes testing. Clear both boxes to remove access from a role. Users may receive access from another role.

Open **Dungeon testing** on the staff menu before editing to generate a one-hour code. A replacement code or API restart invalidates it. Use that code for Send to Test. Changed maps replace the revision under the same ID and return it to Test. Verify the floating revision before publication. Test characters receive real rewards.

## Dungeon gathering

Use **Tools → Harvest node** and choose **Mining** or **Herbalism**. In a published dungeon, players use **Location → Gather** and complete the same three strikes or sweeps as in the overworld. The server checks the tool and profession, uses the character's actual gathering level to select materials, and applies the score to profession XP and the extra material chance. Minimum profession level is an entry requirement, not the reward tier.

Keep **Personal harvests** checked for separate limits and timers. Uncheck it for a shared supply. Only the player who completes the harvest receives the materials. The editor playtest simulates depletion and respawn. Play the minigame in a client to test rewards.

Install the Dungeon Gathering server update after Harvest Radar before publishing new exports. Existing Mining and Herbalism placements work as published. Old node loot lines remain in the draft, are ignored by the server and are omitted on export. Other professions need to be reassigned and republished. Chests retain their loot tables.

## Rescue and quest item appearances

Select **Rescue** or **Quest item** in Tools, place it and open Selection. **Random NPC** generates a character from the local avatar art. Click **Reroll NPC** to try another look. Saving the draft keeps that appearance. Duplicating the placement keeps it too, so reroll the copy for variety.

**Choose NPC** uses an existing character's avatar. **Choose item** uses an item icon. For a map object, select a tile in Tiles and click **Use tile**. The picture is independent of **Interaction** and **Placement name**. It adds no NPC, dialogue or inventory reward. **Clear** removes the artwork and leaves the quest and respawn settings in place. NPC and item previews require the Android art folder.

New placements fade out over 500 ms. For an existing placement choose **On collection → Fade out** or **Add collection fade** if it has no transition. Set **Duration (ms)** and click **Preview collection**. The preview resets automatically. In game a positive respawn delay restores the object, and zero keeps it collected for the run.

Re-export and republish changed maps. The dungeon package includes the rendered pictures. Use Android build 695 and Windows 0.0.103 or newer for the fade. No additional server patch is needed on a current Dungeon Quests and Harvest Radar installation.

## Harvest node icons

Use **Tools → Harvest node** to place a mining node with the overworld rock icon. Change **Profession** in Selection to see the map and preview update. Herbalism and other non-mining professions use the overworld sprig. **Use selected artwork** overrides the automatic icon. **Clear artwork** restores it.

Existing nodes without custom artwork update when you open the draft. Re-export and republish existing dungeons to update their in-game map. The exported dungeon includes the sprites for both clients. Gathering rules, fog, visibility and radar dots are unchanged.

## Dungeon quests and respawning objects

1. In Dungeon Editor, open Tools and place a Rescue or Quest item. Name it and choose artwork. In Selection set **Respawn delay (seconds)**. The default 0 limits the object to one interaction per run. A value from 1 to 86,400 brings it back for the whole party. A quest item counts as progress and takes no bag space. Use a chest or resource node for actual loot.
2. In Quest Editor, create a new quest. Choose Rescue NPC, Collect dungeon item, Open treasure chest, Activate switch, Reach checkpoint or Complete dungeon. Pick one dungeon for all steps. Choose a specific placement, a group with the same name or any matching placement. Set Amount. For example, place a Journal with a 30-second delay and require three collections. You can also use three separate Journals with no timer.
3. Use a placed NPC as the giver and link the quest to that NPC for one local quest per map. Use the same NPC for turn-in. A local quest that includes Complete dungeon finishes automatically once all steps are done. Use a world NPC for persistent quests, rewards or schedules. World quests accept XP and item rewards, a minimum level and one prerequisite. Keep the dungeon unlock quest separate.
4. Export the dungeon ZIP with its linked content. The new features require format 9 and the Dungeon Quests server installer after Pass 3. Keep the full ZIP on the GameServer PC. Use Android 693 and Windows 0.0.101. Everyone should accept before the party interacts. Each eligible member present shares credit. Setting the map exit requirement is separate from adding quest progress.

## Dungeon tools and doorways

**Tools** opens on the left. Choose the placement there, then click the map. **Selection** edits the selected object. **Tiles** selects artwork. Use **Tools → Tile sets and walls** for stamps, smart walls, perimeters and assembled objects. Use **Tools → Rooms and areas** to select, copy, move and stamp rooms.

To fit a door, stamp a North or South stone doorway on Walls. Choose **Tools → Gate** and click the opening between the posts, below the lintel for North or above it for South. Choose Wooden, Portcullis or Rock in **Selection**. The preview identifies the frame automatically and shows the actual wall as the panel slides. The frame determines the angle for fitted panels. The gate still occupies one tile. Existing placements update when the editor reopens. Freestanding presets keep the direction picker. Trapdoors, secret walls and custom artwork keep their own appearance.

## Treasure, gathering and rescues

Open Dungeon Editor, select a map, then choose **Tools → Workshops → Treasure Workshop**. This creates a private copy of an example with a rescue, a vault cache and a personal herb patch. Inspect the sample item choices against your current catalogue before publishing. Existing maps stay as authored.

1. In **Tools**, choose Chest, Harvest node or Rescue and click a walkable tile. Select the marker to edit the rules. Use **Objectives** to center the map or check **Required for exit**. Checkpoints count on arrival. All selected goals are shared. A single character can gather or rescue for the party.
2. Choose a carried key, completed quest, defeated encounter or Rules → Switch locks if needed. These control access. A loot line’s active quest condition instead filters eligible recipients. Keys are kept.
3. Add items through the catalogue. Use 3 and 5 for the minimum and maximum to draw three to five random lines. Each guaranteed line is extra. Weight 3 is three times as likely as weight 1 per draw. Quantity applies to each selected line. Disable duplicates for sampling without replacement. If quest checks shrink the pool, fewer items may drop. Set both counts to zero for gold and guaranteed lines only.
4. Gold goes to each present human. Solo and **Give each eligible player** items go directly to recipients. Other shared drops use sequential ten-second **Location → Roll / Pass** choices. Highest roll wins, timeouts pass, overflow goes to mail and unique ownership still applies. A late arrival sees the open chest and gets no retroactive payout.
5. Choose profession, minimum level, harvest limit and cooldown in seconds. Each harvest pays the gatherer. Personal limits are per character. Shared limits and timers apply to the whole group. For random placement, use the same group name and active count across candidate markers. Leave the group blank for fixed nodes. The server chooses a stable subset for the run. Keep random placements nonblocking and optional.
6. **Reuse a preset** copies placement appearance and settings from this project. Chest and node controls also offer loot-only copies. Local locks and portal destinations stay local. The **Party** tab includes reusable party policies. These are independent copies.
7. For a door, choose Wooden, Rock, Secret, Trapdoor or Portcullis in Selection. Preview open / close plays in the inspector and on the canvas. Adjust freestanding wall direction, transition, duration, passability and sound. Secret uses a wall tile. Match walls detects a vertical wall from its neighbors. Manually choose the opposite face if needed. Custom art takes precedence. Clear artwork to restore a preset. Keep the underlying tile walkable.
8. Validate before export. Check the route manually for branching switches, auto-closing doors, profession availability and one-way travel. Playtest can preview draws, limits and goals. The live server decides claims, actual eligibility, random placement, gold, rolls and inventory. Fixed end rewards and XP remain preview-only.

**Publishing** requires the Pass 3 API after Pass 1 R2 and Pass 2. Wait for Android 691 and Windows 0.0.99 before publishing format 8. Publish items and quest references first. Keep the complete dungeon ZIP in the server PublishedDungeons folder only. Publish the Android app through Play and the Windows build through its updater. The gate sprites are included with both builds. Client packs must exclude private dungeon ZIPs, rules and loot. Existing maps need no conversion. The Achievements editor now uses a fixed category dropdown.


## Dungeon exploration

**Selection** shows the object's movement setting. Expand the tile summary to change the tile underneath it. Keep the floor walkable for a gate that opens.

**Rules → Actions** connects a switch to a gate. Choose the switch as the trigger, Open as the action and the gate as the target. Leave the optional prerequisite empty for an ordinary lever. **Rules → Switch locks** is for a separate requirement on the entire object, such as a portal that stays locked until a switch is used. Existing locks appear in Selection with a shortcut to edit or clear them.

Open Dungeon Editor and choose **Tools → Workshops → Exploration Workshop** to create a private copy of The Sunken Archive. Select Playtest, use WASD or arrow keys and click the lever beside the entrance. The portcullis slides up and stays open for ten seconds. Cross the camp, then click the portal beside the far end of the hall. The Crystal vault has a return landing and a hidden shelf. Walk to the exit in the southeast. Jump to a room or checkpoint from the playtest toolbar. The inventory and quest override in Jump to is local to the preview. In the clients use **Location** for interaction, travel, map zoom and returning to the shared checkpoint.

- **Explore** shows the painted footprint, entrance cross, named areas, portals and gates. Click an area to focus it and select its music. When regions overlap the smallest area wins. Click a marker to edit it. Name rectangles in Rooms. Use **Tools → Rooms and areas → Stamp saved room** to copy a named room into a map in the same project. Internal links get new IDs. Check references to targets outside the copied rectangle. Duplicate dungeon makes an independent private copy with a new ID and clears its unlock quest.
- Place a landing and a portal on separate walkable cells. Select the portal and choose its landing. Select automatic to trigger on entry. Return travel always uses Location to prevent bouncing. A carry check keeps the key. A quest requires completion. Switch and encounter requirements use party progress. Positive discovery radius hides a marker until the party approaches. Hide until ready applies individual requirements too.
- Choose a door preset in Selection. Use the palette to set custom closed, open or frame art. Set the opening duration and the percentage at which collision clears. Closing restores collision at once and a timed close waits for the doorway to clear. A zero delay leaves the door open. Use a linked switch for rule-controlled doors. The six presets reuse the selected art or built-in drawing and existing client cue library.
- Set party sight radius to 1–24 tiles for shared fog. Zero reveals ordinary terrain. Secrets remain server-filtered. The server sends terrain and ordinary art on entry. Use secret markers for hidden objects, never bake their image into a floor tile. The five cardinal arrival cells need clear ground and cannot overlap aggro or a walk-on trigger. Use tiles larger than 0.6 m. Author up to 1024 by 1024 cells within the 40 MiB uncompressed package limit.
- Install Editor Pass 1 R2, then Pass 2 on the GameServer PC. Old maps can stay in place. New exploration maps use format 7. Keep ZIPs on the server. Deploy compatible clients before listing them. The local preview can rewind a checkpoint. Live return only moves that player and followers. Discovery, gates and checkpoints live in the running instance and reset on server restart.

Open **Export & Deployment** or **Exports** to review changes by record and target. Filter by file, platform or change. The world export keeps the original field-level instructions. Local drafts, server data, API code, client builds and signed compatible packs have separate routes. UI comparisons use the saved editor copies and connected Android files. Save custom layouts under the correct runtime name before staging. The centre makes no live writes.

**Achievements** starts from 15 bundled definitions and 16 lifetime counters. When a draft has no entries, the editor loads the server catalogue or, if that is empty too, the original 15 definitions. The built-in baseline label identifies this fallback. Opening the catalogue alone creates no publishable change. After a real edit, the first publication sends the full list. Review rollback carefully because the server disables keys added in that release. Import the latest exported Achievements.json when working from a different catalogue. Entries and dungeon rules persist in drafts. Choose a stable key, category, scope and icon. AND takes the average capped fraction of requirements and OR takes the highest. Prerequisites must match scope and complete first. Multi-goal progress uses a 1,000-point scale. Disabled entries preserve history. Omission does not delete a deployed entry. New keys and changes of scope can unlock from existing counters. New completions can send gold and one item stack by mail, including on first synchronization. Account rewards go to the adventurer whose refresh completes the goal. Already completed records do not pay again.

**Dungeon Editor → Party** offers Hard, Casual, Adventure Zone and Legacy. Edit a preset to change eligibility. Zero AI seats disallows assistants. Use three minimum and no role quotas for three players of any class. The team can start at its minimum and keep accepting humans. Optional run offers expire after one minute. Declines suppress that run for ten minutes. Public dungeons need a published unlock quest. Consult the deployment checks for unsupported map content.

Install the server source separately on the GameServer machine. Export the validated catalogue to server/IRLMMO.Core/Progression/Achievements.json and reviewed dungeon packages to server/IRLMMO.Api/PublishedDungeons. Rebuild and test before deployment. Keep both files private. Use Windows 0.0.98 and Android 690 for the new bindings. No release feed has been changed.

Run SceneCheck with --expansion in a scratch working directory to exercise the pages, draft and ZIP. See the desktop PORT-PARITY.md for checks and outstanding live verification.

# IRLMMO Game Editor 0.47.4

## Session ended

The Account Prompts scene picker includes **Prompt · Session ended**. Edit its frame, title, message and OK button in the shared layout. Android and Windows supply the message from the session reason and bind the positive action to manual sign-in.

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

Open **Dungeons** to create a blank map or load **Tools → Workshops → Gate Workshop**, a small layout with a working lever and gate. Each map supports up to 256 by 256 tiles. The Dungeon tab sets tile size, the recommended level range and party size, a target run time, and fixed gold, XP, and item rewards. The recommended range will guide players while higher-level characters can still enter.

Choose a map and click **Delete dungeon** to remove it from the current draft. The confirmation names the selected dungeon and defaults to **Cancel**.

- **State artwork and transition** is available on gates, switches and props. Assign closed and open sprites, or use an instant swap, a slide, or a frame sequence. Preview open and close on the map. On blocking gates, **Walkable after opening (%)** controls when the collision is released.
- In **Rules**, choose **Player walks onto object** to make a pressure plate or another step trigger. Pick a walkable placement and an action. The rule repeats on re-entry and stays quiet while a player moves within the same footprint.
- Use the **Vertical offset** slider in **Tools → Animated objects** before placement or in **Selection** afterward. It adjusts the artwork in 0.01-tile steps from one tile up to one tile down. **Looping flame** starts at **½ tile down**. Adjusting a placed flame updates the map as you drag.
- **Validate** checks progression and can identify a gate that blocks access to its own switch or an encounter the simulation could not clear. While playtesting, **Jump to…** moves to an entrance, checkpoint or named room and saves the current run state there. Stepping onto a checkpoint also saves the run. **Restart checkpoint** restores that state and **Rule log** shows the rules that fired or waited for a prerequisite.
- Choose **Tools → Rooms and areas → Select area** and drag to select a map rectangle. Name the selection and jump to it later, or copy or move the area as one undoable edit. Copies include layered tiles, complete placements and rules wholly within the selection. Moving keeps existing links and moves any entrance or exit in the selection. Room labels stay in the draft.
- Placement validation reports the failing tile and layer. If you painted room floor artwork on **Walls**, select just the interior with **Tools → Rooms and areas → Select area**, then choose **Move walls to floor**. This keeps the artwork and uses the Floor layer's collision. Undo reverses the move.

- Choose Floor, Walls, or Props. Pick a tile on the **Tiles** tab and paint with one of three brush sizes. Use **−**, **+**, or the mouse wheel to zoom the map. **Fit map** shows the full layout. Drag with the middle mouse button to pan.
- Choose **Thumbnail size** on the **Tiles** tab to change the tile grid. A separate preview shows the selected tile. Drag the divider beside the palette for more room. Use the **Tools** tab for entrances, exits, and object placements.
- Floor is walkable by default. Wall and prop tiles block movement by default. Select a tile on its layer to change **Blocks movement** or restore the layer default. **Show tile collision** highlights blocking tiles.
- The tile picker packs adjacent atlas pieces together in the sidebar. Turn on **Source layout** to see the original spacing. **Expand picker** fits the window to the full current tileset and displays neighboring tiles edge to edge. Drag across tiles from any matching set and click **Use selection** to make them a stamp. Click a single tile to return to normal painting.
- **Artwork** lists the base colors. Find matching shadows and effects under **Type**, or use the **Tools → Animated objects** for complete effects. Change the image resolution from **Add art → Tile resolution**.
- **Town** includes the front-facing stone wall brush, adjustable cobbles, pavement and fountain basins, plus assembled wells, stalls and lamps.
- **Grassland** includes fences, dirt, shoreline and cliff perimeters, and stretchable timber bridges. Paint terrain first, then choose a direction in Woodwork and use **Stretch span**. The bridge deck sits over the terrain and carries movement across water.
- Choose **Shadows** while browsing a pack's main artwork. It uses the shadow sheet for that pack and resolution and paints on the separate nonblocking Shadows layer.
- **Dungeon** includes the assembled north and south stone doorways, stairs and props, and adjustable inlays and pits. Border-only decorations leave their centres clear.
- The Tiles tab organizes all 48 Dungeon, Grassland, Interior, and Town sheets by pack, artwork, type, and matching set. The local editor reads the four packs from its art folder or your project art folder. On another computer, use Add art → Locate art packs to point the editor to your licensed copies. For new standalone images or tilesets, use Add art → Import. Custom imports are copied into dungeon-assets.
- Use **Tools → Tile sets and walls → Stamp set** on an assembled family to preview it and place the pattern from its upper-left tile. Pick any thumbnail to return to single-tile painting. In matching wall families such as Capped stone perimeter, choose Smart wall and drag. The dungeon stone and Town Interior timber brushes place both rows of the wall with matching inside and outside corners. In the Interior pack, choose Walls, then Timber beams and room corners for full-size walls or Wood trim perimeter for the thin inset edging. Erasing either half of a smart wall segment removes that segment and updates nearby pieces. Opening a map updates older smart stone walls and keeps manually placed tiles.
- Use the **Tools → Animated objects** to place looping fire, water, waterfalls, and fountains as props. Each part of an assembled effect stays synchronized when you move the prop. The fire, water, waterfall, and fountain sheets also contain looping tiles. Keep Animate selected and paint or stamp the effect. Turn Animate off for a single frame. Animated tiles and props play in the editor. The dungeon export stores their exact atlas indices, frame order, and duration for the game importer.
- In the Interior pack, choose **Green rug → Smart perimeter** and drag a rectangle. The brush picks the four corners, repeats the sides and fills the centre. Place it over existing floor. The rug is stored on the Floor overlay layer with walkable collision by default.
- Under **Doorways**, choose North, South, East or West wall doorway and click **Stamp set**. The six tiles paint on the Walls layer, and the centre gets a walkable threshold.
- Choose a matching set under **Stairs and railings**, **Bar counters** or **Furniture**. **Place as object** places the art as one prop. Use **Tools → Move object** to reposition it. Toggle collision in **Selection**. Railed stairs and bar returns use the arrangements from the supplied sample.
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
