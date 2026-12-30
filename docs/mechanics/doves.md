# Doves and the obelisk strike

The snow-dove of the eggshell quest (ql006, docs/research/dove-quest.md) and the `FX_Obelisk` effect of the
obelisk vignette. Addresses are SoulbringeVC.exe; float constants were read from its .rdata.

## A. The dove table

Doves are not persons: they live in a flat table of 0x54-byte records (`g_dove_table`, count `g_dove_count`),
cleared on every level load (`level_finish_load_and_init` 0x58f810 sets the count to 0) and written to saves
(`save_write_misc` 0x59bc70, `save_read_misc_section` 0x59bad0; not in the rebuild's saves yet). Only emoors and
obelisk load the art (`gfx_level_load_dove_models` 0x478820).

| offset | field |
|---|---|
| +0 / +4 / +8 | position x, y, z (ints, map units; z is height) |
| +0xc / +0x10 / +0x14 | target / anchor point x, y, z (circle centre in state 5) |
| +0x18 | heading (float, radians; x moves by sin, y by cos) |
| +0x1c | "mode" float: pi/8 after PlaceDove, 8.0 after CircleDove (circle on arrival); orbit phase in state 5; target heading in state 4 |
| +0x20 | turn rate (state 4) / orbit radius (state 5) |
| +0x24 | state byte (below) |
| +0x28 | countdown (ticks) |
| +0x2c | wing angle |
| +0x30 | wing flap rate |
| +0x34 | name |

States (`dove_update_all` 0x478300, run once per frame from `game_run_frame`; "tick" = 30 ms of game time, the
original's `g_frame_dt` / 0x355912c):

| state | meaning | per tick |
|---|---|---|
| 0 | flying to the target | flap, `dove_update_fly_to_target` (0x47a914) |
| 1 | walking on the ground | `dove_update_ground_walk` (0x47a0d4), countdown |
| 2 | standing | z = ground + 10 (`dove_snap_z_to_terrain` 0x479c74), countdown |
| 3 | flapping in place | flap, countdown |
| 4 | turning on the spot | heading += rate, done when within 0.19633 of the target heading; countdown |
| 5 | circling | flap, `dove_update_circle_orbit` (0x47bb44) |

Countdown (`misc_slot_countdown_step`): countdown -= ticks; below 1 -> next state.

Next state (`dove_choose_next_state` 0x478f94): from 5 the dove goes to 0; from any other state to
1 + trunc(rand * 4 / 32768) (1..4). Then:
- 0: `dove_pick_random_target` (0x479554): target = position +/- 7048 (rand * 14096 / 32768 - 7048 per axis),
  clamped to the map, z = ground + 10, flap rate pi/4. (Unreachable in the shipped scripts: state 5 only ends by
  a MoveDove.)
- 1: countdown = rand * 500 / 32768.
- 2: countdown = rand * 100 / 32768.
- 3: countdown = rand * 25 / 32768, flap rate pi/4.
- 4: countdown = rand * 50 / 32768; rate = (trunc(rand*6282/32768) / 1000 (integer division) - pi) /
  (32 + trunc(rand * 32 / 32768)); target heading = trunc(rand * 6282 / 32768) / 1000 (integer division, so 0..6).
  The original's turn loop wraps the rate, not the heading (kept).

Wing flap (`dove_update_wing_flap` 0x479bf4): angle += ticks * rate; past +/-1.2565 the angle is clamped there and
the rate reverses (rate = -rate).

### A1. Flying (`dove_update_fly_to_target`)

- d = 2D distance position -> target (truncated). d < 25: arrive (`dove_step_state`).
- d >= 512: climb, z += 10 per tick while z - ground < 512.
- else: t = d / 512, z = min(z, t * z + (1 - t) * target z), then at least ground + 10.
- heading h = atan2(target x - x, target y - y). If |h - old heading| > 3.0412598 and d < 64: arrive (overshoot).
- x += sin(h) * 16, y += cos(h) * 16 per tick (16 units per 30 ms tick = 533 units/s), clamped to the map.

Arrival (`dove_step_state` 0x47bce4): position = target. If mode (+0x1c) < 8: next state (A). If mode == 8:
circling (state 5), radius 0, flap rate pi/16, phase 0.

### A2. Circling (state 5)

radius += 2 per tick up to 256; phase += 0.09816437 per tick (wrapped at 6.2825196); heading = 6.2825196 - phase;
x = centre x + cos(phase) * radius, y = centre y + sin(phase) * radius, z = centre z.

### A3. Walking (state 1)

Per tick: step 5 along the heading; if the step leaves the anchor (+0xc,+0x10) by more than 256, turn to face the
anchor and step 10 instead. The step is refused when ground + 20 differs from z by more than 50; else z = ground + 20.

## B. Script commands (script_handler_character_dialog_door_commands 0x5eb490)

Positions are spos/areas rects; the point is the rect centre, integer-halved (x + w/2, y + h/2).

- `PlaceDove name point` (`dove_place_at_map_position` 0x477c68 -> `dove_spawn_at_ground` 0x47bdbc): appends a dove
  at the point, z = ground + 10, anchor = position, heading 0, state 3 (flapping in place), countdown
  rand * 100 / 32768, mode pi/8, rate pi/32 (+0x20), flap rate pi/4. No duplicate check: the scripts RemoveDove first.
- `MoveDove name point` (0x4775b8): target = point, z = ground + 10, flap rate pi/4, state 0. Mode unchanged (so a
  placed dove lands and idles, a dove that was circling keeps its phase as mode, < 8, and also idles).
- `CircleDove name point dz` (0x476ecc -> `dove_circle` 0x4774fc): target = point, z = ground + 10 + dz, mode 8,
  flap rate pi/4, state 0: the dove flies there and circles at radius 256.
- `RemoveDove name` (`misc_remove_named_record_by_name` 0x476e34): the last record moves into its slot.
- Unknown names/points print a warning and do nothing.

`FLYING-name` (`script_query_flying_handler` 0x5f12b0): true unless the dove's state byte is nonzero, i.e. true in
state 0 only (not while circling). A name with no dove counts as flying (the lookup returns 0).

## C. Drawing (`dove_draw_all` 0x477d80)

Three billboard models, DOVE.ty7 (sitting), BODY.ty7 and WING.ty7 (flying), loaded by
`gfx_level_load_dove_models` from `<map dir><story-state dir>` + `dove.ty7` etc.: `levels/emoors/WM1/Dove/` and
`levels/obelisk/HS1/Dove/`, textured from that state's pack (page ids 34..52). The copies in `data/` reference page
ids 40..60 that are other art there (drawing them gives scraps of unrelated textures); they are not used. Each card is
drawn by vtable slot 2 of the view-set class (0x410b70 -> `gfx_ty_draw_segment_impostor_oriented` 0x410bb0, extra
rotation 0): the oriented impostor with the third point as twist reference. BODY's second call (slot 4, 0x40f8e0 ->
0x40f920) is the editor wireframe and draws nothing in play. The cards of one dove go through the depth-sorted order
table (no z-test among them); the rebuild sorts them far to near without depth writes, then writes depth. Each is drawn like a
character part between two points with a twist reference (characters.md), lit by the cell shade of the dove's
cell (`terrain_cell_shade_distance_faded`). With s = sin(heading), c = cos(heading), position P (x, y, z):

- states 0, 3, 5 (`dove_draw_flapping` 0x477f74): body from P + 35(s, c) to P - 52.5(s, c), twist reference
  P - (0, 0, 10). Wings: span w = 40 cos(wing angle), lift dz = -40 sin(wing angle); one wing from
  P + (c w, -s w, dz) to P with the twist reference at the body's front point, the other from P + (-c w, s w, dz)
  to P with it at the body's back point.
- states 1, 2, 4: DOVE.ty7 between the same front and back points, twist reference P - (0, 0, 10).

## D. Sounds

All from the scripts: `coo.wav` every two seconds (three per nine-second cycle) at the current perch while `gg_COO`
(emoors.s PigeonCoos/PlayCoo), `Pigeon Wings #1/#2.wav` at the perch it leaves (PlaySFXPosid).

## E. FX_Obelisk point (`fx_spawn_lightning_strike_at_named_rect` 0x525134)

script_handler_world_fx_sound_commands (0x5beb90), argc 2. The rect centre is (x + w * 0.5, y + h * 0.5).

1. Sound 0x2d8 (wavs.dat index) on the ground at the centre.
2. Flash: the shade byte of every visible map cell is set to 0x7f (full bright) for that frame; the lighting pass
   restores it.
3. Bolt: 11 points from (cx, cy, ground + 3000) straight down to (cx, cy, ground) (`map_get_height_at` at the
   truncated centre); the inner 9 get x, y jitter rand * 256 / 32768 - 128 and z jitter rand * 256 / 32768 - 100.
   Each segment is filled with fx-pool sprites at t = 0, 1, .. while t <= length / 60 (a do/while: at least one,
   a NaN length skips the segment), each a random one of 8 spark sprite variants (0x20941bc + n * 0x24, page 87
   U = 26n, V = 234..259). Size +0x44 = 40, timer +0x48 = 5 ticks of the real 30 ms effect clock (+0x5c
   0x47c920 at `g_frame_dt`), draw 0x4f5a90, no motion (+0x50 = 0x468f50): the stored 0.01 * segment vector only
   orients the sprite. These are the cart arcs' sparks (minecarts.md) and the weather bolts' (0x566410).
4. Glow: 3 pairs of the FX_*FireGlow box emitters (kind 1, update 0x4f2490, draw 0x4f3d40, 165 ticks, rate 1),
   blue 0x5297c0, red 0x529680, white 0x529540, one pair each. Box a = centre +-100, box b = centre +-30, both from
   ground + 500 to ground + 1000 (floats 0x36895c0..0x36895e4). The loop stops when a slot of the 100-emitter pool
   is not free.

The rebuild matches 1-4 (`LightningStrike.At`, `GlowFountains.SpawnObelisk`, drawn by `DoveRenderer` with the
page-87 art); the flash holds the light grid at full bright for 3 ticks instead of the original's single pass.
