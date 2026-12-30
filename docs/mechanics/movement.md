# Player movement, collision and terrain height

Task R20. Part A describes the original from inspecting its program.
Part B is the rebuild design. Units follow docs/formats/terrain.md: world units, **256 per cell**, `x` east
(column), `y` south (row), `z` up.

---

# Part A: the original

## A1. Purpose and player-visible behaviour

The hero is driven by the mouse. Pressing the left button on the ground makes the hero walk there. Holding
the button keeps updating the target, so the hero follows the cursor. Double-clicking, holding Shift, Caps
Lock, or the "always run" option makes him run. A small marker particle spawns at the clicked ground point.
Clicks on a raised feature far above or below the hero are ignored.

There is **no velocity model for the hero**. All movement is **root motion**: the hero plays walk, run and
turn animation clips, and the clip's root track moves him. Speed, acceleration and turning all come from
animation data and from how fast clips are played. The ai.dll physics step then accepts or rejects each move
with a box collision test.

## A2. State

| Field | Units | Where (original) |
|---|---|---|
| Hero map position `map_x, map_y` | world units, ushort | ActualCharacter +0x14/+0x16, read by `map_check_point_height_reachable_from_player (0x545018)` |
| ai body position `pos[0], pos[1]` | 1/64 world unit (fixed point, `>>6` = world) | ai object +0x28 -> [0], [1] |
| ai heading | ushort, **2048 per turn** (mask 0x7ff) | ai position block +8 |
| Clip heading `h` | float radians, with `cos/sin` cached | ai body +0x16c, +0x170 (cos), +0x174 (sin) |
| Clip playhead | float frames | ai body +0x58; clip start offset +0x5c; last whole frame +0x168 |
| Pending root motion this tick | float world units | ai body +0xd4 (x), +0xd8 (y) |
| Per-substep velocity | 1/64 units per substep | ai object +0x5c (dx), +0x60 (dy), +0x64 (dheading) |
| Heading clamp window | heading units, base and width | ai object +0x78 (base), +0x7a (width); active when flags +0x58 bit 0x10 |
| Speed scale | float, 1.0 / 0.85 / 1.15 | ai body +0x138, set by `ai_nav_update_speed_scale (0x10034b90)` |
| Move goal | the ai "kind 41" go-to-point task, target (x,y) clamped to the map | actor +0x130, built by `ai_obj_ctor_clamped_pos (0x10020890)` |
| Run flag | 0 walk, 1 run | game global 0x213f3b4 |
| Click mode | 0 path to far point, 2 direct near point, 3 idle | game global 0x213f3c0 |

## A3. Input: click to walk

// was: misc_update_mouse_move_command (0x556e60), called from ui_update_cursor_mode (0x554f10)

Every frame while the button is held (game global 0x213cb44 = "already pressed"):

```
clickMode = 3 (nothing)
if first frame of this press:
    run = (now - lastPressTime) < 1000 ms        // double-click = run
    lastPressTime = now
if LShift or RShift held (remappable DIK 0x2a, 0x36): run = 1
if option "always run" (0x6b80fc) != 0:          run = 1   // options screen setting, saved in soul.opt, default 0
if Caps Lock toggled on:                          run = 1
if cursor is in "walk" mode and the cursor ray hits the ground at P:
    d2 = |P - hero|^2
    if first frame:  clickMode = (d2 < 150^2) ? 2 : 0 ;  nearLatch = (clickMode == 2)
    else if d2 >= 200^2 or !nearLatch: clickMode = 0, nearLatch = 0
    target = P
```

Then `ui_handle_world_mouse_click (0x58a820)`, from the main loop, issues the order if the button is down:

| clickMode | function | ai.dll call, walk / run |
|---|---|---|
| 0 (far) | `gfx_player_move_to_map_position (0x547718)` | renderer +0x108 `ai_actor_set_goal_point_if_unblocked (0x100087e0)` / +0x10c `..._gated_..._unless_bbox_blocked (0x10008940)` |
| 2 (near, under 150) | `player_move_to_point (0x546fa8)` | +0x100 `ai_actor_install_clamped_pos_child_130 (0x100085e0)` / +0x104 `..._gated_child_130 (0x100086d0)` |

Both first pass `map_check_point_height_reachable_from_player (0x545018)`:

```
reject if x < 256 or x > (W-2)*256 or y < 256 or y > (H-2)*256
dz = |height(hero) - height(target)|
accept if dz < 500 or the target cell has no raised feature
```

The order is clamped to `[0, (W-1)*256 - 1]` per axis. The "if unblocked" variants first place the hero's
box at the goal. If it overlaps something, they fall back to the plain install. All variants replace the
actor's task at +0x130 with a kind-41 go-to-point task (+0x70 = 150.0, probably the arrival radius; not
confirmed). The run variants wrap that task in a "gated release" object, which is what selects run clips.
The task plans a path on its first step (`ai_obj_refresh_on_state_flag (0x10020d30)` ->
`ai_task_plan_path_to_goal_cell (0x10020a40)` -> `ai_nav_plan_path_to_goal (0x1001f670)`). On later steps it
revalidates the path (`ai_task_step_revalidate_path (0x10020470)`). The planner probes the start box and
falls back to a free point within radius 20. It drops two-point paths shorter than sqrt(8). Pathfinding
itself (the `pathfind.tyy` grid and vertex graph) belongs to R26.

## A4. Tick structure

// was: ai_world_tick_substepped_movement_update (0x10002da0), renderer vtable +0x10

The game calls the ai world tick **once per rendered frame with the real frame time `dt` in seconds**. There
is no fixed simulation rate. Animation time runs at **120 frames per second** (constant 120.0 at
ai:0x1007c4a0).

```
n = 1; while (dt/n) * 240 > maxFramesPerSubtick: n++         // maxFramesPerSubtick = ctx+0x24 (runtime value, not found)
subDt = dt / n
repeat n times:
    (from the 2nd pass on) world vtable +0x194
    per object: relink finished tasks, end-of-tick, reset, ...
    per object: misc_vec3_div_by_pow_and_update -> ai_entity_apply_root_motion   // root motion -> velocity
    k = 1; while subDt / k > 0.1: k++                                             // physics steps of at most 0.1 s
    repeat k times:
        per object: ai_obj_set_rates_and_register_moving   (velocity / k; mark moving if non-zero)
        ai_update_entity_movement(map, subDt / k)
    per object: ai_obj_update_cached_pose, ai_obj_update_frame_sweep_hit
clear per-tick hit fields, free the moving list
```

`ai_update_entity_movement (0x1001a4b0)` runs one physics step over the moving list. The order is:
rescale and queue, release, clear slots, reset idle, vtable +0x48 (pre-move), **`ai_obj_step_position`**
(add velocity, set heading), advance and notify, **`ai_steer_toward_angle`** (clamp heading),
**`ai_entity_check_collision_or_update_grid`** (test against the controlling object), acquire target,
**`ai_obj_apply_velocity_step_update_grid`** (grid move and collision), scan cells, clear, and
**`ai_entity_finish_move_step`** (commit or revert).

## A5. Speed, acceleration, turning (root motion)

// was: ai_obj_advance_anim_and_root_motion (0x10053f00), ai_entity_apply_root_motion (0x100543c0),
// ai_obj_select_next_motion (0x10055440)

Per tick the clip playhead advances by:

```
f = dt * 120
if body mode (+0x50) == 4:          step = 2 * f
else if flags +0x30 bit 0x10:      step = f * 0.7
else:
    c = world.vtbl+0x140(clipId)                 // a small count per clip; 0..9 ramps (meaning inferred)
    if c < 10: rate = (c*0.1*0.75 + 0.25) * speedScale
    else:      rate = speedScale
    rate = min(rate, 2.0)
    step = f * rate
playhead += step
frame = max(0, floor(playhead) - clipStart), capped at lastFrame (sets "clip ended")
```

Root displacement for the frame change, in world units, uses the clip's root track channels 0 (forward or
side) and 2:

```
dx = track(frame,0) - track(prevFrame,0)
dz = track(frame,2) - track(prevFrame,2)
pending.x += dx*cos(h) - dz*sin(h)
pending.y += dz*cos(h) + dx*sin(h)
```

So:

- **Walk and run speed** = the root-track distance per frame of the hero's walk or run clip x 120 x rate.
  These are **data, not code constants**. Measured in docs/mechanics/animation.md A4 (R31) at rate 1.0:
  **walk 273.0 units/s** (NORM `walkr.mpb` + `<flip>walkr`, 0.475 s per step) and **run 552.6 units/s**
  (RUN `<flip>walkl` + `walkl`, 0.408 s per step). The rate `c` above is the actor's Speed stat (GameObj
  `attr[6]`, default 9 = rate 0.925, i.e. 252.5 / 511.1 units/s), not a repeat counter.
- **The AI clock runs at 1.5x real time.** `sys_update_frame_timing (0x589de0)` hands ai.dll
  `dt = 1.5 * frameSeconds * gameSpeed` each frame (renderer vtable +0x10 = `ai_world_tick_substepped_movement_update
  (ai 0x10002da0)`, which stores the sub-tick dt in `ai 0x10085a8c`): `frameSeconds = 1 / fps` with fps from
  GetTickCount (`1 / (diff * 0.001)`, fps floored at 10, frame time clamped to 0.002..2 s), the factor 1.5 is the
  .rdata double 0x368f088, `gameSpeed` (float 0x6b8604) is 1.0 and only changed by debug hotkeys. `g_game_time`
  (0x709bf0) advances by the same 1.5x. So every clip (and the root motion) plays 1.5x faster than its 120 fps
  capture time: **effective walk 273.0 x 1.5 = 409.5 units/s, run 552.6 x 1.5 = 828.9 units/s** at rate 1.0
  (Speed >= 10), or 378.8 / 766.6 at the default Speed 9 (rate 0.925). The rebuild applies this as
  `PlaySession.GameTimeScale = 1.5` to the hero's mover, animation and NPC clips; the camera and water stay on
  real time (`g_frame_dt`, 30 ms units, is not scaled).
- No other scale exists between clip and world: capture units are world units, actor scale is 1.0 for every
  shipped character (no proportions.dat has the 5th line), and the 0.6 of the `.rft` tables only applies to foot
  travel (animation.md A2, A4). The hero's Speed stat at game start is still open (R22).
- **Acceleration**: there is no ramp in code. `c` is the Speed stat (animation.md A3), so the `c < 10` rule
  is a constant slowdown (25 % at Speed 0 to 92.5 % at Speed 9). The feel of acceleration comes from the
  start clips (NORM `startl/startr`: 65.6 units in 0.558 s) and the transition correction (animation.md A6).
- **Deceleration**: there is no braking model. On arrival the task ends and the next motion selected is a
  stop or idle clip.
- **Speed scale**: `ai_nav_update_speed_scale` sets 0.85, 1.0 or 1.15 from a radius-1000 query along the
  remaining path (crowding).
- **Turning**: heading changes in two ways.
  1. At a clip boundary, `ai_obj_select_next_motion` adds the finished clip's root rotation to `h`.
  2. `ai_action_step_turn_pick_closest_heading_sequence (0x1001d980)` picks, among the turn clips, the one
     whose end heading is closest to the wanted heading.
  There is no degrees-per-second turn rate. The effective rate is the turn clip's angle divided by its
  length. Per physics step there is also `heading += (256/u/u) * dheading` (+0x64, u = +0x94), followed by
  the clamp below.
- **Heading clamp** (`ai_steer_toward_angle 0x1001ba00`): with flag 0x10, if `(heading-base)&0x7ff > width`,
  the heading snaps to `base` or to `base+width`, whichever side is nearer.

## A6. Terrain height

// was: map_get_height_at (0x692460)

The hero stands on the ground at `z = height(x, y)`, with no step physics. Height is a pure function:

```
x = clamp(x, 0, (W-2)*256);  y = clamp(y, 0, (H-2)*256)
cx = x div 256; cy = y div 256; fx = x - cx*256; fy = y - cy*256
cell = cells[cy*W + cx]
if cell.featureMask != 0:
    F = features[cell.featureIndex]; E_y = F.extentY; E_x = F.extentX
    inside = shape 0,9: true
             1: fy < E_y            2: fx > 256-E_x
             3: fy > 256-E_y        4: fx < E_x
             5: (1) or (4)          6: (1) or (2)
             7: (3) or (2)          8: (3) or (4)
    if inside: return cell.height + F.heightOffset        // flat top, a hard step
h00 = cell.h, h10 = right.h, h01 = below.h, h11 = belowRight.h
if cell.flags & 2:     // diagonal TR-BL
    r = fx+fy > 256 ? (h01-h11)*(256-fx) + (h10-h11)*(256-fy) + h11*256
                    : (h01-h00)*fy + (h10-h00)*fx + h00*256
else:                  // diagonal TL-BR
    r = fx > fy     ? (h00-h10)*(256-fx) + (h11-h10)*fy + h10*256
                    : (h00-h01)*(256-fy) + (h11-h01)*fx + h01*256
return r / 256 truncated toward zero
```

`F.heightOffset` is the feature's first vertex height (`.spt` +0x10, relative to the cell). Several callers
inline the same code (for example 0x546fa8, 0x545018). Cells have no slope limit. The only height rule for
the player is the click filter: **500 units** of height difference onto a raised feature. Walkability
otherwise comes from the terrain cells (A7a) and from `.col` shapes.

## A7. Collision

// was: ai_entity_check_collision_or_update_grid (0x1001a6a0), ai_entity_apply_pending_motion (0x10019950),
// ai_obj_apply_velocity_step_update_grid (0x1001a0b0), ai_entity_finish_move_step (0x10019640),
// ai_test_box_collision (0x1001b1b0), ai_obj_test_collision_with_current (0x10018960)

- Each body has an axis-aligned bounding rectangle (vtable +0x34 minX, +0x38 maxX, +0x3c minY, +0x40 maxY,
  in 1/64 units). Bodies are registered in a spatial grid of cells (`>>6` of the bounds).
- Pair filter: skip same nonzero group (+0x2c), self, flags 0x800 on the mover, 0xb00 on the other, 0x300
  on the mover, and the 0x41/0x80 cross combinations (non-colliding classes).
- Broad phase: rectangle overlap. Narrow phase: vtable +0x50 (shape test, `.col` shapes for static objects).
- **On a hit, the step is rejected.** The body gets flags +0x50/+0x54. `finish_move_step` does not commit
  the position. There is **no sliding**: the hero stops dead. The go-to task then revalidates or replans
  its path (`ai_nav_remaining_path_is_blocked_for_agent 0x1001edc0`).
- Velocity per physics step is capped to half a global length (0x100a5c3c) via `misc_dist2d`, which limits
  tunnelling.

## A7b. Character against character

Characters are bodies in the same ai.dll collision grid as everything else (A7), so the hero and NPCs collide with
each other like with walls: a step into another body is rejected (no slide) and the go-to task replans. This holds
for player input and scripted moves alike. Rebuild (`PlaySession.SeparateActors`, run each tick after the hero and
NPC movers): circles of `Radius` (32) each; a mover whose step ends inside the other's circle and closed the gap keeps
its old position (speed 0, `PlayerMover.Blocked`); actors that already overlap (placed on one spot) are pushed apart
along the line between them. A scripted walk blocked by the other character within 2*Radius + 24 of its target
counts as arrived (the original's replan ends next to the body). Fixes the hero and Allis merging on the ferry.
Tests: `ActorSeparationTests`.

## A7a. Terrain-cell collision (walkability per cell)

// was: level_finish_load_and_init (0x58f810); ai.dll renderer vtable +0x1c ai_map_create_and_set_current (0x10003f60),
// +0x24 ai_grid_cell_store_three_layers (0x10003cc0), +0x28 ai_grid_create_all_obstacles (0x10031750) ->
// ai_grid_cell_create_obstacles (0x10031690) -> ai_grid_cell_create_primary_obstacle (0x100313d0) /
// ai_grid_cell_create_secondary_obstacle (0x10031530), +0x2c ai_grid_cell_clear_occupant_flag_2000 (0x10003f20)

At level load the game sends every cell of a **(W-1) x (H-1)** grid (the last map row/column is not part of it) a
collision shape 0..9 (the `.spt` shapes, terrain.md) and two extents, picked in this order:

```
if invis.dat[cell].enabled:   shape = min(invis.shape, 9); extentY = max(invis.a, 2); extentX = max(invis.b, 2)
elif cell.featureMask != 0:   if hcoll.dat[cell] == 0: shape = min(feature.shape, 9); extents = max(feature.extentY/X, 2)
                              else: shape = 9                       // hcoll on a feature cell opens it (jetties)
elif hcoll.dat[cell] != 0:    shape = 0                             // hcoll on a plain cell blocks it (water, off-map)
else:                         shape = 9
```

(When a cell sets no extents the original reuses the previous cell's; they only matter for shapes 1..8, which always set
them.) ai.dll maps the shape through the table at 0x1007c0e0 (`9,1,2,3,4,8,5,6,7,0`) to an obstacle type and creates one
or two **axis-aligned blocking rectangles** in the cell (inclusive bounds, cell origin X = cx*256, Y = cy*256, an extent
of 1 counts as 2):

| shape | rectangles |
|---|---|
| 0 | whole cell |
| 1 N / 2 E / 3 S / 4 W | a strip `extentY` (N, S) or `extentX` (E, W) deep along that edge |
| 5 NW | W strip + N strip right of it |
| 6 NE | N strip + E strip below it |
| 7 SE | E strip + S strip left of it |
| 8 SW | S strip + W strip above it |
| 9 | none (open) |

The rectangles are permanent ai objects with flags `0x60c1` = INERT | SPECIAL (0x41) | NOSPECIALCOLLIDE (0x80) |
OBSTRUCTSVISIBILITY (0x2000) | PERMANENT (0x4000) (names from the ai console's flag dump, 0x1000e970). The pair filter
(A7) skips them only for movers that are SPECIAL or NOSPECIALCOLLIDE themselves; the hero is neither, so they block
him. A second pass clears OBSTRUCTSVISIBILITY on invis cells, hcoll-blocked cells and feature cells whose height
(vertex 0) is below **350** (0x15e): they block walking but not sight.

Consequences:

- **Heights play no part in walkability.** A feature strip blocks however low it is; a whole-cell top (shape 9) is
  open however high it is (stairs, decks). There is **no slope limit** (A6).
- **Water**: there is no depth rule and `SetLiquid`/the water surface (water.md) has no collision. Deep water is simply
  hcoll-flagged cells (eriv: 11,197 blocked cells, the river and everything off the playable area); jetties and the
  boat deck are feature cells that hcoll re-opens (eriv: 15).
- **invis.dat** is the designers' invisible walls (eriv: 12 cells, e.g. the N strips on row 95, x 35..38, south of the
  Madrigal north arch).
- **Map edges**: nothing walks outside [0, (W-1)*256) on either axis; orders are clamped to it (A3).
- **Region borders** (`.rom`) only affect drawing, not collision.
- **Doors/gates** are separate ai objects with CLOSEDDOOR/OPENDOOR/LOCKEDDOOR flags; OPENDOOR (0x800) is skipped by
  the pair filter (docs/mechanics/interaction.md).
- Everything is 2D: no z range on any ai shape.

Rebuild: `Soulbringer.Physics.TerrainCollision` (shape and rectangles per cell) and `CollisionWorld.AddTerrainCells`
(PlaySession.EnterLevel). Console `--showcoll` draws the shapes around the hero (red terrain, yellow/cyan `.col`,
magenta doors, green hero). Tests: `CollisionTests` (eriv jetty/river, city wall and north arch, hut wall).

## A8. Animation states

The motion system is a clip queue (`ai_obj_select_next_motion`). Clip names come from `actions.dat` (R-format
task). For movement, the relevant states are idle, start-walk, walk loop, run loop (selected by the gated or
run task), the turn clips (by angle), and stop. Foot-plant events are reported at transitions through world
vtable +0x148/+0x14c. The exact clip names for the hero are an open item for the characters spec.

## A9. Original quirks (jank) and causes

| Behaviour | Cause | Keep? |
|---|---|---|
| Stops dead against walls, then sometimes takes a detour | rejected step with no slide (A7); the path is only replanned | no |
| Frame-rate dependent feel; jitter at low fps | variable `dt`, sub-stepping by 240/maxFrames and 0.1 s; root motion quantised to whole frames | no, fixed tick |
| Wide arcs and overshoot when turning | heading changes only at clip ends or through whole turn clips (A5) | no |
| Holding the button near the hero gives a different mode from far clicks (150/200 hysteresis) | click modes 0/2 | not applicable (WASD) |
| Clicks onto ledges more than 500 units up or down are ignored silently | `map_check_point_height_reachable_from_player` | no (WASD has no target) |
| Hard snap onto feature tops (stairs or box tops pop the hero by the full offset) | flat feature height, no step-up interpolation | partly: keep the height, smooth the visual |
| Everything (walk too) plays slower for a hero with Speed below 10 | the `c<10` rule is a clip-rate formula from the Speed stat (animation.md A3), not an acceleration ramp | keep as the clip rate (animation.md A11); walk/run speeds come from B3 |
| Double-click run is timing based (1000 ms) | run flag recomputed every press | replaced by Shift/toggle |

## A10. Original bindings that touch movement (and WASD conflicts)

The key table is `byte remap[256]` at 0x202f52c, indexed by DirectInput scan code (DIK). It starts as the
identity and is overridden by a hex pairs file (`input_load_keyboard_remapping_data 0x5e3030`).

| Key (DIK) | Original use | Where |
|---|---|---|
| Left mouse | walk to point; hold to follow | 0x556e60, 0x58a820 |
| Left mouse double-click | run | 0x556e60 |
| LShift / RShift (0x2a/0x36) | run while held | 0x556e60 |
| Caps Lock | run while toggled | 0x556e60 |
| Options "always run" (0x6b80fc) | run | 0x448260 |
| Mouse move (orbit) | camera | `gfx_camera_orbit_by_mouse (0x4530a4)`; R21 |
| **Q W E R T** (0x10-0x14) | HUD action slots 0-4 (`ui_activate_menu_entry`, combat menu) | `hud_process_button_and_hotkey_input (0x4204f0)` |
| 1-0, -, = (0x02-0x0d) | spell slots 5-14 | 0x4204f0 |
| [ ] (0x1a/0x1b) | previous/next list item | 0x4204f0 |
| Enter | use selected slot on target | 0x4204f0 |
| **A** (0x1e) | debug hotkey only | `input_poll_debug_hotkeys (0x58caa0)` |
| **S** (0x1f) | screenshot (in inventory and shop screens) | 0x42bad0, 0x437900 |
| **D** (0x20) | unused | none |
| W also | debug hotkey (dev build) | 0x58caa0 |
| Space | screen advance/confirm | 0x42bad0 and others |
| I, C, M, J, F5, F6, Esc | screens | 0x4204f0 |
| F1 | console / named message | `input_poll_global_hotkeys (0x58d900)` |
| F2 / F3 | display brightness -/+ 10 % per frame (gamma ramp, not volume) | 0x58d900, D3d7Lib 0x10007650; [hud.md](hud.md) "Keys" |
| . (period) | run the vignette out unrendered ("skip entire cut scene") | 0x58d900; [scripting.md](scripting.md) "Skip" |
| , (comma) | dev-only skip (every wait ends), behind the `keys` console toggle 0x35767e0 | 0x58d900 |
| Numpad 2 / 8 / 4 / 6, Z | camera behind / in front / turn / zoom | `gfx_camera_update_frame (0x4518b0)`; [camera.md](camera.md) A4 |

---

# Part B: rebuild design

Ground-click movement has since been restored alongside WASD: see [ground-click.md](ground-click.md)
for input precedence, repeat/run rules, marker timing, tests and remaining fidelity limits.

## B1. Controls (WASD: NF-014)

| Action | Default binding | Note |
|---|---|---|
| Move forward/left/back/right | W / A / S / D | relative to the camera yaw |
| Run modifier | Left Shift (hold) | as in the original |
| Run toggle | Caps Lock | as in the original; plus the "always run" option |
| Always run | `MoveParams.AlwaysRun` (host `--always-run` / `SB_ALWAYS_RUN=1`), default **off**: Shift/Caps Lock then walk | the original's options entry 0x6b80fc (`ui_options_poll_input_and_dispatch` 0x448260 cycles it, saved in `soul.opt`, .data default 0). Many players kept it on, so they mostly saw the run speed; there it makes every click a run (A3), there is no way to walk except turning it off. Ours inverts Shift instead (decided 2026-10-22) |
| Speed multiplier | `MoveParams.SpeedMultiplier` (host `--speed X` / `SB_SPEED`), default 1.0 = original | scales walk and run speed and with them the clip rate; a comfort setting, not in the original (NF-005) |
| Camera turn | right mouse drag; numpad 4 / 6, numpad 2 (behind) / 8 (in front), Z zoom while held (original keys) | [camera.md](camera.md) A4 / B3; the wheel zoom is NF-020 |
| Action slots 0-4 (original Q W E R T) | **1 .. 5**; **F** runs the selected slot | NF-017, [hud-actions.md](hud-actions.md) "Bindings" |
| Combo slots (original 1 .. 0) | **Ctrl+1 .. Ctrl+0** | NF-017 |
| Previous / next item (original - / =) | **[ / ]** | NF-017 |
| List tabs (Insert .. PageDown), arrow target keys, Enter | as the original | |
| Interact / draw weapon | **E** (NF-015) / **Q** (NF-016) | |
| Screenshot (original S in the inventory and shop screens) | not bound | |
| Left mouse on ground | walk / run to the point, as the original | [ground-click.md](ground-click.md) |

Bindings are fixed in the platform layer (`TerrainViewer`, `UiOverlay`); there is no key map file yet, and the
original remap file is not read.

## B2. What is kept, changed and dropped

| Item | Decision | Reason |
|---|---|---|
| Root-motion speeds (walk, run) | **kept as numbers**: measured once per clip as units/s and used as `WalkSpeed`/`RunSpeed` | same feel; a velocity model is robust to the direction changes WASD makes |
| Acceleration | the original has no ramp (A5): start-up comes from the start clip (NORM `startl`, 65.6 units in 0.558 s) and the transition correction. Design: speed rises linearly to the target over `AccelTime`, tuned to the start clip. The `c<10` rule is the clip rate from the Speed stat (animation.md A3) and stays a playback rate, not acceleration | original feel without clip-boundary lag |
| Deceleration | changed: linear brake over `StopTime` (default 0.15 s) | the original stop clip time; no dead stop |
| Turning | changed: turn toward the input direction at `TurnRate` (rad/s, from the turn clip angle and length) | no clip-boundary overshoot |
| Animation | the clip follows the motion state (idle, walk, run, turn-in-place when the angle is over 90°); clip playback rate = speed / clipSpeed | feet do not slide |
| Terrain height | **kept exactly** (`map_get_height_at` algorithm) | data parity |
| Step-up | no hero or NPC height cap, as in the original; both use `StepUp = int.MaxValue` | authored stairs have rises above 64; terrain/object collision decides walkability |
| Step-down | no limit (snap to ground); visual z smoothed over 0.1 s | |
| 500-unit click filter | dropped | there is no click target |
| Click-to-walk, 150/200 modes, double-click run | dropped for the hero | WASD; AI pathing is R26 |
| Box collision with no slide | replaced: circle (capsule in 2D plus z) against shapes, with sliding | fixes stuck and stop-dead |
| Variable dt, substeps | replaced: fixed 60 Hz tick | determinism, replays |
| Crowd speed scale 0.85/1.15 | dropped for the hero | AI only (R26) |

## B3. Movement rules (per fixed tick, dt = 1/60 s)

```
// was: misc_update_mouse_move_command (0x556e60) -- replaced
wish = (input.right - input.left, input.back - input.forward)       // in camera space
if |wish| > 0: wish = normalize(rotate(wish, cameraYaw))            // to world x,y
// rotate((x, y), yaw) = (x cos yaw + y sin yaw, -x sin yaw + y cos yaw)   -- camera.md B3 yaw convention
// (yaw 0 = eye south: W -> (0,-1) north, D -> (1,0) east; camera facing +x is yaw -pi/2, used by vector 10)
run = input.runHeld xor runToggle
target = |wish| > 0 ? (run ? RunSpeed : WalkSpeed) : 0

if target > 0:
    turn heading toward atan2(wish) by at most TurnRate*dt
    if angle error > 90 deg: speed = 0 (turn in place first)
    else: speed = min(target, speed + target*dt/AccelTime) * cos(error)
else:
    speed = max(0, speed - maxSpeed*dt/StopTime)

move = dirOf(heading) * speed * dt
pos = Collision.MoveAndSlide(pos, Radius, move, Height)    // B4
z = Terrain.HeightAt(pos)                                   // A6 algorithm
state = speed == 0 ? Idle : (run ? Run : Walk)
```

| Constant | Value | Source |
|---|---|---|
| `TickRate` | 60 Hz | design |
| `WalkSpeed`, `RunSpeed` | measured from the hero's walk and run clips (units/s) | open: motion reader |
| `AccelTime` | time from rest to the target speed (default 0.3 s; tune against the start clip) | design (A5: start clip) |
| `StopTime` | 0.15 s | design |
| `TurnRate` | from the turn clip (default 2*pi rad/s) | A5 |
| `Radius` | the hero's ai box half-size (default 32 units) | ai body bounds |
| `StepUp` | no hero or NPC cap | A6/A7a: planar collision decides walkability |
| `CellSize` | 256 units | terrain.md |
| `HeadingUnits` | 2048 per turn (only when converting saves or AI data) | A2 |

## B4. Collision: move and slide

- Static shapes: the terrain cells' rectangles exactly as the original (A7a), and the `.col` shapes of placed objects
  (docs/formats/col-shapes.md) as 2D polygons and circles. No z ranges (the original has none). Map edges are walls.
  Actors have no additional height restriction: an open shape-9 top remains walkable regardless of height,
  matching the original. The former 64-unit NPC cap was removed after the diamond investigation
  (2026-10-25); see `docs/research/diamond-brigands.md`.
- Actors: circles.
- Algorithm (at most 3 iterations): sweep the circle along `move`; at the first contact, move to the contact
  minus a skin of 0.5, project the remaining motion onto the contact tangent, and repeat. If still overlapping
  afterwards (spawn or teleport), push out along the minimum separation.
- Broad phase: uniform grid with 256-unit buckets.
- Integer or fixed math is optional. A `float` position is fine if all updates run in the fixed tick in a
  fixed order (determinism within one build).

## B5. Interfaces (Game project, no MonoGame; docs/csharp-style.md)

```
namespace Soulbringer.Input
  enum GameAction { MoveForward, MoveBack, MoveLeft, MoveRight, Run, RunToggle, Slot0..Slot4, ... }
  class InputMap        { void Load(IFileSystem fs, string path); bool IsDown(GameAction a, IInput input); }
  struct MoveInput      { float Forward; float Right; bool Run; }   // sampled once per tick

namespace Soulbringer.Map
  static class Terrain  { int HeightAt(MapData map, int x, int y); }   // was: map_get_height_at (0x692460)

namespace Soulbringer.Physics
  struct Circle  { Vec2 Center; float Radius; }
  class CollisionWorld  {
      void AddStatic(ColShape shape, Vec3 position, float yaw);
      void AddFeatureWalls(MapData map, int stepUp);
      void SetActor(int id, Circle c);
      Vec2 MoveAndSlide(int selfId, Vec2 from, float radius, Vec2 move);
  }

namespace Soulbringer.Actors
  enum MoveState { Idle, Walk, Run, TurnInPlace }
  class MoveParams      { float WalkSpeed, RunSpeed, AccelTime, StopTime, TurnRate, Radius; int StepUp; }
  class PlayerMover     {
      Vec3 Position; float Heading; float Speed; MoveState State;
      void Tick(MoveInput input, float cameraYaw, CollisionWorld world, MapData map);   // B3
  }
```

`Game.Update` runs `PlayerMover.Tick` at a fixed 60 Hz with an accumulator. Rendering interpolates between
ticks. `MoveState` drives the character animator (characters spec).

## B6. Test vectors

Vectors 1-6 are computed from the formulas in A6 and A3 (the C). Vectors 7-9 come from the B3 design rules.

| # | Input | Expected |
|---|---|---|
| 1 | Height. Cell flags 0; h00=0, h10=256, h01=0, h11=256; point fx=128, fy=64 | fx>fy: r = (0-256)*128 + 0*64 + 256*256 = 32768, giving **128** |
| 2 | Height. Flags 2; h00=0, h10=0, h01=512, h11=512; fx=0, fy=128 | fx+fy ≤ 256: r = 512*128 = 65536, giving **256** |
| 3 | Height rounding. r = -300 | truncation toward zero: **-1** (-1.17 truncated) |
| 4 | Feature. Shape 1, extentY=64, offset 300, cell height 100; fy=10, then fy=100 | **400**; then the ground interpolation (not 400) |
| 5 | Click filter. Hero ground 0, target cell with a feature at height 600 | rejected (600 ≥ 500); with no feature: accepted |
| 6 | Click mode. Hero (1000,1000); first press at (1100,1000), then hold at (1250,1000) | d²=10000 < 22500: **mode 2**; then 62500 ≥ 40000: **mode 0** |
| 7 | Physics substeps. subDt = 0.25 s | k = **3** (0.125 > 0.1, then 0.0833) |
| 8 | Root motion. dt = 1/60, rate 1.0, playhead 0 | step = 2 frames; track x 0 -> 10 with h=0 gives (+10, 0); with h=90° gives (0, +10) |
| 9 | Clip rate (Speed stat). c=0, speedScale 1.0 / c=4 / c=12, speedScale 2.5 | 0.25 / 0.55 / **2.0** (capped) |
| 10 | Mover (B3). WalkSpeed=150, AccelTime=0.3, start at rest at (1000,1000) facing +x, W held with the camera facing +x, open ground, 60 ticks | speed reaches 150 after 18 ticks; x = 1000 + 150*(1 - 0.15) ≈ **1127.5** (y unchanged; small rounding differences between implementations allowed) |
| 11 | Slide. Wall along x = 1100 (normal -x), radius 32, at (1000,1000), move (+200, +100) | stops at x = 1100-32-0.5 = 1067.5; the remaining motion is projected onto the tangent, so y = **1100** |

## References

ai.dll: 0x10002da0, 0x10002720, 0x1001a4b0, 0x100197c0, 0x10019950, 0x10019640, 0x1001a6a0, 0x1001a0b0,
0x1001b1b0, 0x10018960, 0x1001ba00, 0x10053f00, 0x100543c0, 0x10055440, 0x1001d980, 0x10034b90, 0x10020890,
0x100085e0, 0x100086d0, 0x100087e0, 0x10008940, 0x1001f670. Constants: 120.0 (0x1007c4a0), 0.1
(0x1007c498), 0.7 (0x1007d690), 0.1/0.75/0.25 (0x1007edf8/f4/f0), 2.0 (0x1007dd18), 256.0 (0x1007d568).
game: 0x556e60, 0x58a820, 0x546fa8, 0x547718, 0x545018, 0x692460, 0x4204f0, 0x58d900, 0x58caa0, 0x5e3030.
Constants: 22500.0 (0x368c8bc), 40000.0 (0x368c8c0), 500.0 (0x368b388).

## Open questions

1. Measure the hero's walk and run root speeds (units/s) and the turn clip angles and lengths from the motion
   data. This needs the motion and actions reader.
2. The meaning of world vtable +0x140 (the `c` in the ramp) and the runtime value of `ctx+0x24` (maximum
   frames per substep). A probe in the original would settle both.
3. The hero's ai box size (bounds +0x34..+0x40), which gives `Radius`.

## Jake cellar stairs regression (2026-10-25)

The cellar is in `jake`: `JF_CELLAR_OUT` at (256,3840), size 512x256, connects to
`JF_CELLAR_IN` at (30464,256). The entrance stair runs north along x=512, from y≈3584
onto the house landing near y=2304. It is terrain, not an object mesh: hcoll opens the
feature cells (shape 9). Sample heights include 116 at y=3584, 235 at y=3583, 337 on
row 12, 440 on row 11, 526 on row 10 and 629 on row 9. Feature tops use vertex 0,
exactly as `map_get_height_at` (0x692460); interpolating feature corners would change
original behavior. Several transitions exceed the former 64-unit cap.

Original ai movement (0x1001a0b0, 0x10019640) rejects 2D collision, not height changes.
Restore that rule for the session hero across keys, click/script walks and root motion.
NPC policy remains scoped to the earlier Mortan work. No OB patch, asset, region,
door, collision cell or save byte needs correction.

`CellarStairTests` loads the supplied save through `OriginalSave.Load`, `ReadControls`,
`LoadWorld` and `EnterLevel`. That save actually restores at (2657.91,3865.17), z=635
in the house, so the test explicitly positions the restored hero on the stair approach.
Four seconds walking north from (512,3500) with the old cap stops at y=3328.87,z=235;
without the cap it reaches y≈1899,z=618. Tests walk down and back up, repeat in a fresh
session, retain wall blocking, and traverse shipped ramps in eriv, market, southsq and
rockpass both ways. This is headless game-logic verification, not a rendered playtest.

Rendered traversal and a side-by-side original runtime comparison remain unverified.

### Corpse contact

Death removes the AI entry (`obj_on_death_drop_items_and_play_anim`, game 0x455f4c,
and `combat_apply_hp_delta_to_obj`, 0x45e1ac, call `ai_entry_remove_by_id`).
The world/render object remains. Dead fighters therefore do not participate in
actor separation: walking actors pass over them without pushing them. Keep the
fighter/world object for loot and Death's Recollection targeting.
