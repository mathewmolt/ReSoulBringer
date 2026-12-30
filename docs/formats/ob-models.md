# `.ob` models (`SJLOBFILEV1.0`)

Static 3D meshes: houses, docks, barrels, props, items. Plain text (CRLF), one file per model.
Shipped: 1,742 files, in `data/` (global props and items) and `levels/<dir>/` (level objects). Every shipped file has
exactly one `OBJS` record and no `FACE4` records. A model name is the file name up to the first `.`; a placed object
(`levels/*` object tables, see level-points.md) refers to it by that name.
Reader: `Soulbringer.Formats.Model.ObModel`. Converted by `sbtool import models` to glTF (below).

Loader: `model_load_ob_file` (0x55e4e4), called per `MODEL=<name>` line by `model_load_datafile_list` (0x67d290).
The original appends everything to global arrays (vertices, object records, quads, triangles) and rebases the
indices by the counts already loaded; this reader keeps each file self-contained.

## Layout

The file is read with `fscanf`, so whitespace is free; the original's formats use `,` between values. The reader
splits on whitespace and commas.

```
SJLOBFILEV1.0
VTXS <nv>          counts: vertices, OBJS records, POLY4 (quads), POLY3 (triangles), FACE4
OBJS <no>
POLY4 <nq>
POLY3 <nt>
FACE4 <nf>
VTXS               section keyword, then nv lines "a,b,c"
OBJS               no lines "v0,v1,v2,v3,v4,v5,v6,v7"
POLY4              nq records (below)
POLY3              nt records
FACE4              nf records
```

Section keywords are consumed by `fscanf` literals; the counts are not checked against anything else.

### Vertices

`a,b,c` are ints. The loader stores them as floats with an axis swap: **game X = a, Y (up) = c, Z = b**
(`p[0]=a; p[2]=b; p[1]=c`). Units are the world's (a cell is 256 units): a barrel is about 175 wide and 210 tall.

### Objects (`OBJS`)

Eight ints per record, stored in the 0xc4-byte model record:

| # | field | record offset | meaning |
|---|---|---|---|
| 0 | vertex count | +0x00 | vertices of the object |
| 1 | triangle count | +0x08 | POLY3 faces |
| 2 | quad count | +0x10 | POLY4 faces |
| 3 | FACE4 count | +0x18 | FACE4 faces (loaded, unused by the draw code; none shipped) |
| 4 | first triangle | +0x0c | index into the POLY3 list (+ triangles already loaded) |
| 5 | first quad | +0x14 | index into the POLY4/FACE4 list (+ quads already loaded) |
| 6 | first FACE4 | +0x1c | index into the quad list |
| 7 | first vertex | +0x04 | index into the VTXS list; stored as a pointer |

Face vertex indices are **relative to the object's first vertex**. The record also carries the name (+0x20, up to
the first `.` of the path) and class flags at +0x40 set by name (`model_set_name_class_flags`, 0x55f554: bit 0 and
bit 1 for fixed name lists; bit 0 means "drawn by the mouse-pick draw path", bit 1 "distance culled"). The names
are in the original's string table and not imported here; they matter for drawing, not for the mesh.

### Faces

POLY4 (quad), per record:

```
i0,i1,i2,i3                  vertex indices
u0,u1,u2,u3,v0,v1,v2,v3      texel coordinates, all u then all v
page                         texture page id (byte)
flags                        byte
```

POLY3 (triangle) is the same with 3 indices and `u0,u1,u2,v0,v1,v2`. FACE4 reads `i0,i1`, 4 us + 4 vs, page, flags,
and one more int that lands in the third index slot (the fourth is zeroed): an unfinished variant, treated by the
reader as a quad with `Extra` set. No shipped file has one.

- **u, v** are texel positions inside the 256x256 texture page (0..255; some files reach 256), stored as shorts.
  Normalised: `u/256`, `v/256`, origin top-left like the page PNG.
- **page** is the texture page id (0..127 slot space) used for the texture-usage histogram
  `model_build_texture_usage_table` (0x55f414); the draw code batches faces per page. Shipped ids span 50 distinct
  values up to 85. Slot `N` is filled at start-up from `tpageN` (`gfx_tex_load_tpage_range(0, 0x70)`, 0x4c45c0,
  called from `game_init_and_run_main_loop`), then the level's page pack overwrites the ids it holds
  (texture-pages.md). So a face's page is the level pack's page if the pack has that id, else the global `tpageN`.
  `data/*.ob` models use ids 60..64 only, which no level pack holds: global tpages.
- **flags** bits 0 and 1: if either is set the face is drawn from both sides; otherwise it is culled when
  back-facing (`xform_draw_model_with_mouse_pick`, 0x557384: `!(flags & 3) && !front_facing`). Shipped values 0..3
  (bit 0: 3,000+ triangles, bit 1: ~3,900 triangles, 29 quads; 0: the rest). Other bits are unused.
- A quad is drawn as two triangles `(0,1,2)` and `(0,2,3)`.

Quirk: `levels/mine/store.ob` leaves out the `flags` line of every POLY4 and POLY3 record. The original's `fscanf`
would then read into the next record and fail, so the file is most likely never loaded. The reader treats a
`flags` value that is not on the line directly after `page` as 0, so all 1,742 files parse.

## Import: glTF

`sbtool import models [dir ...]` writes `assets/models/<dir>/<name>.gltf` plus `<name>.bin` (`dir` is `data` or a
level directory, lower case). Conventions:

- One node and mesh per `OBJS` record (always one), one primitive per (page, sidedness) pair.
- Positions: `(X, Y, -Z)` of the game's model space. The game's frame is left-handed (terrain.md); negating Z gives
  glTF's right-handed Y-up frame with the original winding preserved (verified in Blender with back-face culling:
  outside faces visible on the barrel, boat hull and house roof). Units are untouched (no metre scale).
- Vertices are not shared (each face corner has its own UV). UV = texel / 256.
- Materials are named `page_NN` (or `page_NN_2s` when double sided) and reference
  `../../levels/<dir>/pages/page_NN.png` (written by `sbtool import terrain`) when the level pack has the id, else
  `../../textures/tpageN.png` (written by `sbtool import textures`); run both imports first. `alphaMode` is MASK (page index 0 is transparent),
  nearest filtering, clamped.

## Verification

- `sbtool validate models`: 1,742 files parse; headers' counts match the data actually read; every object's
  ranges and face indices lie inside the file (38,923 vertices, 46,347 triangles, 1,677 quads in total).
- Blender renders of `eriv/barrel`, `eriv/boat` (small wooden boat) and `eriv/smithr` (smithy roof) with the page PNGs
  look right (planks, tiles and barrel hoops mapped correctly).
- Data quirk, not a rebuild bug: `faith/gate1.ob` (the town gates, e.g. door `deriv_faith`, parts #48/#49) is a
  shell with consistent winding (24 one-sided triangles, T-junctions at the hinge corners, open bottom), but its six
  hinge-edge triangles (x = 0) map u 0..40, v 0..208 of page 18, mostly palette index 0 (transparent key). The thin
  hinge-side edge is therefore largely see-through in the original as well (confirmed in the original game,
  2026-10-27). The raw data is pinned by `GateHingeEdgeTests`; the rebuild remaps those six faces at run time as
  [OB-011](../original-bug-fixes.md#ob-011--see-through-hinge-edge-on-the-open-town-gate-gate1ob).

## Unknowns

- Meaning of `flags` bits beyond the culling test.
- Why FACE4 exists (the loader fills `+8` with an extra value and clears `+0xc`).
