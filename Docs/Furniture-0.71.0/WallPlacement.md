# Wall placement for staging

Editor 0.71.0, Android 724 and Windows 0.0.133 use the existing position and rotation fields. The 75 bundled item definitions are byte-identical to [Furniture.server.json](../Furniture-0.70.0/Furniture.server.json). Merge by ID if they have not already been imported. Acquisition rules and guild editing rights remain separate.

[WallPlacement.json](WallPlacement.json) is a reference for server validation of the nine bundled wall items. It is not an import script. For later custom items, take IDs marked **wall** and the **wallRuns** object from the matching staged furniture/catalog.json.

## Validation

- Check ownership, lease, active room and layout revisions as usual. Resolve wall status from the authoritative item definition. Validate in one transaction against other active placements on that floor, excluding the current placement.
- Each row in wallRuns for the room asset gives angle, fixed coordinate, start, end, horizontal art offset and vertical art offset, in degrees and centimetres. Only the first four values affect placement. Missing rooms have no usable walls.
- At 0 degrees the back wall fixes Y and X varies. At 90 degrees the left wall fixes X and Y varies. At 270 degrees the right wall fixes X and Y varies. Require the fixed coordinate exactly and a 5 cm grid. The free coordinate plus and minus half the item's width must be inside the span, inclusive.
- For two hangings on one span, require centre separation of at least half their combined widths plus 6 cm rounded up to the next 5 cm grid point. Keep the 10 cm deep floor_decoration footprint and existing area, walkable and protected clearance checks. Furniture and rugs may sit below hangings.
- Allow MoveFurnishing to change both position and rotation. Persist both and include them in the mutation response, subsequent snapshots and realtime broadcasts. Keep older positions readable and allow pickup. Validate new moves without rewriting saved homes during an upgrade.

## Two-client test

1. Grant a Hollybell wreath, Festival lights and a chair to a test owner. Enter the Starter Cottage and have another player visit.
2. Drag the wreath onto the left wall above storage. Switch to the right wall using the arrow. Verify the visitor sees the new angle and position. Save, reconnect and compare the two clients.
3. Try the window, the door, an occupied spot and the front yard. Confirm the owner can still pick up the wreath. Test the longer lights on both side walls of the Expanded Cottage and compare the glow. Repeat in a guild room only once guild editing permissions are available.
