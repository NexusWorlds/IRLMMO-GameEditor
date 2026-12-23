# Frostlight Festival handoff after 758 - The Great Guild Snowman

December 22, 2026 | IRLMMO | D:\_Projects\IRLMMO

## Start here

Discuss the **Great Guild Snowman** with Geoff before coding. Start with what a member sees when they enter their guild courtyard, what they can make and deliver, and what happens when the last piece goes on. Walk through a guild of two people who log in at different times, then a larger guild. Check the actual guild hall and combat systems before promising how the encounter will work.

The original brief in Frostlight-Handoff-741.md is to **gather and craft materials, build a snowman in the guild courtyard, then fight it as a guild boss**. Scale construction and combat to active guild membership. A permanent trophy is a possibility. There is no implemented guild construction project or agreed encounter design yet. The Tree's guild leaderboard records contributions to the village Tree.

Keep this reusable for future seasons, editable through the existing Game Editor and playable on Android first, then Desktop. Geoff prefers a large coordinated implementation pass once the design is agreed. Leave his drafts, existing maps, live season and server untouched during planning.

## Decisions for the first conversation

The following are proposals to discuss. No costs, stages, timers, eligibility thresholds or loot have been approved for the Snowman.

1. **The courtyard.** Consider an automatic seasonal build site so members can help even when an officer is offline. Compare that with officer placement. What happens if the spot already holds furniture? Preserve decorations, access to doors and walking paths. Check the actual space for the largest stage, nameplate and touch target.
2. **Making something tangible.** Start with normal resources and profession recipes. Let the player craft a real item, see it in the bag and bring it to the courtyard. Discuss visible stages such as snowballs, a face and a scarf, and a short reveal on the next visit after a change. Decide which activities count, whether to accept raw materials, and whether donations pay tokens or also help the Tree. Make any shared credit explicit and award it once.
3. **Small guilds.** Include staff and test with one or two active members. Discuss locking the construction target at the first contribution using recent active accounts in that guild. New arrivals should be able to help without pushing progress backwards. Decide how to handle alts, late joiners, guild changes, returning members and disbanding. Size combat separately for the players who can actually attend.
4. **Bringing it to life.** One option is to let the finished Snowman wait for a deliberate group start. The last crafter could finish it alone without using everyone else's chance to fight. Decide who starts it, where combat happens, whether helpers are allowed, how wipes and retries work, and how absent members catch up. Keep Kragthorn's tuning intact. Give any new boss its own mechanics and profile.
5. **Rewards and the season ending.** Separate a builder's contribution from fight participation and a guild-owned trophy. Discuss personal requirements, repeat rewards, weekly limits, who places the trophy and what remains after shutdown. Keep the village Tree accessible to solo players. Decide if the Snowman follows the Tree's celebration date or has its own schedule.

## Preserve the Great Frostlight Tree

- The Tree is a shared village project across instances. Staff and public runs are separate. The goal is stored when the project opens, using recent accounts or a fixed override. Stages are 0, 10, 25, 50, 75 and 100 percent. Visiting after a change automatically focuses on the reveal. Finishing early still waits for the scheduled lighting. An incomplete Tree lights too, with reduced rewards.
- The intended rhythm is roughly three weeks building to the Frostlight Celebration on December 25 and a week for catch-up. Use the published UTC schedule and show local dates. The changing invitation keeps progress visible. Festival, Donate and Standings are the three tabs. Players and guilds share a split standings page. Event Journal lives in Achievements and retains earlier editions.
- Donations, the seasonal daily quest, eligible Snowgrounds play and credited Kragthorn wins can earn Spirit. Bell Wreath, Garland, Stockings and Lights are actual crafted inventory items. The donation bin filters and sorts a separate view without moving the bag. Enforce the remaining daily token allowance before confirmation and again on the server. Donation tokens pay immediately. Spirit gifts wait for the celebration and appear as a private named parcel beneath the Tree. Outstanding earned gifts have closing settlement.
- Use **Seasonal Events > Community project > Sync from server** to load the existing publication over the HTTPS portal. Use **Refresh progress** to keep local edits. Preserve project key, edition and audience. Do not re-add the Tree to inspect it. Festival appearance edits the invitation chapters and presentation. The graphical UI Editor owns shared layouts and repeated rows.

## Implementation clues to verify before proposing a patch

- **Two different spaces.** Android GuildHallScene.kt maps front_yard to guild_hall_courtyard_v1. Start with HomeActivity.kt, GuildHallAccess.kt, HomeDecorationEditController.kt and HomeDecorationPlacementPolicy.kt. Guild decoration currently checks guildHall.access?.canManage. Verify the server permissions separately for donating, decorating, starting combat and awarding a trophy. Check how the home instance would enter and return from a fight. Desktop starts at Client\GuildHallScene.cs.
- **One project today.** The Tree uses a Dungeon Editor ProjectSite marker, key great_tree, in frostlight_bellrunner. ProjectService has a single current season and display, and View checks that village map. An extra marker alone will not create guild progress. Plan for simultaneous community and guild projects. Scope guild progress, stage acknowledgements, combat attempts and claims by event, project, edition, staff/live audience and guild ID. Preserve legacy publications and Tree history. Test two guilds at the same courtyard coordinates.
- **Editor.** Under IRLMMO.GameEditor\Source inspect SeasonDefinition.cs, SeasonWorkspace.xaml.cs, SeasonSync.cs, ProjectDesigner.cs, ProjectRules.cs and FestivalAppearance.cs. Plan for editable site placement, stage art, recipes, scaling, encounter, rewards, copy, preview and per-guild progress inspection. Check what the server can publish and sync back. Existing publishing still has Frostlight-specific routes.
- **Android.** Under IRLMMO.Android\app\src\main\java\com\nexusworlds\irlmmo inspect CommunityProject.kt, FestivalInvitation.kt, TestDungeonIndoorController.kt and LifetimeProgressionModal.kt. See app\src\main\assets\ui\Projects.editor.json and Progress.editor.json. Every new interface needs graphical editing, preview, bindings and real runtime use. Match the existing bright cartoon art, proportions and animation. Audit available LayerLab assets before proposing a creature.
- **Server.** Read the current NexusWorlds/IRLMMO-Server sources. IRLMMO.GameEditor\Festival758 contains an incremental patch. See ProjectService.cs, ProjectBook.cs, ProjectEconomy.cs, ProjectRules.cs and earlier TreeSync756 and TreeWorkshop754 folders. The donation fix uses a real economy operation ID for item provenance, separate from the retry action ID. Consume items, credit progress, pay and finish the operation atomically. Test retries, concurrent donations and cap rejection against PostgreSQL.
- **Desktop.** Read the workspace and project AGENTS.md files, especially IRLMMO.Desktop\AGENTS.md before Windows changes. Audit Android first and record the workflow in PORT-PARITY.md. Import shared content with Sync-Content.ps1, use SharedUi, cover equivalent offline states and controls, document intentional UiContract.json changes, run Build-Desktop.ps1 -Test on protected Release and review captures and UI-AUDIT.html. Update README and parity report with open work and next steps.

## Baseline for the next chat

Geoff reports all repositories pushed. These are the code revisions before this handoff.

| Repository | Version | Commit |
| --- | --- | --- |
| IRLMMO.Android | Alpha 0.1.225 (758) | 2cdaf1e |
| IRLMMO.Desktop | 0.0.166 | af19270 |
| IRLMMO.GameEditor | 0.87.0 | 0143b19 |
| NexusWorlds/IRLMMO-Server | 758 | 0daee0b |

The 758 report records 283 Android tests, 13 editor checks, 1,658 Desktop checks and 602 captures. The isolated API tests used simulated stores. Live deployment and end-to-end results remain unconfirmed. Keep server installation on Geoff's separate GameServer PC at D:\IRLMMO\IRLMMO.GameServer. Local 758 packages are in D:\_Projects\IRLMMO\_Downloads\Frostlight-758. See Festival758\README.md if needed.

Carry forward a staff smoke test of the existing edition, donation debit and payment exactly once, private gift visibility on two characters, closing settlement and journal, and Android versus Desktop camera timing. These can proceed separately from Snowman design.

Frostlight-Handoff-752.md covers the village, forest, Santa, Kragthorn, Nell's Snowgrounds, Say and patrols. Its Tree planning section is historical. Frostlight-Handoff-741.md retains the original roadmap and shutdown notes. **Frozen Toy Factory** is the next major feature after the Snowman. Secret Santa remains postponed.
