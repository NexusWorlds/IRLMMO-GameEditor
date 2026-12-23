# Frostlight Festival handoff after patch 752

December 22, 2026 - IRLMMO

## Start the new chat here

Discuss the **Great Frostlight Tree** with Geoff before coding. The existing village tree is scenery. Design a reusable community project for future seasons using the existing Dungeon Editor, Seasonal Events, quests, professions, NPCs, rewards and shared UI. Android first, then Desktop. Geoff prefers a large implementation pass once the mechanics are agreed. Leave his drafts and published content untouched during planning.

Read Frostlight-Handoff-741.md in this directory for the original roadmap and event shutdown details. Its Snowball Fight brief and build numbers are historical. This file supersedes those parts. The project root is D:\_Projects\IRLMMO. Read AGENTS.md and IRLMMO.Desktop\AGENTS.md before any Windows work. Audit Android first, record parity and test the protected Release build. Keep the GameServer installation on Geoff's separate PC.

## The Tree design discussion

The original plan calls for one shared tree with visible stages at **0%, 10%, 25%, 50%, 75% and 100%**. Scale goals to active population. Require actual personal participation for community rewards. Give solo and noncombat players useful things to do even after all milestones unlock. Keep tokens and owned rewards across years.

Suggested opening proposal, still awaiting agreement

1. Everyone sees the same stage across all village instances. Select the tree to inspect progress, see personal credit and contribute. Let the editor link an existing map prop to an event project and choose stage artwork.
2. Give gathering and crafting a direct route. Discuss whether quests, eligible Snowgrounds matches and credited Kragthorn wins should also grant progress. Avoid making anyone spend their daily boss idol or shop tokens by accident.
3. Decide what counts as active population and when to lock the goal. A reasonable starting point is to set it at event opening and keep it steady so players never lose visible progress.
4. Decide whether a personal threshold unlocks earlier milestones for late arrivals. Discuss a repeatable personal objective after 100% so someone joining late still has a reason to participate.
5. Agree on rewards, daily or weekly limits, year-to-year reset boundaries, staff previews and shutdown behavior. Keep contribution records separate from the permanent wallet. Prevent duplicate turn-ins and claims on retries.

Start with the experience of a player visiting the tree on opening day and one arriving after it is fully decorated. No specific materials, costs, contribution values, caps, rewards or population formula have been approved.

## Current content

- Seasonal Events controls Frostlight availability, audience and schedule. Social opens the village. The linked maps are frostlight_bellrunner, frostlight_forest and frostlight_market_preview. Check current links before editing. Geoff manages his own draft and has moved NPCs and edited routes.
- Santa's daily The Heart of Frostlight uses Winterberry Sprig, Rimeglass Shard and Solstice Ember to make a Frostlight Idol. The idol summons Kragthorn, the Bellbreaker on open overworld ground. The existing reward plan includes Frostlight Tokens, class rings and Pip. Merry sells furnishings. The original boss payout was 25 tokens for the first credited UTC-day win and 10 thereafter. Verify the deployed rules before balancing the tree.
- Snowgrounds is implemented. Enter through Nell Snowcap in the village, then Services > Snowball Fight for instructions or queue. Earlier Location or Dungeon menu instructions are obsolete. Includes 1v1, team and guild options, click-to-collect vulnerability, held-ball counter, directional throws, freezing, teammate rescue, scoring on every hit and participation-gated token credit. The scoreboards and clock are map props. Desktop has edge fog and direction indicators for phone fairness.
- Author Snowgrounds in the Dungeon Editor. Attach the arena snapshot in Seasonal Events and reattach after arena edits. An arena-only change can use the event publication without replacing the three village maps. Changes to village placements, NPC lines, routes or speed require a publication including the affected maps. A schedule-only receipt does not confirm map replacement.
- Christine Carol is already in Geoff's village draft. Her saved configuration exported ten lines and a 156-step route. She walked but was silent on Desktop and Geoff couldn't select Say. Patch 752 adds instance-aware Local / Say, independent NPC bubbles, a 5-600 second speech interval and route or per-leg speeds from 0.25x to 2x. Talking pauses the actor for everyone in that instance until the last conversation closes. Merrick's 72 lines and 24 mercenary exchanges are editable separately. Dynamic world-news dialogue is still a future idea.
- Enemy patrols use the existing Fight together in encounter and one leader's Waypoints. Reverse retraces the route and Loop returns to the start. Followers use independent companion-style steering. Geoff particularly dislikes snapping, swinging around turns and glued formations. Each member has moving aggro and line of sight. The server simulates approach, combat and return. No patrol was added to Geoff's live maps.

## Build and test status

- Editor 0.84.0 installed locally. Desktop 0.0.161 built locally. Android Alpha 0.1.219 (752) built and signed with the same debug certificate as 751. No updater publication or event publication in the last pass.
- GameServer 752 is packaged for a 751 baseline. **Installation is unconfirmed.** Check the actual server checkout before preparing another installer. Source and instructions are under IRLMMO.GameEditor\NpcPatrolServer752. The package is D:\workspace\Npc752\IRLMMO-Instance-Patrols-Server-752.zip. Geoff installs it from the extracted folder on the server PC using the command below.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-NpcPatrol.ps1 -Apply -RebuildApi

- Local verification passed 1,633 Desktop checks, 581 UI captures with zero gate failures, 282 selected Android tests and 25 isolated server checks. A copy of Christine's route produced a line at three seconds. The exact live cause of her silence remains unconfirmed. The full API build, live chat delivery and on-device behavior remain unverified.
- First live checks when ready are Local / Say within and across instances, Christine's bubble and dialogue pause on two clients, a stationary player drawing patrol aggro, a sharp reversal, retreat and respawn. Carry forward Snowgrounds mixed-device fairness, movement, wallet credit and companion crowding checks. These checks can run separately from Tree design.
- Before release, rehearse event shutdown in staff preview. Verify access gates, scenery reversion, active encounters, token balances and retained purchases. Never change the public event or summon a live boss during design.

## Remaining original roadmap

1. Great Frostlight Tree and the associated personal, guild and server contribution rules.
2. Great Guild Snowman, including gathering, crafting, courtyard construction, a guild boss scaled to active members and a possible permanent trophy.
3. Frozen Toy Factory cooperative dungeon with workshop art, machinery, enemies, bosses, loot and Dungeon Finder.
4. More professions, daily and weekly quests, activities, cosmetics, achievements, titles and guild decorations. See the 741 roadmap for the full idea list. Secret Santa remains postponed.
