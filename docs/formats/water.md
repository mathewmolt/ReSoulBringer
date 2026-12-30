# Water (liquid surface)

A level's water is not stored in the map files. The level script `data/script/<level>.s` sets it at load with

```
SetLiquid <area> <level> <amp> <speed>        e.g. eriv:  SetLiquid ALL 80 20 5
```

// was: script_handler_world_fx_sound_commands (0x5beb90) "SetLiquid", console_cmd_water (0x4c5a28) (dev
`setwater`/`watertest`/`waterclear`), map_anim_tiles_init (0x67b5e0), map_anim_cells_mark_below_level (0x678560),
fx_update_frame_effects (0x4dd420), gfx_draw_visible_xform_models (0x4dcf20), gfx_water_draw_cell_rect (0x677de0).
Reader: `Soulbringer.World.WaterSurface`; drawing `Render.WaterMeshBuilder` + `Platform.MonoGame.WaterRenderer`.

## Record

Each `SetLiquid` appends a 0x14-byte record (table 0x1fcd928, count 0x1fcdba8):

| off | field | from |
|---|---|---|
| +0x0 | float wave amplitude | `<amp>` |
| +0x4 | float wave phase (radians) | 0, advanced per frame |
| +0x8 | float phase speed | `<speed>` x 0.01 (radians per 30 ms unit) |
| +0xc | float base level (height, same units as terrain `z`) | `<level>` |
| +0x10 | int area index | `<area>` via `str_table_find` (case-insensitive) |

`<area>` names an `areas.dat` record (level-objects.md) or `ALL`, the whole-map area the loader appends after
`areas.dat` (string at 0x36a9448, rectangle `0,0 - W*256-1,H*256-1`). An unknown name is ignored. Shipped values:
`ALL` in most outdoor levels (eriv 80/20/5, others 208..1650), `water`/`water2..4`, `newlava` (lava uses the same
surface), amplitudes 2..20, speeds 2..20. `SetWaterType` and `SetWaterAnimSpeed` exist too (type 0 everywhere;
anim speed 0 in five scripts, i.e. no tile animation there).

## Which cells are water

Per cell an 8-byte record (0x1f4d928): flag byte, float phase. At level load all flags are 0 and the phase of cell
(x, y) is `((x + y) & 7) * 0.125 * 2pi` (2pi as the constant 6.2825196).

`SetLiquid` marks, for each rectangle of the area (world units >> 8 = cells, each end clamped to 1..W-2 / 1..H-2,
cells `x0 <= x < x1`, `y0 <= y < y1`):

1. flag = 1 where `level + amp >= height` of any of the 4 cell corners (integer compare, `level` and `amp` truncated);
2. in scan order: flag |= 8 where the cell or its left, upper, upper-left neighbour is flagged (reads live values);
   flag |= 2 where the cell is flagged and the left, upper and upper-left are too;
3. flag |= 4 for cells whose 8 neighbours all carry bit 2 (not used by the draw path below).

eriv: 6625 cells (the river, the shore and the sea around the islands).

## Surface

Drawn after the terrain and objects every frame, for every record and every rectangle of its area, per flagged
cell (the original only visits the visible cell window):

- corner `c` height: `level` if the flag of corner cell `c` (cell, +1, +W+1, +W) has no bit 8, else
  `level + amp * cos(cellPhase[c] + recordPhase)`: a slow swell.
- If no terrain corner is above the water corner, the whole quad is drawn (triangles 0,1,2 and 2,3,0). If some
  terrain corner is below and some above, the triangles are clipped against the terrain along the cell diagonal
  (`gfx_water_draw_cell_triangles*`: the original has no depth buffer). If the water is at or below the terrain at
  all corners, nothing. The rebuild draws the quad when any corner is above (or all equal) and lets the depth test
  do the clipping.
- Texture: page **86 (0x56)** of the level pack, a 4x4 grid of 64x64-texel tiles = 16 animation frames. All water
  cells show the same frame, corner `k` takes the tile's corner `k`. The frame counter advances by
  `g_frame_dt * 0.5` (0x6b86e0, `SetWaterAnimSpeed n` sets n * 0.01) and wraps at 16; `g_frame_dt` counts real
  time in 30 ms units, so about 16.7 frames/s and a 0.96 s loop. Record phases advance by `g_frame_dt * speed`,
  wrapping at 2pi (eriv: 0.05 per unit = 1.67 rad/s, a 3.8 s swell).
- Blending: renderer list 4 with vertex colour `0x80808080` (order-table mode `0x80000000`): alpha 0x80 = half
  transparent, grey 128 = texture colour under MODULATE2X. Key-colour texels (index 0, alpha 0; 800 of them on
  eriv's page) are dropped.
- The "blue shimmer" is in the page itself: dark grey-brown texels with scattered blue ones (36,36,76),
  (20,20,44)... that change from frame to frame; over the dark river bed at half opacity it reads as dark water
  with moving blue glints.

Region: water is drawn whatever the current region (both branches of `gfx_draw_visible_xform_models` draw it;
`gfx_water_draw_cell_rect_b` is the variant used when the current region is not 0/5).

## Not ported / open

- The dev-console `dbwater` toggle (fixed first tile) and the `setwater` console path.
- `SetWaterType` (0 everywhere): which of the two draw variants or textures type 1 selects.
- The rebuild runs the script's `SetLiquid` lines unconditionally (none of the shipped ones sit under an IF).
- Underwater fog/`Underwater` and water damage (`WaterDamage`, hcoll.dat flagged cells) are gameplay, not here.
- The water surface has no collision; deep water blocks only through hcoll.dat cells (docs/mechanics/movement.md A7a).
