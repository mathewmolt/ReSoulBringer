# Ground clicks

Reference: the original's code; no original game was run. This task supersedes the
WASD-only decision in movement.md B; keyboard movement remains available and cancels a goal.

- `misc_update_mouse_move_command` (game **0x556e60**): every rendered frame held in normal
  cursor mode picks ground. First press: distance <150 selects near mode; otherwise far.
  A held near press issues no further order until distance >=200; after that every frame
  replaces the goal. There is no repeat timer. Run is latched by two presses <1000 real ms
  apart, then ORed with Shift, Caps Lock and always-run (never XORed).
- While the button is held, `ui_update_cursor_mode` (**0x554f10**) calls 0x556e60 instead of the hover update
  (0x555140): the cursor mode of the press holds until release. A press that began on a person, item, object or
  door, or with a spell/missile armed, therefore never walks, even when the hover below it later becomes ground
  (a corpse stops being pickable once Death's Recollection has been cast on it). A press over nothing may.
- `ui_handle_world_mouse_click` (**0x58a820**), cursor selection **0x554f10/0x555140**:
  disabled input/UI wins; nearest hovered object/item/person wins over ground; object commands,
  item pickup, talk and attack use their existing handlers. Spell cursor 10 consumes a ground
  click as a spell target, never movement. Only normal cursor 1 permits movement.
- Height filter **0x545018**: x/y in [256,(dimension-2)*256], and reject height difference
  >=500 only when the target cell has a raised feature.
- Near/far dispatch **0x546fa8/0x547718** replaces actor +0x130; walk/run installers
  ai **0x100085e0/0x100086d0/0x100087e0/0x10008940**. Both pathfind.
  The 150 at task +0x70 is **blocked-goal search radius**, NOT arrival tolerance:
  **0x10020a40** uses it to find a free destination. Path revalidation **0x10020470** drops
  obstructed routes and rebuilds them. Physics **0x10019640** rejects collisions without slide.
- Both dispatchers query renderer +0x364, then spawn **0x541f4c** at returned x/y,
  terrain height +16. Same item star: page89, random row 0..2, seven 16x16 frames,
  half-size30, age +=0.2 per 30ms tick (**0x4f6f60**), expires at age7 (~1.05 real seconds at steady frame rate).
  Timing **0x589de0** smooths real ms/30 with weights 0.0625 and 0.9375
  (VC executable constants 0x368f020/0x368f018/0x368f010); the AI's 1.5x clock
  does not multiply FX age.
  Fade is in the sprite frames; no extra alpha fade. Old stars finish after replacement.

Implementation uses the existing Game collision planner and mover, with per-step rejection for
click movement and blocked-route replanning, and the existing star renderer/art. Near/far latch,
run selection and click eligibility live in Game for testing. Marker time advances in simulation.

Fidelity limits: the existing planner is a sampled collision-grid A*, not the original ai.dll
vertex search; the mover uses speed/turn approximations rather than animation root motion.
Exact ai.dll arrival/stop-clip gating and keyboard cancellation have not been established;
arrival uses a small step-sized tolerance and stops translation immediately. These are explicit
remaining fidelity work, not evidence of exact equivalence to the original.

No orbiting (rebuild bug fix, not an OB). The rebuild's mover turns at a fixed rate (2 pi rad/s) while
walking, so a goal closer than roughly speed / (2 * turn rate) (about 44 units running) could be circled
forever without entering the small step-sized arrival tolerance. The original does not move this way: the
approach planner (ai **0x10026080**) chooses among authored clip entries (turn-in-place and walk moves) by
cost |angle| * 300 + distance, and arrival is `ai_target_close_and_aligned` (ai **0x1001cf40**: within 60
units and heading within 0.1745 rad). Go-to inputs now pass `MoveInput.GoalDistance`; `PlayerMover.Tick`
caps speed so the goal's angular drift (speed * sin(error) / distance) stays at most half the turn rate,
which guarantees the heading closes and the goal is reached (turning nearly in place when it is close and
to the side or behind). Keyboard movement is unchanged. Sub-float-resolution displacements no longer count
as blocked steps. Regression: `GroundClickTests.CloseGoalsAtAnyAngleArriveWithoutOrbiting`.

Validation: solution build passes; 87 focused tests pass using xUnit's in-process execution
engine (24 ground-click cases, plus interaction, magic, ranged combat, path planner,
actor separation and ground sparkles). Marker appearance and original-runtime movement equivalence have not been visually verified. Formats and Game
retain their engine-independent project references.

Bodies (2026-11-02, autoplay findings). A step a character's body rejects (`PlaySession.SeparateActors`) marks only that
mover `Blocked` until its next `PlayerMover.Tick`; a blocked click order replans round the living bodies as well as the
level's shapes (`GroundClick.PlanAroundBodies`, as the original's revalidation ai **0x10020470** and obstacle-routing
builder **0x1005f0f0** do), keeps an unchanged route while the hero still turns toward it (ends once he faces it within
0.1745 rad and is still blocked), and ends at the route's free end point when the goal itself is covered (**0x10020a40**
moves a blocked goal to a free point within 150). A goal behind a closed door has no route and the order ends at once, as
in the original. Tests: `GroundClickBodyTests`, `ActorSeparationTests`.
