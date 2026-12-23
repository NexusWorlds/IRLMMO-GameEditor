# Fine placement and tabletop decorations

Matches Game Editor 0.72.1, Android Alpha 0.1.194 (727), Windows 0.0.136. This is a contract and test pack for the GameServer project. No server migration has run.

## Definition import

Merge Furniture.server.json by item definition ID. There are 84 authored designs, including nine new tabletop items. Preserve existing ownership, prices, vendor links, recipes and grants unless intentionally updated. Verify the matching catalog.json against these IDs. Its six extra original visual overrides include **item.home.furniture.simple_table**, a usable surface. Apply their positioning to existing items without creating duplicate definitions. Use catalog.json for the wall flag and wallRuns. WallPlacement.json retains the nine wall IDs and adds the facing wall spans described in Yard-Walls.md. Keep room, wall width, protected areas and movement validation. Existing personal and guild edit permissions still apply.

Positioning belongs to the server definition. Players send only their placement adjustment. Store mode, canRotate, limitX, limitY, step, layer, collision, overlap, attach, snap and optional surface. All distances are integer cm. Fixed disables fine offsets while keeping normal grid drag. Limited defaults to ±25 per axis, allowed limits 0–100. Step is a UI increment from 1 to 25, default 2. A final step may clamp to a limit. Free rebases to the nearest 5 cm anchor at each move, leaving only −2 to 2 cm on each axis. It never bypasses room checks. Wall items support Fixed or Limited. When canRotate is false, require 0 for a new placement and unchanged angle on later moves. Preserve earlier saved rotations. A wall switch changes angle. Fixtures default to Fixed with no rotation. Legacy floor decorations default to Ground and allow overlap. Other ordinary furniture defaults to Furniture with Limited positioning and rotation enabled.

Use collision to set layerType to furniture or floor_decoration in definitions and placement snapshots. Movement blocking uses the anchor as before. Overlap is independent. Reject footprint intersections when both definitions prohibit overlap. Layer determines drawing order, Ground, Furniture, Surface, Elevated, then Wall. Attached items draw above the supports. Never infer permissions from layer.

## Wire and data

Add a nested adjustment to PlaceFurnishing, MoveFurnishing and RotateFurnishing. Echo the complete object on the mutation result, HTTP snapshots, SignalR placements, visitor updates and reconnect. A move may change only the adjustment, or change position and angle together. Preserve all existing lease, inventory, expected revision, action ID and row version checks.

```json
{
  "positionXCm": 100,
  "positionYCm": -50,
  "rotationDegrees": 0,
  "adjustment": { "x": 2, "y": -4, "parentFurnishingId": "", "u": 500, "v": 500 }
}
```

Default old rows and new unattached items to x = y = 0, empty parent string and u = v = 500. Use a nullable database key and serialize no parent as an empty string. Preserve adjustments on old-client operations that omit the object. Reject ambiguous legacy moves of attached items until the client updates. The visual point is (anchorX + x, anchorY + y), with positive Y up. Check the rotated footprint at both the anchor and the shifted position against placement bounds, walkable regions and protected zones. Wall anchors remain on their validated run. Their visual offsets are limited and applied after projection. Keep width, end clearance and occupied span checks at the anchor.

## Attached example

```json
{
  "positionXCm": 100,
  "positionYCm": -50,
  "rotationDegrees": 0,
  "adjustment": { "x": 0, "y": 0, "parentFurnishingId": "EXISTING_TABLE_FURNISHING_ID", "u": 420, "v": 600 }
}
```

- Use the parent furnishing instance ID, never a placement ID or item definition ID. Require the same active home or hall, profile, room, zone and floor. Check materialization and ownership permissions in the same transaction. Require a declared parent surface, an attachable nonblocking child with overlap enabled, zero offsets and u,v in 0–1000. No self, missing, nested or cyclic attachments.
- Store the parent's grid anchor on attached children. Recheck child placement bounds and restrictions. On parent movement update children atomically with the parent, broadcast all changed placements and new revisions. Refuse pickup of a parent with children. Dragging a child clear sends an empty parent and an ordinary validated floor placement. No item is consumed or duplicated by moving or detaching it.
- The rectangle uses thousandths of the displayed artwork, left and top measured from the upper left. The child point inside it is measured from the lower left. Clients rotate the normalized pair per facing, using (u,v), (v,1000−u), (1000−u,1000−v) or (1000−v,u) at 0, 90, 180 or 270 degrees. They use the actual face dimensions and parent lift. Children stay upright. Reset returns to (500,500). With snap enabled a drag up to 12 cm outside the rectangle clamps to its edge. With snap disabled the point must be inside. Server validates the normalized result.
- Server integration tests should cover a 2 cm move without changing the anchor, a 25 cm limit, a rejected 26 cm offset, blocked rotations, negative Free coordinates, shifted doorway rejection, a wreath on both side walls, stacking books on a desk, rotating/moving the parent, pickup rejection, detach, foreign and stale IDs, lease loss, duplicate commands, reconnect, a visitor and legacy snapshots. Test homes and a permitted guild member separately. Verify that an adjustment-only save changes the row version and that another device sees it after a fresh login.

The preview uses generated sample instance IDs. Never import editor preview rooms into player homes. The nine props have no assigned acquisition path in this handoff. Use a test grant until prices and recipes are approved.
