# Frostlight Festival handoff for the snowball fight

Start with the Snowball Arena. Review the existing adventure-zone, party, movement, input, status-effect and reward code before proposing the smallest reusable implementation. Geoff wants a design discussion first for new mechanics and large implementation passes once agreed.

## Working versions and boundaries

- The workspace is D:\_Projects\IRLMMO. The local builds are Android Alpha 0.1.208 (741), Windows 0.0.151 and Game Editor project 0.79.1. The latest client changes were local builds, with no updater release.
- Read the workspace and client AGENTS.md files. Audit Android first, record Windows parity work, use shared editable UI definitions and verify protected Release with Build-Desktop.ps1 -Test. Keep native world rendering separate from menu controls.
- The GameServer runs on Geoff's separate PC. Prepare a version-checked server package with installer, verification, backups and clear PowerShell instructions. Do not assume the remote version or install it from this workstation. Check the installed baseline before preparing the next patch.
- Look in IRLMMO.GameEditor under AdventureServer, AdventureDailyServer, FrostlightServer, DungeonSyncServer and DungeonSyncServer\Hotfix. Relevant patch history includes Frostlight 737, Dungeon Sync 738, the 738.1 post-combat query fix, the publication correction and FrostlightServer\Bellbreaker 739. The last one covers Kragthorn tuning, grouped reports, editor associations and the staff picker. These are source packages, not proof of deployment.
- Use local fixtures by default. Do not overwrite Default, Test Dungeon, Sam's Town or Geoff's published maps. Sync the current server versions before editing. Make a backup before importing. No public summons, live uploads or schedule changes as part of planning.

## Festival switch and permanent ownership

The server controls the event ID frostlight, enabled flag, optional UTC window and staff audience. The Game Editor's Seasonal Events screen publishes that state. To end the event, clear Enable event, choose Publish Frostlight, provide a fresh upload code, confirm Disable Frostlight and check for a server-confirmed Disabled receipt. Saving a draft does not publish it. Staff only is a preview and still blocks public Kragthorn summons. Keep the three map releases in place.

After a confirmed shutdown the server gates festival entry, further adventure actions except leaving or releasing, Merry's shop and new public summons. The Social shortcut and token display should clear on refresh. The published client scene has a 90-second lease. Frostlight flakes, snow cover, winter roofs and temporary props revert to normal as the scene clears. Ordinary scenery now uses the new illustrated buildings and garden props. Packed sprites stay installed. Downloaded temporary season files can be pruned. Earned equipment, pets, furniture, idols and unspent tokens persist. A character's token balance is independent of the calendar and should reappear next season.

Do not promise instant evacuation, cancellation of an existing encounter, or immediate UI refresh. Test a staff-only shutdown with someone in the forest, another client in a yard, an open inventory and saved balances. Re-enable in preview and confirm balances and purchased furniture. Rehearse boss expiry separately in a controlled environment.

## Built so far

- The existing Dungeon Editor supports Adventure Zones, linked edges and landings, winter terrain and placeable props, smart paths and transitions, varied fills, rooms, corridors, decoration brushes, prefabs and connectivity tools. Dungeon Sync supports editing published maps. Use the existing quest, NPC, gathering, vendor, loot, party, mail, wallet and world-boss systems.
- Social opens Frostlight Festival for eligible characters. The village is frostlight_bellrunner. Its north edge leads to frostlight_forest and its east edge to frostlight_market_preview. Return south and west respectively. Geoff confirmed the corrected links after re-uploading. Village presents are optional. The shared zones use population caps, party travel and social placement. Keep party progress and reward eligibility separate from shared visibility.
- The forest has seasonal enemies, gathering nodes, guarded presents and three reagents. Depleted nodes hide until available. Enemies support manual engagement and proximity aggro. Adventure levels project from the viewing player's current level using the overworld rules, then lock to the first player to engage or draw aggro. Later assists keep that fight's level. Ordinary dungeon placement levels stay fixed.
- Santa offers The Heart of Frostlight once daily through the existing quest system. Collect one Winterberry Sprig, one Rimeglass Shard and one Solstice Ember, then turn them in for one Frostlight Idol. The north gift follows the Snowmantle Bear. Merry uses the regular merchant flow with 17 furnishing offers.
- Use the idol on open overworld ground. Kragthorn, the Bellbreaker is the community world boss, superseding the early Grimthorn idea. He stays outside the festival maps. The fight has a seasonal background, magic, goat waves and three bells at 5% health. The 739 patch addresses weak adds, pacing, report grouping and staff testing. Verify the installed revision and resync before assuming the editor lists all seven abilities.
- Victory rewards include persistent Frostlight Tokens displayed with gold, class rings and Pip the pet. The packaged wallet awards 25 tokens for the first credited win of the UTC day and 10 for subsequent wins. This is a boss reward rule, not an agreed snowball payout.
- Both clients have 17 paired village building sprites, six regular and six festival props, snowy outdoor ground, stronger snowfall, contrasting flakes and camera-relative movement. Only home and residential plots receive extra scenery. Leave existing NPCs, their routes and interactions clear. Windows combat status placement and size were updated.
- Latest local verification covered 27 targeted Android tests, 1,609 Windows checks and 566 Windows captures with no audit failures. The fixed-time pan matched all 44 sampled flakes. This does not verify the separate live server, physical-device movement, multiplayer behavior or a full event shutdown.

## Snowball fight brief

The original proposal was a competitive arena open to ordinary players, with guild play as well. Start from three-minute rounds, equalized equipment and abilities, team and free-for-all modes, cover, three hits to freeze and teammate thawing. These are design targets. There is no completed snowball mode yet.

- Reuse a linked adventure map for access and the existing instance infrastructure where appropriate. Keep matches isolated, server-authoritative and usable in future events. Support phone and mouse/keyboard input. Avoid sending the entire map or every projectile every frame.
- Decide team sizes, queueing and party splitting, aiming and dodge rules, throw cadence, hit validation and cover, thaw time, immunity, free-for-all recovery, scoring, ties, late joins, disconnects, and low-population play. Decide whether teams should launch first. No assumption of bots or a specific reward rate.
- Agree on participation, anti-idle rules and capped rewards before connecting the wallet. Use unique match receipts to prevent duplicate credits. Decide what happens when Frostlight ends mid-round.
- Check the current three-map assumptions in Source\FrostlightEvent.cs, Source\FestivalMapUpload.cs, FrostlightServer\Source\server\IRLMMO.Core\Gameplay\Frostlight.cs and IRLMMO.Api\Endpoints\SeasonPublication.cs. If the arena is a fourth map, include it in access checks, publication, sync and verification. Linking an activity in the editor alone does not implement its gameplay.
- Test mixed levels and party sizes, spectators or reconnects, simultaneous hits, blocked throws, thawing, matchmaking, reward replay, shutdown, and preservation of ordinary dungeon and overworld combat.

## Remaining original roadmap

1. Great Frostlight Tree. The existing village tree is scenery. Create shared contributions and visible stages at 0, 10, 25, 50, 75 and 100 percent. Scale goals to active population. Require actual personal participation for community rewards. Keep solo and noncombat progression meaningful after milestones.
2. Personal, guild and server progression. Specify contribution sources, weekly objectives, thresholds, catch-up rules, reward limits and annual reset behavior separately from permanent tokens and possessions.
3. Great Guild Snowman. Guild members gather and craft materials, build it in the courtyard, then fight it as a guild boss for a possible permanent trophy. Scale objectives and difficulty to active guild membership. Check guild decoration permissions.
4. Frozen Toy Factory. Cooperative seasonal dungeon with workshop art, machinery, toy enemies, boss encounters, loot and Dungeon Finder integration. The outdoor winter tileset is not a complete workshop pack.
5. More activities. Runaway Presents, The Stolen Toys, Sleigh Crash, frozen overworld resources, profession recipes, additional daily and weekly quests, Catch the Presents, Ice Fishing and Build a Snowman remain ideas. Workshop, frozen pond or lake, stables and additional adventure areas are possible expansions.
6. Broader rewards. Titles, achievements, cosmetics, recipes, consumables, effects and guild decorations need final decisions. Keep earned rewards usable year-round. Secret Santa was explicitly postponed.

## Other validation to carry forward

Confirm the new village and moving snow on both devices, including yard boundaries, and compare crowded combat buffs. Verify mixed-level tagging and returning to the forest after combat. Confirm a public idol summon, Kragthorn balance and grouped damage report only during an intended live playtest. Check the editor snapshot and the real server's event-off behavior. No client art patch requires a server install.
