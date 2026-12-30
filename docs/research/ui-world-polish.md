# UI / world polish (2026-10-23)

Source: the original's program (the study's `src/game/`) and the constants in `SoulbringeVCnoeax.exe`.

## Ground items

`inv_drop_item_at_pos_jittered` **0x58195c** and `inv_drop_item_at_person`
**0x469778** store terrain height, with no persistent height lift or rest rotation.
`gfx_draw_map_entity_model` **0x505fa8** transforms model vertices without rotation,
using the entity's stored height. It receives the terrain cell's order key from
`map_draw_visible_cells_and_objects` **0x50cf60**, tracks faces reaching that key,
and adjusts order-table entries by their overshoot. The original uses painter's
ordering here rather than coplanar polygons fighting in a modern depth buffer.

Rebuild: keep item positions, saves and model pose unchanged. Give only ground-item
renderers a negative depth bias (-0.00001, slope factor -1), on both face passes.
This is a modern depth-buffer equivalent of the original's terrain/item ordering,
not a recovered original Direct3D constant. It needs visual confirmation at steep
slopes and different camera distances; it must not affect doors, terrain or held items.

## HUD

`ui_update_hover_cursor_and_tooltip` **0x555140**, its HUD branch, asks for tooltip
0 on selected-item commands (7, 8, 15). `ui_get_tooltip_text` **0x557078** resolves
that to the selected object's name, respecting its identified flag.
`ui_init_menu_fonts_and_widget` **0x67f2f0** loads the tooltip font into 0x213acf4
(hbut). `ui_label_place_near_point` **0x556de0** anchors bottom-left at mouse
(x, y+32) in the upper screen half, top-left at (x, y-26) in the lower half.
`ui_widget_get_final_rect` **0x549fc4** shifts the label back into the screen clip.
`ui_draw_focused_widget_outline` **0x554b30** supplies its dark padded backdrop.
The rebuild uses the original bitmap font, one-pixel unpaired glyph spacing,
W/200 and H/154 padding at 640x480, and honours the tooltip setting.

`hud_rebuild_base_gfx_cmds` **0x68a3a0** gives side commands textured hover art;
the four round bottom buttons are plain hit rectangles over the bar artwork.
Rebuild: remove their invented translucent hover fills while preserving clicks
and side-button hover. No timed hover delay is added to the selected item.

## Hex departure and arrival

`FX_Invisible` dispatch in **0x5beb90** calls **0x522d94**: play indexed sound
**0x2d6 = 726**, `WAV_FX_Invisible`, **m-h1.wav** (`data/wavs.dat`), and start a
controller at t=63. **0x522f40** subtracts 1.5*g_frame_dt (real-time 30 ms units),
then writes signed byte trunc(2*t-128) at object+0xa9. Once t<0 it sets hidden
bit 2 at +0xa8 and spawns 50 dust particles. Duration is 63*0.03/1.5 = **1.26 s**.
Constants were read directly from PE addresses 0x3689328 (double 1.5),
0x3689330 (0), 0x3689380 (2), 0x3689384 (128).

This is a **shade ramp, not an alpha curve**: `gfx_calc_actor_shade` **0x543acc**
adds the signed byte to terrain/distance shade and clamps -128..127. The original
darkens to black before hiding. The rebuild applies that same offset to all body
parts (including skirt/wing) and feeds the resulting brightness to the held-item
renderer; the hidden flag suppresses both body and held item.

`FX_Visible` calls **0x5223d4**: clear hidden bit, set shade -127, play
**0x2e3 = 739**, `WAV_FX_Visible`, **twinkle.wav**, and immediately spawn 50 dust
particles. **0x522e70** starts at t=63 and uses trunc(-2*t), restoring shade 0
when t<0. The scripts decide when these commands run; travel itself adds no
invented screen fade or extra wait. The existing hex activation script separately
plays `hex-stone-activation.wav` and waits 2000 ms on first activation.

Dust in **0x5223d4 / 0x522f40**: integer x/y jitter -50..49, height +0..255,
half-size 10..39, acceleration -0.4 per tick, age +0.25/tick, eight frames.
Integration **0x4681c0**, age expiry **0x4f6f60**, ground expiry **0x4f8610**.
The UV table at 0x2b8f7fc is populated by **0x683ed0**: texture page **91**,
eight 16x16 cells, u=16*frame, v=48..64. The rebuild uses those billboards with
additive blending and depth read. Particle ordering, exact random sequence and
blend parity remain unverified without original/rebuild visual comparison.

## Save-library imports

This is rebuild tooling, with no original gameplay analogue. `SaveService.ImportLibrary`
builds an ordinal set of existing entry `Source` values before importing and skips
matching library directory names. Add each successfully imported source to that set.
Already imported saves retain their slot, bytes and metadata. Separate libraries with
the same source name intentionally count as the same source, following the existing
metadata identity. Missing/deleted save slots are importable again.
