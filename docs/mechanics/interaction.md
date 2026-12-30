# Interaction: doors, characters, level exits, cursor

Spec first from inspecting the original, then what the rebuild does. Code: `Soulbringer.Interaction` (Door, DoorSet,
TelePoints, Picking, Interactor, CursorMode), `PlaySession` (EnterLevel, exits, walk-to, messages),
`Platform.MonoGame/CursorRenderer.cs`, `TerrainViewer` (hover, click, E, wheel, level switch). Tests: `InteractionTests`.

## A. The original

### A1. Doors  // was: door_update_animations (0x48c4c0), door_activate_by_name (0x48b784), door_start_transition_by_name (0x48b424), door_trigger_state_by_name (0x48b0e4), door_toggle_by_name (0x48ace4), script_door_cmd_issue_if_flagged (0x48b928)

- Record and parts: docs/formats/level-objects.md `doors.dat`. Progress 1.0 = pose A = the placement as saved in
  `<map>.dat` (how the shipped doors stand: closed); progress 0.0 = pose B (open).
- States (byte +1), from the update loop and the transitions:

  | state | meaning | progress | update |
  |---|---|---|---|
  | 0 | open | 0 | - |
  | 1 | closed | 1 | - |
  | 2 | locked | 1 | - |
  | 4 | closing | rising | `p += g_frame_dt * speed`; > 1 -> state 1, p = 1 |
  | 8 | opening | falling | `p -= g_frame_dt * speed`; < 0 (or NaN) -> state 0, p = 0 |
  | 0x10 | locking | rising | > 1 -> state 2 |

  The script queries agree: `dooropen` = state 0 or 8, `doorclosed` = the rest. `g_frame_dt` counts 30 ms ticks of
  the 1.5x game clock, so speed 0.03 opens a door in 34 ticks (~0.68 s real time).
- Pose: `position = B + (A - B) * p` (truncated to int), `angle = angleB + wrap(angleA - angleB) * p` with the
  difference wrapped into (-pi, pi]. The part models rotate about their own origin (the hinge).
- **Using a door** (`door_activate_by_name`, command `p_<name>`): state 2 posts UI message 0xe0 (the locked text; not
  extracted yet) unless flags bit 0 or the door is `dwell` (crt_stricmp with 0x367dec8: the Well of Souls shows
  nothing); state 0 returns unless flags bit 0; state 0 -> `door_trigger_state_by_name`
  (refused when the renderer reports a part blocked) -> 4; state 1 -> `door_start_transition_by_name` -> 8. Past the
  state-0 return it queues `od_<name>` (prefix 0x367dec4, `misc_strtab_add_unique`) for the scripts, locked doors
  included: wsoul `JumpIntoTheWell` (MSG-od_dWELL, the ending: the script opens the locked well) and manorint
  `ConfrontCrux` (MSG-od_dMEETING) read it. Only the hero reaches it (click/walk-to, `p_`/`u_` commands, the
  player's rect triggers). So the player can open a closed door but **cannot close an open
  one** (unless flags bit 0). `door_toggle_by_name` is really "lock": 0/4/8 -> 0x10, 1 -> 2.
- `u_<name>`: `door_unlock_by_name_consume_key` (state 1, consumes the key item) then activate.
- A click on a door part: the part's message is `c_o_<name>;`; in cursor mode 6 `script_door_cmd_issue_if_flagged`
  rewrites it to `p_<name>` and asks the AI renderer (vtable +0x170) to **walk the player to the object, stop at
  103.0 units, then run the command**. No other range check exists in the click path.

### A2. Hover, click, cursor  // was: ui_update_hover_cursor_and_tooltip (0x555140), ui_update_cursor_mode (0x554f10), ui_handle_world_mouse_click (0x58a820), ui_draw_cursor_and_tooltip (0x631720), game_run_frame (0x5edbd4)

- Hover is tested while drawing: each object triangle against the cursor in screen space (`gfx_is_mouse_in_triangle`
  0x509094; records whose name starts with ';' are skipped), characters by their projected quad
  (`ui_hover_test_character` 0x508c68, `gfx_point_in_screen_quad` 0x508f64; not the dead, except for Death's
  Recollection, and the player only while a spell or action waits for its target, flag 0x2a98750: a click on the own
  figure then casts it on oneself), items by their screen rect + 2 px. The nearest
  by depth wins: hover id 0x21f9bd8, kind 0x21f9bdc (1 object/door, 4 character, 8 item). Nothing in the HUD margin.
- Cursor mode 0x35767f8, from 1 (normal): HUD -> 4; character -> 2 (sword: target/attack), or 5 (talk) if it has a
  dialogue node (list 0x35565c4, +0x18 non-null); item -> 3; object whose command starts with 'c' (third char not
  'b') -> 6 (usable). A hover label (widget 0x213aefc) shows the name next to the cursor.
- Rebuild: a living combat person under the cursor gives mode 2 (sword) when its alignment is bad, 5 (talk) when
  good (`Interactor.CursorFor`); the red rings only while an action waits for its target.
- Click: kind 1 runs the object's `c?` commands (`p_`, `u_`, `o_`, `t_`, `m_` ...); character: mode 2 targets /
  attacks, mode 5 queues the name for the conversation scripts; item: `pickupall` (`pickupone` with Shift).
- **Cursor graphics**: a software cursor in the 640x480 space, one 32x32 quad. Frames are "tile presets"
  (`map_init_tile_presets` 0x682410): texture pages 82, 83, 84 (`data/TPAGE82..84.BIN`, 256x256 8-bit, palette
  `RPG.PAL`, index 0 transparent; imported as `assets/textures/tpage82..84.png`) cut into 8x8 cells; frame f is on page
  82 + f/64, cell f%64. Per mode (start frame, animated, hotspot added to x and y):

  | mode | start | anim | hot | look |
  |---|---|---|---|---|
  | 0 hidden/dead | 0x00 | no | -16 | pentacle |
  | 7 ? | 0x10 | no | -1 | skull medallion |
  | 1 normal, 4 HUD, 8 | 0x20 | no | -2 | small pick |
  | 10 spell target | 0x30 | yes | -16 | red rings |
  | 3 item | 0x40 | yes | -30 | grabbing hand |
  | 5 talk | 0x50 | yes | -30 | skull |
  | 2 attack | 0x60 | yes | -1 | sword |
  | 9 ? | 0x70 | no | -1 | dagger |
  | 6 use | 0x80 | no | -1 | pointing hand |

  The frame counter (0x213cb30) advances by the game ticks of the frame (0x355912c), wraps within start..start+15;
  a non-animated mode stops on its first frame unless a mouse button is held. `data/MOUSE.BIN` is not used for it.

### A3. Level exits and teleports  // was: map_load_tele_spos_hexstone (0x4a2700), misc_rect_records_run_triggers_for_objs_inside (0x6804d0), misc_avg_coord_pair_by_angle (0x54805c), misc_rect_pick_point_by_angle (0x549c8c), game_local_teleport_place_player (0x5487c8), file_level_list_enter_by_code (0x54c694), misc_strtab_process_pending_commands (0x5468d0)

- tele/spos/hexstone records are rectangles x..x+w, y..y+h (inclusive) with an angle. Every frame the player's integer
  map position is tested against each; for `t_`/`m_` records only one **half** counts, picked by the angle in
  quarter bands (constants 0.785, 2.356, 3.927, 5.497): [pi/4, 3pi/4] -> x1 = mid (west half), [3pi/4, 5pi/4] ->
  y0 = mid (south half), [5pi/4, 7pi/4] -> x0 = mid (east half), else y1 = mid (north half).
- `t_XX_POINT` (player alive, not in a cutscene): look up maps.dat by the code `XX` (level directory, map), set the
  current message to `XX_POINT` and load the level with a loading screen; the player arrives at that record.
  `m_POINT`: teleport within the level.
- Placement at a record: the pick point a quarter into the rectangle on the *opposite* side ([pi/4,3pi/4] ->
  (x + 3w/4, y + h/2), [3pi/4,5pi/4] -> (x + w/2, y + h/4), [5pi/4,7pi/4] -> (x + w/4, y + h/2), else
  (x + w/2, y + 3h/4)), facing the record's angle; if blocked, step 10 units along the heading until free (then random
  cells). The arrival point is outside the record's own trigger half, so arriving does not bounce back.
- eriv `ER_NORTH_ARCH` (8704,20736 256x768, 1.5706) `t_FS_EAST_ARCH` <-> faith `FS_EAST_ARCH` (20480,22016,
  4.7119) `t_ER_NORTH_ARCH`; both arches have closed double gates (`deriv_faith` in eriv) to open first.

## B. The rebuild

- **Doors**: `DoorSet.Bind` resolves parts by pose A, searching from the last placement down like the original; door parts leave the static object mesh and static collision and
  are drawn in their current pose; collision uses the fixed footprint described below (`CollisionWorld.Extra`). States, speed and pose maths
  as A1. Using an open door closes it only with flags bit 0 (which skips the occupancy check). Locked: "It's locked." (placeholder for
  message 0xe0). Door states persist across level changes in the game-wide table `WorldState.Doors` (docs/mechanics/save-state.md).
- **Click** (left button): `Interactor.Pick` casts the view ray against the posed door triangles and an upright
  cylinder per character (r 48, h 200, standing in for the projected quad); nearest wins. In reach it is used now, else
  the hero walks toward it (any movement key cancels, 8 s timeout) and uses it on arrival - the original's walk-to.
- **E** (NF-015): the nearest door part (footprint box) or character within reach of the hero, things behind the
  hero counting double. Reach = 103 (the original's approach distance) + hero radius (32), from the hero's centre to
  the footprint.
- **Characters**: cursor mode 5 (talk) and a placeholder line "Allis: ..." until the script engine runs dialogue.
- **Cursor**: `CursorRenderer` draws the original frames (table above) as a software cursor scaled uniformly with the
  640x480 virtual space (display decision), hotspot scaled too, hover label beside it; the OS cursor is hidden when the
  pages are imported. Hidden during the right-drag orbit and while the console is open. Animation: one frame per 30 ms
  game tick.
- **Static vs door meshes**: every host path builds the level's object mesh through `PlaySession.BuildStaticObjects`,
  which leaves the door parts out (the original flags the door's xforms, +0x38 bit 1, and poses them in place). Bug
  fixed 2026-10-22: the host's first object mesh was built without the door parts left out, so in the starting level
  each door also stayed drawn closed where it was placed (noticed on `deriv_faith`; any door opened in eriv before
  the first level switch or region rebuild did it). Test `EveryDoorPartBindsOnceAndIsNotDrawnStatically`: all 58
  levels, 310 parts, each bound to one placement and drawn exactly once.
- **Level exits**: `PlaySession.CheckExits` after every tick (A3 rules; off with noclip). `t_` sets `PendingLevel` /
  `PendingPoint`; the host loads the level (`LevelLoader`, `LevelObjects`), `EnterLevel` rebuilds ground, collision,
  doors and places the hero at the arrival point; the viewer rebuilds terrain/objects/water/snow renderers, and the
  host's `LevelEntered` switches the world sounds and entry music (eriv Rpg11.wav, faith RPG18.WAV until scripts run).
  `m_` teleports in place and rebuilds the meshes for the new region. No loading screen yet.
- **Arrival** (rebuild decision): the hero faces the record's angle (into the level) and the camera **snaps straight
  behind** (`PlaySession.YawBehind`: yaw = heading + pi), no smoothing across the cut. The original
  (`gfx_camera_place_near_player_random_side` 0x450f04, called by `game_local_teleport_place_player`) settles the camera
  at the hero's yaw +/- 0.628 rad on a random side and then holds it (A7 hold mode in camera.md) until the hero moves
  256 units. Before the fix the rebuild put the eye on the side the hero faces, so held W (camera-relative) walked the
  hero straight back out through the exit. **Held keys carry across** the switch, read in the new camera frame:
  since the eye is behind, W keeps walking into the new level (no release needed). Exits are disarmed after an arrival
  (level exit or `m_`) until the hero has stood outside every trigger once, so an arrival pushed into a trigger cannot
  bounce back; a plain teleport (console) leaves them armed. Level start points (new game, `gotomap`) keep the eye on
  the side the hero faces (they stand in doorways).
- **Console audio**: `music`/`sound` look the host's current `LevelAudio` up on every command (it is replaced on each
  level switch); before, they kept driving the first level's.
- **Console**: `teleport <POINT>` of another level (by its `XX_` code, e.g. `teleport FS_EAST_ARCH`) loads that level;
  `gotomap <dir|code>` loads a level at its start point.
- **Wheel zoom**: camera.md B3.

- **Items and usable objects** (2026-10-22): map items (kind 8, grabbing hand, name label) and placed objects with
  `c_r_` / `c_x_` / `c_i_` / `c_f_` commands (pointing hand, no label) are picked, walked to and used like doors;
  spec and details in docs/mechanics/world-items.md. Messages ("It's locked." etc.) now go through the original's
  message line (world-items.md A6).

- **Walk-to route** (2026-10-22): a click's walk-to plans a route around the collision shapes once
  (`PathPlanner`, like scripted walks) and follows its waypoints, then the straight approach; before, a hex stone's
  ring of standing stones stopped the hero. `c_i_` objects queue their name for the scripts and the queued AddControl
  controllers play out (hex stones: docs/mechanics/map.md B3).

Open: the 0xe0 message text; the attack/target cursor once combat exists; NPCs other than Allis.

### Door collision and Seven Kings’ Barrow regression (2026-10-24)

`build/dossier/barrowin.json` identifies `dgargos`, the grate at (25063,17280). Its
`doors.dat` record has flags 0, pose A height 534 and pose B height 86. `barrowin.s`
SETUP opens it with `IDoorOpen`; GargosTrap and GargosDeath subsequently control it.
The player cannot close this open grate: `door_activate_by_name` (game:0x48b784)
returns for state 0 unless flag bit 0 is set. It only activates settled states 0/1;
clicks do not reverse moving doors. Locked state 2 posts the locked message and the
script click message; keys unlock through game:0x4894b4 before activation. No extra
script-only flag is needed: scripts, state and the open-door flag gate supply this rule.

Collision is the original fixed placement footprint, separate from the visual pose.
`xform_place_collision_object` (game:0x67d5c0) creates door shapes with flags 0x4cf.
Opening (game:0x48b424) calls renderer +0x68, resolved to ai:0x10003b50/0x10003b70,
adding 0x400 to each shape's flags; binding an already open door does the same
(game:0x487714). Closing (game:0x48b0e4) calls +0x64 (ai:0x10003ae0), which checks
occupancy with 0x400 removed (ai:0x10003b10), then removes it (ai:0x10003b40).
Thus opening/open doors have no blocking footprint; closing/closed/locking/locked
doors do. Flag bit 0 skips these callbacks and retains the footprint. Rendering
continues to interpolate the linked transforms (game:0x48c4c0). Rebuilding collision
from the visible pose incorrectly made the lowered grate an impassable 2D wall.
Keyboard movement, click rejection and route planning now include the same live
footprints; click movement also sweeps so thin shapes cannot be skipped.
