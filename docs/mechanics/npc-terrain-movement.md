# NPC terrain movement and the Mortan pillar regression

Mortan is `BISHOP`, profile `Rundead_Mortan`, in `stemple` (the generated
`build/dossier/stemple.json`, `stemple.s:155 BishopMortanAttacks`). The dossier is generated data,
not a new checked-in asset.

## Rules traced in the original

- ai.dll `ai_world_tick_substepped_movement_update` **0x10002da0** converts animation root motion
  into body velocity and advances every moving entity through `ai_update_entity_movement`
  **0x1001a4b0**. The root-motion producer is `ai_entity_apply_root_motion` **0x100543c0**;
  attack/cast motion is not permission to skip the body's collision checks.
- `ai_obj_step_position` **0x100197c0** proposes the horizontal position. The grid/object checks
  (`ai_entity_check_collision_or_update_grid` **0x1001a6a0**, `ai_obj_apply_velocity_step_update_grid`
  **0x1001a0b0**) and `ai_entity_finish_move_step` **0x10019640** accept or revert it. Static object
  shapes are installed by the host's `xform_place_collision_object` **0x67d5c0**. These are 2D
  collisions; being vertically above a shape does not permit walking through it. See movement.md A7
  for filtering flags and hcoll/invis/feature cells.
- Host `map_cell_get_feature_shape_extents` **0x530460** returns the feature shape and its strip
  extents (default shape 9). It supplies geometry, not a maximum step height.
- Host `map_get_height_at_float_cb` **0x52f110** truncates x/y and returns `map_get_height_at`
  **0x692460**, including the feature's flat top. It does not select an object mesh's highest vertex,
  compare against the previous actor height, or apply a slope limit.
- `ai_body_compute_joint_positions_on_ground` **0x10033f40** samples that ground for the base and
  fits joints against ground samples with `max_ground_delta`. That clamp is for posing joints;
  it is not a movement step limit. The traced body-position/ground path contains no distinct NPC
  maximum step up/down, slope angle, or integrated vertical falling velocity. As documented for the
  hero in movement.md A6, the rebuild's NPC **64-unit step-up cap is a design rule**, not an original
  constant. Downward ground changes still snap; this fix does not invent falling physics.
  The separate host `map_entity_update_physics` **0x53fc58** has gravity for scattered map entities;
  it is not the ai.dll fighter movement/ground-pose path.

These findings are static source evidence. No original executable, Wine game, or Steam game was run.
Untraced special tasks/flags might have additional rules; this is not a claim that all ai.dll navigation
heuristics have been recovered.

## Rebuild fix

`PlayerMover.MoveBy` is the common displacement path for locomotion, attack/cast/capture root motion,
retreat/spell spacing, knockback/unfinished attack slides, capture fast-forward and actor overlap push-out.
Pursuit, strafe, wander and MoveC already feed `PlayerMover.Tick`; it now delegates to `MoveBy` too.
The common path sweeps static terrain/object/door collision and checks `StepUp` for NPCs. The session
hero now has no height cap (see movement.md Jake cellar regression), matching original stair traversal.
It samples long displacements in at most one-unit pieces so an NPC attack or knockback cannot cross a
raised feature and land beyond it merely because the endpoint is low. Axis alternatives also pass
object collision checks. Z is refreshed only at the resulting accepted position.

NPC scripted walks no longer set full `NoClip`. `IgnoreActors` preserves the existing authored-scene
rule of passing through people, while walls and raised features block NPCs. Both flags are cleared
when the scripted walk loses ownership. Hero scripted noclip and explicit teleports/cutscene skipping
remain authored placement operations. A blocked mover reports `Blocked`, allowing an authored doorway
walk to finish within its existing arrival tolerance rather than wait for its stuck timeout.
A walk that slides along an obstacle never reports `Blocked` (MoveAndSlide keeps creeping), so a walk
within the same near distance (2 radii + `ArriveDistance`) whose distance has not shrunk by 2 units for
0.5 s also ends (`ScriptActor.StallSeconds`). Hammer's anvil TDCapture stand point lies inside the anvil's
box; he pressed against it for the 20 s stuck timeout (then a fixed limit, now a no-headway rule: person-control.md C) before striking (`HammerReachesTheAnvilFromBesideIt`).

## Regression coverage

`NpcTerrainMovementTests` checks the inclusive 64-unit boundary, a blocked 65-unit rise, step down,
a long displacement across an entire raised cell, Mortan and a generic melee fighter in pursuit,
actual attack clip root displacement against a feature and a static object wall, knockback against
both, NPC MoveC, and up to twelve real raised-feature edges in `stemple`.
`InnEntryTests` additionally checks that scripted walks release their people-only exemption, and
that Barthelago can still enter the inn promptly.

The controlled feature tests load the real profiles and motion assets but replace terrain with a small
feature fixture. The real-level edge test uses the shipped `stemple` terrain. Interactive rendering,
the encounter itself, and side-by-side original runtime parity have not been verified.
