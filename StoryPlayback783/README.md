# IRLMMO GameServer 783

Install on the GameServer PC with build 782. Extract the ZIP to a separate directory and run PowerShell there.

    .\Install-StoryPlayback.ps1
    .\Install-StoryPlayback.ps1 -Apply -RebuildApi

The first command previews the exact source checks. The second backs up the modified files beside the server folder, builds the API and Admin, runs tests including TestDungeonStoryPresentationTests, rebuilds the services and checks the running build. Use a restart window. The script restores sources if compilation or tests fail. After a Docker error inspect the service logs and health before retrying.

No migration, map export or journal reset. Existing runs should finish before restarting. Begin a fresh run through Santa afterwards. The initial package now includes the map identity, public story page fields and encounter identifiers on visible spawns. Journal credit, combat rules, gated objects and rewards remain server-controlled. Maps without stories keep the same projection. No previously earned item is changed.

Verify the mountain opening without opening the journal, Buttons walking with an existing companion, Pip's letter, the lever beyond the belts, and combat interruption. Check the epilogue and a second run. Use Windows 0.0.184 or Android 775 for the walking guide. Older 183/774 clients can use the new story delivery but only have the portrait. The new clients also recognize the exact previous public Factory export. Install 783 for future map edits.
