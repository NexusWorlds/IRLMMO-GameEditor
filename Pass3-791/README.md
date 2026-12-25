# Linked maps | GameServer 791

Apply on the GameServer PC with 790 installed. Extract the whole archive into its own folder, open PowerShell there and preview the four source changes. The installer defaults to `D:\IRLMMO\IRLMMO.GameServer`.

```powershell
.\Install-Travel.ps1
```

If the preview succeeds, schedule the container restart with players out of active runs. Then run

```powershell
.\Install-Travel.ps1 -Apply -RebuildApi
```

The script checks file hashes, backs up changed files beside the server checkout, builds API and Admin, runs the filtered server tests, rebuilds the two containers, then checks readiness and build 791 with walkOnLinks 1. It restores changed sources on build or test failure. For a deployment failure, inspect Compose status and logs before retrying. Deployment does not automatically roll back. No database migrations, event publication or client update required for this change.

Use an existing reciprocal link between maps at the same publication stage. Walk the party leader onto the sign. Confirm one transfer and a safe landing for everyone. Walk back, then stop nearby and click or tap the sign to confirm the original action still works. Check that a member cannot take the party across, and that a locked route stays locked. The Map Editor playtest in 0.105.1 supports both inputs. Leave the same-map automatic teleport setting alone.
