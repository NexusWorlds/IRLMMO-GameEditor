# Frostlight Festival 758

Run on the GameServer PC after Sync 756 or Donation 757. The donation fix is included. Extract the archive and run from the extracted folder.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Festival.ps1 -Apply -RebuildApi

The default checkout is D:\IRLMMO\IRLMMO.GameServer. Use -ServerRoot to specify another checkout. Omit both switches for a read-only preview. The installer checks the expected sources, backs up changes, builds the API and runs selected regressions. A build or test failure restores previous source. Deployment briefly restarts only the API. After a Docker or readiness failure, check Docker logs before retrying. Source and backup remain available at that stage.

Wait for "GameServer API is ready. Frostlight festival 758 installed." Upgrade Android to Alpha 0.1.225 (758) and Windows to 0.0.166. Already published projects receive the default invitation automatically. There is no need to republish, re-add a project, move its marker or start a new edition. For customizations use Game Editor 0.87.0, Seasonal Events, Community project, Sync from server, then Festival appearance. Keep the same project ID, edition and audience. Changing audience selects a separate journal.

## Smoke checks on a staff event

1. Open the tree. Check personal and shared progress, local dates, the invitation, the guide and standings. Scroll players and guilds independently. Check donations still consume the exact bundle and award tokens once.
2. Verify that 100 percent before the celebration keeps the star unlit. After the ceremony an eligible character sees their own named gift. An ineligible visitor sees no parcel. Allow one background refresh and the next map update after earning a new gift.
3. Tap the parcel. Verify the reward receipt, inventory or overflow mail, and disappearance of the gift. Re-entering must not grant another gift. Earn another eligible milestone or daily reward to see a new parcel. Uncollected earned rewards are still covered by automatic settlement.
4. Open Achievements and Event Journal. Check earlier editions after the event closes. Ranks become final on settlement. If a character helped multiple guilds, the journal displays the rank of the guild that received most of that character's Spirit. The current standings highlight current membership. Staff and public results are distinct.

The existing publication route still targets Frostlight Village. The style data, shared UI, personal reward and journal mechanisms are reusable. Adding a different live festival requires registering its publication and village in the server.
