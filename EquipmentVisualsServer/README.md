# Equipment Visuals R5

This one-time GameServer update requires World Creation R4. It accepts an existing LayerLab style on a new item or a replacement or removal on an existing item. Changes use the normal Publish world permission, preview, confirmation and release history. The item definition already stores the assignment. No database migration, Admin deployment or client update is required for existing artwork.

## Install on the GameServer PC

1. Extract this ZIP into a new patch folder outside the GameServer checkout. Keep the server folder, manifest and scripts together. The default checkout is D:\IRLMMO\IRLMMO.GameServer.
2. Run Install-and-test.cmd with .NET SDK 10 available. The installer checks all six files before writing. On a source mismatch, keep the current source and report the listed filename. The installer saves affected source files in a unique backup folder. It builds the API and Admin and runs the full server tests. Build and test failures trigger a source rollback. Do not deploy if any step fails.
3. After a successful run, deploy the API with the usual procedure. The installer does not deploy. On the editor PC, open version 0.63.0 and refresh the snapshot in Release Centre → Publish world. Check for “Equipment visuals · R5 ready”. Keep any unsent draft.
4. Use a private test item for the first release. Open Items & Equipment → Details → Choose worn art. Preview a compatible layer, choose Use this style, save the record and review the release. When the artwork is already in both clients, only the server item definition changes. New source artwork must be distributed first.

## Verify on both clients

- Check the inventory icon stays the same. Equip the item, reopen the character sheet, then compare the character, map avatar and another player’s view after refresh. Check unequipping restores the underlying appearance.
- Clear style on a test item and check the underlying layer. Use History to roll back the release. Existing assignments return to their preceding values. Reversing item creation disables the new ID to preserve player history.
- Existing items change for every holder. A main-hand book can use a left-hand graphic. Off-hand visuals can replace it according to equipment display order. Equipment slots, combat stats and handedness have separate controls.

A dry run from this folder is available with PowerShell using .\Install-EquipmentVisuals.ps1 -CheckOnly. For a different checkout, pass -ServerRoot with the absolute checkout path.
