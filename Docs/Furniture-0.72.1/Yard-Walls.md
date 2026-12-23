# Facing walls in home yards and the guild courtyard

Game Editor 0.72.1, Windows 0.0.136, Android 727. This is the complete replacement data for the 726 fine placement handoff. If 726 has already been applied, only the nine eligibility changes and three yard maps are new. No new protocol fields or permission grants.

## Server changes

1. Merge the nine IDs listed in WallPlacement.json as wall decorations eligible for indoor_or_outdoor, based on Furniture.server.json. Include their environment in inventory-backed furnishing records, editor validation and snapshots. Keep ownership, availability, price, grants and recipes unchanged. Other designs still obey the environment authored in the editor.
2. Replace the wall runs from the matching catalog.json or WallPlacement.json. Preserve all eight indoor maps unchanged. Use the actual zone asset key to resolve runs. Keep separate floor IDs for personal yards (yard) and the guild courtyard (front_yard). Keep existing guild edit permissions.
3. Accept a wall item outside only when its environment allows the yard and the anchor fits a declared span on that map. Reject arbitrary lawn placements, the open wooden fence, doors, side fences and gates. Non-wall items keep their existing checks. Use the same lease, zone revision, active layout, idempotency and inventory checks as for indoor moves.
4. Treat a switch between facing sections as MoveFurnishing. The angle remains zero while X or Y changes. Preserve adjustment when cycling. Include the saved coordinates and adjustment in the response and visitor snapshots. Keep wall art offsets separate from the stored anchor and nudge. No update of existing indoor placements is needed.

## Coordinates and width

Each row contains [angle, fixed coordinate, start, end, art offset X, art offset Y] in centimetres except for angle in degrees. Yard rows all face forward. Require rotationDegrees = 0, positionYCm equal to the fixed coordinate, and positionXCm on the 5 cm grid. The whole hanging must fit, using the larger of visual and footprint widths. Each end of the width interval must be between start and end inclusive. Keep the existing rotated 10 cm deep footprint within placement bounds and clear of protected areas.

Check occupied mounts on the same section, excluding the placement being edited. Require centre separation of at least half the combined widths plus 6 cm, rounded up to a multiple of 5 cm. Clients select the nearest available point for a drag. The arrows visit the next or previous eligible section in data order, skipping spans that are occupied or too short. A front-facing item stays upright. Negative Y offsets on gate walls are intentional.

| Zone asset | Building sections | Gate wall sections |
| --- | ---: | ---: |
| home_yard_starter_v1 | 2 | 0 |
| home_yard_expanded_cottage_v1 | 6 | 2 |
| guild_hall_courtyard_v1 | 2 | 2 |

## Acceptance tests

- Starter yard, use the 205 cm Festival lights at (-370,315,0). Move to (300,315,0) with an offset of (0,2). Verify the new anchor and nudge survive a reconnect. Reject (0,315,0), a second overlapping string and a side angle.
- Expanded yard, accept the same string at (-400,640,0) and (-400,-725,0). Reject the narrow section beside a window for a string this wide. Check the 102 cm wreath fits at (-1130,640,0). Keep the gate clear.
- Guild courtyard, accept an authorized decoration at (-500,1795,0) or (500,-1795,0). Reject edits from a visitor. Test visitor visibility on both clients. A stale indoor-only definition must still reject outdoor placement.
- Verify older indoor mounts, wall turns, tabletop attachments and pickup. Use Housing-Server-Handoff.md for the fine placement contract.
