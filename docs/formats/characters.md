# Characters: `.ty7` / `.ty9` body parts, `scaling.dat`, `proportions.dat`, motion capture

Characters are not meshes. Each body part is a **billboard impostor drawn between two points of a
motion-captured skeleton**. The part was pre-rendered from many directions into texture pages, and every
frame the game picks the stored view nearest to the current camera direction relative to the limb. The
skeleton points come from motion-capture clips (`mcap/`) played by ai.dll.

Readers: `Soulbringer.Formats.Character` (`TyFile`, `TyRender`, `Ty9File`, `ScalingDat`, `ProportionsDat`,
`LimbSkeleton`, `MotionClip`, `CharacterDir`, `CharacterPageSource`). Engine logic: `Soulbringer.Character`
(`BillboardView`, `CharacterPoser`, `CharacterAtlasBuilder`, `CharacterAsset`). Tool: `sbtool validate
characters`, `sbtool import characters`, `sbtool character <name> --view N`.

All 3,871 `.ty7` and 50 `.ty9` files parse (335 directories, 243,618 views), along with 6 `SET.TY8` files and
261 motion clips (59,998 frames).

## Where the files are

| Directory | Contents | Pages from |
|---|---|---|
| `levels/<lvl>/<state>/<Name>/` (e.g. `eriv/ER1/AllisHam`) | `<limb>.ty7` per part, `scaling.dat`, `proportions.dat`, optional `type.dat`, `skirt.ty9`, `wing.ty9`, `wng0/wng1.ty7` | `levels/<lvl>/<state>/b16s.b16` / `bins.bin` (story-state pack, page ids 0x1c and up) |
| `data/PCStageN/PCStageN/` (the hero; N = 1, 2, 3, 3B, 4, 5 armour stages) | `.ty7` parts, `scaling.dat` (and `proportions.dat` in some stages) | `data/PCStageN/tpage55..59.b16/.bin` (raw 256x256 pages, ids 0x37..0x3b) |
| `data/` | `BODY.ty7`, `DOVE.ty7`, `WING.ty7` (doves) | `data/tpageNN` |
| `mcap/` | `ctypes.txt`, `mcapver.txt`, `<type>/SET.TY8`, `<type>/ctype.txt`, `<type>/<set>/*.cc0/.rft/.mpb/.trk`, `Info.txt`, `Derive.txt`, `angle.txt` | |

Level model dirs are found by `model_load_level_model_dirs (0x594cb0)`: every subdirectory of the level's
state dir becomes a model record named after the directory. The hero comes from
`model_reload_stage_model_and_tpages (0x5949a0)`, which uses the stage name and loads tpages 0x37..0x3b.
`CharacterPageSource` walks up from the character dir. At each level it tries `tpageNN.b16`, then
`tpageNN.bin`, then the `b16s.b16` pack and the `bins.bin` pack, and it finishes at `data/`. 16-bit pages are
preferred. Every page reference in the shipped data resolves.

## `.ty7`: view set of one body part

Text, CRLF. `// was: gfx_ty_load_renders (0x595b00)`. A variant, `gfx_ty_load_renders_skip_index (0x595f20)`,
drops one view; the model ctor uses it for the body part (index 11) of humanoids when
`misc_find_entry_index_by_xy_globals (0x6923b0)` matches a (rotation, elevation) key held in globals. Why is
unknown.

```
renders=0128          view count
flags=0000            bit 0 set = no twist: elevation-only selection (42 files); clear = oriented
-- per view, 6 lines:
rotation=0.224399     twist angle around the part axis, radians [0, 2pi)
elevation=1.570796    angle from the axis, radians [0, pi]; 0 = looking along the axis from end b
tpage=38              texture page id
u,v=21,46,61,46,61,70,21,70                 4 sprite corners on the page (texels)
originalu,originalv=-9,9,90,9,90,108,-9,108 the same 4 corners of the full square render frame (may leave the page)
ratio=5.657500        frame side / axis length
```

The views form elevation rings. Allis' head, for example, has one view at elevation 0 and 28 rotations at
pi/2, and so on. Mirrored rotations (r and 2pi - r) often share one sprite with the corner order reversed,
which is how flipped views are stored. Pages may hold sprites rotated by 90 degrees: the corner order of
`originalu,originalv` carries the orientation.

Per view the loader stores a 0x5c-byte `TyRender`:
`+0 next` (elevation-group list link), `+4 rotation`, `+8 elevation`,
`+0xc..+0x14 dir = (sin rot sin elev, cos rot sin elev, cos elev)`, `+0x18 quad UVs + page`
(`gfx_quad_uv_set (0x55205c)`), and `+0x3c` four corner offsets `(k0, k1)`.

**Corner offsets** `// was: gfx_ty_calc_quad_uvs (0x552640)`:
- `c` = frame centre = the integer average (C truncation) of the 4 `original` corners.
- If `o.x1 == o.x2` (the frame's 1→2 edge is vertical): `axis_u = (o.x1-o.x0, 0)` and
  `axis_v = (0, o.y1-o.y2)`. Otherwise `axis_u = (0, o.y1-o.y0)` and `axis_v = (o.x1-o.x2, 0)`. Each is
  scaled to length `s = min(frame w, h) / ratio`.
- Each sprite corner `p` is first inset: a coordinate that is not smaller than both neighbours' moves in by
  0.99609375 (`gfx_quad_vertex_coord_inset (0x5528dc)`). Then `k0 = (p-c)·axis_u/s²` and
  `k1 = (p-c)·axis_v/s²` (`gfx_quad_project_vertex_uv (0x552960)`).
- `k1` runs along the part axis and `k0` across it, both in units of the (scaled) axis length. The whole
  frame spans `ratio` axis lengths.

At load the views are threaded into **elevation groups** (`gfx_ty_renders_build_elevation_lists (0x67f630)`):
one linked list per distinct elevation, ascending, each sorted by rotation, with heads at self+0xc and tails
at self+0x10. `gfx_ty_renders_check_regular_grid (0x550be4)` sets self+0x14 when the inner rings are evenly
spaced (tolerance 0.01) and every ring has the same rotations. The rings exclude a pole at 0 and one at
pi ± 0.01. Selection can then compute the ring directly.

View-set object (0x38 bytes, vtable `0x6b8a00`): `+4` oriented flag, `+8` group count, `+0xc/+0x10` heads and
tails, `+0x14` regular flag, `+0x18/+0x1c` first and last inner ring, `+0x20` first ring elevation, `+0x24`
elevation span, `+0x28` centre fraction, `+0x2c` axis scale, `+0x30` count, `+0x34` TyRender array.

## `.ty9`: cloth parts

`tpage=N` followed by `u,v=` with 4 corners. One texture quad, mapped over a procedural mesh: the skirt
(`fx_skirt_ctor_from_stream (0x54f5c0)`, mesh from `skirt.dat` parameters, drawn by `fx_skirt_render
(0x54c860)` / `fx_skirt_build_and_draw_mesh (0x54dde4)`) or the wing (`fx_wing_ctor_from_stream (0x54cc20)`,
which also loads `wng0.ty7`/`wng1.ty7` and `wing.dat`). If `u1 < u2`, the four pairs are rotated left once.
Only humanoid models load them (renderer vtable +0x26c). Both cloth parts are drawn by the shared game/gallery `CharacterRenderer`.

**Skirt** (`SkirtDat`, `SkirtMesh`; 38 dirs ship `skirt.ty9`: Uncle Andrus, Melissa, Elric, the merchants,
Arad Dhom, ...). These characters ship **no `uleg`/`ruleg` views**: the skirt *is* their thighs, so without it
they walk in bare lower legs ("Andrus has no trousers"). `skirt.dat` is optional (8 dirs); without it the
constructor defaults hold: top/mid/bottom radius 11/28/34, top adjust -0.08, bottom adjust 0, 10 vertical
sections, 12 rotations, drawn sections 9 (= sections - 1), drawn rotations 12, twist 0.35. Keys are read in
that file order with `%f`/`%d` (one shipped file has a tab after `midradius=28`).

Per frame (`fx_skirt_render`) the renderer query gives limb 5 a (right hip), limb 6 a/b (right knee/ankle),
limb 7 a (left hip), limb 8 a/b (left knee/ankle), and the shoulder line = limb 3 a - limb 1 a.
`fx_skirt_build_and_draw_mesh`: `h = sections/2` control pairs on hips→knees at
`f = j/h + (h-1-j)·topadjust/(h-1)`, `rest = sections-h` on knees→ankles at `f = j/rest + j·bottomadjust/(rest-1)`.
Each pair gets a ring (`math_arc_points_between_3d`) of `rotations` points: a stadium (two circles of the
ring radius round the two leg points joined by straight flanks), radius top→mid over the first half and
mid→bottom over the second, starting at 3π'/2 plus `twist_angle·(1 - twist)`, where the twist angle is the
shoulder line's angle round the thigh axis (wrapped to (-π', π']). Seam (global `0x6b80a0` = 1): the midpoints
of the two rings meeting at the knees are pushed out to the mid radius from the knee segment
(`math_push_point_to_segment_radius`); the first half is blended toward them by `i/(h-1)`, the second by
`(rest-1-i)/rest`. `gfx_draw_actor_wrapped_grid_mesh` draws quads between consecutive rings (wrapping round),
back faces culled, texels `U = ((n-e)·u0 + e·u3)/n + (u1-u0)·k/m` (C integer division, rows along corner
0→3, columns along 0→1; same for v), one shade per quad `clamp(trunc(cos(normal, eye)·24 - 18), ±18)` added to the
actor's brightness. The rebuild culls by the outward normal against the eye and sorts the quads together
with the billboard parts.

**Wings** (`WingDat`, `CharacterAssetWing`, `WingMesh`; 12 shipped `wing.ty9` directories:
gargoyles and winged dragon knights). The constructor `fx_wing_ctor_from_stream` (0x54cc20) reads
the same two-line texture quad as skirts, plus `wng0.ty7` (root bone) and `wng1.ty7` (fan ribs).
Optional `wing.dat` overrides these defaults, in this order:

| Key | Default | Meaning |
| --- | --- | --- |
| `base[0]`, `base[1]`, `base[2]` | 0.2, 0.2, 0.25 | torso-local attachment coordinates |
| `minfanangle` | 0.314126 | minimum angular step, radians |
| `fananglerange` | 0.942378 | extra angular step at full spread |
| `sections` | 3 | membrane triangles per side |
| `sectionlength` (sections + 1 lines) | 1, 1, 1.2, 1.4 | root bone length, then successive rib lengths |

No shipped directory supplies `wing.dat`. Lengths are multiples of the torso axis length.
`gfx_draw_actor_bone_waving_chain` (0x54d1f4) queries limb 11's three points: origin p0,
axis X = p1-p0 with its projection on Y = p0-p2 removed, then Y resized to |X| and
Z = cross(X,Y) resized to ±|X| for the two mirrored sides. The base is p0 + base[0]X +
base[1]Y + base[2]Z. Flap vectors A/B are transformed through this frame; hinge = base+A,
up-reference = base+B. Draw `wng0` between hinge and base. Normalize A/B to |X|, then accumulate
angle += min(1, 0.4/sections*(sections-i)+spread)*fananglerange+minfanangle. Rib tip is
hinge - A*cos(angle)*sectionlength[i+1] + B*sin(angle)*sectionlength[i+1]. Draw `wng1` between
hinge and each tip. Each membrane quad is (hinge, hinge, tip, previous tip), with the entire
normalized TY9 UV quad: the coincident first corners produce a textured triangle. The first previous
tip is the base. Bones and membranes join the body's painter order, with alpha testing.

`gfx_draw_actor_flapping_wings` (0x40eaf0) uses phase 0..511 and state 0/1 (flap) or 2 (glide).
Flap uses sin of a 32-phase ramp to rotate A/B, and a folded 0..128 ramp for the fan spread;
the original unsigned `16-(phase&31)` underflow is preserved. A/B's spherical angles and the
glide's sine easing are ported in `WingMesh`. Phase advances by trunc(3*g_frame_dt); glide clamps
at 64. A flap wrap plays sound 0x2ed..0x2f0 and changes state 1 to 2. The rebuild currently drives
continuous state-0 flapping at 100 phase units/second (3 per 30 ms original time unit), using
simulation time in combat and paused playback time in the gallery. The renderer exposes phase/state
for glide poses; actor-triggered transitions and wing sounds remain unbound. The original's
screen-space membrane shade is currently approximated by the actor light/fade without a facing offset.
Previously imported character assets need re-importing to include the wing atlas crops and metadata.

## Skeleton: `mcap/<type>/SET.TY8`

`// was: ai_limb_skeleton_load_ty8_file (ai 0x10043ce0)`. The text is `name=`, `limbs=N`, and then per limb
`limb=<name>`, `type=<0|1>` and `point=` (2 points for type 0, 3 for type 1). Character types are the lines of
`mcap/ctypes.txt`: 0 male, 1 female, 2 spider, 3 girl, 4 kraken, 5 tentacle. A model's type comes from its
archetype (`npc_template_find_value_by_alias`), and `type.dat` (first byte) overrides it
(`model_record_ctor (0x595410)`). Six level dirs have one: spiders 2, SKraken 4, SKTent 5.

The male, female and girl skeletons have 35 points and 14 limbs, in this order (= **part index**):

| i | limb | a | b | up ref | | i | limb | a | b | up ref |
|---|---|---|---|---|---|---|---|---|---|---|
| 0 | head | 0 | 3 | 2 | | 7 | uleg | 13 | 16 | 26 |
| 1 | ruarm | 5 | 7 | 21 | | 8 | lleg | 16 | 18 | 28 |
| 2 | rlarm | 7 | 9 | 23 | | 9 | rfoot | 17 | 19 | 11 |
| 3 | uarm | 6 | 8 | 22 | | 10 | foot | 18 | 20 | 14 |
| 4 | larm | 8 | 10 | 24 | | 11 | body | 3 | 4 | 1 |
| 5 | ruleg | 12 | 15 | 25 | | 12 | sword1 | 29 | 30 | 31 |
| 6 | rlleg | 15 | 17 | 27 | | 13 | sword2 | 32 | 33 | 34 |

Point 4 is the pelvis/root (x = z = 0), 3 the neck, 0 the head top, and 1/2 are forward reference points.
Parts 12/13 are attachment slots without a `.ty7`: the held item is drawn by
`gfx_draw_actor_held_item_model (0x41c91c)`. The model ctor takes the part file name from the limb name plus
`.ty7` (renderer vtable +0x268), so spiders load `uleg.ty7` eight times.
`ai_index_map_init_humanoid (ai 0x10044060)` holds the left/right mirror map of the 35 points.

## `scaling.dat` and `proportions.dat`

**scaling.dat**: `"%f %f %*s"`, one line per part. The first value goes to part +0x2c (**axis scale**) and the
second to +0x28 (**centre fraction**). Line *i* goes to part *i* in SET.TY8 order, and only 12 lines are
read (`model_record_ctor`). The labels are written by the editor (`misc_editor_save_limb_data (0x4a4de0)`) in a
fixed order (head, uarm, larm, ruarm, ...) that does **not** match the limb order. They are ignored.

**proportions.dat**: `"%f %*s"` lines read by `actor_ctor (0x534750)` into the actor: +0x1c upperbody,
+0x20 leftarm, +0x24 rightarm, +0x28 shoulderwidthoffset, +0x18 (5th line, scale). The defaults are 1, 1, 1,
0, 1, and the shipped files have 4 lines. A debug editor adjusts them (`char_adjust_player_limb_scale
(0x4a56c4)`, `gfx_debug_draw_limb_edit_values (0x4a5420)`). **Where they are applied is not found yet**,
probably in the skeleton query that the renderer interface hands ai.dll. They are not applied in the
prototype.

## Drawing a part

`// was: gfx_draw_actor_model_parts (0x4f9de4)`. For each part *i*, the renderer interface (global
`0x357e1b4`, vtable +0x248) returns the points `a`, `b` and the twist reference `c` (0 if none) of the
actor's current pose. The previous frame's view, `out[i]`, is stored in global `0x353f704` for hysteresis.
The part is then dispatched:
- `!oriented || c == 0` → vtable slot 1 `gfx_ty_draw_segment_impostor (0x40f2b0)`: elevation only.
- head (i == 0) while the actor's look angle (+0x2c) is nonzero → slot 3, oriented with an extra rotation,
  then slot 5.
- otherwise → slot 2, oriented `gfx_ty_draw_segment_impostor_oriented (0x410bb0)`, then slot 4 (purpose
  unknown).

**Oriented placement** (constants: π' = 3.1412598, 2π' = 6.2825196):
1. `d = a - b`, `ctr = b + d·centreFraction`, `ax = d·axisScale`, `v = camera - ctr`.
2. `w = (c - a)` minus its component along `ax` (twist reference, across the axis).
3. `elev = π' - angle(ax, v)`.
4. `p = v` minus its component along `ax`. `rot = angle(w, p)`. If `rot > 0` and `(w × ax)·p < 0`, then
   `rot = 2π' - rot`. Add the extra rotation (head look).
5. **View** = `gfx_ty_renders_select_nearest_view (0x54fff4)` with target `t = dir(rot, elev)`. The minimum
   squared distance `|view.dir - t|²` wins. It starts from the previous view, whose distance is multiplied by
   **0.7** (hysteresis), or else from the first view. With the regular-grid flag only the poles and the ring
   `round((elev - first)/span·n)` are tested. Otherwise every ring is tested: rings near a pole
   (elev < 0.1 or > 3.0413) completely, the others through the two views that bracket `rot`. The result is
   also written to `0x213f048`. `BillboardView.SelectNearest` searches all views, which gives the same result
   for the shipped data.
6. Screen-plane basis: when `0.1 ≤ view.elev ≤ 3.0413`, `B = ax` minus its component along `v` (the axis as
   seen). Below that, `B = w` minus its component along `v`. Above it, `B = -(w - …)`. `C = B × v`. Both are
   rescaled to `|ax|`.
7. Corner *k* = `ctr + B·k1 + C·k0`. The quad is projected, depth-sorted by the sum of its corner depths
   (`gfx_queue_or_submit_textured_primitive`), and lit with the actor shade `gfx_calc_actor_shade`.

**Elevation-only** (slot 1): the same `elev`. The chosen view is the head (lowest rotation) of the ring
nearest to `elev`. `B = ax` minus its component along `v`, `C = B × v`.

The order between parts comes from the primitive depth sort, plus fixed joint-depth rules for overlapping
limbs (`gfx_anim_apply_joint_depth_rules (0x5174f0)`, `gfx_anim_test_joint_depth (0x5523ec)`,
`gfx_anim_adjust_joint_depth_behind/above (0x5521c8/0x5522d8)`). The prototype sorts by part centre.

The camera position comes from `g_camera_a_cur` with a y/z swizzle (`0x213cbf4..fc`, unless
`0x213cbf0` overrides it). The skeleton is in the same swizzled frame.

## Motion capture (animation data)

`ai.dll` owns playback. The game only asks for the current point positions.

**Clips** are found by `ai_load_capture_by_name (ai 0x100391b0)` and
`ai_motion_load_resource_and_distance_table (ai 0x1003eb20)`. A name with a leading `~` is used as is;
otherwise it is prefixed with the set directory. `<name>.cc0` is tried before `<name>.mpb`
(`ai_resource_files_exist (ai 0x1003ecd0)`). Clips are reference-counted in a cache
(`ai_motion_cache_acquire`, `ai_motion_cache_preload (ai 0x100085a0)`).

**`.cc0`** (`ai_paired_array_data_constructor (ai 0x10044d70)`). Layout: `int32 frames`, then `points + 1`
tracks. Track 0 is the root/trajectory and track *j* is point *j-1*. Each track is `uint32 n`, `n × int16`
frame steps between keys (they sum to frames-1), and `(n+1) × 3 float` key positions. Values between keys are
**linear**: the exporter reduced runs that stay within a tolerance of a straight line,
`ai_paired_array_find_linear_run_length (ai 0x100444d0)`, and playback lerps,
`ai_keyframe_track_get_joint_position_lerp (ai 0x10044b90)`. Points are in capture units, **x forward, y up,
z sideways**, relative to the root (pelvis at x = z = 0). The `.rft` file is a per-frame cumulative distance
table (`ai_gated_block_data_constructor (ai 0x10045b90)`), used to match playback speed to ground distance.
Its format is not decoded yet.

**`.mpb` + `.trk`** (`ai_construct_mapped_mpb_trk_resource (ai 0x10044380)`), memory-mapped. In `.mpb` each
frame is a `float` point count (35.0) followed by `35 × 3` floats. `.trk` has 16 bytes per frame:
`1.0, forward distance (cumulative), ?, ?`. The last two look like a slow lateral drift and a heading.
`ai_trk_distance_table_ctor (ai 0x10045cb0)` builds the distance table on the fly with **scale 0.6**, which
probably converts capture units to world units. `NORM/walkl/walkr` (60 frames) are the only `.mpb` clips.

**Sets per type** (`mcap/male/`): `NORM` (start, stop, walk, turn, step, pick, fall, direction change),
`RUN`, `LONG`, `MARCH`, `BACK`, `STEALTHY` (walk variants), and `COMB1`, `COMB2`, `STAFF` (combat:
attacks/defences, `norm` stance, `draw`/`undraw`). `Info.txt` lists `<clip> <action word> [ints]`, for
example `pickl pick 146` and `stl45 dirstartl`. For combat sets the fields are `AHL1 swinghl 88 169 97
/strike 0`, where the ints are probably the hit window frames: start, hit, end. `Derive.txt` defines
mirrored clips such as `rturn20=<flip>lturn20` and `staff=<stafffix>staff`. They are parsed by
`ai_anim_parse_tagged_name (ai 0x100395b0)`, whose tags are `<flip> <reverse> <static> <null> <turn>angle,spec
<mix>base,top <stafffix> <girlfootfix> <spider*>`. `angle.txt` holds `angle=1.15` (meaning unknown).
`ctype.txt` holds `maxfootmovement`, `maxfilteroffset`, `maxstepoffset`, `haswalks`, `hasstances` and
`ishumanoid`. The registration code is `ai_anim_set_init_from_dir (ai 0x1003a5b0)` (base anims startr,
walkr/zombiewalkr, stopr), the `ai_info_txt_line_handler_action_*_register_anim` family,
`ai_parse_anim_action_line_add_entry (ai 0x1003cba0)` and `ai_parse_stance_transition_line_add_entry (ai
0x1003a040)` (stances.txt: draw/undraw/direct). These are loaded by `ai_load_character_type_data (ai
0x1003e3f0)`.

**Playback** (rough notes for R31):
- Current frame index: actor +0x168 (`ai_obj_get_anim_frame_index_stdcall`). Timed events:
  `ai_state_timer_advance`, `ai_entity_process_timed_events (ai 0x10053b90)`, which reads the frame's hit time
  at frame+0x38, and `ai_obj_update_frame_sweep_hit (ai 0x10002490)`.
- Transitions: `ai_obj_select_next_motion (ai 0x10055440)` reports foot plants of joints 0/1 to the host.
  Root motion: `ai_entity_apply_root_motion` / `ai_entity_apply_pending_motion (ai 0x10019950)` adds float
  deltas (+0x5c/+0x60) to the position and updates the heading.
  `ai_obj_motion_get_heading_and_distance (ai 0x100595f0)` gives a clip's net heading and distance.
- Points are computed on demand and cached with bit masks: `ai_body_compute_joint_positions_on_ground (ai
  0x10033f40)` samples ground height and keeps feet on it (max ground delta = table entry +0x44 × actor
  scale), `ai_body_refresh_joint_cache (ai 0x10058370)`, `ai_actor_get_joint_position (ai 0x100593a0)`.
- Wrappers that modify clips: `ai_body_joint_frames_get_joint_position (ai 0x100486f0)` adds sin²-weighted
  offsets per quarter of the clip, `ai_wrapper_get_joint_position_rest_table_plus_joint4_delta (ai
  0x10040210)` holds a rest pose relative to the pelvis, and `ai_wrapper_get_joint_position_frame0_for_limb_joints
  (ai 0x100403d0)`. These implement the `<mix>`/`<static>`-style tags and transitions.
- **The frame rate is unknown.** The distance tables suggest playback is driven by distance walked, not only
  by time.

`actions.dat` (`action_list_load (0x40d8d0)`) is the **item/action table**, not an animation list. A line
like `START 553 mace act012 ad0000 ... M1H 3 # 0 0 14 # ... END` names the item, the action/sound ids and a
combat set with strike index (`M1H 3`, `MSL 9`, `M2H 0`). This is how a weapon picks its swing from the
COMB/STAFF sets above. The full field list belongs to R13/R31.

**Prototype choice**: *stand* = the last frame of `NORM/stopl.cc0` and *walk* = `NORM/walkl.mpb`. Motion
data is **read raw at run time** by `MotionClip`. It is not imported, so nothing is lost: frames, keys and
root tracks stay exactly as stored until R31 decides on a converted form.

## Imported form

`sbtool import characters [dir ...]` writes `assets/characters/<dir lowercased>/atlas.png` (1024 wide, shelf
packed, identical crops shared) and `character.json` (`CharacterAsset`). The JSON holds the source dir, name,
`type.dat`, the proportions, and the parts in limb order. Each part has the oriented flag, axis scale and centre
fraction. Each view has rotation, elevation, page, the original `PageUv`, `OriginalUv` and `Ratio` (exact,
so nothing is lost), the derived `Corner` k-values, `AtlasRect`, `AtlasUv` (corners in atlas texels, same
order) and `Anchor` (the frame centre = part centre in atlas texels). View selection stays engine logic
(`BillboardView`). For naming of global pages, see texture-pages.md. Character pages are cut straight into
the atlas, so they need no page PNGs.

## Proof renders

`sbtool character hero|hero2..5|allis|<dir> --view N [--pitch 30] [--motion stand|walk|<clip>] [--frame F]`
renders a near-orthographic software view. The camera azimuth is N×45° and 0 = in front (the character faces
+x). The renders for the hero (front, side, back, walk) and Allis (0°, 135°, 270°) match the in-game
screenshots (`build/shots/ingame`, docks): red hair, blue shirt with harness for the hero; Allis with the
wide hat, grey shirt and bare wooden-looking limbs.

`sbtool anim <name> --seq "walk:1.5,run:1.5,stop:1,draw,idle:1,undraw,special:MOAL1,capture:MV1a3"
[--weapon <template>] [--set comb1] [--view N] [--zoom k] [--centre-y u]` renders contact sheets through the game's
animation code (HeroAnimator) and held-item frame at a fixed scale (build/shots/anim/).

## Unknowns / open questions

- Handedness: renders are NOT mirrored (user checked them against the original game, 2026-10-22). The `r` limbs on +z are the character's right.
- Where proportions.dat (and shoulderwidthoffset) are applied. The renderer interface vtable
  +0x244/+0x248/+0x260..+0x274 implementation was not traced (game or ai.dll side).
- Why `gfx_ty_load_renders_skip_index` drops one body view, and what the key globals `0x36902a4/a8` are.
- Vtable slots 4/5 of the view-set class (called after the oriented draw).
- The archetype → character type mapping for dirs without `type.dat`. The prototype assumes male.
- Animation: frame rate and time base, the `.rft` format, the meaning of `.trk` columns 3–4, how idle
  stances are chosen (`hasstances`, stances.txt), transition blending (`<mix>`, wrappers), the units scale
  (0.6?) between capture and world, foot-to-ground correction, and the actions.dat → clip link. All of this
  is for R31.
