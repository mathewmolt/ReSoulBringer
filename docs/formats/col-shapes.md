# `.col` collision shapes

2D collision outline of one placed object, drawn in the object's local ground plane. Plain text (CRLF).
Shipped: 891 files, 128 in `data/` and the rest in `levels/<dir>/`, named like the object's model (`barrel.ob` +
`barrel.col`). Reader: `Soulbringer.Formats.Model.ColFile`; converted by `sbtool import col` to
`assets/collision/<dir>/<name>.json`.

Two loaders read the same file: `xform_place_collision_object` (0x67d5c0, the shapes, called when the object is
placed) and `xform_load_collision_shapes_file` (0x67e8a0, flags/settings/centre, called for every xform by
`xform_load_all_axis_rects` 0x67f1e0). Both skip a record whose flag bit 0 is set; a missing file prints
"Warning, no col file".

## Layout

```
<free text line>          the author's original path, e.g. "F:\wineng\levels\eriv\anvil.col"; ignored
AXIS_RECTS: <nr>          counts
POLYS:      <np>
CIRCLES:    <nc>
AXIS_RECTS:               nr rectangles, 4 ints each, one per line: x1, y1, x2, y2
POLYS:                    np polygons: a line with the point count n, then n lines "x,y"
CIRCLES:                  nc circles: radius, then "x,y" (the centre)
FLAGS:                    zero or more words until SETTINGS:
SETTINGS:
POWER= <n>
MASS= <n>
CENTRE_OF_MASS:
x,y
```

Reading is `fscanf`-based, so line breaks are free. `POWER`/`MASS` are read as numbers (all shipped values are small
ints, kept as floats by the reader). Every shipped file has the leading path line; the reader also accepts a file without it.

- **Rect**: if `x1 > x2` or `y1 > y2` the game swaps them (and prints a warning). When the placed object's angle is
  non-zero the rect becomes a 4-point polygon, corners in the order (x1,y1) (x2,y1) (x2,y2) (x1,y2), reversed.
- **Polygon**: at most 32 points (the original has a 64-int stack buffer and no check). Points are scaled by the
  placement's x/z scale (+0x18/+0x20) and truncated to int.
- **Circle**: `radius, cx, cy`; the centre is scaled, then rotated by the placement angle:
  `nx = cos*sx + sin*sy`, `ny = cos*sy - sin*sx`; the radius is not scaled.
- **Coordinates** are in the model's units, `x` = model X, `y` = model Z (the ground plane; see ob-models.md: model
  Z = file `b`). The renderer's collision API takes them added to the object's position `rec+0` (x) and `rec+8` (z).
- **FLAGS** words seen: `CAN_COLLIDE` (758 files), `IS_DOOR` (118), `CAN_MOVE` (3). `CAN_ROTATE` is parsed by the
  game too (unseen in shipped files). Flags have no effect unless the shape counts are non-zero. In
  `xform_load_collision_shapes_file`: when `CAN_COLLIDE` is set and neither `CAN_MOVE` nor `CAN_ROTATE`, the object is
  placed as a static collider (`xform_place_collision_object`); otherwise it is a movable one (loaded by
  `xform_load_col_settings_place_movable` 0x67ed40, not read for this spec).
- **POWER / MASS**: physics values for movable objects (all shipped 1). **CENTRE_OF_MASS**: x,y passed as the last
  two args of `xform_place_collision_object`.
- The placement flags handed to the renderer depend on the record, not the file: `0x4cf` if record flag 2, else `0xcf`
  / `8` / `0x86` / `0` from the caller's flags, plus `|4` for the object named `ewcart` and `|2` for `nscart`.

## JSON export

```json
{ "canCollide": true, "canMove": false, "canRotate": false, "isDoor": false,
  "power": 1, "mass": 1, "centreOfMass": [-28, -42],
  "rects": [[-56, -96, -1, -2]],
  "polygons": [[-12, -3, -45, -3, -38, 31, -20, 31]],
  "circles": [[150, -520, -511]] }
```
`rects` are `[x1,y1,x2,y2]`; `polygons` flat x,y lists; `circles` `[radius,x,y]`. Values are the file's ints, unswapped.

## Verification

`sbtool validate col`: 891 files parse (552 rects, 259 polygons, 68 circles); counts read match the header counts.

## Unknowns

- `xform_load_col_settings_place_movable` (0x67ed40) semantics (movable objects) beyond the flags above.
- Whether `IS_DOOR` is read at all by the game (the loader only tests CAN_MOVE / CAN_ROTATE / CAN_COLLIDE).
