# Camera: follow, goals, scripted camera, `cam.dat`, projection (R21)

Part A documents the original (Soulbringer.exe, Intel IPO build, the "game" binary). Part B is the
rebuild design. Part B follows the controls decision in docs/design.md: WASD moves the hero, the **mouse only
turns the camera**, the fixed downward angle stays. It is written together with `docs/mechanics/movement.md`
(R20); the interface between the two is B4.

All numbers below were read from the original exe's initialised data (`SoulbringeVCnoeax.exe`) or from the
original's code; "measured" means taken from our own shots of the original (`scripts/levelmaps.py`).
`// was: name (0xADDR)` gives our name for the function of the original at that address.

---

# Part A: the original

## A1. Coordinates and the two camera points

World space is the terrain's (docs/formats/terrain.md): x east, y south, **z up**, 256 units per cell. The
camera is two 3-vectors, each stored as a *current* and a *goal* value (a smoothed pair):

| Name | Globals | Meaning |
|---|---|---|
| A (eye) | `g_camera_a_cur` 0x3575f4c, `g_camera_a_goal` 0x3575f58 | where the camera is |
| B (look-at) | `g_camera_b_cur` 0x3575f64, `g_camera_b_goal` 0x3575f70 | the point it looks at |

Our notes on the original leave the A/B roles open; the code settles it: the orbit function puts A at B plus an
offset, the view matrix is built as `look_at(eye = A, target = B)`, and cutscene nodes are stored as
`eye, look-at` (A first). So **A = eye, B = look-at**.
`// was: gfx_update_camera_view_with_shake (0x67c310)` calls `gfx_build_camera_view_matrix_look_at (0x67c920)`
with `A_cur`, `B_cur`, with y and z swapped (the renderer is y-up) and a roll angle.

Other camera-related globals:

| Global | Meaning |
|---|---|
| 0x3575f90 `CAM_YAW` (float, rad) | the wanted orbit yaw; survives between frames |
| 0x3575fa0 | "follow" flag: 1 = goals are derived from the followed object every frame, 0 = goals are fixed (cutscene node) |
| 0x3575f84 `g_camera_target_obj_id` | the object the camera follows (player by default) |
| 0x3575f9c `CAM_MODE` | 0 = orbit/follow, 1 = hold (see A7) |
| 0x6b8120 (int, init 1000) | eye height above B |
| 0x6b8124 (int, init 2048) | eye horizontal distance from B |
| 0x6b8128 `g_camera_target_height` (int, init 100) | B is this far above the ground under the target |
| 0x6b8130 (int, init 1) | "keep above terrain" flag (`NormalCam` = 1, `FreeCam` = 0) |
| 0x6b812c (float, init 0.1) | smoothing fraction per 30 ms tick (see A3) |
| 0x6b811c (float, init 10) | constant-speed mode speed, units per tick |
| 0x3575fb4 | smoothing mode: 0 = exponential, 1 = constant speed |
| 0x3575f7c / 0x3575f80 | roll (current/goal), radians |
| 0x3575f40 / 0x3575f8c | shake intensity / phase |
| 0x357dba4 | letterbox (cinematic) flag |
| 0x35767e8 | editor flag (map editor free camera); 0 in normal play |

## A2. Per-frame order

`// was: game_run_frame (0x5edbd4)` calls `gfx_camera_motion_idle_timer_update (0x451820)` once per frame, which
resets the idle timer if anything is still moving and calls `gfx_camera_update_frame (0x4518b0)`:

1. `gfx_camera_smooth_step (0x454750)` moves A_cur toward A_goal, then `gfx_camera_b_smooth_step (0x454690)`
   moves B_cur toward B_goal (mode 0), or `gfx_camera_coupled_smooth_step (0x454480)` does both (mode 1).
   `gfx_camera_smooth_scalar_step (0x454380)` does the roll the same way.
2. Per-frame reset: `g_camera_target_height = 100`, eye distance `0x6b8124 = 0x800`, eye height
   `0x6b8120 = 0x3e8`. (This is why nothing else can change them for longer than one frame.)
3. Input, only when `CAM_MODE == 0` and not letterboxed: orbit by mouse / keys (A4).
4. If follow is on: `gfx_camera_update_follow_goals (0x44f550)` recomputes the goals from the target (A5).
5. Roll: when 0x357dbd0 is non-zero the roll goal drifts by 0.006135 rad per tick (the state is not identified); the shake step runs when the intensity differs from 0.
6. `gfx_camera_clamp_to_map (0x453a70)`; if keep-above-terrain is on, `gfx_camera_keep_above_terrain (0x4534f0)`
   then, if B_cur.z >= A_cur.z, A_goal.z += (B_cur.z - A_cur.z) + 1 (the eye is never below the look-at).
7. `gfx_camera_snap_if_close (0x4533a0)`.
8. Later in the frame the view matrix is built from A_cur and B_cur.

Goals are computed **after** the smoothing in the same frame, so the camera follows the goals of the previous
frame (a one-frame lag), and the goals read the hero's integer position (A5).

## A3. Smoothing (units and rates)

The game clock tick is **30 ms**: `0x355912c = (GetTickCount() - last) / 30`, integer division
`// was: sys_update_frame_timing (0x589de0)`. `g_frame_dt` for camera code is that same tick count (a double).

Exponential mode (the default; `SetCamMoveNormal [percent]` sets the fraction, `misc_set_percent_scale (0x454444)`
clamps percent to 1..100, fraction = percent / 100, reset value 10):

```
k   = min(ticks * fraction, 1.0)                 // fraction = 0.1  =>  0.1 per tick
A_cur += (A_goal - A_cur) * k                     // all three components
B_cur += (B_goal - B_cur) * kB                    // kB = min(2*ticks*fraction, 1.0)  (editor flag off)
                                                  //    = k                            (editor flag on)
```

| Quantity | Value | Time constant (exp. equivalent) |
|---|---|---|
| A (eye) fraction per tick | 0.10 | tau = -30 ms / ln(0.9) = **285 ms** |
| B (look-at) fraction per tick | 0.20 | tau = -30 ms / ln(0.8) = **134 ms** |
| Roll | same formula as A, snaps to the goal when closer than 0.001 rad | |
| After `gfx_camera_set_target_and_settle (0x44d870)` | fraction is set to 0.02 (`misc_set_percent_scale(2)`) | slow pan: tau = 1.46 s |

`ticks` is an integer, so the per-frame factor is linear in elapsed ticks, not exponential: a frame that took
3 ticks moves 30 %, not 27.1 %, and a frame with `ticks == 0` does not smooth at all (A11).

Snap: `gfx_camera_snap_if_close`: if `|A_goal - A_cur| < 17` units (3D distance) then `A_cur = A_goal`; the same
for B with 17. An exponential approach from 1000 units reaches that after 39 ticks (1.17 s) for A and 19 ticks
for B (0.57 s); the final jump is up to 17 units, about 3.8 px at the look-at depth (A11).

Constant-speed mode (`SetCamMoveConstant [speed]`, mode 1): A and B move toward their goals **together**,
arriving at the same moment. With `da = A_goal - A_cur`, `db = B_goal - B_cur`, `dm = 0.5 (da + db)`
(component-wise 0.5), `dt = g_frame_dt * speed` (speed default 10):

```
step_A = min(|da|, (|da| / |dm|) * dt)        // moves along da; skipped if step_A <= 1
step_B = min(|db|, (|db| / |dm|) * dt)        // same for db
```

For `|da| ~ |db|` this is about `speed` units per tick (10 units / 30 ms = 333 units/s). A step of 1 unit or less
is skipped, so the final approach is finished by the 17-unit snap. A zero `dm` returns without moving.

## A4. How the camera turns (input)

The original **can** rotate the camera, in three ways, all by changing the yaw of the offset (`CAM_YAW`):

| Input | Effect |
|---|---|
| Right mouse button held + mouse move | `gfx_camera_orbit_by_mouse (0x4530a4)` with the horizontal mouse delta |
| Numpad 4 / numpad 6 (remapped DIK 0x4B / 0x4D) held | orbit by `-W/40` / `+W/40` "pixels" **each frame** (screen width W) |
| Numpad 8 (0x48) / numpad 2 (0x50) | snap yaw to the hero's heading / heading + 3.1412598 (double 0x367abf0, not quite pi): the manual (p. 8-9) names 8 "directly in front of the character" and 2 "directly behind", so yaw = heading is the side the hero faces |
| Z held | zoom in: distance 1024 and height 500 (half of 2048/1000) for as long as it is held, same pitch |

(The key bytes are the game's remappable binding table at 0x202f52c; the DIK values are the identity defaults.
Several more yaw-preset keys (eight compass directions) are dev-only, behind 0x35767e0.) The keys sit in one
else-if chain in `gfx_camera_update_frame (0x4518b0)`, in the order numpad 2, 8, 4, 6, Z: only the first held one
acts, so turning while Z is held drops the zoom (the manual: "moving the camera while zoomed will cause the camera to
go back out to normal distance"). Z needs the `keys` debug toggle off; the whole block is skipped while letterboxed
(0x357dba4) or in hold mode (0x3575f9c). Numpad 4 / 6 act once per frame, 0.16 rad each (W/40 px at 6.4 rad per
screen width): about 5.3 rad/s at the 30 ms frame of the game clock.

Horizontal yaw rule, `// was: gfx_camera_orbit_by_mouse (0x4530a4)`:

```
delta = -(mouse_dx + 0x3575f88) / screen_width * 1.6 * 4.0        // radians; 1.6 = double 0x367acc0, 4.0 = float 0x6b8134
        (0x3575f88 is a console-set offset, 0 in play)
yaw   = atan2(A.x - B.x, A.y - B.y) + delta                       // from the *goal* vectors
A_goal.xy = B_goal.xy + hypot(A-B) * (sin yaw, cos yaw)
CAM_YAW = yaw; set_orbit_target(yaw)
```

So a drag across the **full screen width rotates 6.4 rad (367 degrees)**; one pixel at 640 px wide is 0.01 rad
(0.573 degrees). Dragging right gives a negative delta: the yaw decreases (A5 defines the yaw convention).
Mouse-X is read raw, without acceleration; the mouse is not captured, the right button is the clutch.

Vertical: the same function also applies `0x3575f38` (mouse dy) to the pitch, `pitch += dy * 1.0 * 4.0 / screen_height`,
with the elevation `atan(dz / horizontal)` clamped to **[0, 1.546 rad = 88.6 degrees]** (doubles 0x367acd8..0x367acf8).
But in normal play that change never survives: the same function ends with `set_orbit_target(yaw)`, and every frame
`update_follow_goals` calls it again, which rebuilds the eye offset from the fixed (1000, 2048) pair. **The
effective pitch is fixed.** Only the editor flag (0x35767e8) lets pitch stay. This is the "fixed downward angle".

Nothing in normal play (no keys, no scripts) changes the pitch except the ones above: zoom (Z) changes
distance and height proportionally.

## A5. The follow camera: how the goals are derived

`// was: gfx_camera_update_follow_goals (0x44f550)`, once per frame while the follow flag is on and `CAM_MODE == 0`:

1. **Look-at goal B.** `gfx_camera_set_b_goal_to_target (0x44fca0)`: `B.x = actor.map_x`, `B.y = actor.map_y`
   (the target's integer `ushort` position, **no sub-unit interpolation**), `B.z = ground_height(B.x, B.y) +
   g_camera_target_height (100)`. The ground height is the standard terrain height with feature step heights
   (docs/formats/terrain.md; the same algorithm as `map_get_height_at`).
2. If the player has a combat target (`g_target_obj_id != -1`): `gfx_camera_set_b_goal_toward_actor (0x453d94)` instead.
   B is pulled toward that enemy: `v = ((enemy.x + player.x) * 0.5 - player.x, same for y)`, the vector is
   clamped to length **512** (float 0x367adb4), and B goal = target position + v (the camera favours the midpoint
   of the player and the enemy, at most 512 units from the player). The z is the ground at that point + 100.
3. **Eye goal A.** `gfx_camera_set_orbit_target (0x44e864)(CAM_YAW)`:

   ```
   A_goal.z  = B_goal.z + 1000                      // 0x6b8120
   A_goal.xy = B_goal.xy + 2048 * (sin yaw, cos yaw) // 0x6b8124
   ```

4. Constraints, in this order: `gfx_camera_raise_eye_over_terrain (0x452410)` (A7), `camera_pull_eye_into_region`
   (the eye must stay in the region of the look-at; A7), then (frame step 6) clamp to the map, keep above terrain.

Resulting default view:

| Quantity | Value |
|---|---|
| Eye offset from B | 2048 horizontal, 1000 up |
| Distance \|A-B\| | sqrt(2048^2 + 1000^2) = **2279.1 units** (about 8.9 cells) |
| Pitch (downward angle) | atan(1000 / 2048) = **26.03 degrees** below horizontal |
| Look-at height | ground + **100** (about hero chest height) |
| Yaw 0 | eye south of the hero (larger y), looking north (screen up = -y) |

**Yaw convention** (the one the rebuild keeps): the eye is at `B + r (sin yaw, cos yaw)`. Yaw 0 = eye south;
yaw pi/2 = eye east, looking west; yaw pi = eye north. Increasing yaw moves the eye from south toward east
(counter-clockwise on the top-down map). Dragging the mouse right *decreases* yaw (the world appears to turn
as if the head turned right). Camera right on the ground is `(cos yaw, -sin yaw)`, toward the viewer is `(sin yaw, cos yaw)`.

The yaw is stored in `CAM_YAW`; it is not smoothed. A goal jump of 90 degrees therefore sweeps the eye along the **chord**
of the arc (A_cur lerps in a straight line toward A_goal, A11), not along the circle.

Map clamp (`// was: gfx_camera_clamp_to_map 0x453a70`): x and y of A_cur, B_cur, A_goal and B_goal are each clamped to
**[0, W*256 - 257]** (resp. `H*256 - 257`), independently of one another. Near a map edge the eye is squashed
against the edge while B is not, which shortens the horizontal offset: the view tilts toward top-down and the
yaw skews (A11). The z is not clamped.

## A6. Terrain and wall handling

Three separate mechanisms, in order of application:

**(a) Look-at on the ground.** B.z follows `ground + 100`. `gfx_camera_keep_above_terrain (0x4534f0)` also checks
the ground under B_goal: if `ground > B_goal.z` (B below the ground, e.g. on a raised feature), both A_goal.z and
B_goal.z are raised by the difference. Then A_goal.z is raised so the eye is above B_cur.z (frame step 6).
Active only when the keep-above flag is 1 (`FreeCam` turns it off).

**(b) Ray against the terrain** `// was: gfx_camera_raise_eye_over_terrain (0x452410)`. March from B toward A in
**64-unit horizontal steps** (step vector = (A-B) * 64 / horizontal_distance; `n = horizontal/64 - 1` samples, so
the last 64 units before the eye are not tested). At each sample the ray's z is compared with the ground height
there; for blocked samples (ray z < ground) it computes `s = ground_z / horizontal_distance_from_B` and keeps the
largest `s`, starting from `s0 = A.z / horizontal_distance(A)`. If a larger slope was found the eye is moved up to the
elevation `atan(s_max)` at the same distance: `A.z = B.z + |A-B| sin(atan s_max)`, `A.xy = B.xy + (A-B).xy * |A-B| cos(atan s_max) / horizontal`.
So hills and cliff walls between the hero and the eye **raise the camera** (steeper pitch, same distance); the camera
never moves closer. (It treats absolute heights as slopes from z = 0 rather than from B.z; see A11.)

**(c) Region walls (interiors)** `// was: camera_pull_eye_into_region (inlined in 0x44f550), gfx_camera_pull_eye_in_to_region_boundary (0x452160)`.
Cells carry a region byte (`.rom`, docs/formats/terrain.md; 0 outdoors, other numbers = a building interior). From
B_goal march toward A_goal in steps of 64 units *along the 3D line* (`steps = |A-B|/64 - 1` = 34.6 for the default offset, so about 35 samples; the horizontal step is 57.5 units); at the first cell whose region
byte differs from the region under **B_cur**, stop and call `gfx_camera_set_a_goal_xy_keep_dist (0x452f74)` with the last
inside point: A_goal.xy = that point and `A_goal.z = sqrt(d^2 - h^2) + B.z`, where d is the old |A-B| and h the new
horizontal distance. So **inside a building the eye is pulled in along the line to the hero until the wall, and raised so
the distance stays 2279**: the pitch grows as steeply as the room is small. The two copies of this loop in
`update_follow_goals` (0x44f6b3 in the normal path and 0x44f9e1 in the hold-resume path) use the same constants: z offset 0, length
scale 1/64, step numerator 1, step bias 1, threshold 0.

Roofs and region visibility are **not** a camera feature. The renderer draws a cell only when `current region == cell region`
or either is 5 (shared) (docs/formats/terrain.md `.rom`). The "current" region is the one under the player, so stepping into
a building swaps what is drawn (the roof cells belong to the outdoor region or are feature models and disappear); the
camera then stays inside the room by rule (c). There is no per-frame occlusion test against models, no fade of walls or
trees between the eye and the hero, and `invis.dat` (loaded with `cam.dat`, per-cell bytes) is the editor's "invisible
tile" overlay, not a camera input. Terrain also fades with distance from B (`terrain_cell_shade_distance_faded 0x50f62c`,
radii animated in `map_update_vis_cells_and_fade_bounds 0x5438d0`), which hides the far edge of the draw radius.

## A7. Hold mode and dialogue placement

`CAM_MODE == 1`: the follow
update stops recomputing goals. It stores the hold position (0x3575f94/98 = the player's x, y) and, each frame, measures
the distance of the player from it. When it exceeds **256 units (0x100)**, mode returns to 0, the orbit is rebuilt
and the eye goes through the pull-in/clamp/keep-above chain once more (with the region constants of the second copy,
0x367aa88).

**Placing the hero (level entry, door / exit arrival, teleport).** `gfx_camera_place_near_player_random_side 0x450f04`
runs at the end of `obj_place_at_map_pos 0x54bc80` when the placed object is the player (the level's start point via
`level_finish_load_and_init 0x58f810` -> `obj_place_or_spawn_by_name 0x5c9640`, `PlaceC P`, saved-person restore) and
of `game_local_teleport_place_player 0x5487c8` (m_ teleports and `t_` exits arriving at a tele.dat rectangle). It
targets the player and settles, then `side = (int)(rand() * 2.0 * (1/32768))` (floats 0x367ab4c / 0x367ab50) and
`CAM_YAW = heading + (side == 1 ? +0.62825197 : -0.62825197)` (floats 0x367ab54 / 0x367ab6c), `heading` being the
renderer's yaw of the player (vtable +0x88, the placement record's angle). The goals are rebuilt from that yaw, the
eye pulled in to the region and clamped, and the current points jump to the goals (no smoothing). It sets
`CAM_MODE = 1` only for its own pull-in and clears it again before returning, so the follow camera then runs as
usual. So on every arrival the camera stands **36 degrees off the hero's front** (looking at the hero's face from a
random side), not behind it; the previous camera angle is not kept. `level_finish_load_and_init` then targets the
player once more (`gfx_camera_set_target_by_name_and_settle 0x451654`, 10 settle passes), which keeps that yaw.
Loading a save restores the saved camera block (`save_read_camera_section 0x59bff0`, yaw 0x3575f90 included).

## A8. `cam.dat` and the named scripted camera

`level_load_cam_invis_models (0x598bf0)` reads `levels/<dir>/cam.dat` with `fscanf("%d,%d,%d,%d,%d,%d,%s\n")` into up to
**64** 0x20-byte records at 0x3575fc0 (count at 0x35767c0). Text, one line per camera, comma separated:

```
eyeX,eyeY,eyeZ,lookX,lookY,lookZ,name
17631,4857,591,19864,4473,340,jetty        // eriv: eye (17631,4857,591), look-at (19864,4473,340)
```

World units as above (z up, absolute height, not relative to the ground). Names are 1 to 7 characters
(`camadd` refuses others). The shipped files hold 332 lines over 38 level directories (eriv has 19: `jetty`, `opening`, `ptalk`,
`altalk`, `jetty01`, `pwalk`, `far`, `near`, `behind`, `chat`, `mid`, `pos0` ...). They are written by the dev console
(`camadd <name>` stores the current A_cur/B_cur truncated to int; `camsave` writes `cam.dat`; also `camlist`, `camon`,
`camoff`, ...).

Using a node `// was: gfx_camera_set_target_node (0x4508a8)`: `A_goal = (n0,n1,n2)`, `B_goal = (n3,n4,n5)`, **follow flag = 0**
(the camera now holds those goals; the player-driven orbit is off because `update_follow_goals` is not called). If `smooth`
is 0 the current vectors are also set (a hard cut); otherwise they approach by A3. The index check is `idx > count` (not `>=`):
a one-past-the-end index reads a stale record.

Eriv samples (pitch below horizontal): `jetty` 6.3 degrees at 2280 units, `far` 24.2 degrees at 4029 units, `behind`
and `chat` similar. **Scripted nodes are not at the follow camera's fixed 26 degrees and 2279 units**: the cutscene
look can be a low "movie" shot of 6 degrees, a close-up, or a distant overview. Nodes carry no FOV, roll or duration.

Script commands (`// was: script_handler_camera_commands 0x5f0990`), names are matched case-insensitively:

| Command | Function | Effect |
|---|---|---|
| `CamCut` | `gfx_camera_snap_to_player (0x44e520)` | follow the player; run the follow chain 10 times with cur := goal after each (hard cut) |
| `CamPan` | `gfx_camera_target_player_and_settle (0x44e460)` | follow the player; one update, then A3 smoothing (a pan) |
| `CamCut name` | `gfx_camera_snap_to_named_target (0x44e254)` | name searched in: persons (`g_obj_table`, the hero is the person named `P`: follow that person, hard cut), then `cam.dat` nodes, then area rect records (B at the rect centre, A keeps its offset), then node cut |
| `CamPan name` | `gfx_camera_focus_on_named_target (0x44e094)` | same search, smoothed (a person: follow it, one update, then A3 smoothing) |
| `CamCut name deg` | `gfx_camera_set_target_by_name_yaw_offset_and_settle (0x44dda8)` | follow that person, `CAM_YAW` = its heading + deg * 0.0174514433, 10 settle passes (a cut) |
| `CamPan name deg` | `gfx_camera_set_target_by_name_yaw_offset (0x44dbb8)` | follow that person; the goals use heading + deg once, then `CAM_YAW` is set back to the plain heading, so from the next frame the pan heads for the eye at the person's heading (in front of it). No shipped script uses it |
| `CamNLock deg` | | set `CAM_YAW = deg * 0.0174514433` (only when not holding) |
| `CamCentre name` | `gfx_camera_set_target_by_name_and_settle (0x451654)` | follow the object with the 10-step settle |
| `FreeCam` / `NormalCam` | `misc_set_flag_clamped (0x44da84)` | keep-above-terrain flag 0 / 1 |
| `SetCamMoveNormal [pct]` | | smoothing mode 0 and the fraction (1..100 %) |
| `SetCamMoveConstant [speed]` | | smoothing mode 1 and the speed in units per 30 ms tick |

**Following a person** (`CamCut`/`CamPan`/`CamCentre <person>`). Nothing special about the shot: the follow flag is set
and `g_camera_target_obj_id` (0x3575f84) names the person, so every frame `gfx_camera_update_follow_goals (0x44f550)`
builds the goals of A5 around that person instead of the hero (`gfx_camera_set_b_goal_to_target 0x44fca0`: B = its map
x/y and ground + 100; A = B + 2048 back along `CAM_YAW`, + 1000 up). Distance, height, pitch and the yaw are those of the
follow camera; the letterbox only narrows the projection (A10) and, with `0x357dba4` set, the mouse and numpad turns
are off (`gfx_camera_update_frame 0x4518b0`), so the yaw stays what it was. A pan moves from where the camera stands
with the A3 smoothing (no smoothing change of its own); a cut is the 10 settle passes. The target stays on the person
when it dies (the table keeps the dead) and until a script names another target (`CamCut P` at the end of the scene).
Removing persons does not reset a person target: `obj_destroy (0x54aedc)` only moves the id along with the record it
swaps into the freed slot (a destroyed target leaves the camera on whoever takes its slot), and
`obj_send_to_limbo_by_name_current_level (0x4d92d4)` repairs the id only when the camera followed the hero;
`level_finish_load_and_init` targets the hero again on every level load. Example: rockpass
`HR_Brig_04_Nasty` (`widescreen TRUE`, `Campan HR_FARMER_5`, ... `Camcut P`) pans from the hero to the farmer about
2750 units up the street and watches the brigand kill her there. Shipped person targets: HR_FARMER_5, BANE (also
`CamCut BANE 45`), WITCH, SHAD_CIT_6 and others; CamCentre is used once, on P.

Rebuild: `ScriptWorld.CamCommand` searches the person first (`CombatSystem.Find`, dead included), then the `cam.dat`
nodes; a person sets `ScriptCamera.Follow` and `PlaySession.CameraFocus()` hands that person's position to
`FollowCamera.Tick` instead of the hero's (the rebuild's own smoothing, B2, carries the pan). A person no longer
placed falls back to the hero. Fixed 2026-12-11 (playtest round 2: the rockpass scene stayed on the hero with
"camera target not found: HR_FARMER_5"; `ScriptCameraFollowTests`). Area rect records are not searched.
**NF-041 (decided 2026-12-12):** `CamCut P` / `CamPan P` in the rebuild turn the yaw behind the hero
(`PlaySession.YawBehind`), while the original keeps `CAM_YAW` as it was (0x44e254 / 0x44e460 never write it).

Note the degree factor 0.0174514433 and pi as 3.1412598 (doubles at 0x3697848 / 0x367abf0): the original's
constants are slightly off the true values (0.0174533 and 3.14159265); the error is 0.01 % and 0.01 %, below any visible threshold.

Other uses: area-rect records (the `rect` names in the level's area tables); the weather and sound code read B_cur
(`snd_listener_update_from_camera 0x593a80`; `camera_xz_within_range 0x45c104`: effects and footsteps within **11 * 512 = 5632
units** of B_cur are active). The camera section of save files stores A, B and shake (`save_write_camera 0x59c140`).

## A9. Shake and roll

`gfx_camera_shake_step (0x44d640)`: intensity decays by `0.004 * dt` per frame (dt in 30 ms ticks); `w = max(0, intensity - 2) * 0.1`;
phase advances `0.015625 * dt` rad; roll goal = `cos(phase) * clamp(w, 0, 0.3927 rad = 22.5 degrees)`; the roll
approaches its goal by A3. Roll is passed to the view matrix as a rotation about the view axis.
Separately, an explosion-style shake sets `0x202f864 > 100`: `gfx_update_camera_view_with_shake` adds
`rand() * (shake - 100) / 32768 - (shake - 100)/2` units, independently on each axis, to **both** eye and look-at,
every frame (full-strength white noise, no smoothing).

Constants (image data): decay 0.004 (double 0x367a778), threshold 2.0 (float 0x367a788), scale 0.1 (double 0x367a7a0),
phase rate 0.015625 (double 0x367a798), clamp 0.392657475 (doubles 0x367a7a8 / 0x367a7b0 / 0x367a7b8), roll smoothing
`k = min(ticks * 0.1, 1)` (0x6b812c, float 1.0 0x367adb8) with a snap within 0.001 (double 0x367adc8). The step only
runs while the intensity is not exactly 0 (float 0x367ac00). Per frame: the roll smoothing first (0x454380), the shake
step later (0x44d640), so the roll lags its goal by one frame.

Writers of the intensity: only `gfx_camera_shake_add_and_maybe_apply_sickman (0x47e084)`, called by ale (+1, 0x4010f0)
and ptn_booze (+5, 0x401be0) (potions.md); `misc_reset_camera_fade_state (0x455eb0)` zeroes it; the save's misc
section stores intensity and phase (0x59bc70 / 0x59bad0), the camera section the roll pair (0x59c140). No script
command shakes the camera. The positional shake 0x202f864 is read only by 0x67c310 and written nowhere in the exe
(dead in the shipped game). Boulder's camera bump (spell-fx.md, `g_camera_b_cur[2] += size`) is a look-at offset,
not this shake: rebuild `FollowCamera.Bump` raises `Target.Z` (B current) while the eye, derived from B's goal
(0x44e864), stays; the B smoothing brings the look-at back (`BumpZ` is the part still above the follow path). The original's picking (`gfx_pick_map_point_at_screen_pos` 0x4bc62c) accounts
for a non-zero roll.

Rebuild: `Camera/CameraShake.cs` (`FollowCamera.Shake`, ticked in `FollowCamera.Tick` with dt / 30 ms); the view
matrix is turned by `Matrix.CreateRotationZ(roll)` after the look-at (TerrainViewer). Intensity / phase (MISCSTART)
and roll / roll goal (CAMSTART dwords 12 / 13) are saved and restored (2026-10-27, `HeroSave`). Not ported: the roll in
mouse picking; the sign of the roll relative to
the original's rotation is not checked (the motion is a symmetric cosine).

## A10. Projection

`gfx_build_camera_view_matrix_look_at (0x67c920)` builds: translation by -eye, yaw/pitch (the camera's forward is
horizontal-normalised, then pitch), then row scaling by `sx = 0x2a98708` (x) and `sy = 0x2a98710` (y), then the roll
rotation. Scales are set by `gfx_update_screen_projection_and_logo (0x4dc540)`:

```
sx = 0.8 * zoomX                  // 0x36866a8 (0.8f) * 0x6b83fc (1.0 by default; debug keys scale it)
sy = -0.8 * zoomY * (h / (0.75 w))  // negative: screen y points down. For 640x480: h/(0.75 w) = 1
projection centre x = w/2 - w/12  (266.67 at 640)    // the HUD panel takes the right 1/6; w/2 when the HUD is hidden (letterbox)
projection centre y = h/2 - h/16 (210 at 480)        // 0x2a9870c, from the code
letterbox: sx *= 0.9375, sy *= 0.9375, centre x = w/2, bars drawn
```

The perspective divide and the final pixel scale live in D3d7Lib; the camera maths only give the 3x3 and the translation.
The study calibrated the focal length by shots (`scripts/levelmaps.py`, `FOCAL0 = 514.6`, `BASE_SCALE = 0.8`):

```
screen_x = CX + 514.6 * zoom * X_view / Z_view       // zoom = 0x6b83fc = 1; X_view,Z_view in world units
screen_y = CY + 514.6 * zoom * Y_view / Z_view
```

at 640x480 (focal 514.6 px = 0.8 * 643.25). Measured projection centre in the 640x480 shot: CX = 266.667, **CY = 270**
(levelmaps' measurement of the ground point under a straight-down camera; the code's 0x2a9870c gives 210; the
60 px difference is unresolved, see Open questions), the 3D viewport rectangle is x 6..526, y 6..404 (HUD excluded).

Derived feel:

| Quantity | Value |
|---|---|
| Horizontal FOV over the 3D viewport (520 px) | 2 atan(260 / 514.6) = **53.6 degrees** |
| Vertical FOV over the 3D viewport (398 px) | 2 atan(199 / 514.6) = **42.3 degrees** |
| FOV over the whole 640x480 window | 63.8 x 50.0 degrees |
| Scale at the look-at (distance 2279.1) | 0.2258 px per world unit; a 256-unit cell is **57.8 px** wide, ~25 px high (sin 26 degrees) |
| Look-at on screen | (266.7, 210) by the code (see Open questions) |

Letterboxed cutscenes use 0.9375 times the focal length (FOV 6 % narrower) and a centred projection.

## A11. Known janky behaviours and their causes

| Symptom | Cause | Fix in Part B |
|---|---|---|
| Camera is jerky or hesitates at high frame rate | the camera step uses `ticks = (ms since last frame) / 30` (integer): at more than 33 fps the factor alternates 0 and 0.1; at 60 fps every other frame does nothing, while the hero moves every frame | fixed-step or time-based smoothing |
| Frame-rate-dependent response | the smoothing factor is linear in ticks and capped at 1 (not exponential); a long frame (3 ticks) moves 30 % instead of 27 % | exponential `1 - exp(-dt/tau)` |
| Hero sways in the frame while walking, view wobbles on start and stop | A (tau 285 ms) and B (tau 134 ms) have different lags, so the viewing vector (B - A) changes with the hero's speed (it stretches on start, relaxes on stop); the look direction and pitch wobble | one smoothed target, rigid offset |
| Eye cuts across the circle when rotating | yaw is applied instantly to the goal and A_cur lerps linearly to it: during a 90 degree sweep the eye passes the chord, horizontal distance dips to 0.71 of normal (horizontal offset 1448 instead of 2048 at mid-sweep, 3D distance 1760; a 180 degree sweep passes straight through the hero) | smooth the yaw, rebuild the eye from it every frame |
| Slight pops at the end of a pan | `snap_if_close` jumps up to 17 units (3.8 px at the look-at depth) when the approach enters its radius | snap radius 0.5 |
| Small steps in the camera when the hero walks slowly | B follows `ushort map_x/map_y` integers; goals update in whole units, quantised again by the 30 ms tick | use sub-unit hero position |
| Pitch and zoom squeezed against map edges | A_goal/B_goal/A_cur/B_cur x,y are clamped independently to `[0, W*256-257]`; the eye is clamped while B is not, so the horizontal offset shrinks, the (constant-distance) pull-in raises the camera or the view skews | clamp B only; keep the offset, shrink distance last |
| Camera steps up inside buildings, view becomes nearly top-down in small rooms | the region wall rule (A6 c) keeps `|A-B| = 2279` while the horizontal distance shrinks, so z is recomputed up | clamp to a floor pitch, shorten instead of raise |
| Sudden pitch change near cliffs and on high ground | the terrain ray uses absolute heights as slopes from z = 0 (`s = ground / d`, `s0 = A.z / d`), not `(ground - B.z) / d`; on ground at 3000, a blocked sample yields slopes too steep for the geometry (probable bug of the original; not verified in game) | do the test in B-relative terms |
| Cutscene camera feels abrupt or floaty | `CamPan` after `set_target_and_settle` uses a 2 % fraction (tau 1.46 s) while other pans use 10 %; the per-command fraction persists until changed | explicit per-shot duration and easing |
| Vertical mouse movement does nothing visible, a right-drag with vertical motion gives a flicker | the pitch applied by `orbit_by_mouse` is overwritten within the same call (A4) | drop vertical, or clamp pitch properly |
| Numpad 4/6 turn at a speed that depends on frame rate | W/40 px per frame, no dt | rate in rad/s |
| Shake offsets both eye and look-at with independent white noise per frame | `rand()` per axis per frame | filtered noise |
| `set_target_node` off-by-one, `CamCut name` falling through to the node path after a rect record | `idx > count` instead of `>=`, and the control flow in `focus_on_named_target` | n/a (new code) |

## A12. Test vectors

Default follow geometry (A5), `g_camera_target_height = 100`, ground at z = 300 under the hero at (5000, 5000):

| # | Input | Result |
|---|---|---|
| 1 | B_goal: hero (5000, 5000), ground 300 | B = (5000, 5000, 400) |
| 2 | yaw 0 | A_goal = (5000, 7048, 1400); \|A-B\| = 2279.10; pitch 26.03 degrees |
| 3 | yaw pi/2 | A_goal = (7048, 5000, 1400) |
| 4 | yaw pi | A_goal = (5000, 2952, 1400) |
| 5 | mouse dx = +32 px, screen width 640 (A4) | delta = -0.32 rad (-18.3 degrees); yaw 0 becomes -0.32 |
| 6 | numpad 4 held, 1 frame, width 640 | yaw += 0.16 rad (9.17 degrees) |
| 7 | right-drag pitch of +100 px at 480 high (A4) | elevation += 100 * 4 / 480 = 0.833 rad before the same call resets it: net 0 |
| 8 | A smoothing: A_cur = 0, A_goal.x = 1000, one tick per frame (A3) | after 1 / 2 / 5 / 10 ticks: 100 / 190 / 409.5 / 651.3; snaps after tick 39 (983.6 -> 1000) |
| 9 | B smoothing: same, B_goal.x = 1000 (kB = 0.2) | after 1 / 2 / 5 ticks: 200 / 360 / 672.3; snaps after tick 19 (985.6 -> 1000) |
| 10 | a frame with `ticks = 0` | A_cur and B_cur unchanged |
| 11 | frame with `ticks = 3` | k = 0.3 (A), kB = 0.6 |
| 12 | map clamp: map 128x128, A_goal.y = 40000 | A_goal.y = 128*256 - 257 = 32511; negative values become 0 |
| 13 | Z held (A4) | distance 1024, height 500: pitch still 26.03 degrees, \|A-B\| = 1139.55 |
| 14 | `cam.dat` line `17631,4857,591,19864,4473,340,jetty` | eye (17631, 4857, 591), look-at (19864, 4473, 340); horizontal 2265.78, pitch 6.32 degrees, distance 2279.64 |
| 15 | constant-speed mode, `da = (1000,0,0)`, `db = (1000,0,0)`, speed 10, one tick (`dt = 1 * 10`) | `dm = 0.5 (da + db) = (1000,0,0)`; `step_A = min(1000, (1000/1000) * 10) = 10` units, `step_B = 10`. With `db = (500,0,0)` instead: `dm = (750,0,0)`, `step_A = 13.3`, `step_B = 6.7`: both arrive together |
| 16 | projection (A10): the point 256 units east of B at the same height, yaw 0, 640x480 | 57.8 px right of the look-at point; 256 north of B: 23.0 px above it (depth 2509) |
| 17 | region pull-in (A6 c): B = (5000, 5000), A_goal = (5000, 7048, 1400), the first cell of another region starts at y = 6144 | samples every 57.51 in y (64 along the 3D line); the 20th (y = 6200) is outside, the 19th (y = 6092.7) is the last good one; A_goal.xy = (5000, 6092.7), A_goal.z = sqrt(2279.1^2 - 1092.7^2) + 400 = 2400.1 (61.4 degrees instead of 26.0) |

---

# Part B: rebuild design

## B1. What is kept and what changes

| Original | Rebuild | Why |
|---|---|---|
| Fixed downward angle 26.03 degrees (offset 2048 horizontal / 1000 up) | **kept as the default** | the look of the game |
| Distance 2279 units, look-at at ground + 100 | kept | |
| FOV: 42.3 degrees vertical over the 3D viewport, 63.8 x 50 degrees for the 4:3 window (focal 514.6 px at 640x480) | kept as a **vertical** FOV of 42.3 degrees for the 3D viewport (`Hor+`: wider windows show more sideways, no stretching) | |
| Yaw by right-drag, 6.4 rad per screen width | hold the right button and move the mouse to turn (cursor hidden and held in place while the button is down, restored on release); sensitivity setting, default `0.004 rad / count` (a 1920-px sweep = 7.7 rad: the same order as the original's 6.4) | decided 2026-10-22: the free cursor and left button stay for interacting with items, characters and the HUD |
| Pitch fixed in effect | default 26.03 degrees. Optional **small clamped range** `[20, 38] degrees` on the mouse wheel / Pg keys (2 degrees per step); mouse Y does nothing. Config `PitchAdjustable` default **off** | the user asked: no free pitch |
| Zoom with Z (0.5 x) | wheel is pitch; zoom keeps one slot: `Zoom` in `[0.5, 1.0]` on a hold key (default Z) with smoothing | as the original |
| A and B smoothed at different rates, no yaw smoothing | one target smoothing and a smoothed yaw; eye = target + rigid offset | removes the sway, the chord shortcut and the lag mismatch |
| Integer tick factor, 30 ms | `1 - exp(-dt / tau)` with real dt | frame-rate independent |
| Snap at 17 units | snap at 0.5 units | no pop |
| Terrain ray raising the eye (absolute-slope bug) | same idea with the slope measured from B | fewer wrong pitch jumps |
| Interior pull-in at the region wall | kept, but shorten the distance first and raise to at most `MaxIndoorPitch` (default 55 degrees) | no near-top-down rooms |
| Roofs vanish by region only; trees, walls and models are never faded | **occluder fade** (NF-036): B6; what is on the eye -> hero line and not next to the hero (192) and taller than him fades, overhead arches included | the requested occlusion fix |
| Scripted camera: cam.dat nodes, cut/pan, constant speed | kept as `CameraDirector` commands; per-shot duration and easing | for dialogue and cutscenes (later work) |

## B2. State and update (no MonoGame)

Units, axes and the yaw convention are the original's (A1, A5): world (x east, y south, z up); the platform layer
converts to the renderer's frame. Angles in radians.

```
CameraState                    // all floats; the "truth" the game and the renderer read
    Vec3 Target                // smoothed look-at point (was B_cur)
    Vec3 Eye                   // derived, not stored separately in follow mode (was A_cur)
    float Yaw, Pitch, Distance // smoothed values actually used
    float Roll                 // radians, 0 normally
    float Fov                  // vertical, radians

CameraGoal
    Vec3 Target                // hero ground position + (0,0,TargetHeight)
    float Yaw, Pitch, Zoom     // wanted values
```

Per tick (the same fixed 60 Hz tick as movement; `dt = 1/60`):

```
// 1. input (B3): yaw changes only here
goal.Yaw   -= mouseDx * Sensitivity                       // mouse right => yaw decreases, as in the original
if (PitchAdjustable) goal.Pitch = clamp(goal.Pitch + wheel * 2deg, PitchMin, PitchMax)
goal.Zoom  = zoomHeld ? 0.5 : 1.0

// 2. goals from the hero (replaces gfx_camera_update_follow_goals)
goal.Target = (hero.x, hero.y, ground(hero.x, hero.y) + TargetHeight)      // hero position is the float simulation position
if (combatTarget != null)  goal.Target = hero + clampLength((mid - hero), 512)   // A5 step 2, keep

// 3. smoothing (all exponential, tau in seconds)
a = 1 - exp(-dt / TauTarget);     state.Target += (goal.Target - state.Target) * a        // TauTarget = 0.134
state.Yaw   += shortestAngle(goal.Yaw - state.Yaw)   * (1 - exp(-dt / TauYaw))            // TauYaw = 0.06
state.Pitch += (goal.Pitch - state.Pitch)            * (1 - exp(-dt / TauZoom))           // TauZoom = 0.15
state.Distance += (BaseDistance * goal.Zoom - state.Distance) * (1 - exp(-dt / TauZoom))

// 4. eye from the smoothed values: constant distance on the arc
h = Distance * cos(Pitch);  v = Distance * sin(Pitch)
Eye = state.Target + (h * sin(Yaw), h * cos(Yaw), v)

// 5. constraints, applied to Eye only (the target is never moved by them)
Eye.xy clamped to the map only after shortening distance (never the target)
EyeAfterTerrain = RaiseOverTerrain(Eye, Target)          // B5: slope measured from Target.z
EyeAfterRegion  = PullIntoRegion(Eye, Target)            // B5: shorten first, cap pitch at MaxIndoorPitch
```

Default constants (all are `const` fields in `CameraSettings`, loaded from config):

| Constant | Value | Origin |
|---|---|---|
| `BaseDistance` | 2279.1 | A5 (sqrt(2048^2 + 1000^2)) |
| `DefaultPitch` | 26.03 degrees (0.4543 rad) | A5 |
| `TargetHeight` | 100 | `g_camera_target_height` |
| `TauTarget` | 0.134 s | A3, B tau |
| `TauYaw` | 0.06 s (new: removes the instant yaw; 4 frames to settle) | design |
| `TauZoom` | 0.15 s | design |
| `Sensitivity` | 0.004 rad per mouse count (setting) | A4 (6.4 rad per screen width) |
| `ZoomedFactor` | 0.5 | A4 (Z key) |
| `FovY` | 42.3 degrees (0.738 rad) at the 3D viewport | A10 |
| `CombatPullMax` | 512 units | A5 |
| `PitchMin/Max` | 20 / 38 degrees (only when `PitchAdjustable`) | design |
| `MaxIndoorPitch` | 55 degrees | design |
| `Near / Far` | 64 / 16384 units (far covers the 28-cell terrain draw radius; unconfirmed) | design |

`Pitch` and `Distance` stay the constants above unless the user changed them or a constraint shortened the eye. The
constraints change the *used* eye, not the stored goals, so the camera returns to the normal offset after the obstacle.

## B3. Controls, WASD and the movement spec

Mouse X turns the camera only while the right button is held (decided 2026-10-22; the cursor and left button are for interaction), `Yaw` as above. Mouse Y: unused (or pitch within the clamp if enabled).
WASD is relative to the camera's *facing on the ground*, using the **smoothed** `state.Yaw` (so the character's
walk direction rotates with what the player sees, no sudden turn while the camera swings; docs/mechanics/movement.md B3 reads
`cameraYaw`):

```
facing   = -(sin yaw, cos yaw)         // from the eye toward the hero, on the ground: yaw 0 => (0,-1), north
right    =  (cos yaw, -sin yaw)        // screen right: yaw 0 => (1,0), east
toward   =  (sin yaw, cos yaw)         // toward the viewer (screen down)

wish_world = right * (D - A) + toward * (S - W)         // W/A/S/D as 0/1
           = ( (D-A) cos(yaw) + (S-W) sin(yaw),  -(D-A) sin(yaw) + (S-W) cos(yaw) )
```

This is what movement.md B3 `rotate(wish, cameraYaw)` must evaluate to, with `wish = (right - left, back - forward)`:
`rotate((x, y), yaw) = (x cos yaw + y sin yaw, -x sin yaw + y cos yaw)`. (If movement.md writes the rotation with
the other handedness, change it there: the test vectors in B7 are the contract.)

The camera never reads input directly: the game layer passes `CameraInput { float YawDelta; float PitchSteps; bool ZoomHeld; }`
(from mouse/wheel/keys, accumulated since the last tick). Gamepad: right stick X is a yaw rate in rad/s.
Q/E rotation keys (optional, rad/s): `+-2.0 rad/s`, not per frame like the original numpad.

**Original camera keys** (`FollowCamera.ApplyKeys`, from `CameraInput.Behind / Front / TurnLeft / TurnRight /
ZoomHeld`, called by `PlaySession.Tick` before `FollowCamera.Tick`): numpad 2 sets the yaw goal to heading +
3.1412598, numpad 8 to the heading (both the shortest way round, then smoothed by `TauYaw`), numpad 4 / 6 turn the
goal by +/-0.16 rad per 30 ms (`KeyTurnPerTick` / `KeyTurnTickSeconds`: the original's per-frame step at its frame
unit, so the rate is the same at any frame rate), Z holds the original zoom; in the original's else-if order, so Z
only zooms while no numpad key is held. Locked with the mouse turn while a vignette runs. (The Q/E rotation keys
above were never bound; Q and E are NF-016 / NF-015.)

**Arrival yaw** (`PlaySession.Teleport(x, y, heading)`, `FollowCamera.EntryYaw`): every placement of the hero (level
start point, exit arrival, m_ teleport, `PlaceC P`, console `tp` to a point) snaps the camera to heading + pi (NF-029, straight
behind; original: heading +/- 0.62825 with the side from a C `rand()` draw, A7). The draw (`PlaySession.CameraRandom`, seed 1) is made in both modes. Loading a save does not restore the
saved camera block yet (the rebuild puts the yaw at the saved heading, the hero's front).

**Mouse wheel zoom (decided 2026-10-22; NF-020):** each wheel notch moves `FollowCamera.ZoomStep` between 0 (the normal
follow distance) and 4 (the original's Z-key zoom: half distance and height, same pitch); the zoom factor is
`1 - 0.5 * step / 4`, smoothed by TauZoom. Holding Z still gives the full zoom.

## B4. Interfaces (game side, no MonoGame; docs/csharp-style.md)

```csharp
namespace Soulbringer.Camera
{
    public struct CameraInput { public float YawDelta; public float PitchSteps; public bool ZoomHeld; }

    // What the camera needs to know about the world. The Game project implements it with Terrain/Collision.
    public interface ICameraWorld
    {
        float GroundHeight(float x, float y);          // terrain incl. feature step heights (terrain.md)
        int   RegionAt(float x, float y);              // .rom region byte, 5 = shared
        float MapWidthUnits { get; }
        float MapHeightUnits { get; }
        bool  SegmentHitsOccluder(Vec3 from, Vec3 to, List<OccluderHit> hits);   // B6
    }

    public sealed class FollowCamera
    {
        public CameraState State;                      // the smoothed truth; read by the renderer
        public float Yaw { get { return State.Yaw; } } // used by movement (B3)

        public void SnapTo(Vec3 target, float yaw);    // CamCut / level entry: sets state = goals, no smoothing
        public void Tick(float dt, CameraInput input, Vec3 heroPosition, ICameraWorld world);
    }

    public struct CameraNode { public Vec3 Eye; public Vec3 Target; public string Name; }   // one cam.dat line

    public sealed class CameraDirector      // later: cutscenes; owns a FollowCamera and can override it
    {
        public void LoadNodes(string camDatText);       // A8 format, 64 nodes max
        public void Cut(string name);                   // hard cut to a node / object / area rect
        public void Pan(string name, float seconds, Easing easing);   // default 1.0 s, EaseInOut
        public void PanConstantSpeed(string name, float unitsPerSecond);   // was SetCamMoveConstant (10 units/tick = 333)
        public void FollowObject(int objectId, float yawOffset);       // was CamCut/CamPan name deg
        public void LockYaw(float yaw);                  // was CamNLock
        public void ReleaseToPlayer(float seconds);      // CamPan back to the hero
        public CameraState Current { get; }
    }

    // Platform-neutral output for the renderer (no matrices, no MonoGame):
    public struct CameraView
    {
        public Vec3 Eye; public Vec3 Target;             // world frame (x east, y south, z up)
        public float Roll;                                // radians about the view axis
        public float FovY;                                // radians, vertical
        public float Near, Far;
        public float CenterX, CenterY;                    // projection centre in normalised viewport units; default (0.5, 0.5)
    }
}
```

The **platform layer** builds the matrices from `CameraView` (the only place with MonoGame):

* world to renderer: `(x, y, z) -> (x, z, y)` (terrain.md); this mirrors the handedness, so use a left-handed
  `LookAt(eye, target, up = +Y)` (or flip the winding);
* `view = LookAt(eye', target', Y up)` rotated by `Roll` about the view axis;
* `projection = PerspectiveFieldOfView(FovY, viewportAspect, Near, Far)`; the 3D viewport is the window area left by the HUD
  (the original: x 6..526, y 6..404 of 640x480, centre x at 266.7/640); default: the whole window until the HUD spec decides.

`CameraState` -> `CameraView` is a pure function in the Game project, so tests can compare projected points without a GPU
(test vector 16: a point one cell east of the look-at lands 57.8 px right at 640x480).

## B5. Terrain and region constraints

Both act on the eye only, from the smoothed target (so the camera does not jump when the hero crosses a boundary: the
eye eases back through the smoothing that already exists, and the result is additionally smoothed with `TauTarget`):

1. **Terrain** (`RaiseOverTerrain`): sample the segment target to eye every 64 units horizontally; for each sample with
   `ground(x, y) + ClearHeight (60) > ray.z`, compute the slope `(ground + ClearHeight - Target.z) / horizontal_from_target`;
   if the maximum exceeds the current slope, set the elevation to `atan(maxSlope)`, **keeping the distance**, capped at
   `MaxCliffPitch = 60 degrees`. (The original compares absolute heights; A6 b, A11.)
2. **Interior** (`PullIntoRegion`): march the segment target to eye in 64-unit steps; at the first cell of another region
   (not 5), stop and shorten the eye to the last good point minus a margin of 64 units. If the remaining distance falls below
   `MinIndoorDistance = 0.45 * BaseDistance` (~1025), stop shortening and instead raise (pitch up to `MaxIndoorPitch`,
   55 degrees). The result: rooms get a closer, steeper but readable camera, the original's top-down tilt is limited.
3. **Map edge**: do not clamp B; clamp the eye to `[0, size - 257]`, and if clamping moved it, shorten the distance
   (project the eye back along the segment to the target) instead of changing the angle.
4. Eye stays `>= ground + 50` at its own position.

Regions and the draw rule (`.rom`) stay the renderer's job (terrain.md). The camera only reads `RegionAt`.

## B6. Occlusion fix: fading things between the camera and the hero (NF-036, implemented)

The original never fades occluders (A6): a tree, wall or house corner between the eye and the hero hides him. Indoors it
only pulls the eye in to the region border (A6 c) and draws the current region's cells (the roof and outer cells vanish
by the region rule); walls and arches inside the room are never cut away or faded. The rebuild
(`Soulbringer.Camera.OccluderFade`, `PlaySession.Occluders`):

* Occluders are tagged per vertex (`TerrainVertex.Occluder`): a static model placement `i + 1`, a feature cell `-(cell + 1)`;
  ground quads, door parts, items and characters are 0 (never faded). Bounds per id come from the drawn region's meshes
  (`SetGeometry`, called by the renderer when it rebuilds them); feature cells under 128 high are dropped.
* Every second tick (30 Hz) the segment from the eye to `hero + (0, 0, 200 * 0.6)` is tested against each box grown by
  `Radius = 96`. Purpose (2026-10-28): nothing in the middle of the eye -> hero line or close to the camera
  obscures the view, but what is right next to the hero stays opaque. So every box the segment crosses fades,
  including overhead ones (an arch or bridge span entirely above the hero's head; the earlier "lowest point below
  `hero.z + 200`" rule kept the emoors road bridge near the level start opaque), except:
  - what he stands on: he is inside its footprint, its bottom is at or below `feet + 32` and its top below his head
    (`feet + 200`): a floor, a bridge deck with its parapets;
  - what is next to him: horizontal distance from the hero to the box below `NearHero = 192` and the box reaching
    below his head (the house wall he leans on), unless the line enters the box farther than `NearReach = 384` from
    him (a tree canopy reaching over him, a deep span: what blocks is out towards the camera). Trees are tall
    things like arches: on the line they fade. Overhead spans are not exempted by this.
  - anything lower than the hero: the box top at or below `feet + 200` (a table, a crate, a low wall) cannot hide
    him and never fades (2026-10-28).
* Models in pieces (2026-11-03): `ObjectMeshBuilder.Pieces` splits a model into its disconnected pieces (faces
  sharing a vertex index or position) and tags each with its own id (`OccluderFade.PieceId`: piece 0 keeps the
  placement id, piece k adds `k * 2^20`). The hit test above still runs on the whole model (its pieces merged), so
  every rule keeps its meaning; a hit model fades all its pieces except the low ones: top at or below `feet + 200`,
  or at most 200 tall and resting at the model's base (bottom within 64 of the model's). The slab inside efens'
  ring of trilithons (`hinges`, one model of 16 pieces) stays while the stones and lintels fade. Mouse picking asks
  `IsPlacementFaded` (any piece faded).
* Feature-cell houses (`WholeCellBlock`): the original drops the ground under a block, so a faded wall showed the empty,
  unlit inside (a solid black rectangle, the "black wall" report). The builder puts that ground quad in
  `TerrainMesh.Underlay`, tagged with the block's id (`KeepGroundUnderBlocks`); `TerrainRenderer.DrawFaded` draws an
  underlay opaque, before the faded walls, only while its block's alpha is below 1. The unfaded image and
  `TerrainMesh.Triangles` stay exactly the original's (no wedges where a block top sits below its ground corners, no
  z-fighting with coplanar tops).
* Hits ease to `OccluderAlpha = 0.25` (`TauOut = 0.12 s`), others back to 1 (`TauIn = 0.25 s`).
* Outdoors and indoors alike (decided 2026-10-28: rooms such as Elsbeth's manor have walls and arches in the way).
  What the region rule hides is not in the meshes, so it is never faded; a region change keeps the alpha of occluders
  still drawn (no flash at the border).
* Terrain hills are not faded; they are handled by `RaiseOverTerrain` (B5).
* Rendering attribute only: the camera state does not read it. `TerrainRenderer` (Platform) leaves faded triangles out of
  its opaque passes and `DrawFaded` draws them after the characters and water: a depth-only prepass (alpha tested), then
  texture x light x 2 as a blended plus an added pass at depth LessEqual, so only the nearest faded surface shows. The
  faded triangles are grouped per occluder and the alpha is the effect alpha per group, so the vertex split is rebuilt
  only when the faded set changes (or every frame anyway while the distance fade / point lights are on).
* The mouse goes through: `Interactor.Pick` skips a usable object whose placement is faded and, for a faded feature cell,
  aims at its plain ground (`IsFaded`: targeted, or alpha below 0.9).
* Not during vignette shots: while a script camera (`CamCut`/`CamPan`, `ScriptCamera.Active`) holds the view nothing
  fades and what was faded is opaque again at once. Those shots were authored for the original, which never fades.
  Playtest 2026-12-10: in `ErivFerryVig` the line from `pos100` to the hero at pP_POINT crosses the boat's box (prow 695
  high) far out towards the camera, so the whole ferry went to 0.25 under the hero until `campan chat` settled
  (`OccluderFadeTests.ScriptedShotNeverFades`). The follow camera (`camcut p 90` hands back to it) fades
  as before.
* Allis's ship never fades (2026-12-13): the model `boat`, placed only in eriv (56) and constep (6), gets no occluder
  id (`OccluderFade.NeverFades`). The arrival at the Shadowguard steps (`constep.s` `ArriveAtStage2`) has no script camera, so
  the rule above did not cover it and the ship stood at 0.25 under the hero the whole time.
* Off switch: `OccluderFade.Enabled = false` (the original look). No Options row (decided).
* Coarse: bounds are boxes, so an L-shaped model can fade when the line passes its empty corner.

## B7. Test vectors for the rebuild

1. Default follow: ground 300 at (5000, 5000), yaw 0, steady state: Eye = (5000, 7048, 1400), Target = (5000, 5000, 400).
   Pitch 26.03 degrees, distance 2279.1. (Same as A12 #1 and #2.)
2. Yaw ramp: yaw goal changes from 0 to pi/2 instantly, `TauYaw = 0.06`: after 0.06 s, yaw = (1 - 1/e) * pi/2 = 0.993 rad; the distance
   |Eye - Target| stays 2279.1 on every tick (the original's chord dips to 1760 in the middle of a 90 degree sweep).
3. Hero stands still, mouse moves 100 counts to the right, `Sensitivity 0.004`: `goal.Yaw = -0.4` (yaw decreases).
4. WASD (B3): yaw = pi/2 (eye east, looking west): W gives world (-1, 0); D gives world (0, -1) (north); A gives (0, 1).
   yaw = 0: W gives (0, -1), D gives (1, 0). yaw = pi: W gives (0, 1), D gives (-1, 0). W+D at yaw 0 gives (0.707, -0.707) after normalising.
5. Frame independence: smoothing a target jump of 1000 units at 30 fps, 60 fps and 144 fps (fixed 60 Hz tick, render interpolated)
   gives equal positions at t = 0.134 s: 632.1 (1 - 1/e).
6. Edge: target at (100, 100), yaw 0 (eye south), map 128x128: the eye y = 100 + 2048 = 2148 is inside the map: unchanged.
   Target at (100, 32000), yaw 0: eye y would be 34048 > 32511: shorten along the segment so Eye.y = 32511 and the pitch stays 26 degrees (the original clamps only the eye: horizontal offset 511, pitch 62.9 degrees).
7. Interior: target in a room whose wall is 600 units from the target along the eye direction: eye is placed 536 units back along the segment (600 - 64);
   536 < 1025, so the pitch is raised to 55 degrees at distance 1025 (not 536 at 26 degrees).
8. `CameraDirector.LoadNodes("17631,4857,591,19864,4473,340,jetty\n")`; `Cut("jetty")`: Eye = (17631, 4857, 591), Target = (19864, 4473, 340);
   the followed hero is ignored until `ReleaseToPlayer`.
9. Constant speed pan: from node A to node B, eye distance 2000: `PanConstantSpeed(name, 333)` takes 6.0 s; both the eye and the look-at arrive together.
10. Projection: `CameraView` for vector 1 at 640x480 (3D viewport 520x398): point (5256, 5000, 400) projects 57.8 px right of the viewport centre;
    point (5000, 4744, 400) (one cell north, same height) projects 23.0 px above it (foreshortened by sin 26.03 degrees, and farther away: depth 2509).

## B8. Order of work

1. `CameraState`, `FollowCamera.Tick` without constraints, `CameraView`, the platform matrix builder, tested with vectors 1 to 5 and 10 (prototype: eriv).
2. WASD against `state.Yaw` (agree with movement.md, vector 4).
3. Terrain ray and region/edge constraints (B5), vectors 6 and 7.
4. Occluder fade (B6): done (NF-036).
5. `CameraDirector` and `cam.dat` (B4) with the cutscene/dialogue spec; `shake`/roll later.

## Open questions

1. Projection centre y: levelmaps measured 270 px in the 640x480 shot, while `gfx_update_screen_projection_and_logo` stores
   210 in 0x2a9870c. Resolve by a shot of a known ground point (the study's `shot N`); the rebuild centres the viewport until then.
2. (Resolved: the manual names numpad 8 "in front" and numpad 2 "behind", so yaw = heading is the hero's front.)
3. Terrain-ray absolute-height slope (A6 b) is read from the original's code; whether it visibly misbehaves in game is not tested.
4. Near/far planes and the exact terrain draw radius are renderer values not read here.
5. Whether `g_camera_target_height = 100` is the same for all characters (it is reset to 100 each frame; the code never writes another value).

**NF-029 (rebuild):** the entry camera sits straight behind the hero (yaw = heading + pi, no side offset; the rand() draw is still consumed), so WASD (NF-014) is not reversed on arrival and W keeps walking into the new area. `FollowCamera.OriginalEntryCamera = true` restores the original placement in front.
