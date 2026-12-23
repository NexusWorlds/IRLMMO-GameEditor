# Dungeon Sync and adventure combat 738

Use Desktop 0.0.147 or Android Alpha 0.1.205 (738). The editor is 0.79.0. No map upload is needed if all three corrected 737 maps are already active. Make a fresh visit after the API restarts.

A zone uses the active class frontier and stable spawn roll from the overworld. The first player to draw aggro or engage locks all participants to that fight. Assist from the same room honors reach, roster limits, mentoring and participation. The normal victory pipeline uses the locked level for adventure rewards and retains the map's authored drops. Ordinary dungeon placements stay fixed. No changes to zone reset timers, world bosses or admission.

Test from two separate characters in one room. Compare previews at levels 1 and 50. Start as the low-level player, assist with the other and compare combat level and rewards. Repeat in reverse and check an ordinary dungeon. A party cannot start a second fight while another encounter is active. Check map import access using a fresh staff code.

Install after Frostlight 737. On the GameServer PC run Install-DungeonSync.ps1 -Apply and Verify-DungeonSync.ps1. Only after both succeed, run `docker compose up -d --build --no-deps irlmmo-api irlmmo-admin` from the server deploy folder. Obtain a new dungeon code after the restart. This update has no database changes and does not upload, replace or publish maps.

In Editor 0.79.0 use Dungeon Editor → Pull maps or select Review dungeon maps after sync. Use the trusted HTTPS portal and a Dungeon testing code issued to a user with Manage dungeon releases. The catalogue connection key is separate. Check stage, layout and revision before replacing local work. Select linked maps together. Each successful import backs up the current draft and preserves unrelated maps, prefabs and existing catalogue records. Missing linked records from the archive are added locally. Review changes and validate before publishing. Use Import ZIP files for local exports without a portal.

Only the current archive for each authored map is available. Previously overwritten releases, unpublished tools, generated shadow ownership, project prefabs, custom enemy presets and unsent catalogue changes cannot be recovered from an old runtime export. Retain the original editor drafts. Send to Test still replaces a changed revision and ends active visits. Release is a separate operation.
