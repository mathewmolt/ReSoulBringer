# Melee combat: handheld weapons

Combat has three parts: handheld (melee) weapons, magic spells and ranged weapons. This spec covers only
handheld weapons. Part A describes the original, taken from its program (game addresses are plain,
ai.dll addresses are written `ai 0x1...`). Part B describes the rebuild and lists what it simplifies. Related
specs: animation.md (clip playback, rate, hit frames), stats.md (ratings), hud-actions.md (the action column),
world-items.md A1 (loot rolls) and characters.md (skeleton). The player-defined combo editor: combo-screen.md.

## A. The original

### A1. How a hit happens

1. **The player clicks a move or presses a combo slot.**
   - A single move goes through `spell_use_by_index (0x4168cc)` and `gfx_renderer_target_action_call (0x41710c)`.
   - A sequence slot 0..9 (keys 1..0, HUD buttons 0x16..0x1f) goes through `spell_cast_sequence_slot (0x416b44)`.
   - Both call AI vtbl+0x19c, `ai_obj_replace_slot_130_with_copied_arrays (ai 0x1000af80)`. It receives the
     target (`g_target_obj_id` 0x6b80d8; sequence slots require a target; single moves also have a targetless renderer +0x280 path (0x4168cc, 0x41709c)) and a list of entries
     (weapon class, strike index, ...).
   - If interface +0xb4 accepts the request (ai 0x1000af80), the new list **replaces** whatever the actor has pending at +0x130. Single clicks are therefore not stacked:
     the latest click is the move that plays after the current one. A sequence slot sends its whole list (up to
     15 entries, records of 0x2b0 bytes at 0x365cf3c).
2. **ai.dll plays the list in order.** At the end of each clip, `ai_obj_select_next_motion (ai 0x10055440)`
   takes the next entry. Leftover clip time carries over into the next clip, and the transition lead is 0
   (animation.md A3/A6).
3. **The hit test.** Two paths reach `combat_handle_weapon_contact (0x45c8cc)`:
   - **The swept contact (the ordinary hit).** `ai_world_tick_substepped_movement_update (ai 0x10002da0)` runs
     `ai_obj_update_frame_sweep_hit (ai 0x10002490)` for every AI object on every sub-tick. While the clip's frame is
     inside the current frame record's +0x30..+0x34 window (`ai_time_in_current_frame_range` ai 0x100567d0), and only
     until the first contact of the clip (+0x158), `ai_obj_test_path_blocked (ai 0x10035ac0)` builds two triangles from
     the weapon segment of the last pose (+0xf0) and of this pose (+0xec): the selected joint pair, i.e. the first
     entry of the skeleton info's +0x24/+0x28 list (`ai_get_selected_joint_pair_positions` ai 0x100585e0; for the male
     skeleton the sword1 limb, points 29-30). `ai_map_for_each_cell_in_segment_pair_bounds (ai 0x10035890)` visits every
     body in the map cells under that sweep (`ai_segment_hit_query_visit_obj` ai 0x100357b0: not the attacker, not a
     body with CannotBeHit, i.e. +0x30 bit 1; bodies whose +0x30 value-4 bit (the alignment) equals the attacker's are
     skipped unless either is the "special" entry, the one keyed "P" (`ai_is_special_entry` ai 0x10059ff0, key
     0x100845a0): the hero). The query stops at the first body touched (hit flag 0x100a8f58) and +0x158 then latches
     the clip, so **a blow lands on one body**. Each **body segment** of the visited body, swept from its last to its current
     pose, is tested against the two triangles (`ai_body_call_cached_joint_segments` ai 0x10058a60 ->
     `ai_quad_intersects_two_stored_triangles` ai 0x100355d0 -> `ai_triangle_intersects_triangle` ai 0x10071ad0). The
     segments are the SET.TY8 limbs (point pairs, skeleton info +0xc, count +0): for a humanoid (type record +0x28)
     every limb except 2 rlarm, 4 larm, 9 rfoot, 10 foot, 12 sword1, 13 sword2, plus the point pairs 5-6, 5-12, 6-13
     (tags 0xe, 0xf, 0x10) and 5-9, 9-30 (tag 2); for other types (spider, kraken, ...) every limb except those in
     the info's +0x24/+0x28 list. A humanoid also gets a capsule test of one segment (joints at info +0x84/+0x88,
     tag 0xb, radius 2 × 0.2 × its length; `ai_obj_emit_segment_via_callback` ai 0x10058d30 ->
     `ai_segment_near_test_store_start` ai 0x10035500). The joints are placed on the ground under the body
     (`ai_body_compute_joint_positions_on_ground` ai 0x10033f40: ground height at the body's position, legs fitted to
     the ground under them), the weapon on the attacker's. The touched segment's tag is the part passed on; on a hit
     the world interface (0x10085acc) vtbl +0x1c gets the contact point, attacker, target and part (that this is the
     game's 0x52ef30 -> 0x45c8cc is inferred from the argument shape, not traced).
   - **Three sweeps.** `ai_obj_test_path_blocked` runs the query up to three times and stops at the first touch: the
     weapon (points 29-30); for a humanoid the arm (5-9, shoulder to hand); then the line from the weapon's tip to the
     shoulder (29-5). Triangles (B last, B now, A last) and (A last, A now, B now). The first and third are full blows.
     The arm's touch ends the swing but hurts nobody and makes no sound: `combat_handle_weapon_contact` wants the
     weapon's part on one side. There is no reach, arc or slack test: a swing that touches nothing misses.
   - **The pose that is swept** is the drawn one: every point turned by heading + **root channel 1 at the frame**
     (`ai_obj_update_cached_pose` ai 0x100023e0 -> `ai_obj_angle_0_2pi` ai 0x10054700, added by
     `ai_body_compute_joint_positions_on_ground`). The clips keep the hips square to their own yaw, which runs to 1.7 rad
     in an attack (STAFF ATM1: 1.35 at its hit frame); it is this turn that brings the blade onto the target.
   - **The recoil.** After any contact (weapon, arm or block) the end-of-tick pass ai 0x10053570 replaces the clip by the
     part played so far, reversed (+0x154; Info.txt's 4th / 5th numbers, default 1): the attack plays back to its first
     frame and is no longer an attack. A miss and a dodged blow play out.
   - **The answered blow.** `ai_task_try_start_synced_response_anim (ai 0x10028970)` sets the attacker's +0x178 (a block)
     or +0x17c (a dodge); both switch the sweep off. A dodged swing plays out touching nobody. For a blocked one
     `ai_entity_process_timed_events (ai 0x10053b90)` reports weapon against weapon at the hit frame (+0x38): the clash
     below, then the recoil (A4).
   - **The push.** Any contact (the arm's too, whatever becomes of the blow) shifts the struck person's upper body along the
     sweep: +0x100..+0x108 = 0.01 x the speed of the middle of what touched it, in units per second of clip time
     (+0x144 frames / 120), +0xfc = 1; a new contact replaces it. Humanoids only (body type +0x28). Each tick
     `misc_vec3_div_by_pow_and_update` (ai 0x10002660) divides it by 2^dt: half is left after a second.
     `ai_body_compute_joint_positions_on_ground` adds it to the points that the glance also turns (0x1007e250: head,
     arms, held weapons). Interface slot 0x338 would set it from the game; no code in the exe uses that slot, so arrows and
     spells push nobody. Rebuild: `CombatSystem.Push`, `HeroAnimator.Push`, `HitPushTests`; a broadsword's low swing
     gives about 22 units.
   - So **shape and height come from the geometry alone**: a spider's segments lie within ~140 units of the ground,
     so only a blade sweeping that low touches it; a person higher up a slope has its segments lifted by the ground
     difference, so a low swing passes under it. No move choice by target height was found: NPCs play their macro
     lists (A7), and the `height=` ranges of `mcap/KEYWORDS.TXT` (`ai_parse_height_block_selector_token`
     ai 0x1001d5c0: all ±1000, normal ±100, low -1000..-100, high 100..1000) belong to the defence table, where every
     entry is `height=all`.
   - If both parts are weapon parts, it is a clash: no damage and no wear; 5..9 sparks at the attacker's weapon tip
     (0x45cd04 -> 0x4664ac) and a sound by the two held classes (`snd_3d_play_weapon_clash_at_obj` 0x4645a8): both 0..2
     0x265 + rand 9, both 3..5 0x277 + rand 8, mixed 0x26e + rand 5; none when a weapon has no class.
4. **Finding the damage record.** `spell_dispatch_matching_def (0x45ca8c)` looks for the move record with the
   attacker's weapon class, strike index and held item. Its handler, usually `combat_apply_move_table_damage
   (0x415a0c)`, applies the damage (A5).

### A1b. Target, contact, facing, spacing

- **Target** (`g_target_obj_id` 0x6b80d8). A click on a person selects it; a click on the current target uses the
  HUD's selected slot on it (`ui_handle_world_mouse_click` 0x58a820). Keys (`combat_target_poll_keys` 0x463920,
  bindings 0x202f5f4/5fc/5f7/5f9, the arrows): Up the nearest living non-friendly person within
  `g_terrain_fade_radius_max` (`combat_target_select_nearest_enemy` 0x463fc0), Down clears, Left / Right step
  through the candidates sorted by bearing (qsort compare 0x4555d0), wrapping, only when a target exists. Every
  frame `fx_update_frame_effects` (0x4dd420) drops a target with hp <= 0 or beyond the fade radius.
- **Who can be a target: alignment.** "Friendly" is the npc info record's +0x18: `AddCharacter` copies the cinfo
  profile's +0x24 (the second number after the portrait; `CScriptCharInitMan::AddChar` 0x675460), the script
  command `SetGoodBad <person> good|bad` changes it (`npc_set_alignment_by_name` 0x5f6588). 1 = good: never
  selected by the keys, and the cursor over it is the talk cursor (mode 5: a click queues its name for the
  conversation scripts); 0 = bad: the keys select it and the cursor is the sword (mode 2: a click targets it, a
  click on the target uses the selected HUD slot) (`ui_update_hover_cursor_and_tooltip` 0x555140). In cinfo.dat 105
  profiles are bad (all brigands, undead, guards of the mines/fay) and 90 good (citizens, Hwell_Guard, ...). The
  red-rings cursor (mode 10) is only for a spell/action waiting for its target (0x2a98750).
- **HUD** (`hud_update_bars` 0x4234b0, `hud_draw_target_name` 0x422590): the right-hand pair of frames mirrors the
  player's hp/mana pair; the lower one is the target's **hp** bar (same fill as the player's hp), the upper one holds
  the target's name. There is **no target mana bar and no portrait**. The name is `npc_get_name` (0x44d064): the
  person's cinfo archetype, then its name id (cinfo token 3, profile +4) when the profile's known flag +0x10 (a
  copy of cinfo token 5, +0xc) is set, else its title id (+8), read from `<l>_cinfo.uni` ("Brigand" for
  Mbrigand_Wuss: flag 1, both ids ukn031; Allis Ham flag 0 shows her title "Ferryman" until the flag changes).
- **Target marker** (`misc_record36_emit_for_actor_in_current_cell` 0x4f99a0, `misc_record36_emit_square_around_obj_pos`
  0x4636c4 / `_b` 0x463784): an animated ring decal on the ground, the actor's feet position ±0x50 (160×160 units),
  split at the 256-unit terrain cells and laid on the terrain height (`misc_record36_emit_terrain_edge_split_at_cell`
  0x468f70, shade = `terrain_cell_shade_distance_faded`, so it fades with the world), drawn with
  `gfx_emit_textured_quad`, depth arg 0.0. Texture page **0x55** (`tpage85`), 64×64 frames, 4 per row
  (`map_edit_tile_uv_tables_init` 0x685c60): table 0x3556384 = rows 0–1 (**red**), 0x35564a4 = rows 2–3 (**green**).
  Frame = (int) phase 0x35590f8, advanced by 0.2 per 30 ms tick (0x3686790) while a target exists and wrapped at 8
  (`fx_update_frame_effects` 0x4dd420): 1.2 s per loop. Colour rule: an actor that equals the renderer's answer for
  the player (vtable +0x1a4 on the player's render handle: the player's combat opponent) gets the **red** ring, else
  the target gets the **green** ring; anyone else gets the ordinary blob shadow
  (`misc_record36_emit_random_edge_split_around_obj` 0x508b94). So the marker follows the target for any person,
  peaceful ones included; red marks the renderer-linked person (+0x1a4); interpreting that as fighting the hero needs controller context. Blending: the page is black-keyed
  glow art (added).
- **Contact.** `combat_handle_weapon_contact` (0x45c8cc) gets part pairs (object + part on each side) from the
  supplied contact records and does not read the selected target. The ordinary pairs come from the swept segment
  test of A1.3, which visits every body in the cells under the sweep, so non-targets can be hit, one body per blow. The
  side filter: the +0x30 value-4 bit is the alignment, set from the game interface's vtbl +0xec =
  `npc_info_get_alignment_by_obj_stdcall` (0x531520, npc info +0x18) when the AI body is created (ai 0x100040c0)
  and again on `SetGoodBad` (0x5f6588 -> renderer +0x27c -> `ai_actor_refresh_flag4_from_host` ai 0x1000b6d0). Two
  persons of one side never touch each other; the hero touches and is touched by anyone, good persons included.
  Weapon-on-weapon is a clash.
- **Facing.** `ai_obj_install_face_target_anim_sequence` (ai 0x10001240) queues a face-the-target angle record
  before the action (field 0.31412598, likely its rate, units not traced); `obj_face_target_then_forward`
  (0x4175cc) for the hero. `<turn>a,clip` (ai 0x100395b0) is a fixed heading offset -a applied to the clip.
- **Spacing (original).** The traced shared routines use one combat approach distance; a universal claim about all controllers is **UNVERIFIED**. The
  approach range is one global float, the "target combat distance" at `[ai 0x10085524]+0x50`, set to **407.0** by
  `ai_load_character_type_data` (ai 0x1003e3f0) after the ctype files load (ai console: `checkcombat <name>` prints
  "target combat distance is: %f", `scd <float>` sets it; `ai_console_execute_command` ai 0x1000e970). Users:
  `ai_check_attack_approach_clear` (ai 0x10024090) and `ai_task_step_approach_target_choose_move` (ai 0x10024360)
  in these traced shared routines head for the point 407 short of the target when farther than 407 + 15, then test each move's end offset
  (rotated by the heading) and pick a move that fits; `ai_goal_check_approach_slot_reachable` (ai 0x10025d40),
  `ai_vtbl_1007d26c_slot_6_plan_approach_to_point` (ai 0x10026080), `ai_group_entry_rebuild_state`
  (ai 0x100273b0) and `ai_nav_find_clear_approach_pose` (ai 0x10027c50) use it (half of it for slot offsets
  around the target). mcap/<type>/ctype.txt (male, female, spider, girl, kraken, tentacle) only carries
  maxfootmovement / maxfilteroffset / maxstepoffset / haswalks / hasstances / ishumanoid; cinfo.dat has no
  distance field (its nine `-1 Offensive 0 0 0` slots are the ability picks of
  `ai_task_pick_ability_healing_offensive_defensive` ai 0x1002bfb0). What differs per enemy is the script
  control it runs: `MeleeAttack` / `MeleeAttackBlands` (approach and fight), `StaticMeleeAttack` /
  `StaticMeleeAttackBlands` (fight in place), `AttackDemo2`, `Engage`, `EngagePoint`,
  `RestrictedWanderButAttackOnSight` (`script_handler_person_control_commands` 0x5c4130 -> ai interface methods
  +0x2d4 / +0x2e8 / +0x358 / ...); the per-control approach code is not traced beyond the shared 407 range. One
  group/boss controller (`ai_vtbl_1007e01c_slot_4_pick_request_by_target_distance` ai 0x1002dcf0) uses its own
  bands: < 130 close-contact hook, 800..1800 close in, < 700 circle (8 sectors), 730..2200 attack/regroup. Its
  slot loop gives tasks to persons named base + '0'..'7', the naming `placekraken` uses (0x5c4130), so it is the
  kraken / tentacle group controller, not a general boss controller.
  Body radius: `obj_point_in_body_cylinder` (0x57ee58) 50, placement radius 50.
- **How the original spaces and lands a melee move (traced 2026-11-02).** Hero and NPCs use the same objects, and no
  step depends on the weapon:
  1. *Who builds the move list.* The hero's click or combo slot calls AI vtbl+0x19c
     (`ai_obj_replace_slot_130_with_copied_arrays` ai 0x1000af80), which puts a new 0x80-byte object
     (`ai_object_reset_defaults`) at actor +0x130. The NPC attack controllers build the same 0x80-byte objects:
     AttackDemo / AttackDemo2 go through interface +0x124 / +0x128 (0x5c4130; AttackDemo2 is ai 0x10004f50) and
     MeleeAttack through +0x2d4 (ai 0x100062e0); StaticMeleeAttack is +0x2e8 (docs/mechanics/person-control.md).
     Bishop Mortan gets this from `AttackDemo2 BISHOP` (stemple.s:155). His dedicated `ai_bishop_mortan_think`
     (ai 0x1001e570) is not what the script installs (docs/research/mortan-combat.md).
  2. *Each move* is an attack action (kind 55, vtable 0x1007de4c). Its condition object comes from
     `ai_obj_evaluate_condition` (ai 0x10029590) and `ai_group_entry_rebuild_state` (ai 0x100273b0). That object is
     vtable 0x1007dcb0, with desired range +0xc = `[0x10085524]+0x50` (407) and heading offset +0x10 = −(stance record
     +4, the angle.txt angle). `ai_check_attack_approach_clear` (ai 0x10024090) tests it. Beyond 407 + 15 (0x1007dd10)
     the actor must stand at the point 407 short of the target. Inside 422 the point is the actor's own position, so
     only the alignment to bearing + angle is checked (`ai_target_close_and_aligned`). In face-only mode (+0x10 set,
     `ai_action55_update_build_approach_step_lists` ai 0x10029940) the target must be within 440 (dist² <= 193600).
     A failed sub-action walks back to within 400 and retries (`ai_action55_step_retry_after_approach` ai 0x10029150).
  3. *Approach steps* (vtable slot 6, `ai_task_step_approach_target_choose_move` ai 0x10024360). This step picks
     the stance's own step moves, not the attack. The list is ctype record +0x20[agent +0x15c], +0x20/+0x28. For each
     move it rotates the end offset (root channels 0/2, last frame minus first, × scale +0x1c) by the heading, tests
     the offset for collisions, and scores the end point against "407 from the target at bearing + angle" (scorer
     vtable +0xc; ×2.5 penalty when blocked, 0x1007dd14). The best-scoring move plays. So "pick a move that fits"
     means step moves that bring the actor to 407. The attack is never picked by its reach.
  4. *Hold-distance aim* (the same object's slot 9, `ai_cond_face_target_entry_and_hold_distance` ai 0x10024ea0).
     `ai_obj_select_next_motion` (ai 0x10055440) runs controller +0x24 whenever a clip is installed. The anchor is
     the actor's position plus the root travel left to the clip's last frame (`ai_compute_anchor_point`
     ai 0x10057380). The callback adds a local offset (+0x188/+0x18c, clamped to +0x34 / +0x38;
     `ai_world_to_local_point` ai 0x10057d40, spread over the clip by `ai_ctor_rotated_offset` ai 0x10046c10) that
     moves this anchor to 407 from the target's anchor. It also turns the actor to bearing + angle (+0x184). Attack
     clips end about where they started, so the actor springs in with the clip's root step and returns to about 407.
  5. *Contact.* Two paths, neither with a reach test against 407:
     - `ai_obj_update_frame_sweep_hit` (ai 0x10002490) sweeps, inside the frame's action window, the actor's selected
       joint pair (`ai_get_selected_joint_pair_positions` ai 0x100585e0) from the last tick to this one, as two
       triangles, against the map cells (`ai_obj_test_path_blocked` ai 0x10035ac0, mode 0xc). The pair reaches the
       sweep through the weapon wrapper (`ai_child_query_vec3_extend_ends_1d_1e_by_length` ai 0x10049600, vtable
       0x1007eb10). `ai_obj_build_wrapper_chain` (ai 0x10054f60) installs that wrapper for every type except 2. With
       actor +0x20 / +0x24 (`ai_obj_init_anim_slots_and_rebuild_pathfind` ai 0x100531d0) it sets point 30 = grip and
       point 29 = grip + **160** × blade direction, or −185 .. +265 for a class 3 weapon (staff). So the swept blade
       is 160 units for every non-staff weapon, whatever the held model's size (knife 27, mace 70, broadsword 184).
     - The answered blow (A1.3, A4): no geometry; the weapons meet at the hit frame, or nothing does.
  So the original holds 407 for every weapon and character type in these paths. The hit lands because the move's
  root step carries a 160-unit (staff 265) contact segment onto the body, or because the defender's response
  accepts it. Not traced: the scorer's formula, the values the other controllers put into +0x184..+0x18c, the
  0x80 object's own tick, and the body shape the triangle sweep is tested against (the cell callback).
- **Stance angle and attack steps.** mcap/<type>/<SET>/angle.txt holds the stance's angle: COMB1 `angle=1.15`,
  COMB2 `angle=0.78`. Attack clips' root tracks step diagonally: knife DAHR1 reaches forward 177 / right 225 by
  frame ~150 and is back within ~10 of the start at the end; across the COMB1/COMB2 moves the step leaves at
  atan2(right, forward) ≈ 0.6..1.0 rad right of the heading, which, less the clip's Derive `<turn>a` (DAHR1 0.42,
  AHR2 0.07, AUR1 0.16), matches the stance angle. ai.dll applies a clip's root (channels 0 forward and 2 right)
  rotated by the heading held since the clip started, and changes the heading only at clip boundaries
  (`ai_entity_apply_root_motion` ai 0x100543c0, `ai_obj_advance_anim_and_root_motion` ai 0x10053f00; animation.md
  A4). **Stance heading = bearing to the target + angle** (ai.dll: the stance record's +4 from `ai_group_get_value_at`
  ai 0x1005a7b0 is added to the target bearing in `ai_goal_check_approach_slot_reachable` 0x10025d40, the approach
  planner 0x10026080, and fed as the face-target turn +0x184 by `ai_action_apply_path_pose_to_head_global` 0x1002ac30;
  the approach checks 0x10027170/0x100284f0/0x10029940 test |bearing - heading + angle| against 0.52/0.26/0.63 rad).
  Heading convention (sin h, cos h), +x right of heading = (-cos h, sin h), as the rebuild's. The Derive `<turn>a`
  then yaws the whole attack clip a constant -a (animation.md A2.4), which carries the step and the blade from the
  stance heading onto the target. Before 2026-10-23 the rebuild dropped `<turn>`, so every COMB1/COMB2 attack
  played 0.07..0.52 rad (knife 0.42) left of the target: knife blades missed by 70..290 units
  (`HeroFacingTests` sweep: now 9..72 for DAHR1..DATH1, from all 8 approach angles, any start heading/camera yaw). The rebuild faces left of the target, and each attack's step
  carries it diagonally in at the target and back. After a clip is installed, `ai_obj_select_next_motion`
  (ai 0x10055440) lets the controllers add a turn (+0x184, clamped to ±+0x3c, spread by `ai_source_cursor_ctor`)
  and an offset (+0x188/+0x18c, clamped to +0x34; `ai_ctor_rotated_offset` 0x10046c10 redistributes it over the
  clip) to aim the move; their values per controller are not traced. The move chooser
  (`ai_task_step_approach_target_choose_move` ai 0x10024360) tests each candidate's end offset (root channels 0 and
  2 at the last frame, scaled by the actor scale +0x1c, rotated by the heading) for collisions.
- **Spacing (rebuild).** As the original: hero and NPCs approach to the global combat distance **407** when farther
  than 407 + 15 and attack from there. A universal absence of per-weapon/per-type controller ranges is UNVERIFIED. The rebuild stance heading is target + angle
  (`MotionLibrary.StanceAngle`; the rebuild turns to it at FaceRate between moves and at once when a move
  starts, standing in for the face-target record). Attack clips play with root motion at a fixed heading
  (`HeroAnimator.RootFixedHeading`), and so do hit reactions; bodies block the step (`SeparateActors` after each
  animator tick, hero included). The hero's queued move waits up to 1.5 s while the hero walks in (407 + 15 ..
  407 + 400). Rebuild rule (NF-007): an idle NPC closer than 250 gives ground (90 u/s), so fighters pressed together by
  cut-short steps separate. Beyond the hysteresis a fighter walks all the way to 407 (`OutOfPlace`). Each attack and
  defence clip ends on its place again: the rest of its root travel, up to 30 units (ctype maxfilteroffset) and 0.628
  rad, is taken back evenly over the clip (`CombatSystem.PlayCombatClip`; original slot +0x24 ai 0x1002ac30 ->
  ai 0x10055440). The original does this to the place 407 / 2 from the pair's midpoint or its own slot; the rebuild uses
  407 from the opponent. Hit test: B2.
- **Spacing measured (2026-12-12, `MeleeSpacingTableTests.SpacingTable`, eriv flat ground, the ported contact).** The
  hero clicks one move with the target 520 away and walks in; the enemy (hostile, the hero passive) comes in from 600
  and plays its macro. How far the step had carried the attacker in when the blow touched, from a start at 388..402:

  | attacker | weapon | moves: step in until contact |
  |---|---|---|
  | hero | knife | DAHR1 231; DALL1 225; DAHL1 257; DATH1 207; DSOH3 197 |
  | hero | spade | AMR1 154; ALR1 misses here (its tip grazes the front of the legs) |
  | hero | club, mace | AHR2 181; ALR1 181; STL2 161; AUR1 115; SOH1 misses |
  | hero | longsword | AMR2 170; ALR1 181; DATH1 207; SBL2 181; AUR1 115 |
  | hero | waraxe | AHL1 152; AUR1 167; AML1 135; STR1 180; SBR1 165 |
  | Rundead_Mortan | lore_staff | AHL1 142; ALR2 133 |
  | Mbrigand_Hunter | club | AHR2 177..183; ALR1 180; STL2 156 |
  | Mbrigand_Wuss | knife | DAHR1 227..236; DALL1 215 |
  | Tsoldier_Infantry | scimitar | AHL1 178..186 |
  | Tsoldier_Halberdier, Esoldier_Spearsoldier | halberd | ATM1 137; AHR1 129..131 |

  Every weapon lands from 407 by its sweep alone, within a few frames of Info.txt's hit frame. COMB1 SOH1 (overhead) never
  does against someone standing: its window is 169..198 and the weapon comes down only in frames 199..210. That is the
  shipped data (an original bug, ported).
  Asset/rebuild measurement, not original contact evidence; original gameplay implications UNVERIFIED (`StepsFromTheCombatDistanceReachTheTarget`, from 407 at target + angle): closest tip to the
  target's centre over the clip / attacker's closest centre (posed without the clip's own turn, so the tips are not where the contact sweeps them):

  | weapon | moves: tip closest, body closest |
  |---|---|
  | knife | DAHR1 59/145, DALL1 84/192, DAHL1 74/206, DATH1 108/199, DSOH3 107/217 |
  | broadsword | AHR2 18/203, ALR1 69/201, AUR1 30/248, SOH1 127/237, STL2 33/247 |
  | greatsword | AHR1 30/224, ALR1 13/245, ATH1 128/281, AML1 85/266, AOS1 116/228 |
  | mace | AHR2 19/203, ALR1 30/201, STL2 84/247, AUR1 113/248, SOH1 117/237 |

  The earlier rebuild spacing (standoff = furthest in-place tip point + 30, `WeaponReach.Standoff`) is kept as an
  unused fallback.

### A2. Weapons, stances, draw

- **Weapon class** is actions.dat +0x14, set by `action_list_load` (0x40d8d0). It is not in obj.dat.

  | class value | actions.dat word | stance set (mcap/STANCES.TXT order) |
  |---|---|---|
  | 1 | M1H, dagger, F1H | COMB1 |
  | 2 | M2H | COMB2 |
  | 3 | MSL | STAFF |

- **Held item.** The held item is GameObj +0x174 (`obj_set_held_item` 0x469328). The hand slots are equipment
  slots 9 and 10. HUD rule: performing an action draws the selected item (hud-actions.md A1).
- **Draw and undraw clips.** Each set has `draw` and `undraw` clips. Info.txt marks the frame where the weapon
  changes hand: `draw draw 125` (COMB1) / `100` (COMB2, STAFF), and `undraw undraw 115 190` / `84 138`.
  Info.txt's `norm direct` / `comb2 direct` / `staff direct` lines are **stance transitions**, not idles
  (`ai_parse_stance_transition_line_add_entry`, ai 0x1003a040: draw, undraw and direct records): COMB1/norm.cc0 is
  the 92-frame direct change from COMB1 back to NORM, with a step (root +30). The rebuild's combat idle holds the
  last frame of the clip that just ended (draw, attack, dodge), as the NORM idle holds the stop clip's last frame.
- **Weapon on the skeleton.** Sword1 points29/30/31 are direction, **model origin**, and twist reference;
  point9 is the hand. STAFF's `<stafffix>` tag (`ai:0x10049770`) rebases29/30 along their raw axis by
  factors2.18/1.18. The actor wrapper (`ai:0x100531d0`, `0x10054f60`, `0x10049600`) then puts30 at
  child30-185*axis for action class3, or child30 otherwise;29 becomes child30+265*axis (class3) or
  child30+160*axis. These run before the original per-point transition blend. Special casts have no
  stafffix tag but do get the actor wrapper. The mesh's actual grip can be far from its origin:
  Staff.ob spans x80..360 world units, with the hand around x160 in casts and x255 in attacks;
  knife/sword handles use negative x. obj.dat +0xf0/+0xf4 are effect parameters (`game:0x56250c`),
  not grip lengths. See [the traced chain and mesh tests](../research/mortan-combat.md#staff-attachment-corrected-2026-10-24).
- **Held item model** (`gfx_draw_actor_held_item_model` 0x41c91c, called by the sword1 part with a = 29 tip,
  b = 30 base, c = 31 up): axis = tip - base, up = (c - base) orthogonalised, side = axis x up, all three set to
  the axis length and the vertices then multiplied by `1.0 / len` (0x6b84d0), i.e. an **orthonormal frame, model
  scale 1** on the loaded vertices (iobjs models are loaded at 0.01, `map_entity_models_load_obfile`). Layouts:
  group 5 (weapons) or charges != 0, and obj.dat +0x56 != 2: `P = base + x*axis + y*side - z*up` (blade along
  model +x, model origin at point30); otherwise `P = o + x*side + y*axis + z*up` with `o = base` (group 5 /
  charges) or `base - 20*axis/len` (0x36778a4 = 20.0). Rebuild: `HeldItemFrame`.

### A3. Moves (actions.dat 0x200..0x2b5) and clips

- **Move records.** A line has the form `START id weapon label ad0000 ... SET strike # 0 0 gate # ... END`.
  - The record binds to the obj.dat template `weapon`.
  - +0x16 is the strike index.
  - +0x20 is the gate. The HUD removes a move when the hero's effective combat attribute (+0x28) is below it
    (hud-actions.md A2). A gate of 9999 means NPC only, and those moves have hidden "#" labels.
- **Strike index.** The strike index is the position of the line among the attack lines of
  `mcap/male/<SET>/Info.txt`, in file order (`ai_parse_anim_action_line_add_entry` ai 0x1003cba0). Attack lines
  are those whose action word starts with swing, overhead, lunge or uppercut, or is `unblockable`. The
  `/strike N` comments agree with this order but are not parsed.
- **Info.txt fields.** An attack line is `clip word a b hit`:
  - `a..b` is the action window, used for defence timing.
  - `hit` is the hit frame. When it is missing, it defaults to `(a+b)/2`.
  - All frames are at 120 per second.
- **COMB1 attack lines.** COMB2 and STAFF are in the files.
  - Strikes 0..14: AHL1 swinghl 88 169 97, AHR2, ALL1, ALR1, AML2, AMR2, AOS6, ATH3, AUL2, AUR1, SBL2, SBR1,
    SOH1, STL2, STR1.
  - Strikes 15..26 are the dagger set: DAHL1 swinghl_ob 127 148 133, **DAHR1 108 134 118** (strike 16),
    **DALL1 123 146 124** (strike 17), DALR2 (18), DAML1, DAMR2, DAOS2, DATH1, DATM1 (23), DAUL2, DAUR1, DSOH3.
  - Strikes 27 and 28: AHLex3, AOSex1. Strikes 29 and 30: SGD1, SPW1 (unblockable).
- **Damage.** `data/dam.dat` row `id - 0x200` is `weapon damage f1 f2 f3`.

| weapon | moves (id: clip, gate, damage) |
|---|---|
| knife (the hero's starting weapon) | 542 DAHR1 g0 5; 543 DALL1 g0 6; 544 DAHL1 g10 8; 545 DATH1 g11 12; 546 DSOH3 g13 15 |
| shortsword | 586 AHL1 g0 15; 587 ALL1 g13 30; 588 DATM1 g14 35; 589 AUR1 g15 40; 590 AOS6 g17 50 |
| longsword | 547..551: strikes 5/3/22/10/9, gates 0/18/19/20/22, damage 25/40/50/60/85 |

- **Speed.** ai:0x10055440 sets an attack clip's rate to `0.8 + 0.25 * (ramp(combat) + ramp(speed))`, ramp(v) =
  (v - 10) / 60 within 0..1 (interface +0x140 speed, +0x144 combat), then the Speed < 10 slowdown of
  ai:0x10053f00 and the cap 2.0 (`GaitMeasure.Rate`). Other clips take `1 + 0.5 * ramp(speed)`. Ported
  (`Fighter.AttackRate`); until 2026-12-12 the rebuild used the second for attacks too, 1.25 times too fast for a
  novice. The AI clock runs 1.5 times real time (movement.md A5).

### A4. Defences

- Info.txt also lists blocks and dodges per set, for example `DHL1 blockhl 37 70`, `DMD1 dodgebackm 50 83` and
  `DOD1 dodgeleft`.
- `mcap/KEYWORDS.TXT` maps each attack word to the defences that counter it. `_ob` attacks can only be blocked,
  `_od` attacks can only be dodged, and `unblockable` cannot be countered. The defender's AI picks the
  counter.
- **Who and when** (`ai_task_try_start_synced_response_anim` ai 0x10028970, from the attack order's slot +0x20 ai
  0x1002ac10). Everybody who is in an attack order of his own, **the hero too, without any input**: there is no block
  key, and a hero who has not attacked does not defend himself. One try when a move of the order ends; once the list is
  done (the hero's single click, a combo without a loop) one try per AI sub-step while he stands in his place, until
  another order replaces it. Never during his own attack, on the way in or before his first move has ended. Only against
  his own opponent, and only while that one fights him.
- **Chance.** Nothing happens when `1 - min(1, combat / 70) > rand`: a person of combat 7 tries one time in ten, one of
  70 always.
- **Which clip.** The stance set's lines whose word KEYWORDS.TXT lists under the attack's word and whose start frame can
  still be reached by the attack's hit frame at the rate `0.9 + 0.25 * (ramp(combat) + ramp(speed))`; one of them at
  random, held at frame 0 so that the two frames meet. Spiders and the other non-humanoids have none.
- **Effect.** A `dodge*` word: the swing touches nobody. Any other: the clash of A1.3 and the attacker recoils. No
  damage, no weapon wear, no stamina (there is none).
- The sub-step is one per drawn frame, so in the original the idle tries, and with them the chance to defend, grow with
  the frame rate. Ported as one per 60 Hz tick (`CombatSystem.DefendBetweenMoves`, `TryDefend`, `Clash`).

### A5. Damage (exact)

`trunc` rounds toward zero. `rand` is MSVC rand(), 0..32767. The ordinary living-target damage calculation with bypass flag 0x3557ba4 clear makes five rand calls, in this order (sounds/reactions/death may draw more). Dead targets return before armour calculation (0x41b4e0); with the bypass flag set 0x45ce20 returns the unmitigated damage without its four draws:

```
base  = dam.dat damage of the move (+20 for a "pick" against kind-4 targets; integer-halved for lilith before condition scaling)
r     = weapon cond / template max cond (NaN or > 1 -> 1, < 0 -> 0)
dmg   = trunc(r*base*0.5 + base*0.5)
total = dmg + trunc(rand1 * rating(attacker strength attr[5]) / 32768)                       // 0x41ad94
d     = total - trunc(rand2 * rating(target speed attr[6]) / 32768)                          // 0x466154
for channel k = 0..2 with share f_k (float32 from dam.dat) and the target's armour level L and resist r_k
  of the hit kind:
  b_k = r_k * L * 0.5;  c_k = max(0, f_k*d - trunc(rand_{3+k} * trunc(b_k) / 32768) - b_k)
hp loss = trunc(c0 + c1 + c2)                                                                 // 0x45ce20
```

- **Hit kind** comes from the body part touched (`combat_apply_damage_to_obj` 0x41b4e0): head 0, body 1,
  arms 2, legs 3.
- **Target armour.**
  - The hero uses the armour shorts +0x3c/+0x4e/+0x5e/+0x6e and the resist maxima (stats.md 1).
  - An NPC uses the 4 × (L, r0, r1, r2) at the end of its cinfo.dat record.
- **Ratings.** Rating is stats.md's table: rating(9) = 4.
- **Not in this path:** no hit chance, no criticals and no combat-rating roll.
- **Worked examples** (tests `CombatTests`):
  - **Shortsword 587**, every rand 16384, target without armour: total = 32, d = 30. The sum
    0.7f·30 + 0.2f·30 + 0.1f·30 = 29.9999998 gives **29**. A double-only port gives 30.
  - **Knife 542**, full condition, strength/speed 9, rand1 = 32767, rand2 = 0, rand3..5 = 16384, target L 10 with r = (0.5, 0.6, 0.2): total = 8, d = 8.
    c = 1.3 + 0 + 1.4, so the loss is **2**.
- **Wear.**
  - The hero's weapon loses `|total| - |loss|` condition (0x4693fc).
  - The hero's armour loses D = `|d| - |loss|` (0x46945c):
    - The robe (slot 0) always takes 2D/20.
    - The rest depends on the hit kind: head (slot 1) 18D/20; chest (slot 3) 18D/20; arms and hands (slots 6
      and 7) 9D/20 each; legs and feet (slots 5 and 8) 9D/20 each.
    - An item already at zero condition returns without wear or breaking. A previously nonzero condition reduced to <=0 breaks (0x53918c); each armour-slot integer division truncates separately.
- **Archetype bonus.** After the normal hit, some moves' callbacks deal another 50 hp that skip the armour (flag
  0x3557ba4, `combat_apply_damage_at_obj` 0x45b3f8) when the struck person's archetype has a flag set. Actions
  562..575 (0x232..0x23f, 0x40b410..0x40b9c0) test archetype +0x44 (`cinfo` int 9) and credit a hero kill (0x3557b1c).
  Bloodmaster's 595..598 (0x253..0x256, 0x40bdc0..0x40bee0) test +0x3c (int 7). Only `Bvampire_Lightstealer` has
  +0x3c: his armour 5000 stops every blow, so the bonus is the only way Bane and then the hero hurt him
  (`CombatSystem.ArchetypeBonusHit`; missing until playtest 2026-11-03).

### A6. Reactions, death, sounds

- **Exceptions and attribution (0x45e1ac, 0x41b4e0).** Player flags &2 and archetype death_type 3
  return before HP changes. HP application is bracketed by player-kill global 0x3557b1c;
  player-attributed kills call `npc_apply_amount_by_info_flag` (XP), and destiny deaths call
  `ui_destiny_character_killed`. The rebuild supports its developer invulnerability guard but also honours death_type 3 immunity, but does not yet
  model the remaining attribution/XP branches. These are implementation gaps, not original omissions.
- **Characters of destiny (0x45fb54, 0x45fbe0, 0x456650).** The death of a person whose cinfo profile has +0x28 set ends
  the game, whoever dealt the blow (40 of 195 profiles at the start, the hero's among them; scripts clear it with
  ChangeProfileToNotDestiny). Letterbox, message queue emptied, interpreter abort flag 0x100, camera on the body with a slow
  roll (+0.006135 a tick), "GAME OVER" (pan214) at a quarter of the height, pan216 / pan217 (sex 0) or pan218 / pan219
  (sex 1) with the name; after 5 s pan220 waits for the left button, then noise fills the screen and the title follows.
  Rebuild (since 2026-12-29): `ScriptWorld.EssentialDeath.cs`, `EssentialDeathTests`; the hero's controls are off meanwhile, no
  saving. The screen stays until the player loads a save (F9) or opens the menu (Esc); the click and the way to the title
  are left out on purpose (2026-12-31, below). Not modelled: the hover-name colour (0x555140).
- **The red drops when the game is lost (0x456650 states 3..6, 0x456df0, 0x4573b0).** Original: the hero's own death (0x455f4c ->
  0x456450) leads to the same GAME OVER screen with pan215; after the click 639 columns run down between the letterbox bars, each
  by rate / 300 of the way a 30 ms tick; rate = 4.00 .. 13.99 at random, then six times smoothed with (1/4, 1/2, 1/4), zeros
  outside the table, so the outermost columns are the slowest. First red ones (page 71, tile at 186,146), half see-through, then
  black ones over them (page 77, 250,1), then the title. With Blood "Off" (0x357dbcc = 0) only the black ones. Seen there on
  2026-12-30 (red about 2.1 s); its 256 colours turn the tint brown and pink in places, the rebuild's does not.
  **Rebuild (NF-046, 2026-12-31):** the red drops alone, at once, when the hero or a character of destiny dies;
  the picture then stays red and the game stays there: the player knows Esc and F9. The hero's death keeps its message
  "You have died.". **Left out on purpose, not gaps:** the black drops, the click and the title after it, and the sound the original plays at game over (a switch in the
  options may bring it later). `DeathDrops`, `DeathDropsTests`.

- **Damage handling** is in `combat_apply_hp_delta_to_obj (0x45e1ac)`.
  - It calls AI vtbl+0xa4, the hit reaction. ai.dll chooses the clip (not traced). The male sets have no hit
    clips; ai.dll wobbles the body (animation.md A7).
  - A pain voice can play (A6b).
  - Blood bursts appear for blood types 1..5.
- **Death.**
  - The death cry is A6b.
  - Death dispatch depends on archetype death_type and renderer result (0x45e1ac). Type 0 result 0 selects indices 7/5, result -1/1/3 selects 0/3/4/6, result 2 selects 3/2, result 4 has its own random range, otherwise index 0. Types 1/2/4 use index 0, type 5 has a separate voice path; type 3 is immune at entry. The player uses a separate result switch (0x455f4c). The rebuild's unrestricted NORM fall1..8 is a simplification pending renderer-result support.
  - NPC death drops inventory in 0x45e1ac; the player death helper is 0x455f4c. The loot was rolled when
    the person was created (world-items.md A1).
  - The hero's death refills hp under the god flag.
- **Sounds** (wavs.dat indices):
  - Swing (`snd_play_random_weapon_sound_at_obj` 0x5a5ef4): held class 0..2 picks from 0x28f + 0..3, classes
    3..5 from 0x293 + 0..4. The class comes from obj.dat flags 0x4000..0x80000 (`obj_get_held_item_class`).
  - Hit (`snd_play_random_sound_by_held_item_and_target_kind` 0x464a18): row = group × 5 + target kind, with
    variants {8,5,7,7,5, 6,3,7,3,5, 6,4,5,5,4} from 0x215 / 0x21d / 0x222 / 0x229 / 0x230 / 0x235 / ... /
    0x261. The target kind is cinfo +0x30 mapped 0→2, 1→3, 2→4, 3→1, 4→0.
  - Clash: 0x265..0x27e.
- **Effects:** blood (A8), weapon trails (A9), damage numbers (floating-numbers.md).

### A6b. Pain and death cries

The voice is cinfo +0xb4, the token before the dead reaction ("ML", "FS", the hero's "DH1"; "#" none): the recordings in
`data/wavs/screams/<voice>/{short,long,death}/` (37 voices, 503 files; loaded by 0x6749f0). "MG" (two women) has no folder,
so they are silent. Both cries play at the person's place at volume 1 (0x5a26a0).

- **Pain** (`snd_ouch_pick_sfx_for_damage` 0x46a088, from 0x45e1ac when the person survives the loss; the hero too). The
  measure is loss / the **archetype's** full health (+0x54), not the person's own: for the hero that is always 100.

  | Loss | Chance | Recording |
  |---|---|---|
  | under 0.15 | none | |
  | 0.15 up to 0.3 | 1 in 3 | a random short one |
  | 0.3 and more | 1 in 2 | a random long one; short if the voice has no long ones |

  Who cries is put in a list (0x202f730) and does not cry again while that file still sounds (`0x584764`, each frame).
- **Death** (`misc_obj_pick_random_voice_set_entry` 0x469ef4 in 0x45e1ac, 0x455f4c for the hero): a random death recording,
  always, also over a pain cry. The number is drawn before the body drops its things.
- **Silent deaths:** archetypes with cinfo +0x34 set (the 12 skeletons; death type 0) fall to pieces: `fx_spawn_hit_effects`
  (0x45ff3c) returns 4 or 0 before it looks at anything else, and those two results have no voice. The three death
  recordings of their voice "SK" are therefore never heard from them. With the Blood option on "Gore" a person who loses the
  head (result 0) is silent too; the rebuild has no bodies in pieces, so there everybody else is heard.
- KillC and RemoveC make no cry.

Rebuild: `CombatCries.cs`, `VoiceSets.cs`, `CryTests`. Without sound no number is drawn.

### A7. NPCs: archetype, macro, attack on sight

- **cinfo.dat** (`char_profile_load_from_stream` 0x644650): after the model, prefix and portrait come:
  - 11 ints. +0x30 is the material kind.
  - 6 numbers. +0x54 is max HP; +0x58 is current HP (0x613ff0).
  - The held weapon, then +0x68 (knife **30**; weapon's condition percent: the created item's ushort condition is scaled by +0x68 * 0.01 and truncated (0x536b1c)).
  - **The macro** (+0x6c), then +0x70 (the first kit list's condition percent, world-items.md A1), the loot pairs
    and behaviour records.
  - 5 ints (10 each: strength +0xa0, combat +0xa4, speed +0xa8, health +0xac, magic +0xb0; copied to the
    GameObj at spawn, 0x613ff0), 2 strings and 5 floats.
  - 4 × armour (L, r0, r1, r2).
- **Macros** (`script/macros.s`): `AddMacroEntryLoop M_WKNIFE 542` + `AddMacroEntry M_WKNIFE 543` is the NPC's
  attack sequence (542, 543, 542, ...). It is sent through the same queue call as the hero's combos.
- **A macro row brings its own weapon.** AttackDemo2 & co. (ai 0x10004f50) read the rows through host +0x184
  (`ai_builtin_iface_slot_97_get_char_macro_slot_action` 0x533f30): a weapon move (spell def kind bit 1) names its
  own item, with need_item set. The sequence player (ai 0x1004ecf0) skips a row whose item the person does not carry
  (host +0x118, 0x532170) and, starting one, puts that item in hand (host +0x114, 0x532150 ->
  `obj_set_effect_from_inventory_ref` 0x53534c, which searches the backpack, then its bags). So an archetype with no
  held weapon (`#`) fights with the macro's weapon from its backpack: Lilith (M_MESS4 572/573, mess4), Gargos2,
  Skorn, Chant, Renya, Bart, Will, the assassins, Circe, the Thar swordsman. `DrawSword <person>` (0x544214) only
  re-applies a held item already set, so it arms nobody. Rebuild: `CombatSystem.TakeMacroWeapon`, when the person is
  about to draw for its next row; the item stays listed in `Carried` (the original's +0x174 points into the backpack).
- **Eriv's brigand.** chars.s has `AddCharacter ER_BRIG_2 mbrigand_wuss`. eriv.s then runs:
  - `PlaceC ER_BRIG_2 pER_BRIG_2` and `AwardOb ER_BRIG_2 brignote`
  - `WaitUntilDamaged`
  - `AddFilter ... CompletesOnSightOfPlayer` and `AddControl ER_BRIG_2 FILTER timeout 3 setscriptflagcontrol
    gg_BrigSeesPlayer`, which sets a flag that starts the vignette `ErivBrigand2Attack` ("More scum for the
    mines")
  - `AddControl ER_BRIG_2 RestrictedWanderButAttackOnSight`

  The brigand has 15 hp, a knife, no armour and loot of gold 4 and apple 2.
- Shared approach distance is traced as 407 (+15); the sight rule is in person-control.md C; controller-specific pauses remain **not traced**. Leads:
  `ai_vtbl_1007e01c_slot_4_pick_request_by_target_distance` (ai 0x1002dcf0) and
  `slot_6_queue_s328_action_on_cooldown` (ai 0x1002e190).

### A8. Blood

- **How much.** One burst for each full fifth of the person's own full health that the blow takes: trunc(loss / (hp_max x 0.2)),
  the constant a double (0x367b758, 0x367bad0). On "Normal" that is halved, rounded down; then at most 5. So on Normal a blow
  under 40% of the full health draws nothing.
- **Which.** The blood type is cinfo +0x2c (`Ints[3]`; GameObj +0x39, 0x613ff0):

  | Type | Who | Burst | Art (30x30 on page 91, type 1 32x32 on page 88) |
  |---|---|---|---|
  | 0 | Lightstealer, three corpses | none | |
  | 1 | most men and women | large | (128,64) red; option Off: **small**, 0x3557a64 (65,193) brown splinters |
  | 2 | zombies, spiders, the Kraken | large | 0x3557a88 (97,193) green |
  | 3 | demons | large | 0x3557aac (129,193) black |
  | 4 | the 12 skeletons | small | 0x3557ad0 (161,193) |
  | 5 | statues, golems | large | 0x3557af4 (193,193) |

  **The art of 4 and 5 is an original mistake, kept:** bone and stone splinters are painted at (129,225) and (161,225), but the
  records (filled at 0x68591c, 0x68593f) name (161,193) and (193,193), where two skulls lie. Skeletons and statues throw
  pieces of those pictures.
- **The option** (0x357dbcc) is the first number of soul.opt (0x6b80ec): 0 Off, 1 Normal (the default in `.data`), 2 Gore; the
  options screen (0x447020) steps through them; copied by 0x41e900 and 0x4204f0. "Off" only changes type 1; the other types
  bleed on, and unhalved.
- **Who and when.** 0x45e1ac draws it when the person survives. A last blow goes through 0x45fe8c to `fx_spawn_hit_effects`
  (0x45ff3c), same numbers, but not for bodies that are no humans (ctype.txt `ishumanoid` 0: spiders, the Kraken) and not for
  archetypes that fall to pieces (cinfo +0x34, the skeletons). Never the hero.
- **Only from a blow:** the damage call must bring a place and a movement. Those do: weapons (the middle of the blade's two
  ends, now - last, per second of clip time: ai 0x10002490), the flaming weapon, arrows, bolts, missile spells, bees, beetles,
  the wave, the scorch strip, lava, frost, the elemental glyph. Area blasts, bombs, poison, scripts and the Kraken's slam
  pass none (0x457f28, 0x459448, 0x459c48, 0x45a438, 0x45ac40, 0x45b3f8, 0x480ce8, 0x5b38f8).
- **Large burst** (`fx_pool10k_spawn_burst` 0x45ec3c): one drop flying **back against the blow** (- movement + -2..2 an axis, at
  most 32 a unit; size 10..24) and 10 around it (+-32, speed -4..4, size below the first's), gravity -2. The first leaves a
  drop behind each update (0x4f66c0, gravity -1). Every one marks the ground (0x4f5c60): 1.5 x its size, growing for 50
  units, then shrinking away.
- **Small burst** (`_burst_small` 0x45f3cc): the same with size 5..14 and 20 drops; no trail, no marks.

Rebuild: `CombatBlood.cs` (`SpillBlood`, one line in `Damage`), `Blow.cs`, `BloodParticles.cs`, `BloodArt.cs`;
`CombatSystem.Blood` follows `GameSettings.Blood` each frame. The Hex stake's burst (deaths-recollection.md) shares the code.
**Not ported:** the pieces of a skeleton, and what "Gore" adds to a last blow (severed limbs, fountains: the rest of 0x45ff3c).
Differences: the drops are not lit by the light grid; the first drop's trail follows the 60 Hz tick (original: each frame).

### A9. Weapon trails

- **When.** ai.dll puts the events "B<action>" at the start and "E<action>" at the end of every weapon move's clip
  (ai 0x1002b140, 0x10029940, fired by 0x10053b90; an interrupted clip still fires its E, 0x100541a0). The game's handler
  (0x530b10 -> `spell_play_cast_effects_from_str` 0x4180c0) turns B into `fx_actor_enable_weapon_trail` (0x41baa4) and E into
  `ai_entry_remove_by_id` (0x68a330); death and level load remove it too. So the trail lives for the whole attack, for the hero
  and for everybody else.
- **What.** obj.dat +0xec picture, +0xf0 / +0xf4 the stretch of the weapon limb (points 30 -> 29) it covers (0x56250c;
  `ItemDef.IntEC`, `FloatF0`, `FloatF4`). The table holds 50 (0x2094a9c, 0x244 bytes each).

  | Picture (page 72, 127x31 at ((n & 1) x 128, n / 2 x 32)) | Weapons |
  |---|---|
  | -1 none | bows, crossbows, the spade |
  | 0 orange | club |
  | 1 white edge | spears, halberd |
  | 2 two white edges | staffs (0.2 to 0.8) |
  | 3 blue | toothsword |
  | 4 white | most swords (0.1 to the tip), axes, hammers, the mace (their heads only) |
  | 5 red | firesword, blooddrinker; every item without an entry of its own (0 to 1) |
  | 6 green | plaguemace, plastic_sword |
  | 7 pale violet | acrimon, katana, fayrapier, execblade, ahammer |
  | 8, 9 | bladechain, ebladechain: a ball on a chain instead, below |

- **How.** Each frame (0x4df360) the two points are noted if they moved, 20 at most. Drawn (0x4def90, 0x4df69c, 0x42c730,
  additive) are the pieces between notes younger than 0.125 s of game time (0.083 s real), one fewer than there are such
  notes; the picture is stretched over all of them, its left end at the blade.
- **Blade chains** (0x5661f4 yellow, 0x566304 blue): for 50 units a turning spiked ball (page 72, six frames of 40x40 at
  (1 + 41n, 169) or (.., 128), size 30) flies out along the weapon limb and back (0x569880), never below the ground + 1. While
  it is drawn it lays links toward the hand, one for each 60 units begun (0x569610 rings, page 91 (184,96); 0x569330 sparks, page 87
  (26n, 234)), which last one frame.
- **Their specials** (actions.dat 410 ebladechain 0x5a947c, 411 bladechain 0x5a92ac) throw the same ball, with the same links.
  The ball first swings once as in a normal attack (0x4180c0: ids above 0x199 start the weapon's trail; no other special does).
  It starts at rest in the hand (point 9) and steers to the ground at the target + 100 (0x4f65f0: each frame the speed gains
  0.01 of the way left and keeps 0.85 of itself). It passes through walls. The first living person it meets, other than the
  thrower, takes 100 (blue) or 50 (yellow) Air damage (0x5aa0c0 / 0x5a9650, 0x45923c) and the ball turns back; after 70
  units without a hit it turns back with another 70 (0x5aa930 / 0x5a9ec0). It ends when the thrower is the first body it is in,
  or when its time is up: after a hit at fighting distance (407) the rest of the 70 units is just too short for the way back.

Rebuild: `CombatTrails.cs` (one line in `StartAttack`, one in `AfterHero`), `WeaponTrail.cs`, `BladeChain.cs`,
`BladeChainParticles.cs`, `SpellRenderer.DrawTrail`; the specials `CombatChains.cs`, `ThrownChain.cs`. Differences: notes are taken at the 60 Hz tick (original: each frame), and
the hero is drawn between two ticks, so a trail can stand up to one tick beside the blade. Somebody
without a weapon would get picture 5 over the whole limb (kept, but in the rebuild nobody strikes without a weapon item).

Pictures: `sbtool shot stemple 11200 8200 1150 --melee-fx <weapon> --fx-stage swing|hit --melee-ticks <n>
[--melee-share <percent of the victim's health>] [--victim <archetype>] [--blood 0|1|2] --yaw 0 --dist 800 --pitch 25`.
The two chains' specials were compared with the running original on 2026-12-30 (same save, same clicks: same course, same
experience); the trails and the blood were not. Tests: `CombatVisualsTests`, `WeaponSpecialTests`.

## B. The rebuild

Code is in `Soulbringer.Combat`:

- `CombatMath`: A5.
- `WeaponMoves`: move id → clip, frames, damage.
- `MeleeMove`.
- `Fighter`.
- `CombatSystem`: the queue, hits, reactions, death and loot, the NPC brain and the weapon frame.

Readers: `MotionInfo` (Info.txt), `DamDat`, `MacroFile`, and the `CharacterProfile` combat fields.
Drawing: `CombatRenderer` (platform). Animation: `HeroAnimator`'s action layer (`PlayAction`, `Stance`).

### B1. What matches the original

- Move tables and Info.txt clips, frames and strike order.
- The ordinary damage formula with five calculation draws and float32 shares; the original armour-bypass flag is exposed as CombatSystem.BypassArmour.
- Weapon and armour wear, plus breaking.
- Hit frames, which fire on the first tick whose integer frame reaches the hit frame.
- The attack clip rate from combat and speed, and the 1.5 times game clock (A3).
- The weapon's contact, the recoil, blocks, dodges and clashes (A1.3, A4).
- Draw/undraw clips and hand frames; combat idle holds the final frame (rebuild choice), not a `norm` loop.
- Simplified death falls from NORM fall1..8 and inventory drops (A6).
- NPC loot rolls (rarity and gold reroll).
- Swing and hit sound tables.
- The gate on HUD moves.
- Macros.
- The eriv brigand's script chain: placement, AwardOb loot, the sight flag that starts `ErivBrigand2Attack`,
  `ISDEAD-`, and `KillC`.

### B2. Simplified or chosen by the rebuild

| topic | rebuild |
|---|---|
| hit test | ported (A1.3; `CombatSystem.TickContacts`, `BodyContact`): any living body, target or not, one per swing, never a person of the attacker's own side unless one of the two is the hero; the segments, sweeps, arm touch, recoil and clash of the original. Differences: one sweep per 60 Hz tick, where the original takes one per drawn frame; bodies are visited nearest first, the original goes by map cells; the attacker is swept without the transition from its last clip, because the rebuild walks up with the NORM gait where the original steps up in the stance; the skip list of non-humanoids (skeleton info +0x24/+0x28) is UNVERIFIED for spiders, all 26 limbs are used. Until 2026-12-12 a blade within 50 + 35 of the body axis, or anyone in a ±0.9 rad arc, was hit, at the hit frame, and the attack clips were posed without their own turn, so staffs and halberds landed only through the arc (`BlowPartTests`, `CombatDefenceTests`) |
| targeting | original model: only bad-alignment persons (`Fighter.Good` from cinfo +0x24, `CombatSystem.SetGoodBad`) are targets for clicks and arrows; cursor sword over them, talk over good ones; dropped when dead, beyond 2560 or turned good. Rebuild additions: a move used without a target takes the nearest bad person (as Up); Left/Right without a target select the nearest. `SetGoodBad person good|bad` is wired for combat fighters; peaceful-person coverage remains incomplete |
| target HUD | original: name in the upper right frame, hp bar in the lower (no target mana in the original). The name follows npc_get_name (A1b); a person without a cinfo profile shows its script id |
| target marker | only the target gets the ring (red when it is engaged = AI Attack with the hero as target, green otherwise); the original's red ring would also mark a non-target opponent. Drawn additively as an 8×8 grid on the ground height, lifted 2 units, dimmed by the distance fade (`TargetMarkerRenderer`) |
| facing | fighters with a live target turn toward it at π rad/s whenever they are not walking (also during attacks) — rebuild rate |
| spacing | the original's global combat distance 407 (+15 hysteresis) for hero and NPCs; stance heading = target + angle.txt (COMB1 1.15, COMB2 0.78); attack clips and hit reactions move the body by their root step at a fixed heading, blocked by bodies; the weapon contact segment is the original's 160 units from the grip (staff 265), not the held model; idle NPCs closer than 250 give ground (rebuild). A1b \"Spacing (rebuild)\". Console `spacing on` logs the distances |
| queue | NF-008: **1** clicked move waits; a newer click replaces it (the original keeps only the latest click). Combos replace the queue with their whole list. Q (sheathe) clears it. **Movement input** (keys or click-to-walk) clears it and cuts off a playing attack at once (an unreached hit frame does not resolve); draw/undraw, hit reactions and death are not cut (rebuild rule, `CombatSystem.HeroMoveInterrupt`; test `MovementInterruptsTheAttackQueue`) |
| hit reaction | The original's hit call (AI vtbl+0xa4 = ai 0x10006e50) only notifies the actor's controller and logs a timed "P" record: no clip, no stop. The hero therefore never plays a reaction (traps, spell barrages and blows do not lock it; `HitReactionTests`). For NPCs (rebuild) the male sets have no hit clips, and a reaction in progress is not restarted by further hits. A drawn fighter plays its set's `DMD1` (dodge back), an unarmed one NORM `steplb`. An attacker hit before its own hit frame keeps swinging. Queued moves wait for the reaction to end |
| root motion | attacks and reactions set RootMotionClip / RootFixedHeading; their root step moves the body and body separation constrains it |
| NPC AI | fights while it sees its target as in the original (2000 units ahead or 1000 all round, high terrain blocks, remembered for 15 s; ai 0x10070010 -> ai 0x1005a4e0, person-control.md C) and stops where it is when it does not. Rebuild values: draws at 900, approaches (running beyond 600) to its standoff (below), plays the next macro move with a 0.6 s pause (the original has none); it walks back to its post once the target is dead. A peaceful archetype with a weapon and a macro fights back when the hero hits it, except on a scripted walk (MoveC / MoveCDir / MoveC_1tel / Engage): the original's hit call (ai 0x10006e50) only calls slot +0x34 of the go-to task, the no-op ai 0x1000d220, so the walk goes on (dhex2 AmbushAtPentagram: Skorn flees to NEAR_EXIT; `SkornEscapeTests`) |
| held weapon | the item's .ob model at the map items' scale (0.01) in the original's frame (`HeldItemFrame`, A2). It is shown for the whole draw clip (on the back until the hand takes it), while drawn, and for the whole undraw clip (back onto the back); hidden when the undraw ends. Weapon points retain their own original transition offsets after the stafffix/weapon wrappers (animation.md A5/A6) |
| NPC stats | the archetype's base attributes, copied by `obj_spawn_npc_from_info` (0x613ff0) for every archetype: cinfo +0xa0 strength -> GameObj +0x18, +0xa8 speed -> +0x1a (+0xa4 combat -> +0x1e, +0xac health -> +0x1c, +0xb0 magic -> +0x20). The `10 10 10 10 10` before the two strings are these five; 9 is only the GameObj default (`CombatSystem.SetSpawnStats`) |
| hero death | the hero falls and the message "You have died." appears; there is no game-over flow yet. `invulnerable` (dev) blocks damage |

### B3. Queue and combos

- **Clicks.** A HUD weapon move (`HudActions.Run` → `CombatSystem.HeroUseMove`) puts the move's weapon in the
  hand and appends the move to the queue. A move above the hero's combat attribute is refused.
- **Order of play.** When the hero is idle, the queue head plays. If the weapon is not drawn, the draw clip
  plays first; a different set causes an undraw and then a draw.
- **Cutscenes.** The letterbox (`Widescreen TRUE`) leaves a drawn weapon in the hand, as in the original: 0x5eb490 only
  sets the flag 0x357dba4. The weapon goes away only where a script says `UnDrawSword` / `UnDrawSwordRemember`. Rebuild:
  the waiting moves and a running combo end there (`HeroDropOrders`). From 2026-10-23 to 2026-12-29 the rebuild sheathed
  at every letterbox, which also cut off a hero's capture right after it (Skorn's scenes in dhex2, monex, wsoul).
- **Hand-off.** Each move starts on the tick its predecessor ended (lead 0).
- **Combos.** `CombatSystem.Combos[0..9]` hold lists of move ids, edited on the combo screen
  ([combo-screen.md](combo-screen.md)); Ctrl+1..0 or a HUD sequence slot runs one (`HeroRunCombo`: needs a target,
  as the original). The console command `combo` runs a list directly. Rows that are not weapon moves (spells, items,
  arrows) wait in the same queue and are done by `HeroCastRow` when they reach its head (combo-screen.md A5b).

### B4. Controls (NF-016 Q draw/sheathe, NF-017 key remap; defaults; all bindings are data and remappable later)

| key | action | original |
|---|---|---|
| 1..5 | run HUD action slot 0..4 (weapon move → queue) | Q..T |
| F | run the selected action slot (the "default in combat" slot) | click on a target |
| Q | draw / sheathe | (automatic) |
| Ctrl+1..0 | combo slot 0..9 | 1..0 |
| E | interact (unchanged) | |
| right mouse | orbit camera (unchanged) | |

| click a person | select it as target; click the current target: run the selected slot | same |
| Up / Down / Left / Right | nearest enemy / clear / previous / next by bearing | same |

The HUD's target bar and name show the hero's selected target.

### B5. Persons in scripts

- `PlaceC` of a person whose archetype (chars.s `AddCharacter`) has a held weapon or a macro creates a fighter.
  The fighter rolls its loot once.
- `AwardOb` to a fighter adds the item to what it carries.
- `AddControl ... *AttackOnSight` makes the fighter hostile.
- `AddControl ... FILTER ... setscriptflagcontrol F` sets F when the fighter first sees the hero.
- `KillC` / `RemoveC` remove the fighter.
- `ISDEAD-<person>` is true when no living person of that name is in the level: after its death, and also when it
  was never placed or was removed (`objmgr_person_name_not_alive` 0x5f6d64).
- A level keeps its persons (alive or dead) when the hero leaves and comes back in the same session
  (`PlaySession.levelPersons`; not in save games yet), since scripts place them only once (`gd_PLACED_ER_BRIGAND_2`).
- `MoveC` on a fighter moves its post; its AI walks there (`FighterAi.Return`), `CC-` is true on arrival.
- **Will in the inn cellar (Madrigal rat siege, market1.s 123-174).** Checked 2026-12-07 against the original
  commands; the rebuild already plays it as the original, so nothing in the fight itself is a deviation:
  - `AwardOb WILL shortsword "sword"` (PubInvasion) puts a shortsword in his backpack. He never swings it: his
    archetype `Mcitizen_Will` has no held item (`#`) and macro `M_CLUB` (rows 525..527), whose rows bring the club
    of his kit (A7, ai 0x1004ecf0 -> host +0x114 0x532150). He fights with the club; both drop when he dies.
  - `MeleeAttack PB_RAT_1 / PB_RAT_2 / WILL` (0x5c4130 -> +0x2d4, ai 0x100062e0, goal "nobody"): the two rats take
    Will (the nearest person of the other side), Will takes rat 1 (`CombatSystem.Enemy`). `AttackDemo2 PB_RAT_3`
    sends the third rat at the hero.
  - `ChangeProfileToNotDestiny mcitizen_will` clears archetype +0x28 (`misc_char_archetype_set_field_28` 0x5f3a94).
    The profile is all there is: at a death `combat_apply_hp_delta_to_obj` (0x45e1ac) asks
    `npc_is_character_of_destiny` (0x469e74: person -> archetype +0x28), so with the flag clear Will's death is an
    ordinary death, not the destiny game end (`ui_destiny_character_killed` 0x45fb54, A6).
  - `SetHP WILL 500` (`obj_set_hp_by_name` 0x5f6968: any living person, no clamp; the rebuild clamps to max HP,
    1500 for Will, so no difference here).
  - Damage is the ordinary A5 formula: rat cleaver blows against Will's armour (L 100; r 1.0 / 0.6 / 0.35) do 0..82,
    head blows mostly 0; Will's club does 0..1 to a rat (L 30). With the hero idle, the two rats kill him in about 35 s
    (`WillSiegeTests.WillKilledInTheCellarFallsAndStaysDead`: 19 blows, 500 -> 0). At 0 HP he plays a fall clip, stays
    as a body and drops club and shortsword; next tick `PubInvasionWillDeath` sets `f_WILL_DEAD`.
  - The playtest of 2026-12-06 ("Will took hits and was still standing"): the level-31 hero killed all three rats
    19 s and 14 s after PubInvasionPart2 (play log 12:40:59 -> 12:41:18, 14:02:52 -> 14:03:06). In the replay with
    the hero idle Will still has about 250 of his 500 HP after 19 s, so he outlived the fight. A slow hero loses him.
  - After Bart's defeat, the inn's SETUP takes Will away for good in the original; OB-018 puts a
    survivor back behind the bar (docs/original-bug-fixes.md).
- An aggressive spider outside its 450 / 400 bite band walks to the hero by the shared `Navigate`: straight when the
  line is clear, else a planner route re-planned about once a second (or when the hero moved 128 units), the re-plans
  of all fighters spread over eight 1/8 s slots by a counter. The original re-arms its go-to-P child there (ai
  0x10068940 -> `ai_com_slot_query_replace`). Before, every spider planned a full route every tick: hadesrim's eight
  cost ~9 ms and ~7 MB per tick on arrival (playtest 2026-11-04; `HadesRimPerformanceTests`).

### B6. Dev console

| command | effect |
|---|---|
| `fight [archetype] [distance]` | place a hostile person in front of the hero (default Mbrigand_Wuss at 400) |
| `wield <template>` | put a weapon in slot 9 |
| `draw` | draw or sheathe |
| `attack <id...>` | queue moves |
| `combo <id...>` | run a move list |
| `fight ... [angle°]` | the angle places it off the hero's heading |
| `target nearest\|next\|prev\|clear\|<name>` | select the target (the arrows) |
| `teleport x y heading°` | the heading in degrees is new; useful for shots |

`--console "@cmd"` defers a line until a script step `C`. Script keys: `Q` draws, `1..5` run HUD slots.
`--shot-every s` sets the shot interval.

### B7. Verification

- **Tests:** `CombatTests`:
  - the hand-computed damage of A5;
  - the move → clip/damage tables against the game data;
  - cinfo armour parsing;
  - a queued 542, 543, 542 sequence that plays in order and hits on the Info.txt hit frames.
  - `HudActionTests` covers the gate and the queueing.
- **Shots** (eriv, real brigand, `build/shots/melee/`): `drawn_idle.png`, `queued_3_attacks.png`,
  `hit_reaction.png`, `death_loot.png`. The frames are in `brigand/`. Run:

  ```
  dotnet run --project src/Soulbringer.Host -- eriv --console "@teleport 11090 9900 0" \
    --script "_:0.5,X:1.5,C:0.3,y300:1,Q:3,_:1.4,1:0.1,2:0.1,1:5,_:10" \
    --shots build/shots/melee/brigand --size 1600x1200
  ```

  In that run the brigand sees the hero ("More scum for the mines"), draws, approaches and attacks with
  542/543. The hero's queued 542 → 543 → 542 hits for 5, 6 and 4, and the brigand falls (fall3) and drops the
  knife, 2 apples and the brigand's note.

- **Targets, facing, spacing, non-target hits, mist** (`build/shots/melee2/`): `exchange_sheet.png` (two
  brigands: target bar and name switching between them, facing and spacing during the exchange; the log shows
  `P 542 hits ER_BRIG_2 (not its target)`), `mist/play_002.png` (brigands at 1700/2300/2700: darker in the fade,
  hidden beyond it — fighters and held weapons take the world's distance fade and cell light). Tests:
  `TargetSelectionCyclesAndClears`, `SwingHitsANonTargetInReach`, `NpcTurnsAndKeepsItsStandoff`.

  ```
  dotnet run --project src/Soulbringer.Host -- eriv --console "@teleport 11090 9900 0;@fight Mbrigand_Wuss 350 50;@target next" \
    --script "_:0.5,X:1.5,C:0.3,C:0.3,y300:1,Q:3,_:1.4,1:0.1,2:0.1,1:3,C:0.5,1:0.1,2:0.1,1:5,_:6" \
    --shots build/shots/melee2/two --shot-every 0.25 --size 1200x900
  ```

- **Marker, name, spacing** (`build/shots/marker/`): `green_marker.png` (a peaceful brigand placed with
  `place`, targeted: green ring, HUD "BRIGAND"), `red_marker.png` (fighting brigand: red ring),
  `exchange_sheet.png` (frames 16/24/32/40/48/60 of `fight/`). Same run as melee2 plus `@spacing on`: every attacking tick of both brigands measured d = 186 centre to centre against
  standoffs 179–187 (was ~100–120), hits still land at that distance.

  ```
  dotnet run --project src/Soulbringer.Host -- eriv --console "@teleport 11090 9900 0;@place Mbrigand_Wuss 300 20;@target DEV_MBRIGAND_WUSS_1" \
    --script "_:0.5,X:1.5,C:0.3,C:0.3,C:0.3,y300:1,_:1" --shots build/shots/marker/green --shot-every 0.6 --size 1200x900
  ```

- **Close-up sheets** (`sbtool anim`, software render through HeroAnimator + HeldItemFrame, build/shots/anim/):
  `draw_sheathe_side.png`, `draw_idle_front.png`, `draw_comb2.png` (greatsword); in game
  `melee_ingame_sheet.png` (eriv, `wield broadsword`, Q, attack 1, Q).

### B8. Gaps

- Hit-reaction clips and wobble.
- Bodies that come apart (A8): the skeletons', and the severed limbs of the Blood option's "Gore".
- The weapon shown on the back while sheathed (between an undraw and the next draw; NORM clips hold 29/30 in the hand).
- The variant handlers (mess*, bloodmaster extra damage, sparks).
- Female/F1H moves.
- Original sequence slots from saves (MACSTART).
- The ai.dll controller values and approach logic: the approach range is traced as 407 (+15); the collision radius
  at ai 0x100a5c3c and the face-target rate (0.31412598, units) need a runtime dump.
- Stepping back slides without a backward-walk clip.
- The original's movement-cancels-attack rule: the click-to-walk path (`misc_update_mouse_move_command` 0x556e60)
  only sets the walk state 0x213f3c0 / goal; what ai.dll's motion queue does with a playing or queued move when the
  walk state changes is not traced, so B2's interrupt rule is the rebuild's.
- Hero death flow.

The A1b/A2 coordinate samples are asset/rebuild measurements from the shipped male motion data, not verified original gameplay geometry. `StepsFromTheCombatDistanceReachTheTarget` supplies the rebuild sampler; an asset hash/version was not recorded, so original gameplay implications remain **UNVERIFIED**.
