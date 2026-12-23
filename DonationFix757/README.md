# Frostlight donations 757

Install on the GameServer PC with Frostlight Sync 756 already applied.
Extract the archive and run this from the folder containing Install-Donation.ps1.

    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-Donation.ps1 -Apply -RebuildApi

Omit both switches for a read-only preview. The default checkout is D:\IRLMMO\IRLMMO.GameServer.
Use -ServerRoot to specify another checkout. The installer checks the expected sources, backs up changed files next to the checkout, builds the API and runs selected tests. If the build or tests fail, it restores the files before deployment. Deployment briefly restarts the API only. If Docker fails or readiness times out, check the API logs before retrying. The installer retains the patched source and backup at that stage.

Wait for "GameServer API is ready. Frostlight donation fix 757 installed." Reopen the tree and submit the previously failed donation once. Check the bag, personal and community Spirit, token balance, daily allowance and journal. Seven bundles costing two linen each at 25 Spirit and 4 tokens per bundle should use 14 linen and award 175 Spirit and 28 tokens at normal rates. A fresh 30-token allowance will have 2 remaining.

The fix records the authenticated economy operation before consuming inventory. The client action ID still identifies retries. Inventory, project credit and the wallet commit in the same transaction. No schema migration, client update, event republication or reset is required.
