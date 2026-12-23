# Adventure zone combat refresh 738.1

Apply after Dungeon Sync 738 on the GameServer PC. Run Install-AdventureSweep.ps1 -Apply, then Verify-AdventureSweep.ps1. Only after both pass, rebuild irlmmo-api from the server deploy directory. The installer backs up the previous source, refuses unexpected source edits and is safe to repeat. It does not change the database, clients, maps or Admin portal.

The query now compares the Preparing and Active status constants directly. Verification compiles the SQL with Npgsql without connecting to a database, then checks that a defeated wolf releases its tag while another fight remains active. The test uses a private in-memory database. After the API restarts, re-enter the Forest and verify one fight, the return to the map and the reward history. This fix does not replay rewards.
