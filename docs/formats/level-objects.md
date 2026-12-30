# Level object tables: `<map>.dat`, `rtr.dat`, `areas.dat`, `cam.dat`, `doors.dat`, `hcoll.dat`, `invis.dat`, `gmats.dat`

All in `levels/<dir>/`. `tele.dat`, `spos.dat`, `hexstone.dat` (named rectangles) are in level-points.md. Readers:
`Soulbringer.Formats.Level` (`ObjectsDat`, `RtrRecord`, `AreaRecord`, `CamNode`, `DoorRecord`, `CellTable`, aggregate
`LevelObjects`). `sbtool import objects` writes `assets/levels/<dir>/objects.json` (format version 1, every table, byte tables
as base64); `sbtool validate objects`; `sbtool dump level <dir> [--atlas atlas.json]`.
World units as in terrain.md: x east, y south (row axis), z / height up, 256 per cell.

## `<map>.dat`: the object table  // was: model_load_datafile_list (0x67d290), map_dat_load_object_placements (0x55dc34)

Text, CRLF, named after the map (`eriv/east.dat`). Header `SJLRESOURCEFILEV1.0`, `MODELS=n`, n lines `MODEL=pine.ob`, then one line per
placement. The `.hed` `VER` selects the record (all 58 shipped levels are VER 4):

```
O=1,X=11391,Y=26142,H=415,RX=0.392657,SX=1.000000,SY=1.000000,SZ=1.000000,DF=0,COL=0      VER 4
(VER 3 stops after DF; VER < 3 after SZ)
```

| key | xform record | meaning |
|---|---|---|
| O | +0x10 | index into the MODEL list (the xform holds the model record pointer). Out of range: VER < 4 is a fatal "dodgy .dat file", VER 4 silently stops loading |
| X | +0x00 | world x |
| H | +0x04 | height (z, up), absolute, not relative to the terrain |
| Y | +0x08 | world y (the model's Z axis) |
| RX | +0x0c | rotation about the up axis, radians |
| SX, SY, SZ | +0x18, +0x1c, +0x20 | scale along model X, Y (up), Z |
| DF | +0x25 | region byte (see below) |
| COL | +0x38 | bit 0 set: no collision shapes (`.col`) are loaded for this object |

The xform record is 0x44 bytes (`g_xform_table`, 0x357e1b8): +0x14 next xform in the cell chain, +0x24 drawn-this-frame flag,
+0x2c message, +0x30 id (from `rtr.dat`), +0x38 flags (bit 1: owned by a door, bit 2: model reaches > 1000 units, drawn through
the large-object candidate list). Each xform is appended to the chain of the cell `(Y/256, X/256)` (`cell +0x30`)
// was: map_load_models_and_index_xforms (0x6865e0).

**Transform** // was: gfx_transform_and_project_vertices (0x67d120). A model vertex (X=a, Y=c up, Z=b, ob-models.md) becomes
`xm = X*SX, zm = Z*SZ`, `world x = xm*cos + zm*sin + X`, `world y = zm*cos - xm*sin + Y`, `world z = Y*SY + H`
(`cos`/`sin` of RX). That is scale, then rotate (a `CreateRotationY` in the (x, up, y) space), then translate; no
translation by the model's own origin. Faces keep the file's winding; in (x, up, y) space they are clockwise seen from outside
(Direct3D), so a one-sided face is culled with `CullCounterClockwise` (verified by rendering eriv: barrels, boat hull, house roofs).

**Region** // was: map_draw_visible_cells_and_objects (0x50cf60) pass 2. The current region is the region byte of the
cell under the camera's followed object (normally the player), selected in `game_run_frame` (0x5edbd4,
target id 0x3575f84 -> person +0xac -> map position +0x14/+0x16 -> .rom table 0x3561334 -> current byte 0x2a988b8).
It does not come from the camera eye's cell or each placement's cell. A placement is drawn only if
`current == DF`, or either is 5 (shared); outdoors is region 0. There is no adjacent-region indoor placement pass.
eriv: 89
placements region 0, 21 region 1 (the huts' interiors).

The later **large-model pass** (`gfx_draw_visible_xform_models`, **0x4dcf20**) additionally draws candidates
when the current region is 0 or 5, without testing their DF. Candidates are models whose maximum unscaled
horizontal vertex radius, truncated to an integer, exceeds 1000 (`map_load_models_and_index_xforms`,
**0x6865e0**). A placement already drawn by the cell pass is not drawn twice. This matters for market's
`hutr1` at (18688,14848): DF=1, but its roof must still draw outdoors. Region changes select meshes afresh;
there is no persistent cutscene roof-hide set or roof alpha fade in these original paths. The ordinary
black distance fade still applies.

Roof investigation: `sbtool shot market 18800 16500 384 --yaw 180 --region 0` reproduces the
reported house beside the inn (the screenshot is market, rather than eriv). A render at `beb1972` is
byte-identical to pre-fix HEAD; the first object-renderer commit `625a873` also omits this roof (54 placements,
772 one-sided triangles). Its region-only filter omitted the candidate pass from the beginning. Restoring
that pass gives 55 placements and 820 one-sided triangles. `RoofVisibilityTests` checks the radius boundary,
indoor/shared regions, PubIntro completion, the outdoor mesh, and original-format save/load.

**Roof height** (checked against the original, 2026-10-23): a model vertex lands at `H + y*SY`, with x/z scaled by
SX/SZ, rotated by RX and offset by X/Y. That's `gfx_transform_and_project_vertices` (**0x67d120**: `[v+4]*m2 + ty`),
called from `xform_draw_model_with_mouse_pick` (**0x557384**) and its `_b` variant (**0x558da8**) with xform
+0x18/+0x1c/+0x20 as m1/m2/m3 and FILD of +0x00/+0x04/+0x08 as tx/ty/tz. `map_dat_load_object_placements`
(**0x55dc34**) stores H at +0x04 and SY at +0x1c unchanged. `model_load_ob_file` (**0x55e4e4**) stores the file's
`a,b,c` as `(a, c, b)`, so the third value is up. Nothing outside the door and editor code writes +0x04/+0x1c.
The hut walls are `.spt` features (cell height + the +0x10.. shorts, `map_draw_cell_feature` 0x4fb4fc), not part
of `hutr1`, which is a roof-only model with lowest y 380. The rebuild matches all of this. Market's inn hut at
(18688,14848) has `H=384, SY=1.2`, so its eave sits at 840 over 816 wall tops. That 24-unit gap is in the data and
in the original. The other huts fit: market (19712,21248) `H=436 SY=1` is 816 over 816, nforest 1536 over 1536,
and emoors 1424 over sloped tops from 1406. `RoofGapTests` pins these original values.
The confirmed [OB-002](../original-bug-fixes.md#ob-002--roofs-floating-above-their-terrain-walls)
now lowers affected runtime placements through `OriginalBugFixes`, keeping SY and source/save data unchanged;
the full all-level survey is recorded there.

Quirk: eriv's list has both `Bpoly.ob` and `bpoly.ob` (case-insensitive duplicates); `dhex1` lists `Bpoly.ob` but has no such file
(no placement uses it; the original's behaviour on a missing file is not checked).

Verification (`sbtool validate objects`): 58 levels, 10,205 placements, every model index valid, every `.ob` present (one
unused exception above); `eriv` rendered with `sbtool shot eriv --top` fills the former black holes with houses, boat and
jetty at the positions of the study's map picture of eriv.

## `rtr.dat`  // was: FUN_0049e8d0 (reader, unnamed), xform_set_message_and_id_by_pos_and_model_name (0x49ea2c), xform_save_rtr_dat (0x49eaf0)

Three lines per record, `fscanf("%d,%d,%s\n%s\n%s\n")`:
```
15384,4179,cratey       x, y of the placement and its model name (case-insensitive)
none                    id      -> xform +0x30
c_r_erstone;            message -> xform +0x2c  (container contents `c_r_<item>;`, `c_i_ALLISBELL;`, signs `c_x_sign01;`, `none;`)
```
A record that matches no placement only raises the generic error helper. All 320 shipped records resolve (eriv: 18). The
saver skips records whose id is `none` and message `none;`, and xforms owned by doors (flag +0x38 bit 1). The message
prefixes `c_` are script commands of the object's click action (containers, items, signs); that mapping is for the script
specs. Unknown: what the id is used for besides door objects (door binding sets id = door name, message `c_o_<door>;`).

## `areas.dat`  // was: area_load_table_from_file (0x688d60), area_save_table_with_new_entry (0x688ba0)

Array of 0x128-byte records, read until a short read; the game then appends a whole-map default area.
```
+0x000  ushort[4] x N   rectangle i: x1,y1,x2,y2 (world units)       N <= 32
+0x100  int             N
+0x108  char[32]        name (bytes after the NUL are leftovers)
```
eriv: 17 areas (`brig`, `er_allis_hut`, `spider`, `river1`, `fox`, ...). Used by the script conditions `INAREA-`,
`OBJINAREA-`, `CARTINAREA-` (an area is the union of its rectangles), the same table also drives the water rectangles
(`gfx_draw_visible_xform_models`: each water record points at an area index). Unknown: precisely which areas are water.

## `cam.dat`  // was: gfx_camera_add_node_from_current (0x450964), console_cmd_camera (0x44e938), level_finish_load_and_init (0x58f810)

Text, one node per line, `ax,ay,az,bx,by,bz,name` (`%d,%d,%d,%d,%d,%d,%s`): A = camera position (`g_camera_a`), B = look-at point
(`g_camera_b`), x east, y south, z up; name 1..7 characters; at most 64 nodes (0x20-byte records at 0x3575fc0). Static
cameras for cutscenes and scripts (console `camadd/camsave/camon <name>`). eriv: 19 (`jetty`, `opening`, `ptalk`, ...), eye about 2 cells
from the docks target. Optional file.

## `doors.dat`  // was: door_table_read_records_from_stream (0x4824b0), door_read_link_pose (0x48276c), door_record_write_to_stream (0x481fa0), door_relink_transforms_for_level (0x48d2d0), door_bind_transforms_and_apply_pose (0x487714), door_update_animations (0x48c4c0)

Whitespace-separated text. Each door: a header, then always four part lines (unused ones all zero):
```
DOOR dallis 2 1 0 0.03 1 0 eriv       name, part count, state, flags, speed, progress, extra, level directory
90 15491 384 3340 15491 384 3340 4.71189 3.14126     part: saved xform index, pose A x,h,y, pose B x,h,y, angle A, angle B
```
Door record 0xe0 bytes (all levels' doors in one table; only those whose level equals the current directory are live).
- *state* (+1): 0 open (progress 0, pose B), 1 closed, 2 locked (both progress 1, pose A), transients 4 closing,
  8 opening, 0x10 locking (from `door_update_animations`, `door_activate_by_name` and the `dooropen` query = state 0
  or 8; docs/mechanics/interaction.md A1); all shipped eriv doors are 1 (closed, as placed). *flags* bit 0: no animation calls.
  *speed* is progress per second; *progress* is reset from the state on load (1.0 for states 1 and 2, 0.0 for 0).
- A part's object is found at load by position: the placement whose `(X, H, Y)` equals pose A; the saved index is ignored
  (a part without a match removes the whole door). All 310 parts of the shipped levels resolve (eriv doors: `door1` x2 for
  Allis, `smithdr` x4 for the smith, `gate1` x2 for each of the two arches).
- Pose at progress p: `position = B + (A - B) * p`, `angle = angleB + wrap(angleA - angleB) * p`. In eriv A and B positions are
  equal, so doors only swing (angles differ by pi/2). The door binds its objects by setting id = door name and message
  `c_o_<name>;`.
Unknown: `extra` (0 in all files seen?). Using doors: docs/mechanics/interaction.md.

## `hcoll.dat`  // was: FUN_0049f040 (reader), map_save_level_files (0x491af0, writer), level_finish_load_and_init (0x58f810)

64 KB, one byte per cell (index row*width+col, only the first W*H used). Non-zero cells invert the walk/collision shape the
ai terrain grid gets from the cell's feature: a flagged cell without a feature becomes shape 0 (blocked); a flagged
cell with a feature keeps the default shape 9 (open). Editor tools (flood fill, wireframe overlay) treat it the same way.
eriv: 11,212 cells flagged (the water and everything off the playable area; 15 of them are jetty/boat feature cells,
re-opened). Confirmed in ai.dll: docs/mechanics/movement.md A7a.

## `invis.dat`

`W*H*4` bytes, 4 per cell: `enabled, shape, extent a (y), extent b (x)`. An enabled cell overrides the collision shape sent to
the ai grid (shape clamped to 9, extents at least 2) instead of the cell's feature and hcoll: invisible walls (or, with shape 9,
an opened feature cell). eriv: 12 enabled cells. Optional (zeroed when missing). Collision: docs/mechanics/movement.md A7a.

## `gmats.dat`

32 KB in most levels, but its size does not follow the map size (three levels have other sizes) and **no string `gmats` exists in any of
the executables: the game never reads it.** Probably a leftover of the editor (2 bytes per cell, values 0, 2, 3, 6). Kept
as raw bytes in `objects.json`.

## Not covered

`pathfind.tyy/.tyz`, `bins.bin`, `ER1`/`ER2`, `.col` (col-shapes.md), the extra `.dat` files some levels carry (`hexy.dat`,
`hex.dat`, `lost.dat`, `passe.dat`: unread leftovers or other tables, not looked at).
