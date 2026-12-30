# Diamond brigand floor and navigation investigation (2026-10-25)

## Spawn data and height

`data/script/diamond.s` places DI_BRIG_01..19 and DI_BRIG_00 (the last uses
pDI_BRIG_20_START), then later DI_BRIGB_1..10. Their profiles are in `chars.s` /
`cinfo.dat`; their positions are rectangle centres from `levels/diamond/spos.dat`.
The three additional early patrol points are pDI_BRIG_06B / 07B / 15B; the second
population also has A/B patrol endpoints. There are 37 relevant points in total.
The [point inventory](diamond-spawns.csv) records all coordinates, heights
and radius-50 static collision probes. None is on a blocking feature or a wall top.
All heights are 592 except pDI_BRIG_02_START=628, pDI_BRIG_03_START=569,
pDI_BRIGB_8=595 and pDI_BRIGB_10B=615. Raw shipped and imported terrain agree.

Original source chain (paths relative to `c/src/`):

- `game/005f625c_misc_rect_apply_at_named_center.c`: PlaceC uses x+w/2, y+h/2
  (integer division), angle; **there is no authored spawn Z**.
- `game/005c9640_obj_place_or_spawn_by_name.c`: existing person reposition, limbo
  restore, or profile-based creation.
- `game/00582a70_obj_create_render_object_at_free_pos.c`,
  `game/0054bc80_obj_place_at_map_pos.c`, and
  `game/006139e0_obj_move_render_object_to_free_pos.c`: radius-50 placement query;
  when blocked, advance ten units along facing until free, then random cell centres
  if the search leaves the map. The rebuild's direct placement omits this fallback;
  it does not explain these 37 initially clear diamond points. This change does
  not invent new saved positions or apply a nearest-floor heuristic.
- `game/00692460_map_get_height_at.c`: clamp X/Y, test the feature shape at the
  point, return cell height + `.spt` first vertex height if inside, otherwise the
  appropriate ground triangle. No roof mesh test, highest-collision query, Z-based
  floor selection or multi-floor search occurs here.
- `ai/10033f40_ai_body_compute_joint_positions_on_ground.c`: body height comes
  from the ground-height callback at actor X/Y; foot adjustments are clamped.

The latest supplied save is rockpass (entry 89), with no diamond persons in its
current or limbo tables. `s_ai.sav` positions decoded by `OriginalSave.CurrentActorPositions`
are X/Y/heading (two AI body snapshots); they do not supply an independent actor
floor Z. Per-level limbo positions are record +0x254/+0x258 and heading +0x25c.
An offline scan of all available sample saves found no diamond
current-level sample. Thus the specific reported wall-top actors could not be
identified from a saved snapshot.

## Movement discrepancies corrected

`ai/100197c0_ai_obj_step_position.c`, `1001a0b0_ai_obj_apply_velocity_step_update_grid.c`
and `10019640_ai_entity_finish_move_step.c` update planar positions and accept or
reject collision; they do not impose a 64-unit height limit. `hcoll` can explicitly
open raised features; shape 9 is open by default. Both fresh and restored rebuild
NPCs now use the original's lack of a height cap. Downward movement was already
unlimited. Blocking walls still use terrain/placed-object collision.

`ai/10020a40_ai_task_plan_path_to_goal_cell.c` and
`1001f670_ai_nav_plan_path_to_goal.c` plan obstacle routes. The rebuild's humanoid
combat approach and walk-home previously steered directly toward the target,
unlike its script walks and spiders. They now use the existing `PathPlanner`,
cache waypoints and refresh for a moving target. The rebuild's existing circle/A*
planner remains an approximation of the original box/visibility-graph planner;
the one-second refresh and 128-unit target threshold are rebuild scheduling values.

No original data correction is justified by this evidence. Height selection and
asset/save readers are unchanged. The exact reported wall-top appearance remains
unreproduced; the confirmed navigation discrepancies above are covered separately.

## Other levels

Scanned all 58 imported levels against their shipped level scripts, resolving 1,186
PlaceC occurrences to points in the corresponding level tables. [Raised-point inventory](raised-person-points.csv)
lists the 16 occurrences more than 64 units above base ground across nine levels.
These include eriv's ferry, Mortan's upper platform, and ravint1's raised floors;
being elevated does not by itself establish a bad spawn. This is a static point
survey, not a claim about every script execution or saved actor. No points were
lowered and no roof or collision data was edited.

## Verification

`DiamondBrigandTests` pins all 37 original floor heights through raw and imported
terrain and live spawning; drives pursuit from each point toward a reachable hero;
checks a humanoid detour around a wall; and checks an hcoll-open 600-unit feature
in both directions. Existing NPC wall tests now provide actual collision walls
rather than relying on the removed NPC height restriction. The optional generic
mover step-cap tests remain explicit.

No comparison with a running original was made.
