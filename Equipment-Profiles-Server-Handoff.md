# Animated equipment, actors and weapon coatings | GameServer handoff

## Workshop additions in Editor 0.67.0, Android 715 and Windows 0.0.125

These are client and editor changes. Keep the following server capability disabled until database reads, validation, publishing, broadcasts and both client versions support the same contract.

- Advertise `worldEffectWorkshopV1` for workshop extensions. Preserve the existing equipment, actor, alignment, advanced effects and custom style checks wherever applicable. The new flag grants no items or gameplay powers.
- A version 1 or 2 equipment profile can also carry one optional `tintTo` colour in #RRGGBB form. Use the existing periodMs for the colour cycle. Strip this optional key when checking the old required field counts.
- Each effect can contain `spread` (integer 10–300 percent), `lifetime` (integer 25–400 percent) and `endColor` (#RRGGBB). Both percentages default to 100. Lifetime controls particles only. A coating still expires according to the server clock. The additional kinds are `lights`, `swirl`, `heartorbit`, `butterflies` and `rainbow`.
- Allow actors to specify a single `second` object with the same validation as their first effect. Reject nested second layers and reject weapon-only trail, attackOnly, fireLength or curve fields on standalone actors. Equipment retains its prior two-layer limit.
- In creature_visual_catalog.json the optional top-level `variants` array refers to existing base entries by `variantOf`. Each entry supplies visualAssetKey, displayName, sizePercent (50–175), materials and optional actorEffect. Each of up to eight material rules has from and to (#RRGGBB) and tolerance (integer 0–100). Approve only concrete keys in deployed catalogues. Keys such as `pet.custom.rose` must never create a pet, enemy, reward, inventory record or shop entitlement on their own.
- Current avatar packs contain **53 entries**. Three more custom pages supplement the original custom equipment page. Never send these packs to builds expecting 49 or 50 entries. Version-gate the client packs as a pair and keep the previous pair available. Rebuild after changes to local catalogue or art and confirm approved key lists before enabling server references.
- Verify round trips of a two-layer seasonal look, an inherited mesh, and an actor variation on owner and observer. Then test a timed coating, including a repeated request, replacement, reconnect, expiry and removal. Keep all consumption, shop, crafting and bonus calculation on the server.

## Appearance studio in Editor 0.66.0, Android 714 and Windows 0.0.124

The following contract is a proposal implemented by the two clients for offline tests. Coordinate field names before enabling it. Keep flags absent until both clients have compatible packs. No live migration, shop grant or server change ships with this client update.

### Custom equipment

- Advertise `worldCustomEquipmentV1` only after a snapshot, draft, export, server reload, equip and appearance broadcast can round-trip a custom style. Preserve each normal slot range. Add 1000 through 1999 only on equipment fields with an actual approved skin for that field. Reject unused indices and character-creation requests for custom styles. Continue to apply the existing item type, slot and ownership rules.
- The first two entries are `gearRightStyle = 1000` (Giant Candy Cane, cloned from right hand 18) and `gearLeftStyle = 1000` (Christmas Wreath, cloned from left hand 9). Skin numbers are one higher than style values. Each uses a new region on custom_equipment.png. There are now 50 avatar pack entries. Older clients checked for 49. Serve these packs only to compatible builds and retain the previous pair for rollback.
- After each import, rebuild the Android and Windows avatar packs from the same source. Review the skin list, both pack hashes and the client version requirements before publishing. Android and Windows texture encodings differ. Item icons and inventory records remain separate.

### Extended effects

Require `worldAdvancedEffectsV1` in addition to applicable existing flags for any new effect kind or field. Allow snow, hearts, leaves, bats and bubbles for actors or equipment. A highlight can use `coreColor` in #RRGGBB form. Equipment and coating effects also accept `attackOnly` (boolean, default false), `curve` (integer from -100 to 100 for fire only, default zero), and a single additional effect in `second`. Validate the second object the same way, disallow another second layer. Attack visibility follows the current animation. These fields never authorize damage. Combat bonuses, stacking, duration and expiry come exclusively from server gameplay state.

### Player choices

Include an optional `appearanceStudio` object at the character sheet root for owned choices and removals, or on the bag entry for a coating. An example bag entry would carry this object.

```json
{
  "version": 1,
  "revision": "opaque-revision",
  "characterId": "current-character",
  "inventoryItemId": "source-stack",
  "choices": [
    {
      "id": "opaque-choice",
      "operation": "apply",
      "targetId": "equipped-instance",
      "targetName": "Giant Candy Cane",
      "name": "Ember oil",
      "activeName": "Frost",
      "expiresAtUtc": "2026-12-20T23:59:59Z",
      "bonusLabel": "+3 fire damage",
      "durationLabel": "30 min",
      "enabled": true,
      "effectiveAppearance": {
        "gearRightStyle": 1000,
        "equipmentVisuals": {
          "gearRightStyle": {
            "version": 2, "style": 1000,
            "color": "#FFFFFF", "accent": "#FFFFFF", "strength": 0, "pulse": 0, "periodMs": 2000,
            "effect": {
              "kind": "fire", "color": "#FD5328", "x": 0, "y": 0,
              "size": 80, "speed": 92, "density": 12, "opacity": 90, "behind": false, "curve": -24
            }
          }
        }
      }
    }
  ]
}
```

- Replace example IDs, date and values. Supply the full resolved look after selection for each preview. Provide unique IDs and at most 500 choices. Use `enabled: false` and a short `reason` to explain an unavailable target. Omit activeName and expiresAtUtc when no existing effect will be displaced. The countdown is for the existing effect. Use durationLabel for the proposed duration.
- For bag entries use `apply`. Also mark the entry `isWeaponCoating: true` and reject generic use on the server. Character sheet choices omit inventoryItemId. Use `equip` or `clear` for a reusable unlock and `remove` for a coating. Character and gear effects use effectiveAppearance. For a pet preview include `petVisualAssetKey` and its resolved effectiveAppearance.actorEffect. Per-player pet effect replication outside the studio still needs a live DTO and rendering pass.
- Both clients submit `POST /api/game/world/appearance/select` with clientActionId (UUID), characterId, expectedRevision, choiceId and, for apply only, inventoryItemId. Validate session, ownership, applicable target and slot, exact current revision, available stack and eligibility again. Validate the quoted replacement. Consume the item, update the effect and apply any gameplay modifier in one idempotent transaction. Enforce expiry even if a client disconnects. Reject stale or unauthorized requests without mutation.
- Return success (boolean), characterId and message. Refresh the bag and sheet from authoritative state and broadcast the effective look on use, change, expiry and removal. Test a retry of the same clientActionId and two concurrent choices for one stack. Reject a second spend. Account unlocks and paid purchases need independent server verification.

## Alignment addendum for Editor 0.65.1, Android 713 and Windows 0.0.123

The nine required effect fields below remain unchanged. Accept two optional fields on the same object. Reject unknown fields and duplicate keys. A missing field retains the original presentation.

- `rotation` is a clockwise integer from −180 to 180 degrees in the unmirrored pose. The default is 0. Applies to equipment, coating, NPC and creature effects.
- `fireLength` is an integer from 10 to 200 percent, only for equipment or coating fire. The default is 100. A single visible hand attachment uses this span along the weapon. The midpoint stays fixed.
- Require the existing capability for each type. Additionally return `worldEffectAlignmentV1: true` on the snapshot once the extended fields survive validation, create, update, clear, rollback, effective appearance, cache revision and remote observation. The editor checks this flag for edits involving either optional field. Older clients with an exact nine-field validator require the server to omit these extensions for them to retain the base effect.
- A colour picked graphically still uses `#RRGGBB`. No HSV values or combat changes go over the wire. Test rotation-only and length-only changes, negative and positive limits, and invalid types in the server suite.

Game Editor 0.65.0, Android Alpha 0.1.179 (712) and Windows 0.0.122 implement authoring and display. Server work belongs on Geoff's separate machine. Keep the existing v1 requirements below. No item, recipe, shop offer or combat change has been published. The three new snapshot flags are independent. Advertise each only after creation, edit, clear, rollback, snapshot and all runtime consumers work.

## Animated equipment

Require `worldEquipmentProfilesV2` alongside `worldEquipmentProfilesV1`, `worldEquipmentVisuals` and the existing world creation contract. Preserve the atomic `server/avatarOverrides` edit. Profiles without particles continue to use v1. One v2 example for the sample sword follows.

```json
{
  "gearRightStyle": 13,
  "equipmentVisuals": {
    "gearRightStyle": {
      "version": 2, "style": 13, "color": "#FFFFFF", "accent": "#FFFFFF",
      "strength": 100, "pulse": 0, "periodMs": 2000,
      "effect": {
        "kind": "fire", "color": "#FF591C", "x": 0, "y": 0,
        "size": 100, "speed": 100, "opacity": 95, "density": 12, "behind": false
      }
    }
  }
}
```

Use EquipmentArt.ValidProfile and ValidEffect in the editor's WorldContract.cs as the contract reference. Require exactly the nine effect fields above. Support fire, frost, lightning, smoke, sparkles, glow and orbit plus trail on equipment only. Colour is #RRGGBB. Offsets x and y are integers from −140 to 140 with positive y upwards. Size and speed are integer percentages 25–250, opacity 5–100 and density 1–18. Behind is boolean. Reject invalid or duplicate fields. Refresh the appearance version on effect-only changes. Do not accept any appearance as proof of a damage bonus.

## Actors

`worldActorEffectsV1` permits the optional NPC field `appearance/actorEffect` using the same effect object without trail. Support null before or after for add and clear. Preserve across snapshot, version, runtime appearance and local combat transitions. Use `actorEffect` at the root of the resolved avatar appearance. Creature catalogue artwork has an independent shared client-side actorEffect in the Android asset entry. A catalogue edit affects every use of that key after sync and builds. Per-spawn overrides would need a separate contract.

## Alchemy and other consumable sources

`worldWeaponCoatingsV1` permits the atomic item field `server/weaponCoating` on a consumable. The same world creation prerequisite applies. A new coating item has `server.itemType` set to `consumable`. Use an ordinary Alchemy recipe output referencing the item ID. Validate creation as well as changes and removals. Only support this capability when the server can deliver resolved equipment effects. Example definition for testing follows.

```json
{
  "version": 1, "durationMinutes": 30, "element": "fire", "bonusDamage": 5,
  "effect": {
    "kind": "fire", "color": "#FF591C", "x": 0, "y": 0,
    "size": 100, "speed": 100, "opacity": 95, "density": 12, "behind": false
  }
}
```

- Require all five fields. Duration is 1–240 whole minutes. Element none requires zero bonus. Fire, frost and lightning use a flat 1–1000 integer bonus per eligible hit. Element identifiers are lowercase. These editor limits and sample values are provisional. Review balance before publishing. A visual alone grants zero damage. Keep paid cosmetics cosmetic by default.
- Define an authoritative use operation with the owned consumable, target weapon instance, expected equipment state and an idempotency key. Resolve the definition on the server. Validate ownership, equipped slot, compatibility and quantity. Consume once and store the timed application in the same transaction. Reject stale or invalid requests without consumption. Return the updated inventory, appearance, active bonus and server expiry. Agree the request, response and error shapes with both client implementations before enabling player use.
- Proposed rules for review are one coating per weapon, explicit replacement, absolute UTC expiry through logout, inactive when unequipped and cleared on transfer. Preserve the authored tint and any underlying cosmetic. Overlay only the effect on the winning weapon layer, using its actual style. Restore the previous effect on expiry. Invalidate nearby, party, roster and combat caches even when the numeric style is unchanged.
- Calculate the bonus once on an eligible landed weapon hit. Specify mitigation, crit and multi-hit rules before enabling. Test misses, immunity, periodic ticks, off-hand attacks, damage recursion, switching gear during combat, simultaneous expiry and reconnect. Include the elemental amount in combat results. Clients render server outcomes.
- Test cosmetic-only and damaging potions, crafting and inventory use, repeated requests, replacement, trade, expiry, rollback, older clients and two observers. Verify that a paid entitlement cannot change damage. Coordinate smaller live limits or additional elements with the editor.

# Equipment profiles v1 • GameServer handoff

The Game Editor 0.64.0, Android Alpha 0.1.178 (711) and Windows 0.0.121 support equipment tints and pulses. Server integration belongs in the current GameServer checkout on Geoff's other machine. Leave the older Equipment Visuals R5 installer intact. This brief contains no installer or deployment steps.

## Wire format

Keep the existing item property `server/avatarOverrides` as the atomic unit for creation, editing, undo and optimistic concurrency. A plain item still has a single numeric style or an empty object. For example, this is the complete override for chest art 23.

```json
{
  "topStyle": 22,
  "equipmentVisuals": {
    "topStyle": {
      "version": 1,
      "style": 22,
      "color": "#FF7141",
      "accent": "#FFBA52",
      "strength": 100,
      "pulse": 55,
      "periodMs": 1500
    }
  }
}
```

1. Review `Source/WorldContract.cs` in the editor for EquipmentArt.Error and ValidProfile. Update the live API contract and tests against the current branch. Retain the existing style/slot whitelist, bounds and hand rules. Reject duplicate keys, unexpected properties, mismatched or missing style, invalid colour strings and unsupported versions. Numeric fields are integers. Both colours use #RRGGBB. Strength and pulse are percentages from 0 to 100. Period is 600–8000 milliseconds. A profile affects only the indicated layer. The second colour covers sleeves, helmet rear or trouser legs where present.
2. Inspect all readers that currently expect Dictionary<string,int> including world preview, audit history, snapshot, gameplay items, equipment composition, cache hashing and seed validation. Keep numeric overrides for existing consumers. Parse the optional profile independently. Avoid silently dropping the numeric style on old clients. Preserve plain legacy multi-layer reads where already supported.
3. Build effectiveAppearance on the server. Merge style numbers in established display order. For each winning layer, remove any previous profile for the same key even if the style number did not change. Then set the winner's matching profile, if any. A resolved appearance can have several profiled keys. Remove the entire equipmentVisuals object when empty. Never modify baseAppearance or trust a client profile on character creation/customization. The equipment row fallback uses item.avatarOverrides in the shape above.
4. Include the resolved profiles everywhere effectiveAppearance is returned, including the player's own sheet, nearby visuals, character roster, group and combat. Change equipmentVisualVersion on colour-only edits, removal and replacement. Invalidate affected caches and test a second observer. Do not transmit animation ticks. Each client animates locally.
5. Only advertise the top-level snapshot boolean `worldEquipmentProfilesV1: true` alongside the R5 and creation flags after the complete round trip works. Before that the editor retains a local draft and blocks publishing the affected item. Keep the capability off if any profile reader cannot preserve the complete edit or compatibility with existing clients has not been verified.

## Acceptance checks

Use a private item and a second character with the same plain base skin. Check R5 rejection, created item, update, rollback, unchanged stats/icon and no colour bleed. Test a second slot, changing just the pulse, logout/login, equip/unequip, same-style replacement, left-hand book plus shield, expired cached version, combat entry and remote observers. Test clients with and without v1 support. Run the server suite and leave installation to Geoff.

## Future cosmetic items • design only

Keep an item's authored appearance separate from player choices. A possible precedence is item default, owned cosmetic selection, then temporary coating. Removing or expiring an effect reveals the previous selection. Resolve each visual channel separately so a flame can coexist with a dye. Store ownership, use, expiry and compatibility on the server. Prefer a specific item instance for temporary coatings and an account unlock for reusable cosmetics. Define trade, logout, replacement and refund rules before implementation. For consumables, validate the target, apply the cosmetic and decrement inventory in a single idempotent operation. For shop items, grant a verified entitlement once. Keep appearance changes independent of power and item values. Fire, animated particles, player application UI and transactions are outside v1.
