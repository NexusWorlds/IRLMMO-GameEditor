# Linked adventure maps • server handoff

Keep this package private. Extract it outside the server checkout. Use the server PC and its project instructions. Run the following in PowerShell from the extracted folder.

```powershell
$root = 'D:\IRLMMO\IRLMMO.GameServer'
.\Install-Adventure.ps1 -ServerRoot $root
dotnet run --project .\Check\Check.csproj -c Release
```

The first command checks six source baselines and two new files. If any source differs, merge Edits.json against the current code on the server PC and repeat validation. The allocator check needs .NET 9. After reviewing the changes, use the following to back up and patch source only.

```powershell
.\Install-Adventure.ps1 -ServerRoot $root -Apply
Set-Location $root
git diff --check
dotnet build .\server\IRLMMO.Api\IRLMMO.Api.csproj -c Release
```

Run SourceSizeBudgetTests, existing Finder, adventure, quest, dungeon release and delivery tests and the full server suite according to the checkout's instructions. Verify serialization of old Finder state, per-map claims across restarts and the readiness of every human in a premade. Run the normal deployment process only after the build and tests pass. The installer makes no database, deployment or release changes. For source rollback restore the six originals in the printed backup folder and remove only the two new source files from this patch.

## First session

Use Android 729 and Desktop 0.0.140 or later. Upload the two files in Maps individually as Test content. Check for collisions with prior prototypes before uploading. Both use their existing IDs. Enter Frostlight Village via the staff-enabled Finder. The market is intentionally absent from the list. Keep the two maps at the same stage. With a party of two to five, have the leader use Travel at village (10, 11), then market (14, 12). Check an existing parcel stays collected after returning. Test a refused travel during a pending roll, a lost response, an outdated token, a disconnected member and a staff permission loss. Use a second party to verify shared visibility and separate objectives. Verify client memory, network rate, frame time and gate contention under sustained traffic.

## Scope and limits

Format 10 maps have a maximum of 256 by 256 cells, 24,576 tile entries, 512 placements, 4,194,304 sheet pixels, 6 MiB of PNG data and 4 MiB of map and linked JSON. Only the entered map's presentation is sent. The server can retain party progress for eight maps per run. Only claims persist for previously visited maps on a server restart. Live room membership is held in one API process under the existing finder gate. Do not assume cross-VM routing.

The village prefers 30 and caps at 50. The market prefers 20 and caps at 35. Social matches may exceed the soft limit. A party reserves seats as a unit. Nearby non-party actors are limited to 12 within 12 tiles and a combined 24 KiB of source appearance text per update. Public roster updates are spaced at least 600 ms apart except on entry. The byte budget excludes JSON escaping, positions, party actors and other state. Empty rooms close on departure. Abandoned groups expire after 30 seconds on a subsequent presence sweep. This controls public visibility. Combat, loot and objectives use each party's existing run. This is a single-process first pass. No live capacity guarantee is implied.

The village daily and idol will use existing quest and world-boss systems. No seasonal boss spawns inside these maps.
