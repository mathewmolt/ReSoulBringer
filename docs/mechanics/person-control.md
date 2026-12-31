# People and their controllers (ai.dll)

How the level scripts' people are placed and what drives them between vignettes. Script side:
`script_handler_person_control_commands` (game 0x5c4130) and `script_handler_character_dialog_door_commands`
(game 0x5eb490) resolve the person to its render handle and call the ai.dll interface object at 0x357e1b4 (vtable
0x1007c108 in ai.dll). Each person owns one **controller slot** (ai object +0x130). Rebuild code:
`Scripting/ScriptControl.cs` (the controller classes), `ScriptActor` (slot, task), `ScriptWorld` (commands),
`CombatSystem.PersonDrive` (walks of people who are not fighting). Tests: `PersonControlTests`.

## A. Placing people

- `PlaceC person point` places any person whose `AddCharacter` archetype (chars.s) has a cinfo profile naming a
  model. Every person is a `Fighter` in `CombatSystem.Npcs`: model, portrait, held item, hp, loot and alignment
  (cinfo +0x24, `Good`) come from the profile. There is no separate NPC slot any more (Allis is a person like
  the others).
- A person of that name parked on **another** level (alive or a body) is taken from there instead of a new one being
  made (`obj_place_or_spawn_by_name` 0x5c9640: the live table, then every level slot's stash, then
  `obj_spawn_npc_from_info`; `PlaySession.TakeParkedPerson`). Bane, mustered in shadpass, is taken into blood and is
  gone from the pass. The Blood Kin blood places were first deleted by `ResetStats`, so they are fresh; the other seven
  stay at the muster, as in the original. The taken person comes **without a controller**: the stash record is
  the GameObj copy (0x1d0 bytes + slot arrays), the ai controller stays with the level it left. That includes a
  loaded save's controller still waiting to be replayed on entering that level (`Fighter.SavedControl` /
  `FromSave`, G): it is dropped too. Before, it was replayed after the entry scripts and overrode what they had
  ordered: after a load, the hex stone trip to Madrigal ran `StartBartsAssault` during the level entry, PlaceC took
  ELRIC from faith1 and faith1's `ElricActions` routine (never completes) replaced `EngageAndFace ELRIC P 600`;
  that wait and the next `UUComplete ELRIC` both ran into the 30 s timeout (playtest 2026-12-06,
  `ParkedPersonControlTests`). A person already on the level is only moved (`obj_move_render_object_to_free_pos`
  0x6139e0): it keeps hp, state and kit (fixed 2026-12-06; it used to be re-made by `Combat.Spawn`).
- **Placement on free ground** (all three branches: new person `obj_create_render_object_at_free_pos` 0x582a70,
  person on the level `obj_move_render_object_to_free_pos` 0x6139e0, person from a stash `obj_place_at_map_pos`
  0x54bc80). The spot (point centre, x + w/2) is tried with the renderer's free test (+0x3c,
  `ai_map_add_box_obj_at_angle_with_flags` ai 0x100035b0, box size 0x32 -> `ai_obj_test_bbox_overlap_any`
  ai 0x1001a930). When the box overlaps, the spot steps 10 units along (sin angle, cos angle) of the point's angle until
  it is free; once the walk comes within 50 of the map edge, random cell centres
  ((rand * (W - 10) / 32768 + 4) * 256 + 128) are tried until one is free. Rebuild: `PlaySession.FreePlacementSpot`
  (from `PlacePerson`), testing the level collision (terrain cells, placed objects, doors) at the body radius 50. Not
  modelled: the original's box test also counts the other persons (here merged bodies are pushed apart by
  `SeparateActors`), and the +0xb4 gate of the two move branches. Before 2026-12-11 the rebuild placed persons on the
  point as given, so a point inside collision left the person stuck there. Playtest round 2: ravint1's RKI_BODY_2
  (`PlaceC RKI_BODY_2 pBODY_2`, then RestrictedWanderButAttackOnSight) stood "trapped down the drain": pBODY_2
  (19448,36555, angle 0) is in the sewer drain (floor 224, terrain cells shape 0; the walkways are at 736). The
  vanilla original (hook probe right after the entry, back-to-ravenscar -> RI_MANOR_IN) has him at 19459,37183 on the
  south walkway, 620 units south, wandering x 16256..19459 along it; the rebuild now puts him at 19448,37175.
  Survey of all 1121 PlaceC point/person pairs in the level scripts: 15 are blocked at radius 50, all checked where
  the original could be probed: ravint1 RKI_BODY_3 (pBODY_3, 2420 units south; original 24701,28479), RAV_SPIDER_2
  (990), mires2 MIRE_EVIL_06 / 09 (3160 / 4790; original 19754,15421 / 11262,15201), constep LUCKLESS_BRIGAND_6
  (20640; the original's saves have him near 58949,27497), the mine's ASM_GUARD_8 and ASM_MINER_5..7 (solid rock to
  the map edge: the original put them at random cell centres, e.g. 14976,5248 / 10112,19840 / 20608,16000), and short
  nudges of eriv HAMMER (pANVIL, 100), gthor ASHATAR (190), ravcar RC_SKEL_5 and stemptop ST_SKEL_3 (20..40).
  `PlacementFreeSpotTests`.
- **One person per name.** The original never holds a name twice (PlaceC moves or takes before it spawns; a person
  leaving by an exit is destroyed as it is stashed, 0x54912c). Saves of older rebuilds (PlaceC spawned anew on each
  level until 2026-12-06) hold some persons on several levels, e.g. ALLIS on eriv (files) and constep (body line):
  PlaceC took one and faith1's SETUP the other, so Allis stood in Elric's house and outside it. Rebuild repair
  (`PlaySession.DropOtherCopies`): once PlaceC places a person (any branch) or a person leaves for another level, its
  other copies go from the levels' persons, World.Persons and the files (`OriginalSave.DeletePerson`).
  `PersonLeavesByExitTests`.
- `RemoveC` sends the person to **limbo**: `obj_send_to_limbo_by_name` (0x5f61a4, only a person on the level) ->
  `obj_send_to_limbo_by_name_current_level` (0x4d92d4) copies its GameObj (backpack included) into a 0x278 record of
  the level slot **past** the levels (index = level count, byte 0x34fac14: group 58 of 58 levels; the original's saves
  have RemoveC'd persons there, e.g. Barthelago) with map x/y and heading 0. No level entry restores that slot; PlaceC
  on any level takes the person from it with everything it carries (`PlaySession.SendToLimbo`, `WorldState.LimboLevel`
  = "#58", `TakeParkedPerson` in slot order, the limbo slot last). `KillC` = the same (also moving a person parked on
  another level into limbo) followed by `person_remove_by_name` (0x5f5d24): the first record of that name is deleted, so
  a later PlaceC makes a new one. Both are mirrored on the save's file model (`OriginalSave.SendToLimbo / TakeParked /
  DeletePerson`: PSTART <-> LSTART records, PSTART removal as `obj_destroy` 0x54aedc swaps the last entry in).
  Before 2026-12-06 RemoveC/KillC simply dropped the person: Barthelago, given `bart_scroll` in the sewers (msewer.s
  `AwardOb`, RemoveC in green fire), came to the Madrigal hex stone as a new person without the scroll, which blocks
  `TeleportToMiresPit` (`NpcCarriedItemTests`).
- Persons are kept per level for the session and written to / restored from the save's person store (savegame.md,
  `World.Persons`) with their backpack (inventory.md 3); their controllers are saved by the rebuild in a sidecar (G).
- **Drawing** (`PlaySession.PersonDrawn`, was `gfx_draw_actor_item_and_run_effect_lists` 0x4f9790 / 0x4f9a70): a
  person is drawn only when the `.rom` region under it equals the current region (exactly; the shared region 5 that
  placed models get does not apply), and not while `MakeInvisible`. So hadesrim's eight statue persons (Necronom
  model, made invisible in SETUP) are never seen, and Dragor in his house (region 1) is not drawn from outside
  (region 0). Picking still finds them (the original's person hover is not traced).
- Good persons are never combat targets (`SelectNearest`, `SelectTarget`); a click or E on one walks to it and
  posts `i<NAME>` (its `MSG-i<NAME>` talk vignette). A click on a bad one targets it.

## B. The controller slot

| command | ai.dll | effect |
|---|---|---|
| `MoveC`, `MoveCDir`, `Capture`, `LookAtTurn`, `LookAt`, `Face`, `TDCapture`, `Wander*`, `DelayControl`, `AttackDemo2` ... (direct) | factory slots (+0x188, +0x178, +0x14c, +0x16c ...) delete the old object at +0x130 | the slot is **replaced**; the walk / turn / capture starts at once |
| `AddControl person sub...` | +0x1cc take, sub-command built on the empty slot, +0x1d0 put back, +0x1d4 `ai_object_append_child_ref` (0x1000a920) | appended: an empty slot takes it, a single controller becomes a run-once sequence `[old, new]`, a sequence grows |
| `SequenceLoops` / `SequenceRandomlySelects` | +0x1dc / +0x1e0 (0x1000aaa0 / 0x1000ab30) | the slot's sequence gets mode 1 / 2 (a single controller is wrapped) |
| `PushControl` / `PopControl` | +0x1cc take + `misc_id_list_push_capped`; `misc_int_stack_pop` + +0x1d0 | one global stack; push leaves the slot empty |
| `SwitchOnSightOfPlayer person sub...` / `SwitchOnScriptFlag person flag sub...` | +0x174 / +0x298, node vtable 0x1007c720 | switch: each tick the condition picks `sub` (true) or the old controller (false); not latched |
| `AddFilter person modifier [args]`, `Filter person modifier [args] sub...` | +0x1cc/+0x1d0 then the modifier's wrap | see C |
| `SetScriptFlagControl person flag` | +0x294 wraps the slot | the flag is set when the wrapped controller completes; as a sub-command (empty slot) at once. The game passes value 0; the tag node (ai 0x1000b860, vtable 0x1007d08c) forwards (tag, 0) to host slot +0x168 = `flags_add_to_global` (0x533ca0): **created with 0, an existing flag keeps its value** (diamond.s `DRBrig06 ... gd_DI_BRIG_06_ATTACK=0` relies on it) |
| `GiveSightOfPlayerTo person` | +0x2cc (ai 0x10006e80) | inserts the sight memory record {"P", now} (`ai_append_named_context_record` ai 0x1005a6f0): the person counts as seeing the hero for 15 s |

**Sequence** (`ai_value_ref_ctor` 0x1006ee60, `ai_playlist_advance_and_run_next` 0x1006ef10): when the current
entry completes, mode 0 moves to the next and completes after the last; mode 1 wraps to the first; mode 2 jumps to
a random entry of the whole list (`misc_rand_range(count)`, the same may repeat). The entry moved to is restarted
(its slot +4). Loops and random sequences never complete. One advance per tick.

**Completion** (`CC-`, `UUComplete`): the slot is empty or its controller has completed. A random patrol never
completes, so `UUComplete` on it runs into its timeout, as in the original; the talk vignettes therefore replace
the controller first (`LookAtTurn MG_PATA P`) and re-issue the orders at the end (`RunS MadGuardPatrolAOrders`).

## C. Controllers

| controller | completes | traced values |
|---|---|---|
| MoveC / MoveCDir point [run] | on arrival (MoveCDir: after turning to the point's angle). **No time limit** in the original: the kind-41 go-to task (`ai_obj_ctor_clamped_pos` ai 0x10020890, step `ai_obj_refresh_on_state_flag` ai 0x10020d30) replans a dropped or blocked path every 3 s + rand(1) (`ai_task_step_revalidate_path` ai 0x10020470) for as long as it runs; it fails (status 2, `ai_obj_consume_pending_status` ai 0x10020cf0, +0x88) only when `ai_task_plan_path_to_goal_cell` (ai 0x10020a40) finds no free start, no free goal or no route. Rebuild safety net: a walk (also EngagePoint / Engage) gives up when it has not moved 128 units (`ScriptActor.StuckProgress`) in 20 s of game time (`StuckSeconds`); until 2026-12-06 every walk ended after 20 s, which stopped Madrigal's siege rats beside MG_PATA and Laen short of the Mire Pits' F03 (`ScriptWalkTests`) | route: the rebuild's grid planner; when its window/budget gives up (long go-tos such as emoors' trade route to the High Rock Pass exit), the shortest route over the pathfind.tyy vertex graph (`PathPlanner.PlanOnGraph`: start/goal join the vertices they see on a clear line; legs not clear in the rebuild's collision are refined by the grid planner) |
| LookAtTurn / Face target | after the turn | the whole body turns (renderer +0x12c / +0x134, ai 0x10007430 / 0x10007640) |
| LookAtTurnFollow target | never (keeps facing) | |
| LookAt target | when the rest of the glance is under 0.2618 rad (15 degrees), or at once when the wanted glance is over the limit | a **glance** (+0x130 / +0x138, task 0x1007cb98, step ai 0x100179d0): hips and legs keep their heading, the upper body (points 0-3, 5-10, 21-24, 29-34; table 0x1007e250) turns half the way to the target, at most 0.5235 rad (30 degrees), 0.2618 rad per second of game time (ai 0x10057a80, angle +0xf8). When no controller steers it, it returns at 1.7156 rad/s (ai 0x10053570). `GlanceControl`, `HeroAnimator.GlanceToward` |
| LookAtFollow target | never (keeps glancing) | the same under the wrapper 0x1007cc68 (+0x1ac). Until 2026-12-13 the rebuild turned the whole body for both (newshad's mourner stayed turned from her grave) |
| Capture clip | at the clip's end | |
| TDCapture clip point a b [notify...] | at the clip's end and after its notifies | walks to the stand point and faces the point's angle first (Emma's lever): point minus the clip's point b at frame a, turned by the angle (ai 0x100595f0 / 0x10008f40). The original's sideways part reads root channel 0 (forward travel) where the pick entries read channel 2 (`PickMotion.CaptureOffset`); Allis's bell ringer stands 24 units further to the side for it |
| DelayControl a b | after a + rand(0..b) AI seconds | `ai_obj_init_pair` 0x10017e20, `ai_rand_deadline_expired` 0x10017e40 (AI clock = game time) |
| Wander | never | see D |
| Engage / EngagePoint target dist | within dist (EngagePoint faces it) | the stop is on the straight line, unless that is inside something solid: then the first clear spot within dist along the planned route (`MoveControl.StopOnRoute`; the original checks its stop against collision and moves it to clear ground, ai 0x100216a0 / 0x10020db0); as a direct command it replaces the walker's controller (vfn 0x13c, `misc_obj_order_toward_named_obj` 0x5f749c); EngageAndFace releases it first (+0x1a8). The rebuild drops the walker's routine in both (`EngageStart`); a routine left running made every `UUComplete` on him run into its 30 s timeout (PotionFromCaldor). `AddControl` behind a running Engage waits for the walk, as for any controller in the slot (ai 0x10007f50 writes +0x130, 0x1000a920 makes `[Engage, new]`): the rebuild's direct Engage walks with an empty slot, and `ScriptActor.AppendControl` puts the walk under way into the sequence as its first entry (`EngageControl`; saved as its script line). Until 2026-12-29 the added order stopped the walk (Renya in faith `FightBart` died 2900 units from Barthelago). A queued or loaded Engage follows a living person too (`ScriptWorld.Chase`) |
| RunAwayFrom target | after running 2500 units away (ai 0x10022c20) | flee task ai 0x100223e0: +0x78 = 2500 x agent+0x1c (scale assumed 1); the original's up to 10 nav hops away from the source (jitter ~0.196) are a straight run in the rebuild; source re-polled every 5 s (not ported) |
| AttackDemo, AttackDemo2, MeleeAttack(BLands), Static*, *AttackOnSight | when dead | the person turns hostile; CombatSystem's brain fights |
| StaticMeleeAttack (+0x2e8, ai 0x10005940), StaticMeleeAttackBLands (+0x35c, ai 0x10005e10) | when dead | as MeleeAttack(BLands) with attack object +0x10 = 1: never steps, swings only at a target in reach (ai 0x10029940), still uses its ability rows (`Fighter.Static`) |
| SynchronizeWith partner | when the partner has come to its own SynchronizeWith for this person; both go on together | ai vtable 0x1007d0ec (0x10017f20, 0x10017ef0), asked through a sequence for the entry under way (0x1000d5f0). Seen in the original on 2026-12-30 (faith): MG_PATA stood still for the 24 s the hero needed to come. mine.s AsmodeusSpeaks: three times toss and accept. `SynchronizeControl`; rebuild guard: a partner that is gone or has no order left ends the wait |
| PlayChopCapture (lilith.s only) | after the strike | into the COMB1 stance, then that stance's first strike line (FEMALE AHL6, MALE AHL1) with whatever the hand holds; in the original the person stays in the stance (ai 0x1000b580 (actor, 1, 0), step 0x1001e2a0). Seen in the original on 2026-12-30: Lilith strikes with empty hands (`DrawSword` finds no held item) and waits for the fight like that. `ChopControl`: the clips of her own type, then back to standing (the rebuild stands and walks women with the male clips, whose COMB1 stance pulls her dress out of shape) |
| stance / notification controllers | at once | not modelled |

Filters (AddFilter modifiers): `CompletesOnSightOfPlayer` (+0x1bc), `CompletesOnDamaged` (+0x1b4: hp went down since
the filter started), `CompletesOnScriptFlag f` (+0x29c), `Timeout t` (+0x1c0, game seconds), `DontGoFar d1 d2` /
`DontGoFarFrom d1 d2 point` (+0x1b8, below), `KeepPosition(D) point` (+0x288 / +0x28c, node vtable 0x1007d028, tick ai 0x1002bc00: back to the point once
farther than 200 units (dist2 > 40000); D also faces the point's angle; D's extra 20-degree bearing test is not ported), `Permanent` (+0x2c4: restart the inner controller when it completes),
`FilterToStart`, `UntilSuccess`, `FailCompletes` (pass through: the rebuild has no failing controllers).

**Sight** (`CombatSystem.SeesNow` / `Sees`, `ScriptWorld.Sees`; one rule for the scripts' sight controllers and the
fighting persons): `ai_obj_accept_entry_by_key` ai 0x1005a400 -> `ai_obj_accept_entry_with_recent_cache` ai 0x1005a4e0
-> `ai_obj_target_in_range_fov_and_unobstructed` ai 0x1005a010, view parameters from the game's
`gfx_get_obj_view_range_params` 0x5343f0: the target is within 2000 units, inside a 180-degree cone around the
person's facing (half angle 1.57063) **or** within 1000 units all round, and the line is clear. The kraken (character
type 4, renderer slot +0x25c = actor +0x13c) sees 3000 all round; the software renderer's 3000/1500 is not used.

- **What blocks the view** (`Physics.SightMap`): the ray queries (ai 0x1005ef60 / 0x1005ed70) test only objects with flag
  0x2000 (filter vtable 0x1007d3a0 -> ai 0x10032360) other than the two persons. Only the terrain cells' rectangles are
  created with it (0x60c1), and `level_finish_load_and_init` (0x58f810) takes it away again from invis cells, plain hcoll
  cells (water, the edges of the playable area) and features lower than 350. The `.col` objects are registered without
  it (0xcf / 0x4cf / 0x86 / 8, `xform_place_collision_object` 0x67d5c0), so houses, trees, doors and persons never hide
  anybody. The blocks count 67 units larger on every side (the ai map's +0x88 = 0x43, ai 0x10003d30). Rebuild: when an
  end of the line stands closer than 67 to a block, that distance is used instead, because the rebuild's 32-unit bodies
  can stand there and would otherwise be invisible along the wall.
- **Memory**: a sighting writes the record {"P", now}; without one the person still "sees" the target, wherever it is, for
  15 s of game time (10 s real) after the last sighting, GiveSightOfPlayerTo, or blow it took (ai 0x10006e50 -> ai
  0x1005a6f0, whoever struck). Polled whenever a controller asks (no sight rate); no lighting or invisibility test (host
  +0xcc returns 0). The record is not in the rebuild's saves.
- **Fights**: every step of an attack controller looks its target up through this test (`ai_lookup_entry_for_current_context`
  ai 0x10070010) and does nothing without it, so a person that has lost its target stops where it is; a SwitchOnSightOfPlayer
  or RestrictedWander* person is back on its routine. MeleeAttack* persons consider the others within 2500 (ai 0x1004ea70).
  (Until 2026-12-12 the combat brain used its own 1500 units all round, through walls, and walked home from 2500.)

Uncertain: the switch's polarity in ai 0x1000d7e0's pseudo-C looked inverted; the rebuild keeps sub = seen (the
shipped scripts' LookAtTurnFollow P on sight confirm it).

## D. Wandering

- `Wander person [a b]`: `npc_recreate_component_and_wrap_metadata_by_name` (0x5f7c3c) with wrap 0: a new wander
  component (ai +0x188, `ai_component_with_owned_subobject_constructor` 0x100210d0, vtable 0x1007da70). **The 4-word
  form's a and b are ignored.**
- The wander component's tick (`ai_obj_refresh_random_vertex_path` 0x10021600) builds a new random path the moment the
  old one is walked: `ai_nav_build_random_vertex_path` (0x10021220) chains up to 10 random neighbouring vertices of
  the pathfind graph (`ai_path_pick_random_vertex_from_endpoints` 0x10062f50). No pause between paths.
  Rebuild (`WanderControl.GraphPath`): the graph from `pathfind.tyy/.tyz` (docs/formats/pathfind.md,
  `PathfindGraph`); the first vertex is a random one the person can walk to on a clear line, then up to 9 hops to a
  random neighbour other than the previous vertex (`misc_rand_range` over the valid candidates in index order); the
  person walks the vertex chain straight from vertex to vertex (the graph's edges are clear lines). Not ported: the
  turn-side rule (`ai_path_vertex_turn_blocked` ai 0x10032a40), the object-footprint vertices (indices 2+nRec..N-1,
  built at load by ai 0x10060600, not decoded: their edges are dropped), the pathfinder between hops (edges are
  straight already). Without a graph or a vertex in sight: the old random straight legs (256..1024 units).
- `WanderNotFar person [a b]` = Wander plus a DontGoFar filter (+0x1b8) around the person's place at that moment,
  `near = a * 256`, `far = b * 256` (defaults a = 15, b = 5; the shipped scripts use e.g. 2 6, 4 10, 8 16). Confirmed
  (2026-12-06): game 0x5f7c3c passes (x, y, a << 8, b << 8) to interface vfn +0x1b8 = `ai 0x10006ef0`, which stores
  the first float at +0x10 (near) and the second at +0x14 / +0x18 (far, threshold). So the 2-word form used in thard
  and market has **near 3840 > far 1280**.
- DontGoFar (`ai_wrapper_step_toggle_clamped_pos_obj_by_distance_then_forward_slot18` 0x1002b550, filter vtable
  0x1007c54c): threshold T starts at `far`. Every tick: with no helper, a person farther than T gets one (a go-to
  home, `ai_obj_ctor_clamped_pos` 0x10020890); with a helper, a person closer than `near` loses it and T becomes
  `far + rand(0..1100)`. A helper whose walk completes is released by the filter's completion query
  (`ai_com_obj_refresh_or_release_slot` 0x1000d120 -> `ai_release_slot` 0x100180e0) **without** a new T. The filter
  never completes while it has a helper. Steering (`ai_obj_dispatch_by_predicate` 0x1000d1a0, slot +0x24) goes to
  the helper if there is one, else to the wander; it is asked only when a clip ends (`ai_obj_select_next_motion`
  0x10055440 from `ai_entity_apply_root_motion` 0x100543c0), not every tick.
  With near > far (WanderNotFar's defaults) the helper made beyond T is released the next tick (the person is
  inside `near`), so between T and `near` it exists on alternate ticks; beyond `near` it holds until the person is
  back inside. The wander keeps its vertex path meanwhile (+0x90 is rebuilt only when empty, 0x10021600).
  Rebuild (`FilterControl.TickDontGoFar`): the helper test runs every tick as above; the steering child is picked
  once per step (walkr / walkl, 58 / 60 frames at the rate the person's speed gives the gait) and keeps the person
  for that step; the wander carries on along its path after the walk home (`WanderControl.Resume`; the planner's
  route back to the path's next point when the line is not clear). Before (playtest 2026-12-06) the walk home and a
  freshly drawn wander path took the person on alternate ticks: thard's THARD_BOD_1 turned on the spot for 104 s,
  others flipped walk / turn up to 3968 times in 3 minutes (`WanderLeashTests`). Consequence, as the original's
  mechanism implies: between T and `near` about every other step goes home, so a person whose path leads outward
  shuffles to and fro along it until the path is used up (`WanderControl.LegTimeout` per hop is the rebuild's limit);
  thard's people now roam up to ~3900 from their posts (before: a de-facto leash at ~2400 from the flicker).
  The AddFilter forms `dontgofar d1 d2` / `dontgofarfrom d1 d2 point` take d1 / d2 in world units (strtod, no << 8);
  the shipped ones (1000 2500, 6000 9000) have near < far.
- `WanderInRectangle person a b` (game 0x5c4130, AI vfn 0x18c): **one** rectangle from the centre of record `a`
  (x + w/2, y + h/2) to the centre of record `b`; refused unless a is below-left of b (x1 < x2 and y1 < y2). The
  leg ends are picked inside it. (Fixed 2026-11-03: the rebuild had taken each record as its own 64x64 square, so
  Caldor only walked between two lab corners and pinned himself in pCALDOR_B.)
- `RestrictedWander*` (game 0x5cafa0 RestrictedWanderButAttackOnSight, 0x5cac20 ...IfProvoked): the wander half is
  Wander + DontGoFar(post, near 350, far 2800); the attack half Attack + DontGoFar(post, 350, 3920 / 3930), switched
  on sight (game 0x5cafa0: +0x1b8 with 350.0f / 3920.0f = 0x45750000; 0x5cac20 ...IfProvoked: 3930.0f = 0x4575a000).
  The rebuild applies 350 / 2800 to the wander; the attack half is the combat brain with a per-fighter leash
  (`Fighter.Leashed`, centre = the person's place when the command ran): while fighting, once the person itself is
  farther than its threshold (3920 / 3930, then far + rand(0..1100)) from the centre it turns back, walks home
  without fighting until within 350, then fights again if the hero is in sight, else returns to the wander half.
  Other attack controllers (MeleeAttack +0x2d4, AttackDemo2 +0x128, ...: ai 0x100062e0 / 0x10004f50 build generic
  0x80-byte attack objects) have no give-up distance: they only stop once the target is out of sight (section C). A plain `Wander` has no leash in the original either (the graph walk is
  unbounded), so e.g. southsq's SS_BRIG_3 / SS_BRIG_4 (`Wander` + SwitchOnSightOfPlayer) roam the square.
  Checked for a hidden limit (2026-10-23), none found: (1) no activity window: the AI world tick
  (`ai_world_tick_substepped_movement_update` ai 0x10002da0) runs every agent in the map's active list (map+0x44)
  each sub-tick, wherever the hero is; an agent leaves that list only through interface slot +0xb0
  (`ai_obj_clear_tasks_and_relink_to_context` ai 0x10004620, moved to context+0x48), which the game calls only for
  KillC / RemoveC-style removal (script_handler_person_control_commands 0x5c4130), and re-enters through +0x84
  (ai 0x10004440, `obj_move_render_object_to_free_pos` 0x6139e0 placement); the controller tick
  (`ai_actor_reset_and_notify_child` ai 0x100541a0, child vtable +0x18) has no distance or region gate. (2) The
  wander path (`ai_nav_build_random_vertex_path` ai 0x10021220) restarts from the agent's own position each time
  and chains visible nav vertices (`ai_path_pick_random_next_vertex` ai 0x10033210 keeps any neighbour that is not
  the previous one and passes the turn test); nothing compares against a home point. The +0x78/+0x88 pair only
  records whether the path is longer than a threshold. So a plain Wander diffuses over the level's connected
  walkable area in the original too; the home areas the player remembers are the RestrictedWander* / WanderNotFar /
  DontGoFar persons.
- KeepPosition(D)'s 200 is fixed (ai 0x1002bc00, dist2 > 40000 at 0x1007dfa4); the rebuild had given it DontGoFar's
  `far + rand(0..1100)` after the first walk back (fixed 2026-12-06).

## E. Movement among people

- People who are not fighting are moved by their controller's task (`CombatSystem.PersonDrive`); fighting ones by
  the combat brain. Wander legs and NPC scripted walks (MoveC from a script, the DontGoFar walk
  home) collide with the level. NPC walks use `IgnoreActors` for authored scenes; only hero scripted
  walks retain full noclip. See [npc-terrain-movement.md](npc-terrain-movement.md).
- A scripted walk passes through people: no body separation for a person or the hero on a scripted walk (the
  seen in play: Barthelago stuck on a guard in MeetBartIntro). How ai.dll's go-to task treats other bodies is not
  traced (rebuild decision).

## F. Gaps

The pathfind.tyy vertex graph is not used; the
attack controllers all map to the one combat brain; stance / notification controllers are not modelled.

**Walk or run** (`SetWalkType person run|walk`, ai actor +0x44: 0 walk, 3 run; `ScriptActor.Runs`): `Engage`, `EngagePoint`
and the wander go by it. A `MoveC` / `MoveCDir` / `MoveC_1tel` carries a mode of its own (its optional last word `run`, none =
walk), sets it at every step and leaves it behind (game 0x5ca7f0, ai 0x10004730, 0x10020470). An attack order and the
player's own steps set it back to walk (ai 0x10029940, 0x100085e0, 0x100087e0). Measured in the original on 2026-12-30
(faith): 380..450 units a second walking, 780..890 running; the rebuild 410 and 830. Saved: `s_ai.sav` actor +0x44, and
the pose flags of `s_rebuild.sav` (`PersonPose.Runs`). The rebuild takes a change from the next leg on, not mid-walk.

## G. Saving the controllers (rebuild choice)

The original saves each person's controller object graph in `s_ai.sav` (`ai_save_object_state` ai:0x10009a80: obj
+0x98 controller pointer and its polymorphic body, then the actor record; ~100 classes through
`ai_file_read_shared_polymorphic_node` ai:0x1005d320; savegame.md 5). The rebuild writes that graph for the original
(savegame.md 5.10) but does not read it: it **rebuilds** each controller from the script lines that made it:

- `ScriptActor.Journal`: every slot command (`Direct` forms, `Filter`) starts a new journal; `AddControl`,
  `AddFilter*`, `Sequence*`, `SetScriptFlagControl`, `SwitchOn*` append; `StopC` / `MoveC_1tel` clear it;
  `PushControl` / `PopControl` move it on a stack beside the controller stack. A controller put back by `PopControl` inside
  another order is saved as its own lines and a `PushControl` line in front (until 2026-12-30 it was lost by a load: the
  moor's hunters `WM_BRIG_HUNT_3/4`, `NF_BRIG_1..3` and `RC_ZOMBIE_1/2` no longer attacked). Each line keeps the person's x/y
  when it ran (WanderNotFar / RestrictedWander* centre their leash there).
- Persons the original files have no record for (a person a script placed after the template save was made,
  e.g. the south square's and north forest's brigands in a game started in the rebuild) get one (savegame.md 5.9); the few
  for whom that fails are kept as `body` lines in `s_rebuild.sav` (`OriginalSave.NotInFiles`) and added back on load when the
  files still lack them. Before, they were dropped on save and the loaded game had none of them.
- Save: `SaveService.WriteControls` writes `s_rebuild.sav` (`ControlSaveFile`, text) next to the three original
  files: per person level, name, the completed flag, the lines, and the progress a replay cannot know
  (`ScriptControl.SaveState`: sequence entry, switch branch, filter elapsed / DontGoFar threshold, delay left).
  The original files are untouched (same bytes with or without the sidecar; the original ignores it); a slot
  without controllers has no sidecar.
- Load: `SaveService.ReadControls` -> `SavedPerson.Control` -> `Fighter.SavedControl`; on entering the person's
  level, after the entry blocks, `ScriptWorld.RestoreControl` replays the lines and loads the progress; the
  person stays where the save put it and the current entry restarts its task from there.
- On a level entered after the load (travel), an order the entry blocks give a person wins over its saved
  controller, which is then dropped: the original restores a level's persons, ai controllers included, before it
  runs the entry blocks (level_finish_load_and_init 0x58f810: obj_restore_saved_person 0x545d88, then
  script_load_map_script_and_enter 0x596d04). Before 2026-12-06 the replay came last and overrode them: a save made
  away from nforest before the Hex put ANDRUS back on his AndrusActions chores over nforest SETUP's
  `MeleeAttack ANDRUS`, so he walked off to pAN_WORK1 while Tamaran fought him (`SavedControlEntryOrderTests`).
  On the save's own level no SETUP runs, as in the original (save_read_game_file 0x598190 loads s_ai.sav, then runs
  only EnteringMap and TempSetup), and the replay comes last. Rebuild limits: an
  EnteringMap / TempSetup order on the save's own level loses to the replay (the original's wins); an `AddControl`
  in the entry blocks on a travelled-to person replaces the saved controller instead of appending to it.
- An original save (no sidecar) still loads without controllers: only the routine commands of the level's SETUP are run
  for those persons (`ScriptWorld.RoutineOf`), nothing that places, moves or takes things.
- Limits: a `PopControl` used as an `AddControl` sub-command replays against an empty stack; GiveSightOfPlayerTo's
  timer is not saved.

Test: `PersonControlTests.PatrolSurvivesSaveAndLoad` (faith: MG_PATA saved mid-patrol loads as the same
switch / random sequence at the same entry and walks again; the original files are identical with and without
the controllers).

Tests (2026-10-23): `PersonControlTests.PathfindGraphsParse` (every level's files parse to the end, symmetric edges;
faith N 274 / 88 corners), `WanderWalksTheVertexGraph` (paths are 1..10 vertices, consecutive ones neighbours),
`SightHasConeRangeAndMemory` (cone, near radius, range, memory).

## H. Talking to a person

The click (`ui_handle_world_mouse_click` 0x58a820, cursor mode 5) only queues the name (MSG-i<NAME>); the engine
pauses nobody (no suspend in the frame loop, `Say` only pumps frames). What stops the person is the talk vignette:
- `EngageAndFace P <person>` (`misc_obj_order_toward_named_obj_and_wait` 0x5f6dec): first
  `gfx_dispatch_person_by_name` (0x674f60) -> ai +0x1a8 `ai_obj_release_child_130` (ai 0x100083a0) **deletes** the
  person's controller (it stands still; nothing is suspended), the hero walks within 200 (or the given distance) and
  the script waits, then `misc_objs_goto_each_other_and_wait` (0x5f7028) -> `obj_goto_target_by_name` (0x615a4c) on
  both: +0x1a8 again and +0x12c (ai 0x10007430, a face-the-named-person controller): both turn to face each other;
  the script waits for both. Rebuild: `ScriptWorld.CmdEngageAndFace` / `EngageWait` (the person gets
  `LookAtTurn person P`, journaled).
- The routine comes back only by the vignette's own `RunS ...Actions/Orders` (TalkToEmma ends with
  `RunS EmmaActions`; TalkToMadGuardPatrolA uses `LookAtTurn MG_PATA P` ... `RunS MadGuardPatrolAOrders`): it
  **restarts** from its first entry, as in the original (no resume of the old step).
- Andrus (nforest TalkToAndrus): `Say an007c` comes before `EngageAndFace P Andrus` in the script, so during that
  first line the hero still faces the easel (MeetAndrus ends at pLOOK_AT_EASEL), as in the original; from the
  engage on he faces Andrus.

Tests: `PersonControlTests.EmmaStopsAndFacesTheHeroWhileTalking`, `PatrolGuardStopsWhileTalking`,
`AndrusNightTests.SleepingAtAndrusEndsTheNight` (hero heading toward Andrus at the menu, < 0.15 rad).
- Click range: the click on a talkable person queues its name at once, at any distance (0x58a820 mode 5:
  `misc_strtab_add_unique`, no walk); the talk vignette walks the hero (TalkToWill: `MoveCDir P pP_TALK_WILL` or
  `EngageAndFace P WILL` behind the bar; TalkToAlphIntro: `EngagePoint P pP_APPROACH_AL 150`), so a counter in
  between does not matter. Rebuild: `Interactor.Activate` uses a Character target at once. Test:
  `WillTalksAcrossTheCounter`.
- The hero after a vignette: a never-ending controller can stay on him (market1.s PubIntro `LookAtTurnFollow P LAEN`,
  newhex.s TalkToMalkuth `AddControl P LookAtTurnFollow HEX_KEEPER`). Outside a vignette a movement key, a ground-click
  waypoint, a walk-to or a pick hands him back to the player (`ScriptActor.ReleaseToPlayer`: slot emptied as StopC P);
  a scripted walk under `PlayerControl Off` (ClickFaithHex) is left to arrive. `PlayerControl` (0x6b84e8) gates world
  mouse clicks only (`ui_handle_world_mouse_click` 0x58a820), not the keys; a loaded game drops vignettes still
  running and starts with PlayerControl on (rebuild choice). Tests: `AfterCutsceneControlTests`.
- Facing after a capture (common cause of "the hero does not face X" in cutscenes): a new task (turn, walk, delay)
  replacing a capture that was still playing left the capture's root track driving the hero, so its yaw undid the
  turn frame by frame. `ScriptActor.EndCapture` drops the root motion when a task replaces a capture (the original
  deletes the capture controller with the slot). A capture started right after a walk also never showed (the gait's
  stop clip replaced it the next tick: `HeroAnimator.GaitStopped`). Test: `HeroFacingCommandsFaceTheirTarget` runs
  every `Face` / `LookAt` / `LookAtTurn(Follow) P <target>` line of the shipped level scripts in its level and checks
  the hero faces the target and keeps facing it.
- obelisk.s ApproachObelisk has no facing command for the hero (`StopC P`, captures, says): he keeps the heading he
  arrived with, as in the original.
- nforest UsePedestal (`c_i_PED_ANDRUS`, rtr.dat): MoveCDir P pLOOK_AT_EASEL, with the dreams rune `Capture P
  cM_TOSS_GENTLE` + `FX_Sprinkle P` (sound 0x2e0 at the person; the 100-particle burst, template 0x2b8cafc, is not
  drawn), the rune removed, `f_ATTUNED_DREAMS`, xp, then `SpellPanel DREAMS` (0x5a8044: school index 4 into 0x6b810c,
  `ui_run_ingame_screen_loop(3)`, the magic screen). The rebuild has **no magic screen** yet: the request is
  `PlaySession.PendingSpellPanel` (school index) for the host. Using the pedestal again goes straight to SpellPanel.
  Test: `AndrusNightTests.PedestalAttunesTheDreamsRune`.

### Festival / hex control follow-up (2026-10-24)

`hexstns.s` ReachedFaithHex is the **only** shipped script that removes `gg_JUST_AFTER_FEST`.
It requires `gd_GOT_TO_FAITH_HEX`, `mj_BEEN_TO_HEX`, and no `f_DISABLE_HEXSTONE_FAITH`.
FestivalOfLights posts `i_FAITH_HEXSTONE`; pending-command dispatch (game 0x5468d0) feeds
ClickFaithHex, whose queued flag controller completes the walk before ReachedFaithHex runs.
The flag is removed and PlayerControl restored before the first-time teleport to NX_HEXSTONE.
No flag-clearing runtime change was needed: the unskipped festival regression completes this chain,
then MeetHexKeeper, and confirms CrucibusPowerUp leaves world clicks enabled. It loads common.s and
hexstns.s as eriv's setup.s does, rather than starting with an isolated faith.s alone.

Default newhex entry formerly used the corner (13056,23552) of maps.dat's `NX_hexstone`
tele.dat rectangle (512 by 512, angle 0). The original `game_local_teleport_place_player` (0x5487c8)
uses `misc_rect_pick_point_by_angle` (0x549c8c), giving (13312,23936), not the corner. The corner fails
an original-sized radius-50 collision probe; the arrival is clear and keyboard movement works there.
Both points are in ROM region 0 with open terrain cell shape 9 and ground height 1024: this is an object
collision/entry-coordinate issue, not a region or terrain-height gate. Default entry now uses the same
arrival calculation as named entry. The original also searches forward in 10-unit steps if its arrival
probe fails (0x368b710 / 0x368b718); that general fallback remains unported and is unnecessary here.
