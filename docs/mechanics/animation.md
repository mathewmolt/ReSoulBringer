# Character animation: motion-capture playback, transitions, root motion

Task R31. Part A describes the original from its program (
ai.dll addresses are `ai 0x1....`, game addresses are plain). Part B is the rebuild design and Part C the
evaluation against the original. It builds on docs/formats/characters.md (R11: skeleton, `.cc0`/`.mpb`
readers, billboard parts) and answers its open animation questions. docs/mechanics/movement.md (R20) uses the
speeds measured here.

The motion capture is a signature of the game. The goal of the rebuild is to keep the exact poses, timing and
foot behaviour, and to drop only the machinery around them (virtual wrapper chains, x87 quirks, frame-rate
dependence, the camera-distance LOD).

---

# Part A: the original

## A1. Summary of the answers

| Question (characters.md) | Answer |
|---|---|
| Time base | **Fixed 120 frames per second, time-driven**, scaled by a per-actor rate. Not distance-driven. `step = dt * 120 * rate` (A3) |
| Interpolation between frames | **None**: the playhead is a float, but poses are taken at `floor(playhead)`. Inside a `.cc0` file the tracks are keyframes with linear interpolation between keys (an encoding, not a playback blend) |
| `.rft` | Per-foot cumulative travel distance, `int32 tracks, int32 frames, float[tracks][frames]`, tracks = points 20 (left foot) and 19 (right foot), unit 0.6 x capture unit, planted-foot steps zeroed (A2.3) |
| What the distance table is for | Not playback speed. Transitions and steering spread their pose corrections over foot travel, so a planted foot is never moved (A6, A7) |
| Root motion -> speed | The root track (forward, heading, sideways) moves the actor; speed is pure clip data x rate x actor scale. Walk **273.0**, run **552.6** world units/s at rate 1.0 in capture time (A4); the game's AI clock runs 1.5x real time, so on screen 409.5 / 828.9 (movement.md A5) |
| Rate | `(Speed attribute * 0.075 + 0.25) * crowdScale` when the Speed stat (GameObj `attr[6]`) is below 10, else `crowdScale`; capped at 2.0 (A3) |
| `<flip>` | Mirror map of the 35 points plus `z = -z`; root heading and sideways channels negated (A5) |
| Stances / idles | Combat sets have a `norm` stance clip (draw/undraw transitions from STANCES/Info.txt); standing still holds the end of a stop clip. Breathing is a procedural chest scale (A8) |
| Footsteps | One footstep callback per clip boundary of a walk-type clip, with the planted foot's ground position: footprint decal + sound (A9) |
| Attack hit frames | Info.txt `name word a b c`: `c` is the hit frame, `a..b` the action window (A9) |
| 0.6 scale | Only the unit of the foot-travel tables (`.rft` files and the table built for `.mpb` clips). Capture units **are** world units (actor scale 1.0) |
| proportions.dat | Applied in ai.dll as pose modifiers in the clip wrapper chain: upper body, left arm, right arm scale about a joint, shoulder width offset (A5) |

## A2. Data

### A2.1 Coordinates and units

Clip points are in **capture units = world units** (256 per terrain cell) at actor scale 1.0. The hero stands
about 280 units tall (head top y = 264 in `NORM/walkr` frame 0, 278 in `STAFF/norm`), the pelvis (point 4) is
at y = 133. Per point: `x` forward, `y` up, `z` sideways (+z is the character's right; characters.md
handedness note), relative to the root (pelvis x = z = 0).

The root track has three channels per frame (`MotionClip.Root`):

| channel | meaning | evidence |
|---|---|---|
| 0 | forward distance, cumulative | `RUN/walkl` 0 -> 225.8 over 50 frames |
| 1 | heading, radians, cumulative | `NORM/lturn90` ends at 1.683 (96.4°); applied to the heading at clip end (A4) |
| 2 | sideways distance, cumulative | |

In `.trk` files these are columns 1..3 (column 0 is always 1.0). A `.trk` heading may start a hair above 0
(0.000345 in `NORM/walkl`); ai.dll adds the heading value of the **last** frame, not the difference.

### A2.2 Clip storage (`MotionClip`, characters.md)

- `.cc0`: per track, keyframes with linear interpolation between them.
  `ai_keyframe_track_get_joint_position_lerp (ai 0x10044b90)`: `out = k0 + t*(k1-k0)` per component, `t =
  (f - f0)/(f1 - f0)` in x87 precision, each product and sum rounded to float. The reader in
  `MotionClip.ReadCc0` matches this to float rounding (A2 test vectors). This is an encoding of the original
  per-frame capture (the exporter merged runs that stay near a line, `ai_paired_array_find_linear_run_length
  (ai 0x100444d0)`), so expanding it at import loses nothing.
- `.mpb` + `.trk`: raw frames, memory-mapped (`ai_construct_mapped_mpb_trk_resource (ai 0x10044380)`). Only
  `NORM/walkl` and `NORM/walkr` (60 and 58 frames). `NORM/zombiewalkl.cc0` is a mirrored copy of `walkr.mpb`.
- Lookup (`ai_motion_load_resource_and_distance_table (ai 0x1003eb20)`): `<name>.cc0` + `<name>.rft` if the
  `.cc0` exists, else `<name>.mpb/.trk` and a generated distance table.

### A2.3 Foot-travel tables (`.rft`)

`ai_gated_block_data_constructor (ai 0x10045b90)`: `int32 A` (tracks), `int32 B` (frames), then `A*B`
floats, track-major. All shipped files have A = 2 and B = the clip's frame count. The tracks are the
skeleton's foot list from `ai_index_map_init_humanoid (ai 0x10044060)`: `+0x14 = 2`, `+0x18 = {20, 19}`, so
**track 0 = point 20 (left foot end), track 1 = point 19 (right foot end)**.

For `.mpb` clips the game builds the table itself (`ai_trk_distance_table_ctor (ai 0x10045cb0)`, scale
**0.6**, `MotionDistanceTable.FromClip`):

```
T[t][0] = 0
T[t][j] = T[t][j-1] + 0.6 * |(P[j] - P[j-1]) + (R[j] - R[j-1]) with R.y = 0|       // P = foot point, R = root (ch 0, -, 2)
          (a negative or NaN step counts as 0)
```

The shipped `.rft` files follow the same formula and scale for the swinging foot (e.g. `RUN/walkl` track 0
ends at 221.6, the formula gives 221.3 from the `.cc0`), but the exporter **zeroed the steps of a planted
foot**: `NORM/startl` track 1 (the right foot, which stays down) is 0 for all 68 frames, where the formula
gives 11.7 of small drift. The gate threshold is not in the shipped code. For the rebuild the `.rft` files are
kept as data, so the gate does not need to be reproduced (B2).

The meaning: "how far has this foot travelled through the air by frame f". It drives A6 and A7.

### A2.4 Clip sets and names

`mcap/<TYPE>/<SET>/`; for the male type: NORM (base), RUN, LONG, MARCH, BACK, STEALTHY (gait variants),
COMB1, COMB2, STAFF (combat). `Derive.txt` maps a clip name to a spec with tags
(`ai_anim_parse_tagged_name (ai 0x100395b0)`); a name not in `Derive.txt` is the file itself; `~male\norm\x`
refers to another set. Tags:

| tag | effect (wrapper vtable) |
|---|---|
| `<flip>spec` | mirror (A5) (`0x1007e580`) |
| `<reverse>spec` | play backwards (`0x1007e4c4`) |
| `<static>spec` | hold a pose (`0x1007e480`) |
| `<turn>a,spec` | yaw the whole clip by a constant `-a` (right): every point's yaw (vtbl +0x18, `ai_child_forward_slot18_2args_add_offset` ai 0x10040490) and the root step channels 0/2 (`ai_rotated_offset_get_component` ai 0x10049820); the heading channel 1 is unchanged (wrapper vtable `0x1007e44c`, yaw at +0x1c). Used for attack aim (COMB1/COMB2 Derive). Rebuild: `MotionClip.Yaw` in `MotionLibrary.Resolve` (until 2026-10-23 the rebuild dropped it) |
| `<mix>base,top` | base clip with the frame-0 pose of `top` for points 0..10 and 21..24, 29..34 (upper body and weapon) (`0x1007e418`) |
| `<stafffix>spec` | rebase points29/30 by 2.18/1.18 times their difference (`ai:0x10049770`, vtable `0x1007e53c`), before the actor weapon wrapper; implemented by `MotionClip.StaffFix` |
| `<girlfootfix>spec` | `0x1007e508` nudges a point toward its neighbours |
| `<null>` | empty motion |
| `<spiderwalk>` `<spiderdie>` `<spiderstrike>` | procedural spider motion |

The **base gait** of a set (`ai_anim_set_init_from_dir (ai 0x1003a5b0)`) is the r-clips and their mirrors:
`startr`, `<flip>startr`, `walkr`, `<flip>walkr`, (NORM only: `zombiewalkr`, `<flip>zombiewalkr`), `stopr`,
`<flip>stopr`. So a walk is `walkr, <flip>walkr, walkr, ...`: one clip per step. In NORM, `walkr` is the raw
`walkr.mpb`; in RUN, `walkr = <flip>walkl`, so the run is `<flip>walkl, walkl, ...`. The same function
precomputes the walk direction and the start/stop alignment offsets (+0x90..+0xc0 of the set) by chaining the
root motion of start, walk and stop clips.

Info.txt lines are registered by action word (`ai_info_txt_line_handler_action_*_register_anim (ai
0x1003c260..0x1003c6c0)`, `ai_parse_anim_action_line_add_entry (ai 0x1003cba0)`): turns (`lturn20`,
`lturn90`, `ltrn180`), direction starts (`stl45..stl180`), steps, picks (`pickl pick 146`: pick at frame
146), direction changes, attacks and defences.

### A2.5 Clip lengths (male, frames at 120/s; one clip plays `frames - 1` frames)

| clip | frames | time at rate 1 | root at end: fwd, side, turn |
|---|---|---|---|
| NORM/walkr (.mpb) | 58 | 0.475 s | 128.5, -17.5, +16.4° |
| NORM/walkl (.mpb, not in the base gait) | 60 | 0.492 s | 151.2, 20.9, -20.0° |
| NORM/startl | 68 | 0.558 s | 65.6, 1.8, -8.8° |
| NORM/stopl | 114 | 0.942 s | 80.3, 7.1, -8.6° |
| NORM/lturn20 / lturn90 / ltrn180 | 174 / 226 / 194 | 1.44 / 1.88 / 1.61 s | turn +31.4° / +96.4° / -178.6° |
| NORM/stl45 / stl90 / stl135 / stl180 | 122 / 160 / 164 / 180 | 1.01..1.49 s | turn -52.6° / -108.9° / -142.1° / +158.0° |
| RUN/walkl | 50 | 0.408 s | 225.8, 2.3, -5.5° |
| RUN/startl / stopl | 124 / 132 | 1.03 / 1.09 s | 262.6 / 242.3 forward |
| STAFF/norm (combat stance) | 192 | 1.59 s | ~0 |
| STAFF/draw / undraw | 278 / 322 | 2.31 / 2.68 s | |
| COMB1/AHL1 (swing high left) | 310 | 2.58 s | hit at frame 97 = 0.81 s |

## A3. Playhead and timing

// was: ai_obj_advance_anim_and_root_motion (ai 0x10053f00), ai_obj_advance_aux_frame (ai 0x10053900)

Called once per ai sub-tick (movement.md A4) with that sub-tick's `dt` (global `ai 0x10085a8c`, seconds).

```
f = dt * 120                                     // 120.0 at ai 0x1007c4a0
if mode (+0x50) == 4:           step = 2 * f     // forced fast clip
else if flags (+0x30) & 0x10:   step = 0.7 * f
else:
    s = host.GetSpeedAttribute(actor)            // game vtable +0x140 = obj_get_attr6_of_record_stdcall (0x533590): GameObj attr[6]
    rate = s < 10 ? (s * 0.1 * 0.75 + 0.25) * speedScale : speedScale      // speedScale = +0x138
    rate = min(rate, 2.0)
    step = f * rate
playhead (+0x58) += step
frame = floor(playhead) > start (+0x5c) ? floor(playhead) - start : 0
if frame >= frameCount: frame = frameCount - 1, ended (+0xdc) = 1
process timed events (A9) for `frame`
root motion for the change prevFrame (+0x168) -> frame (A4); prevFrame = frame
```

- `attr[6]` is the **Speed** statistic (manual p.15: "how fast you move in combat"; `attr[5]` is Strength).
  The default of all ten attributes is 9 (`GameObj.attr`, symbols/types.h), so an actor with default Speed
  plays every clip at **0.925**. From 10 up the rate is just `speedScale`. The hero's Speed at game start is
  an open question (R22).
- `speedScale` is 1.0, 0.85 or 1.15 from crowding (`ai_nav_update_speed_scale (ai 0x10034b90)`,
  movement.md). Queued combat moves whose name starts with B, S or E set it instead
  (`ai_obj_select_next_motion`, override branch): `1 + 0.5 * ramp(Speed)` for an attacker, `0.8 + 0.25 *
  (ramp(attr[8]) + ramp(Speed))` for a defender, `ramp(v) = clamp((v - 10) / 60, 0, 1)`.
- **No sub-frame sampling.** All pose queries use the integer `frame`. At 30 fps rendering and rate 1 the
  game shows every 4th capture frame; at 60 fps every 2nd.
- `start` (+0x5c) skips leading frames of a clip (request field; +15 for some mode-1 starts).
- At the end of a clip (`ended`), `ai_entity_apply_root_motion (ai 0x100543c0)` calls
  `ai_obj_select_next_motion (ai 0x10055440)`. If a new clip is selected, the playhead is set back by
  `lastFrame + start` so the leftover time carries into the new clip (no time is lost at boundaries). If the
  same motion continues, the same carry happens with `prevFrame = 0`.
- An auxiliary layer (+0x1bc, `ai_obj_advance_aux_frame`) advances its own playhead with the same rate rule
  and stops at its last frame; it mirrors the main frame when inactive.

## A4. Root motion and the walk/run speeds

// was: ai_obj_advance_anim_and_root_motion (ai 0x10053f00), ai_entity_apply_root_motion (ai 0x100543c0),
// ai_obj_select_next_motion (ai 0x10055440)

Per frame change (channels through the wrapper chain, A5):

```
dx = R(frame, 0) - R(prev, 0)          // forward
dz = R(frame, 2) - R(prev, 2)          // sideways
pending.x += dx * sin(h) - dz * cos(h)  // +0xd4; +0x170 holds sin(h), +0x174 cos(h)
pending.y += dz * sin(h) + dx * cos(h)  // +0xd8
```

At a clip boundary: `h += R(lastFrame, 1)`, normalised to [0, 2π) (`ai_angle_normalize_0_2pi`), then sin
and cos are recomputed. **The actor's heading only changes at clip boundaries**. The points are in the frame
of the clip's own yaw (the hips stay square to it), so within a clip the body is drawn at heading + R(frame, 1)
(`ai_obj_angle_0_2pi` ai 0x10054700, the angle of `ai_body_compute_joint_positions_on_ground` ai 0x10033f40). The rebuild
does so for attacks, blocks, dodges, hit reactions and picks (`AnimationPlayer.DrawHeading`); other action clips and the
gait are still drawn at the heading alone and take the turn at their end. (movement.md A5 writes the formula with the sin/cos labels swapped; the code above is the
literal one.) The physics step then moves the actor by `pending` (movement.md A4/A7).

**Speeds** (`GaitMeasure.Speed`, net displacement over a 20-clip cycle / time, rate 1.0, actor scale 1.0):

| gait (male) | clips | one step | net speed | at rate 0.925 (Speed 9) |
|---|---|---|---|---|
| **walk** (NORM) | `walkr.mpb`, `<flip>walkr` | 57 frames, 0.475 s, 128.5 forward | **273.0 u/s** (1.07 cells/s) | 252.5 |
| **run** (RUN) | `<flip>walkl`, `walkl` | 49 frames, 0.408 s, 225.8 forward | **552.6 u/s** (2.16 cells/s) | 511.1 |
| long stride (LONG) | walkr, flip | 59 frames | 358.9 | 332.0 |
| march (MARCH) | | 65 frames | 319.6 | 295.6 |
| stealthy | | 113 frames | 130.6 | 120.8 |
| backwards (BACK) | | 71 frames | 193.5 (backwards) | 179.0 |
| zombie (NORM zombiewalk) | | 57 frames | 273.0 | 252.5 |

Each step also turns the body: the NORM walk step turns +16.4° then the mirrored step -16.4° and the sideways
drift alternates, so the path is straight on average but the heading swings ±8° around the course every step.
That sway is part of the look.

**Actor scale** (+0x1c, `ai_obj_build_wrapper_chain`): scales positions and root channels 0 and 2 (not the
heading). For the hero and all shipped characters it is 1.0 (no `proportions.dat` has the 5th line).

## A5. The pose: wrapper chain

A clip is never sampled directly. `ai_obj_set_motion_wrapper (ai 0x10055220)` wraps it in a chain of
decorator objects; every pose query (`slot +0x14 point(frame, i)`, `slot +0x10 root(frame, ch)`,
`slot +0x18 joint yaw`, `slot +0x1c correction`) goes through them. From inner to outer:

1. **Tags** from `Derive.txt` (A2.4).
2. **Actor scale** `0x1007ec68` (`ai_child_query_vec3_scale_by_factor (ai 0x1004e240)`,
   `ai_child_query_scale_unless_mode1 (ai 0x1004e200)`): `p *= s`; root ch 0, 2 `*= s`. Only if s ≠ 1.
3. **proportions.dat** (actor `+0x11c` record: +0x1c upperbody, +0x20 leftarm, +0x24 rightarm, +0x28
   shoulderwidthoffset; `ai_obj_build_wrapper_chain (ai 0x10054f60)`). Each wrapper exists only if its value
   differs from the default:
   - upper body `0x1007ebf0`, left arm `0x1007ebb4`, right arm `0x1007eb78` (`ai_obj_blend_offset_vec3
     (ai 0x1004e2b0)`): for the points in the wrapper's set, `p' = k*p + (1-k)*A(frame)` where `A` is the
     anchor point and `k` the factor, i.e. a scale by `k` about the anchor. Upper body: anchor point 4
     (pelvis), points {0,1,2,3,5..10,21..24,29..34} (table `ai 0x10084148`). Left arm `0x100841d4`: anchor 6,
     points {8,10,22,24,32,33,34}. Right arm `0x10084260`: anchor **6** as well (`ai_method_return_6`; the
     right shoulder is 5, so this looks like an original bug), points {7,9,21,23,29,30,31}.
   - shoulder width `0x1007eb44` (`ai_vec3_query_proxy_apply_scaled_offset (ai 0x10049280)`): `o = P6 - P5`
     (the frame's shoulder vector, cached per frame); the right-side points 5, 7, 9, 21, 23 and sword1 29..31
     move by `-k*o`, the left-side points 6, 8, 10, 22, 24 and sword2 32..34 by `+k*o`; all others unchanged.
   The shipped `proportions.dat` files have 4 lines; values other than 1/1/1/0 exist for some NPCs. This
   answers characters.md's "where proportions.dat is applied".
4. **Girl foot fix** `0x1007e508` for character type 3.
5. **Weapon length** `0x1007eb10` (all types but spiders; `ai_child_query_vec3_extend_ends_1d_1e_by_length
   (ai 0x10049600)`): points29 and30 are both based on child30: +0x20 is the base displacement (-185 for
   action class3, zero otherwise), +0x24 the tip displacement (265 or160). STAFF's `<stafffix>` tag
   (ai:0x10049770) first rebases29/30 by 2.18/1.18 times their raw difference; Special casts do not
   have that tag. These are class constants (ai:0x100531d0), not obj.dat's trailing effect floats.
   See [staff attachment](../research/mortan-combat.md#staff-attachment-corrected-2026-10-24).
6. **Transition blend** (A6), **steering turn** and **steering offset** (A7), death sample sets and the
   procedural death/fall wobble (`ai_body_joint_frames_get_joint_position (ai 0x100486f0)`: sin²-weighted
   offsets per quarter of the clip), and the index remap for flag 8.

**Mirror** (`<flip>`, `ai_obj_call_indexed_then_negate_z (ai 0x10040450)`, `ai_child_query_negate_if_flag
(ai 0x10040420)`): `point'(i) = point(mirror[i])` with `z` negated; root channels 1 and 2 negated.
`mirror = {0,1,2,3,4,6,5,8,7,10,9,14,13,12,11,16,15,18,17,20,19,22,21,24,23,26,25,28,27,32,33,34,29,30,31}`
(`MotionClip.HumanoidMirror`; note sword1 29..31 swaps with sword2 32..34).

## A6. Transitions (the blend)

// was: ai_obj_set_motion_wrapper (ai 0x10055220), ai_named_resource_bundle_variant_ctor (ai 0x100461f0),
// ai_named_resource_bundle_secondary_buffer_ctor (ai 0x10046970),
// ai_wrapper_eval_blend_weight_channel_with_curve (ai 0x10046a30), ai_motion_bundle_accumulate_track_offset (ai 0x100463f0)

There is **no crossfade**. A new clip starts at its own frame 0, and the pose jump is removed by an
additive per-point correction that fades out while the new clip plays:

1. When a new clip is selected and the actor is within the camera view radius (game vtable +0xd0 =
   `misc_actor_in_camera_view_radius (0x530f30)`; off-screen actors snap), the new chain is wrapped in a
   *transition bundle*.
2. For every point i: `off[i] = W(old, lastFrame, i) - W(new, 0, i)`, where `W` is the point rotated about y
   by its clip yaw (slot +0x18) plus the actor heading. The old pose is read through the **old wrapper**, so
   any correction still active at the end of the old clip carries into the new one. `L[i] = |off[i]|` for
   the leg points.
3. Pose at frame f: `P(f, i) = P_new(f, i) + w(f, i) * off[i]`.
4. Weight `w(f, i)`, with N = frames of the new clip, `D_t(f)` = its foot-travel table (`.rft`), `lead` =
   40 x actor scale for walk-type states (`+0xc4` in {0, 1, 2, 7}) and 0 otherwise, and the skeleton's point
   class `k = map[i]` (`ai_index_map_init_humanoid`: points 18, 20 -> foot 0; 17, 19 -> foot 1;
   14, 16, 28 -> 2 (leg 0 secondary); 11, 15, 27 -> 3 (leg 1 secondary); every other point -1):

```
if k == -1:  w = (N - f - 1) / N                                   // upper body: linear fade over the whole clip
else:
    t = k mod 2  (foot track), Dend = D_t(N-1), L = L[i]
    if L <= 0.01:            l = 0
    else if Dend == 0:                                             // this foot never lifts in the new clip
        r = L - lead
        if r <= 0:  return k < 2 ? 1 : 1 - (f/(N-1)) * 0.5        // correction kept (carried on)
        x = f * r / (N-1); wd = r
        l = min(x / L, x / wd)
    else:
        x = D_t(f); wd = Dend
        if Dend + lead < L:  q = (L - lead) / Dend; x *= q; wd *= q
        l = min(x / L, x / wd)
    if k >= 2:  l = (f / (N-1) + l) * 0.5                          // knees/hips: half time, half foot travel
    w = 1 - l
```

So a foot's correction is consumed only as that foot travels through the air: **a planted foot stays exactly
where it was** (no foot sliding at transitions), the swinging foot lands in the new clip's place, and up to
`lead` = 40 units of leftover offset can be carried into the next clip. The upper body eases linearly over
the clip. This is the heart of the feel and is kept exactly in the rebuild, with these rebuild choices:
non-staff weapon orientation retains the existing rotation easing (avoids COMB2 undraw flips),
while staff points keep the original linear blend. Every weapon origin keeps its own offset, not
its hand's. After blending (and after the ground fit, A10) the toe
of each foot (19, 20) is put back at the clip's own ankle-toe distance. The ankle and the toe get different
weights (different L), which stretched the foot card by up to a third (RUN walkr after stopl: 41.6 against the
clip's 30.8), the "enlarged feet" seen whenever feet moved.

**Re-cuts are capped (rebuild choice).** The original selects the next motion only when the current clip ends
(`ai_obj_select_next_motion (ai 0x10055440)`), and `ai_obj_set_motion_wrapper (ai 0x10055220)` hands the old
wrapper's frame count - 1 to the bundle ctor, so the old pose is read at its last frame, where its own offset is
used up to at most its lead: a new offset is never longer than the raw pose jump plus the old lead. The rebuild cuts
clips mid-way (`HeroAnimator.TickGait` starts the stop clip the tick the mover stops, the gait the tick it moves) and
reads the old pose now, carrying the old offset at its current weight for continuity. A person whose mover flips
between `Walk` and `TurnInPlace` every few ticks (thard townspeople, playtest 2026-12-06: thousands of flips a
minute; the cause is in the controller/turn logic, not here) restarted the clips each time with leg weights still at
1 (the foot had not lifted), so the clips' first-frame motion was added to the offset every tick: offsets of 600+
units in thard, a shin card 6-9 x its length after 10 s and 20 x after 60 s, a brown slab of leg several times the
person's height. `AnimationPlayer.Play` now treats a cut of a clip that itself began by a cut, within `RecutFrames`
(30) of its start, as a re-cut and scales the whole new offset (one factor for all points, so no limb is pulled
apart) until every point is within `max(old |off[i]|, raw jump[i] + old lead)` (`CarryCap`). Ordinary cuts (a stop
mid-step, a walk from a held stop, a quick key tap) are untouched: their offsets and per-tick motion are identical to
before. `LimbStretchTests`: flips every 1..8 ticks stay within 1.45..1.93 x the longest captured limb length with no
growth from 10 to 60 s (an ordinary walk -> stop already reaches 1.5 x, the knee's weight running ahead of the
ankle's), and an ordinary stop keeps its whole offset. Shots: `build/shots/limbstretch/{before,after}/`,
`before_after_strip.png` (thard, hero next to THARD_BOD_1 stuck turning at 21966,20668; rows before/after, shots
006, 009, 012, 015 at 5 s intervals). The flipping person still looks restless until the turn logic is fixed.

**Out of view the clip snaps.** The bundle is only built when the actor is within the camera view radius
(`misc_actor_in_camera_view_radius (0x530f30)`: distance from camera B, the look-at point, below `0x6b8140` = 11
cells x 256); otherwise the new clip plays with no offset. The rebuild keeps `AnimationPlayer.InView`, refreshed
for every person by `CombatSystem.UpdateInView` at placement and at the start of each tick. Without it, the Madrigal
north gate captain (placed at level load, far from the camera) blended from the stop clip into the guard-stand
captures (vigmcap `cM_GUARD_STAND1..3` = MHRa1..3, whose `.rft` foot travel is 0) and kept the stop pose's splayed
feet for good, the "dragging feet" playtest report of 2026-10-27 (`OffscreenSnapTests`; shots
`build/shots/guard-before`, `build/shots/guard-after`).

**Captures blend with lead 0.** A script `Capture` (game `vig_mcap_apply_to_named_person` 0x5f6328 -> ai
0x10007780 installs a task whose step `ai_task_step_start_named_motion_entry_with_event_lists` (ai 0x1001e2a0) sets
the queued override motion +0x190) reaches the queued-override branch of `ai_obj_select_next_motion`, which calls
`ai_obj_set_motion_wrapper(me, motion, 1, 0.0f)`: lead 0. With `Dend == 0` the weight is then `1 - f/(N-1)`, so the
offset is gone by the capture's last frame and a chain of captures (`SequenceRandomlySelects` over
`cM_GUARD_STAND1..3`) never piles up foot offsets. The rebuild had used the walk lead 40 (`ScriptActor.PlayCapture`),
which kept up to 40 units per foot for good on guards watched up close
(`OffscreenSnapTests.LoopingCapturesInViewDoNotKeepFootOffsets`).

The bundle's `lead` argument is `40.0` for the new-request branch (walk-type states) and `0` for death and
queued moves (combat moves and captures); the forced-motion branch passes 40 as well.

## A7. Steering inside a clip (turn and offset requests)

// was: ai_obj_select_next_motion (ai 0x10055440) "layers" block, ai_source_cursor_ctor (ai 0x10047030),
// ai_sequence_sample_offset_10 (ai 0x1004d9a0), ai_sample_child_value_with_keyed_offset_correction (ai 0x100470a0),
// ai_ctor_rotated_offset (ai 0x10046c10), ai_wrapper_eval_ramped_offset_channel (ai 0x10046f80),
// ai_wrapper_get_joint_offset_with_ramped_xz_correction (ai 0x10046d10)

At every clip boundary the actor's controller (task +0x134/+0x130/+0x12c, vtable +0x24) may request a turn
`a` (+0x184, clamped to ±+0x3c) and an offset `(ox, oy)` (+0x188/+0x18c, length clamped to +0x34, or +0x38
in death mode). This is how a walk bends toward a path point without a turn clip.

- **Turn**: the root heading channel becomes `R1(f) + a * f/N` (so the heading change lands at the clip
  end). Foot points' yaw: `yaw(f) - (f/N - l) * a` with `l = min(D_t(f) / |96*s*a|, D_t(f)/D_t(N-1))`,
  i.e. the planted foot keeps its old orientation and the swinging foot turns as it travels; secondary leg
  points get half of it. 96 = distance per radian (`ai 0x1007e6b8`) x actor scale `s`.
- **Offset**: root channels 0 and 2 get `+ f/N * o` (rotated into the clip frame); foot points get the same
  foot-travel ramp as A6 so the feet do not skate.
- A body-wobble layer (`ai_body_joint_frames`) takes `max(|a| clamped to 1.047 * 0.2388, |o| clamped to 80 *
  0.003125)` as its amplitude during death/hit reactions.

## A8. Stances, idles, breathing

- `ctype.txt` (male): `maxfootmovement=30 maxfilteroffset=30 maxstepoffset=160 haswalks=1 hasstances=1
  ishumanoid=1` -> type record +0x44..+0x4c (`ai_load_character_type_data (ai 0x1003e3f0)`).
- `mcap/STANCES.TXT` lists the stances `norm comb1 comb2 staff`; NORM/Info.txt `comb1 direct` etc. and the
  combat sets' `draw`/`undraw` clips are the stance transitions (`ai_parse_stance_transition_line_add_entry
  (ai 0x1003a040)`: kind 0 draw, 1 undraw, direct). Each combat set has a `norm` clip (STAFF/norm, 192 frames)
  that loops as the combat idle; `COMB1/COMB2 Derive.txt` map `staff=norm`.
- Out of combat the hero ends a walk with a stop clip and **holds its last frame** (the prototype uses
  `NORM/stopl` frame 113). The idle selection when nothing is requested (`ai_motion_slot_next_request`) is not
  traced further here (open question).
- **Breathing**: when +0x8 is set, a phase `+0xc` advances by `dt*120*(+0x10)` and wraps at 480
  (`ai_obj_advance_anim_and_root_motion`). The on-ground pose (`ai_body_compute_joint_positions_on_ground (ai
  0x10033f40)`) scales the masked points by `0.98625 + 0.0275 * sin²(phase)` (per-point bit tables
  `ai 0x1007e1c4`/`0x1007e2dc`). Mapping of the 0..480 counter to the sine phase is to be confirmed.

## A9. Events: footsteps, hit frames, picks

- **Footsteps**: at each clip boundary, for humanoids (type record +0x28) and transition state `+0xc4`:
  states 0, 2 (and 4 on the first pass) report foot track 0 (point 20), states 1, 7 (and 3) foot track 1
  (point 19). The ground-projected positions of the foot and a reference point are passed to the game: vtable
  +0x148 / +0x14c = `fx_footstep_print_and_sound_if_near_camera (0x5335d0)` / `_b (0x5337e0)`, which drops a
  footprint decal at angle `-atan2(dy, dx) + π'` on soft surfaces and plays the surface footstep sound when
  within the view radius. So **one footstep per walk/run clip**, at the moment the clip ends (the foot that
  just landed).
- **Attack hit frame**: Info.txt `AHL1 swinghl 88 169 97 /strike 0` -> entry +0x30 = 88, +0x34 = 169, +0x38 =
  97 (5th int defaults to `(a+b)/2`). `ai_entity_process_timed_events (ai 0x10053b90)` fires the weapon
  contact test (game vtable +0x1c `combat_weapon_contact_from_records (0x52ef30)`) once when `frame >= +0x38`,
  using the weapon points; on a hit it clamps the frame to the hit frame and sets the strike flag. The
  strike midpoint (`ai_class_1007e404_calc_midpoint`) is the weapon position at that frame. `a..b` is the
  move's action window (defence/AI timing, see R23).
- **Pick**: `pickl pick 146`: the item is taken at frame 146. Other timed events at +0xbc (ground point
  effect, vtable +0xc8), +0x88/+0x8c/+0x90 (state changes) use the same `frame >= t` rule.
- Events compare against the **integer frame** after the playhead step, so at low frame rates they fire late
  by up to one tick, never early.

## A10. Feet on the ground

`ai_body_compute_joint_positions_on_ground (ai 0x10033f40)` turns the clip pose into world points: each point
= rotated clip point + actor position with y = ground height at the actor (game vtable +0x24
`map_get_height_at_float_cb (0x52f110)`). Then, for points with a ground reference, the ground height under
the referenced point minus the actor's ground height, clamped to ±`maxfootmovement` x actor scale
(30 units), is added to y (half for secondary points). Feet thus follow slopes and steps up to 30 units;
the body stays at the actor's ground height. A struck person's upper points are shifted before that (combat-melee.md A1.3,
"The push"). The results are cached per tick with a bit mask
(`ai_body_refresh_joint_cache (ai 0x10058370)`, `ai_actor_get_joint_position (ai 0x100593a0)`) and handed to
the renderer (characters.md "Drawing a part").

**Feet and the ground in the rebuild.** The sole points (17-20) end up within about 1 unit of `HeightAt`, but the
foot sprite is a card centred on the ankle-toe axis, so its lower half reaches below the ground. The original never
cuts it because it draws through a depth-sorted order table without a z-test between terrain and sprites. The
rebuild keeps the depth buffer and pulls every character card 48 units toward the eye
(`CharacterRenderer.DepthPull`, `SB_DEPTH_PULL`), which stops the feet sinking into flat ground and slopes
(build/shots/fix/feet_*_before_after.png). Near a raised feature the ±30 clamp still lets a foot stand on a wall top
behind a doorway (e.g. the eriv start point, ankle over the 816 wall top): matches the original.

## A11. Original quirks and causes

| Behaviour | Cause | Keep? |
|---|---|---|
| Animation steps visibly at low frame rate | integer frames, no interpolation (A3) | no: interpolate for display (B4) |
| Footstep/hit timing jitter of one tick | events checked on the integer frame after the step | no: exact crossing times |
| Off-screen actors pop when they come into view | transitions only blended near the camera (A6) | no: always blend |
| Heading only changes at step boundaries; ±8° sway per walk step | root heading applied at clip end (A4) | keep the sway in the pose; heading from the movement spec |
| Right-arm proportion scales about the left shoulder | anchor 6 for both arms (A5) | open: decide with a visual check (no shipped NPC may hit it) |
| Speed stat below 10 slows **all** clips (walk too) | one rate for everything (A3) | keep for combat clips; walk speed from movement.md |

## A12. Test vectors (original data; `tests/Soulbringer.Tests/AnimationTests.cs`)

| Input | Expected |
|---|---|
| `RUN/walkl.rft` | 2 tracks x 50 frames; T[0][49] = 221.61086, T[1][49] = 61.06559 |
| `NORM/startl.rft` | T[1][67] = 0 (right foot planted) |
| table generated from `NORM/walkr.mpb/.trk`, scale 0.6 | 58 frames; T[0][57] = 17.73 (left foot planted, drift), T[1][57] = 166.95 |
| `<flip>RUN/walkl` | root end (225.79, -6.18769, -2.26656); point 20 = point 19 of the source with z negated |
| walk cycle `walkr.mpb, <flip>walkr` | 273.0 u/s (±0.5) |
| run cycle `<flip>RUN/walkl, RUN/walkl` | 552.6 u/s (±0.6) |
| rate(Speed 0 / 9 / 10 / 25, scale 1.15) | 0.25 / 0.925 / 1.0 / 1.15; capped at 2.0 |
| playhead: rate 1, dt = 1/60 | +2 frames per tick; walkr step ends after 28.5 ticks; the 0.5 frame carries over |
| AHL1 at rate 1 | hit test at frame 97 = 0.808 s after the clip starts |
| transition weight, upper-body point, N = 58 | w(0) = 57/58, w(28) = 29/58, w(57) = 0 |
| transition weight, foot, Dend = 166.95, L = 50, lead = 40, f where D = 83.5 | l = min(83.5/50, 83.5/166.95) = 0.5, w = 0.5 |
| transition weight, foot, Dend = 0, L = 30, lead = 40 | w = 1 for the whole clip (offset carried) |

---

# Part B: the rebuild

## B1. What is kept and what changes

| Item | Decision |
|---|---|
| Clip data (points, root, foot travel) | **kept exactly**, converted once to `assets/motion` (B2) |
| 120 fps clip time, rate formula | kept; clip time is a float in frames |
| Pose sampling | changed: **sample at the fractional frame** (lerp between the two integer frames) for display; root motion and events stay frame-exact (B4) |
| Wrapper chain | replaced by a fixed, explicit pose pipeline (B3) with the same math |
| Transition correction (A6), steering spread (A7) | **kept exactly**, always on (no camera LOD) |
| Root motion for the hero | from the movement spec (velocity model with speeds measured here); the clip plays at `speed / clipSpeed` so the feet match the ground (movement.md B2). NPCs keep clip-driven root motion |
| Footsteps, hit frames | kept as clip events, fired at the exact crossing time |
| Ground fit of feet | kept (A10), clamp 30 units |
| Breathing | kept (A8) |
| proportions.dat | applied as in A5 (including the arm anchor until checked) |

## B2. Converted clip format (`sbtool import motion`)

One directory per character type: `assets/motion/<type>/` (`male`, `female`, `girl`, `spider`, `kraken`,
`tentacle`).

- `clips.bin`: little-endian, one record per **source file** (not per derived name):
  `char[32] name ("norm/walkr")`, `int32 frames`, `int32 points`, `float root[frames][3]`,
  `float points[frames][points][3]`, `int32 footTracks`, `float footTravel[footTracks][frames]`.
  `.cc0` keys are expanded with `MotionClip.ReadCc0` (bit-exact to the game's lerp up to float rounding);
  `.mpb` frames are copied; `footTravel` is the `.rft` table, or `MotionDistanceTable.FromClip(..., 0.6)` for
  `.mpb` clips (exactly what the game uses). About 26 MB for all 261 clips uncompressed; dense frames keep the
  runtime trivial and make fractional sampling a plain lerp.
- `motion.json`: the type's skeleton reference (`SET.TY8` limbs and points), the mirror map and foot list,
  `ctype.txt` values, and per set (`norm`, `run`, ...) a name table: every name resolvable in that set ->
  `{ "clip": "norm/walkr", "tags": ["flip"] }` with tag parameters (`turn` angle, `mix` top clip). Derived
  clips stay **recipes**, evaluated by the same code as the game, so the data stays identical and small.
  Plus the Info.txt entries per set: `{ name, action, a, b, hit, opt4, opt5 }`, stance transitions and
  STANCES.TXT.
- `sbtool validate motion` checks every name resolves and every clip's foot table has the clip's frame count.

Engine-independent: the C# reader is a plain `BinaryReader` over `IFileSystem`.

## B3. Animation system (`Soulbringer.Game.Animation`, no MonoGame)

```
MotionLibrary        // loads motion.json + clips.bin; Resolve(set, name) -> ClipRef {Clip, Mirror, TurnAngle, MixTop, ...}
MotionClipData       // frames, points, root[], points[], footTravel[]
PoseModifiers        // per actor: scale, proportions (upper/left/right/shoulder), weapon lengths, girl foot fix
AnimationPlayer      // per actor
    ClipRef current; float time (frames); float rate; int lastFrame
    TransitionOffset blend;   // off[35], L[35], lead, N        (A6)
    SteerSpread steer;        // turn a, offset o                (A7)
    float breathPhase
    void Play(ClipRef next, float lead)        // builds blend from the current final pose
    void Advance(float dt, IAnimationEvents ev, out RootDelta delta)   // A3/A4, events at exact crossings
    void SamplePose(Pose out)                  // B4 pipeline, fractional frame
interface IAnimationEvents { void Footstep(int actor, int foot, Vec3 at, Vec3 from); void HitFrame(...); void ClipEnded(...); }
GroundFit            // A10: per-point height clamp ±30*scale, uses the terrain height function of movement.md
```

Plain classes and arrays, `// was:` lines on every ported method (docs/csharp-style.md). The movement and
combat systems choose clips (`Play`), the player only plays them.

## B4. Pose pipeline per rendered frame

```
ft  = time (fractional frame), f0 = floor(ft), f1 = min(f0 + 1, N - 1), u = ft - f0
raw = lerp(Sample(clip, f0), Sample(clip, f1), u)       // Sample = recipe (mirror/turn/mix) + PoseModifiers
pose = raw + w(ft, i) * off[i]                          // A6 weights evaluated at ft (D_t lerped)
pose = steer(pose, ft)                                  // A7
pose = rotate(pose, heading) + position; GroundFit; breathing scale
```

With `u = 0` the result equals the original at that integer frame, which is what the evaluation compares.
Root motion and events use integer frames as in A3/A4 (NPCs) so their paths stay identical; for the hero the
movement spec owns the position and the clip rate follows the speed.

## B5. Fixed tick

The game runs a fixed 60 Hz simulation (movement.md B3): `time += 2 * rate` frames per tick. Rendering
interpolates the pose between ticks (`ft` of the previous and current tick). This removes the original's
frame-rate dependence (A11) while giving the same frame sequence as the original at a steady 60 fps.

---

# Part C: evaluation against the original

## C1. Offline (no game run): frame-exact data and math

Runs in `dotnet test` with the game data (`[GameDataFact]`):

1. **Clip expansion**: every converted clip equals `MotionClip.ReadCc0/ReadMpb` (bit-exact) and every derived
   name resolves (B2).
2. **Reference pose stream** from the original: its ai.dll functions (a loader)
   are driven with a scripted sequence and fixed `dt` (1/60): `walk start -> 6 steps -> stop`, `run`, `turn
   90 in place`, `AHL1`, `draw/undraw`, a walk with a 0.3 rad turn request and a 40-unit offset request.
   Per tick it dumps the 35 points (after the wrapper chain, before ground fit), `pending`, heading and
   events. The C# player runs the same script; comparison per tick:
   - points: |Δ| ≤ 0.01 units (float rounding; the C uses x87 extended intermediates),
   - root position after 10 s: ≤ 0.5 units, heading ≤ 1e-4 rad,
   - events: same tick.
   Until the loader runs ai.dll code, the A12 vectors are the reference.

## C2. In-game captures (not done)

Probe captures from the study's test runner at a forced fixed `dt`, of the hero (and Allis as a
second skeleton with proportions):

| # | capture | what |
|---|---|---|
| 1 | idle 5 s after a stop | joint dump +0xec per tick (breathing), screenshot every 30 ticks |
| 2 | walk start, 6 steps, stop, straight on flat ground | joints, `+0x58` playhead, `+0x168` frame, `+0x16c` heading, actor x/y per tick; footstep callback log |
| 3 | run start / loop / stop | same as 2; confirms 552.6 u/s and the hero's rate (Speed stat) |
| 4 | turn in place 90° and 180° (click behind the hero) | clip names chosen, heading per tick |
| 5 | walk along a curve (path with a bend) | the turn/offset requests (+0x184/+0x188/+0x18c) per clip; joints |
| 6 | walk over a slope and a step | ground-fitted joints (A10) |
| 7 | attack AHL1 with a sword, draw/undraw | frame of the contact test, strike flag, joints |
| 8 | Speed stat 5 vs 10 (save edit) | rate 0.625 vs 1.0 |

Each capture also takes screenshots at fixed ticks for a side-by-side visual check with the rebuild renderer
(same camera, near-orthographic as in characters.md proof renders). Tolerances: joints ≤ 0.05 units (ground
sampling uses the truncated map height), position ≤ 1 unit after 10 s, events same tick, screenshots
reviewed by eye (billboard view choice uses the same points, so any mismatch shows up as a different sprite).

---

## References

ai.dll: `ai_obj_advance_anim_and_root_motion (0x10053f00)`, `ai_entity_apply_root_motion (0x100543c0)`,
`ai_obj_select_next_motion (0x10055440)`, `ai_obj_set_motion_wrapper (0x10055220)`,
`ai_obj_build_wrapper_chain (0x10054f60)`, `ai_anim_parse_tagged_name (0x100395b0)`,
`ai_anim_set_init_from_dir (0x1003a5b0)`, `ai_parse_anim_action_line_add_entry (0x1003cba0)`,
`ai_motion_load_resource_and_distance_table (0x1003eb20)`, `ai_gated_block_data_constructor (0x10045b90)`,
`ai_trk_distance_table_ctor (0x10045cb0)`, `ai_keyframe_track_get_joint_position_lerp (0x10044b90)`,
`ai_index_map_init_humanoid (0x10044060)`, `ai_named_resource_bundle_variant_ctor (0x100461f0)`,
`ai_wrapper_eval_blend_weight_channel_with_curve (0x10046a30)`, `ai_motion_bundle_compute_track_scale
(0x10046510)` (sibling with a fixed lead of 30), `ai_entity_process_timed_events (0x10053b90)`,
`ai_body_compute_joint_positions_on_ground (0x10033f40)`.
Game: `obj_get_attr6_of_record_stdcall (0x533590)`, `fx_footstep_print_and_sound_if_near_camera (0x5335d0)`,
`misc_actor_in_camera_view_radius (0x530f30)`, host vtable `0x6b8a50` (set by `misc_init_vtbl_6b8a50_and_copy_flag
(0x52ecf0)`, handed to ai.dll by `ai_load_dll (0x44d524)`).
Readers: `MotionClip` (+ `Flip`, `HumanoidMirror`), `MotionDistanceTable`, `GaitMeasure`.

## Open questions

- The hero's Speed stat at game start (R22): with Speed 9 everything plays at 0.925 (walk 252.5 u/s).
- Which set the hero's run uses: RUN is assumed (`ai_anim_set_init_from_dir` per set; the gated run task
  selects it). Confirm with capture 3.
- Idle selection when no request is pending (`ai_motion_slot_next_request`), and whether `<static>` is used
  for standing.
- The `.rft` exporter's planted-foot gate (not needed: the files are kept).
- Breathing phase mapping (0..480 counter -> sine phase) and which points are masked.
- The right-arm proportion anchor (point 6, A5): original bug or intended.
- Shoulder-width point ranges (A5) are read off the index switch; verify on an NPC with a nonzero value.
- The meaning of transition states `+0xc4` 0..7 beyond "which foot lands".

## Root motion of captured clips (2026-10-22)

Script `Capture` / `TDCapture` / `AddControl ... Capture` clips (mcap/SPECIAL through data/vigmcap.dat) move the
actor by their root track, as ai.dll's `ai_entity_apply_root_motion (ai 0x100543c0)` does: per tick the change of
root channels 0 (forward) and 2 (sideways, +z = right) is added in the frame the clip started in (actor heading
minus the clip's heading at the start), and the heading channel turns the actor. The points stay relative to the
root (pelvis x = z = 0); heights come from the ground under the actor. `HeroAnimator.RootMotionClip`. The eriv ferry
jump `cM_V1_STRIDE_JETTY3_JUMP` = MV1a3 (500 frames) travels 228 forward / 15 left, landing the hero on the jetty
before `MoveC P pP_TALK`. Gait clips keep the movement code in charge; combat moves (lunges) are not root-moved
yet (gap).

## Scripted terminal poses and restored corpses (2026-10-25)

`ai_obj_advance_anim_and_root_motion` (ai `0x10053f00`) clamps the sampled frame to
`count - 1`. `ai_obj_select_next_motion` (ai `0x10055440`) retains forced motion
state 2; completing a script controller does not request standing. The rebuild's
`ScriptActor.Drive` now completes Capture without replacing its clip. `Finish`
(fast-forward) likewise samples the terminal frame after applying the remaining
root delta. A following Capture starts from that held pose, rather than blending
from an unsolicited standing clip. Gait requests can still replace the pose.

`ai_actor_load_from_file` (ai `0x10051a60`) restores the motion resource, playback
state, joint buffers and frame (`+0x168`, clamped to the resource's final frame).
Loading an already dead person must not initiate a new death event. Since the
rebuild currently reconstructs dead NPCs with `fall1`, `PlaySession.RestoreFighter`
now selects its final frame immediately, marks playback ended and disables the
initial standing-to-fall blend. The existing choice of death clip is unchanged;
restoring arbitrary original `s_ai` death resources is still outside this change.

`HeldPoseTests` covers kneel/stand (`MV5c1`/`MV5h1`), chair sit/get-up
(`RNMEbw1`/`RNMEbw11`), crouch/stand (`MALa1`/`MALa2`), sleep holding until wake,
fast-forward holding, and humanoid/spider corpses before the first simulation tick.
The stand sequences compare every body limb against the normal standing reference
at every tick, allowing 25% elongation because the original capture point tracks
already vary in length; they also check five seconds of unchanged terminal pose
and position. This is regression coverage for these clips, not a fixed-length
constraint imposed on all original animations. No shipped motion data is changed.
They also check the transition correction against the previous held pose with its
heading applied once, including the pelvis height used by the stand-up capture.
