# Terrain: `.hed`, `.map`, `.spt`, `.spg`, `.rom`

One set per map in `levels/<dir>/`, named after the map (`eriv/EAST.*`). `data/maps.dat` names the map of a
level directory (`thard/` holds two). All little-endian. Reader: `Soulbringer.Formats.Map`.

## Coordinates and units

- Grid of `WIDTH x HEIGHT` cells (from `.hed`; 32..256 per side), row-major, index = `row * WIDTH + col`.
- World units: **256 per cell**. Cell `(col,row)` owns the grid corner at world `(col*256, row*256)`.
  World `x` grows with the column (east / right on the top-down map), `y` with the row (south / down).
- Height `z` is a plain int in the same units, **up** is larger (camera is lifted to `z >= height`,
  // was: gfx_camera_keep_above_terrain 0x4534f0). eriv spans 0..4421.
- This is a left-handed frame when z is up. Our MonoGame layer maps `(x, y, z) -> (x, z, y)` (Y up), which
  gives the right picture: a straight-down view with screen-up = -Z matches `build/maps/<level>.png`.
- The last row and column only provide corner heights; ground quads are drawn for `0..W-2 x 0..H-2`.

## `.hed` (text)  // was: map_load_header (0x4c4ba0)

```
MAP NAME:east.map
DIMENSIONS: WIDTH:128 HEIGHT:128
VER:4
```
`VER` selects the `.map` layout; missing = 0. Every shipped map is `VER:4`.

## `.map` (binary)  // was: map_load_level_files (0x4c2a00), type MapCell

VER 2..4: the file is the raw cell array, `W*H` records of 0x38 bytes (eriv: 917,504 bytes).
VER 0/1 (0x68-byte records, cell fields at different offsets) exist in the loader but in no shipped file;
not implemented.

| off | size | field | meaning |
|---|---|---|---|
| 0x00 | 4x int | u[4] | 16.16 texel u of corners TL, TR, BR, BL (TL = this corner, TR = col+1, BR = col+1,row+1, BL = row+1) |
| 0x10 | 4x int | v[4] | 16.16 texel v, same order |
| 0x20 | byte | page | texture page (0..127) in the level's page pack |
| 0x21 | 3 | - | padding/unknown |
| 0x24 | int | height | corner height |
| 0x28 | sbyte | shade | light: 0 normal, -128 black, >0 brighter |
| 0x29 | byte | flags | bit0 draw ground as one quad; bit1 split along TR-BL (else TL-BR) |
| 0x2a | byte | feature mask | nonzero = cell has a raised feature; bit k = draw feature face k |
| 0x2b | byte | ? | unknown |
| 0x2c | ushort | feature index | into `.spt` |
| 0x2e | byte | ? | unknown |
| 0x2f | byte | hide ground | nonzero: ground not drawn |
| 0x30 | int | xform head | runtime model chain; rebuilt at load, ignore |
| 0x34 | uint | region flags | bits 1..2: authored compass north quarter-turn (compass.md); other bits runtime |

UVs are rounded to whole texels at load (`(v + 0x8000) & ~0xffff`) plus a driver edge inset that is 0 on
the order-table renderer // was: gfx_quad_uv_snap_inset (0x4c355c); gfx_init_renderer (0x597110) sets the four
inset globals to 0 when `g_gfx_use_order_table`, else min +0x8001 / max -2. The rebuild always filters bilinearly,
so it insets every ground and feature quad by half a texel at its min and max u and v (`TerrainMeshBuilder.Inset`). Normalised UV = `u / 65536 / 256`.
Most cells use 64x64 texel tiles inside a 256x256 page.

Ground draw rule // was: map_draw_visible_cells_and_objects (0x50cf60): skip if region hidden (see `.rom`),
if `hide ground`, or if the cell's feature has shape 0. Two triangles per cell, diagonal from flags.

Light: the per-vertex light is `shade` (faded towards -128 with distance from the camera between two radii,
// was: gfx_project_visible_map_cells 0x50f710; docs/mechanics/atmosphere.md, `DistanceFade`) looked up in a 256-entry grey ramp at index
`shade+128`: the index itself up to 128, `*1.5` clamped to 255 above // was: gfx_init_renderer (0x597110).
Grey 128 is "texture colour unchanged": stage 0 uses D3DTOP_MODULATE2X (texture x vertex x 2; D3d7Lib's colour-op
table at 0x10020440 maps field 4 to 5 = MODULATE2X, and `g_d3d_stage0_modulate` 0x100786c4 flags it so cards without
2x get the same primitives drawn a second time with ONE/ONE blending, `d3d_order_table_flush` 0x10009550). Values
above 128 brighten up to twice the texture colour. The rebuild draws the same additive second pass (R30;
TerrainRenderer), stencil-guarded so every pixel is added once (without it, pixels on the shared edge of two cells
were added twice: the thin white lines between ground tiles); checked against original top-down captures (build/shots/r30/sbs_tile*.png: mean brightness within 1-5 %).

## `.spt` raised features  // was: map_load_features (0x4c3f30), type MapCellFeature

Array of 0x28-byte records (count = size / 0x28; max 4000).

| off | size | field |
|---|---|---|
| 0x00 | 8x ushort | face UV index per face, into `.spg` |
| 0x10 | 9x short | vertex height relative to the cell height (top polygon first, then ground points on inner edges) |
| 0x22 | byte | shape 0..9 |
| 0x23 | byte | ? |
| 0x24 | ushort | extent along the row axis (y), 0..256 |
| 0x26 | ushort | extent along the column axis (x), 0..256 |

Shapes (in-cell, `E` = extent): 0 whole-cell block (ground hidden, 4 walls + top); 1..4 a strip `E` deep along
the north/east/south/west edge; 5..8 L-shaped corners (NW, NE, SE, SW) = two strips meeting; 9 whole-cell
top face only (ground still drawn). Faces: wall `k` joins top-polygon edge `k -> k+1` down to the terrain
under it; the top is face 4 (4-vertex shapes) or faces 6/7 (L shapes, split at the inner corner). Face
quad corner `i` takes face-UV corner `i`; wall corner order is (top k+1, top k, ground k, ground k+1).
// was: map_draw_cell_feature (0x4fb4fc), map_feature_compute_corner_heights (0x4ac374),
map_feature_calc_edge_heights (0x4bf7d8)

**Face light and culling** // was: map_draw_cell_feature (0x4fb4fc), gfx_fill_quad_triangles_from_points_lit_cull
(0x50e870): each face vertex takes the light of one cell corner: its own corner, or for an in-cell coordinate the
side the shape stands on (east shapes x = 256, south shapes y = 256, else 0), not the cell's NW corner for all
(docs/mechanics/lighting.md A7). Faces are one-sided (back faces culled).

**Features of another region** // was: map_draw_cell_feature (0x4fb4fc), map_compute_cell_region_border_flags
(0x4ad228): a feature whose cell region is not visible from the current region is *not* skipped. Its face mask is
replaced by a per-cell table (0x34acefc) that holds `borderFlags & mask`: the wall bits facing a neighbour cell of a
different region (north 1, south 4/0x10, west 8/0x20, east 2/8 depending on the shape: shapes 0-4 and 7 use
W 8, E 2, S 4; 5: W 0x20, E 2, S 0x10; 6: W 0x20, E 2, S 4; 8: W 0x20, E 8, S 0x10; 9 none). Left/right neighbours
are plain index -1/+1 (no column-edge check). This is how a hut's outer walls (region 1 cells) show from outdoors
while its inside does not; skipping them left the eriv huts with missing walls. (The loader would read this table
as the `.rom`'s second 64 KB; no shipped file has one, so it is always the computed border mask.)

**Shapes 1-8 in the original** use 6 or 9 vertices: the extra ones are the inner-edge ground points with their own
heights (`+0x10` shorts 4..8, relative to the cell height), not the bilinear terrain. The rebuild still uses the
bilinear terrain for those points (identical on flat cells; open for sloped ones).

**Collision**: every feature shape 0..8 is also a blocking rectangle set in the ai grid regardless of its height, and
shape 9 is open; hcoll.dat/invis.dat change that per cell (docs/mechanics/movement.md A7a).

Unknown / approximated: the exact vertex order of L-shape top faces 6/7 (UV rotation may differ); the
region border flag (MapCell +0x34 bit 3) that hides a feature; what +0x12..+0x21 hold beyond heights; +0x23.

## `.spg` feature face UVs

Array of 0x24-byte records (type MapTileUV): `u[4]`, `v[4]` (16.16 texels, same snap), page byte at +0x20,
3 bytes padding. Same layout as the first 0x24 bytes of a map cell.

## `.rom` regions  // was: misc_load_rom_tables_or_reset_defaults (0x4c4d40)

Always 65,536 bytes: one region byte per cell (grid index; only the first W*H used). The loader also tries
to read a second 64 KB table (per-cell feature face mask used for cells of a foreign region) but no
shipped file has one. Rule: a cell is drawn when `current == cell region`, or either is 5 (shared).
Interiors live in the same grid as another region (eriv: 0 outdoors, 1 = Allis's hut, 4 = Hammer's hut
area, the islands at the map edge); the current region is that of the cell the player stands on, set every frame
(`game_run_frame` 0x5edbd4 -> 0x2a988b8), so a doorway or a teleport both switch it (rebuild: `PlaySession.CurrentRegion`,
meshes rebuilt on change).
Missing file = defaults (not ported).

## Imported form (docs/asset-pipeline.md)

`sbtool import terrain [level...]` writes `assets/levels/<dir>/terrain.json` (format version 1; `TerrainAsset`):
`Hed`, `Width`, `Height`, `Cells` (every MapCell field above, UVs already texel-snapped), `Features`,
`FaceUvs`, `Regions` (the `.rom` region table, base64), `Points` (tele/spos/hexstone records),
`StartPointName` (from `maps.dat`) and `Pages` (ids with a PNG under `pages/`). The game
(`LevelLoader.Load`) uses it when present and falls back to the raw install otherwise; the two render
pixel-identically (eriv top-down). Nothing is lost in the conversion: every on-disk field is kept,
including the unknown bytes, so later findings need no re-import of the raw files beyond re-running the
importer. JSON was chosen over a binary of our own for diffability (eriv: 3.8 MB); revisit if load time matters.
The runtime-only fields (xform head, region flags) are carried but rebuilt by the game.
