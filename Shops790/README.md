# NPC shops · GameServer 790

Install on the GameServer PC with 789 R3 already installed. Extract the ZIP outside your repository and open PowerShell in the extracted folder. The default repository is D:\IRLMMO\IRLMMO.GameServer. Supply -ServerRoot if needed.

1. Run `./Install-Shops.ps1` to preview and verify the source. Stop if any file differs.
2. Run `./Install-Shops.ps1 -Apply -RebuildApi` to back up source, apply, build, run the filtered .NET 10 suite and rebuild API and Admin. Use a maintenance window. A build or test failure restores changed sources before deployment. A Docker failure requires checking the deployment and backup manually.
3. Confirm /health/ready, then check /server-build for build 790 and shopCurrencies 1. No schema migration or season reset is required.
4. Roll out Android 781 and Windows 0.0.190 before publishing changes. Older festival clients see only single-item token offers. Older clients cannot reliably display ordinary inventory offers in tokens.
5. In Editor 0.105.0, review any pending work and sync current content. Open NPCs, select Merry, Holly Stitch or Pipkin, then Shop. Price buys one pack. Quantity sets items per pack. Max purchase sets packs per order. Listed controls visibility. Save the NPC. Publish seasonal settings for Frostlight vendors. Check the schedule, audience, edition and pending changes before confirming. Publish any brand new world item before selling it. Ordinary inventory shops use world publishing. No map edits are needed for prices.
6. Use a test environment first. Try a mixed shop, stale price, insufficient funds, pack maximum and repeat confirmation. Verify the item count, one ledger debit in the selected currency, no charge on refusal, and that resync preserves both prices. Check Pipkin's companion exclusivity and Merry's separate quest menu. Revert test settings before release.

Unedited events retain the existing 26 token offers. Unlisting everything keeps the shop empty. Dedicated village pet and furniture checkouts retain Gold. Ordinary token offers require the public event.
