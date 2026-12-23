# Guild Raid 766 R3

This replaces the original 766 and R2 installers. R3 fixes how Windows PowerShell 5.1 reads Reconnect.json. All three reconnect edits are still required. Use a fresh extraction folder. The installer validates three guest reconnect edits within JoinRealtimeAsync and keeps the server room scheduler, heartbeat and disconnect code. It accepts the original and updated room write implementations. The original installer stopped without modifying source. Keep the Android 766 and Windows 0.0.174 builds.

Install over Guild Raid 765 on the GameServer PC. Extract outside the checkout. Run in PowerShell from the extracted folder.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-GuildRaid.ps1 -Apply -RebuildApi
~~~

Omit both switches for a read-only source check. Use -ServerRoot for a different checkout. The installer saves backups, builds the API, runs required state and PostgreSQL query translation checks, then runs related server regressions. A failed build or test restores source before deployment. A successful check rebuilds only the API, which briefly disconnects players. Wait for "GameServer API is ready. Guild Raid 766 R3 installed." If Docker fails, inspect its output and the source backup before restarting.

No database constraint changes, data edits, season republish, progress reset or boss balance changes. The combat session keeps the return courtyard ID. The initiator and all joining characters clear the home instance and role when entering combat. A guild room reconnect preserves the fight. On exit, only a valid guild occupant in the original open courtyard returns there. Otherwise the character returns to exploration. The guild reservation clears immediately on a rejected start with no persisted fight. An existing fight or newer attempt is preserved.

## Verification

With Android Alpha 0.1.233 (766) and Desktop 0.0.174, stand at the completed Snowman. Ready on both, then Awaken before expiry. Check both characters enter the same Yeti session. Finish or retreat and check movement, the Raid tab and another ready attempt. Failed submissions remain on the Raid tab. Rejoin battle is available when the server returns an active session for that participant. Test a second start with the other platform leading.
