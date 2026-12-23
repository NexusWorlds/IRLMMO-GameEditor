# Kragthorn 739

Incremental server patch for Frostlight 737 with the 738 series updates. Install between fights. Keep the current festival schedule and maps. No new migration, client release or idol is required for the staff picker.

Extract the ZIP and run this from the extracted folder on the GameServer PC.

    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Update-Kragthorn.ps1 -Apply -RebuildApi

Omit both switches for a read-only preview. The installer checks source versions before writing, saves a backup beside the server folder, and runs the focused .NET 10 tests before rebuilding the API. If tests fail, source changes remain on disk and the API stays up. Review the failure before deploying. To undo, restore the files listed in the backup's Changes.json from that backup and remove the newly added KragthornTests.cs if listed as new. Rebuild the API after restoring.

## Playtest

With a public festival and no active world boss, open the staff radial and choose World Bosses, then Kragthorn, the Bellbreaker. This opens a public lobby and alerts players. Staff-only preview and disabled events continue to block public summons.

At ten fighters expect 224,000 boss HP. Two different goats arrive at 10 seconds with 8,960 HP each. Watch for Cinderhoof's targeted smash, Frostbite's raid breath, Twinkle's Shatterfrost and Hollyhorn's healing. Kill a caster during its windup to cancel the cast. At 5% there are three bells with 3,136 HP each and ten seconds to break them. The report combines repeated goats by type and all bells into one row. Action history keeps unique IDs. Resync the editor for scripted mechanics and the seven boss abilities.
