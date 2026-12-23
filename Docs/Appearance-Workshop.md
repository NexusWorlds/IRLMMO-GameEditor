# Appearance workshop

Editor 0.67.4 • Android Alpha 0.1.184 (717) • Windows 0.0.126

## See the whole outfit

Open **Asset Library → Appearance sandbox**. Try the Giant Candy Cane, Christmas Wreath and Alchemist fire with a bat and an enemy. Switch **Lighting** to Snowfield for a light background or Moonlight for a dark one. **Turn** flips the player. **Attack** starts a local animation. Pause and scrub or step through it to check the grip and where the flames land. Choose **Original** under Simulated coating to compare. Use **Full**, **Reduced** and **Off** to check readability.

![Local preview with a coated candy cane and wreath](Appearance-Sandbox.png)

The sandbox uses local art and the Windows animation renderer. It never uses a potion, awards a reward or calculates damage. Lighting changes the backdrop. Opening **Sandbox** inside an equipment preview also brings in the current draft.

## Fit fire to the axe

1. In **Asset Library**, open LayerLab **Right hand 18** and select **Visual effects & colours**.
2. Pick **Axe edge** and enable **Handles**. Zoom in if the control points are close together.
3. Drag each turquoise point to an end of the cutting edge. Pull the gold point out to curve the fire. Drag away from the points to move the entire effect.
4. Check **Attack1**, **Walk** and **Turn** at quarter speed. Use **Play** to resume. The three handles apply to the primary fire layer on hand equipment. The second layer has its own sliders.
5. Name the look and use **Save copy**. In an item draft, apply the preset to the worn artwork and save the item.

![Two endpoints and the gold curve control](Flame-Handles.png)

## Create gear and colour variations

Open **Asset Library → LayerLab** and select a piece that moves the way your new artwork should. For example, search for **Right hand 18** to use the axe grip. Click **View on avatar** in the preview panel or double-click the tile. The import button is in the window that opens.

The importer supports both hands, tops, bottoms, boots, gloves, helmets, eyewear and back items. Hair, face and body layers have no artwork import button. For your own artwork, choose **Import artwork using this template → Choose PNG or WebP art**. A transparent background lets the character show through around the edges.

For bottoms, enter one style name. Choose **bottom**, **bottom_l** and **bottom_r** in turn and load the artwork for each piece in the same window. Each row keeps its image, position, scale, rotation and colours while you work. **Reset alignment** preserves the selected artwork. **Restore this part** discards edits to that part only. You can leave any part unchanged.

To recolour existing gear, select a part and click **Pick material colours**. Sample a colour on the original, choose its replacement and adjust the colour range. Reduce the range if a nearby shade changes too. To use one palette for the whole style, check **Share this part’s palette across all parts**. Uncheck it to return to individual palettes.

Use **Place attachment point** to align a spot on the new artwork with the template centre. The template controls the skeleton and mesh deformation. Check the whole outfit with **Preview on avatar**, then click **Save new style** once. Auto searches up to four artwork pages. Saving creates one local style and a 128-pixel PNG of the assembled garment. Assign the new worn style and inventory art separately.

In **Asset Library**, **Show earlier styles** reveals unassigned custom styles used as templates for a newer style with the same name. Their artwork and IDs are preserved. Assigned styles stay visible.

## Dress a LayerLab NPC

Open **NPCs → Appearance → Custom equipment**. Select any thumbnail to put that piece on the NPC. Each selection changes only its own slot. Click the hat, top, pants and boots in turn to see the complete Santa suit. The candy cane uses the right hand and the wreath uses the left.

Each slot also lists its custom styles by name and ID. Earlier versions remain available in the dropdown, marked **earlier**. Use a numbered option to restore a base piece, or **None** to clear an optional slot. Save the NPC once when the preview looks right. The outfit is independent of item ownership and generated inventory icons.

![Santa outfit in the NPC Appearance tab](NPC-Custom-Equipment.png)

If a saved piece is unavailable, use **Locate Android project…** to connect the project containing its artwork. The draft keeps its style IDs. Dedicated sprite NPCs keep their own artwork. Check the matching avatar packs and server support for the selected NPC styles before publishing.

## Create a pet or enemy

Select the creature in **Asset Library** and choose **New variation**. Enter a name and unique lowercase ID, preview an animation, set its size, and try **Material colours** or an effect preset. **Save variation** creates a local catalogue entry linked to the original animations. The 128-pixel icon and 256-pixel portrait use the recoloured idle frame. Find PNG exports in the GameEditor project’s **GeneratedArt** folder.

## Use a saved variation on an enemy

In **Enemies**, create or open an enemy. Open **Appearance → Saved variations** and choose the name and visual key you saved. The list appears when the connected Android project has custom enemy artwork. You can also use **Browse enemy and boss avatars** and search by name or ID. Custom artwork carries a **CUSTOM** or **CUSTOM BOSS** badge.

Change **Preview pose** to check the colours and effects during an attack. Save the enemy draft. The **Variant key** on the Profile tab is a separate gameplay field. Leave it unchanged when you only want to switch artwork.

![Flame Wolf selected on the enemy Appearance tab](Enemy-Variation.png)

## Seasonal presets

| Holiday | Effects |
| --- | --- |
| Christmas | Snowfall, String lights, Candy swirl, Golden stars |
| Valentine | Floating hearts, Pink sparkles, Rose petals, Heart orbit |
| Easter | Flower petals, Pastel sparkles, Butterflies, Rainbow trail |
| Halloween | Flying bats, Ghostly mist, Soul flames, Haunted aura |

## Before publishing

Sync and rebuild both clients after saving new art or catalogue variations. Test with matching client packs and check the [server handoff](../Equipment-Profiles-Server-Handoff.md) before using any new keys on a live server. The editor keeps unsupported effect changes local. Scheduling events, creating game items, granting cosmetics and applying combat bonuses require separate content and server work.
