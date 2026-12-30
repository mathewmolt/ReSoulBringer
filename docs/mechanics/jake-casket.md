# Jake's casket

Static reference inspection, 2026-10-25; the original game was not run.

The quest item is `casket` in `data/obj.dat`, inventory image `JakeCask`, model
`Casket.ob`. Comoro awards it in `market1.s`, rather than Jake giving it to the hero.
It is not an ordinary inventory container. In `jake.s`, showing it sets
`gt_JAKE_SEEN_CASKET`; conversation choice 2 sets `gt_JAKE_OPEN_CASKET_NOW`.
The subsequent death vignette inside `TalkToJake` opens it:

1. `SetObjInLeftHand P casket`, `CamCut SwapCam`.
2. `Capture P cM_OBJ_FROM_BKPK_2H_TABLE_PLACE notify 550 DropCasket`.
   This is the hero's authored placement motion, not an animated casket model.
3. At capture frame 550, `DropCasket` clears the second hand render slot,
   executes `DeleteObjectsInBackpackWithID P casket`, and `Reveal casket casket`.
   The latter spawns the scripted nwobj.dat placement on the table.
4. After `UUComplete P`, `FX_Carran_head_appears pCARRAN` and
   `DeleteObjectsInWorldWithID casket`. The scene waits 10000 script units,
   speaks `ca0001` with `CARRAN.BIN`, then executes `FX_carran_head_explodes`.
5. The remaining authored scene summons Raal and the shadows, kills Jake,
   plays the toss/accept captures and awards `jakes_key`. It sets `f_JAKE_DEAD`,
   replaces quest ql008 with ql015, and awards `xp_DELIVER_CASKET` (30).
   Carran's head is the casket's reveal; the key is Jake's subsequent reward.

Original code references (`src/game/` of the study):

- `005c4130_script_handler_person_control_commands.c`: Capture's optional
  `notify` and `notifies` arguments, with nonnegative capture frame numbers.
- `0041bbec_obj_find_item_and_enable_render_slot.c`: resolve the carried item,
  including nested containers, and enable the second held model slot.
  `0041bb44_obj_clear_last_render_slot.c` clears it. The second attachment is
  `sword2`, capture points 32/33/34 in male SET.TY8; it is separate from the weapon.
- `0051ef44_fx_spawn_particle_at_named_rect_sound_2d0.c`: head at rectangle
  centre, terrain +50, positional indexed sound 720 (`elem-t1.wav` in wavs.dat),
  and the short box particle cloud. The head uses the level's Carran HEAD.ty7.
- `00520490_fx_pool10k_cb4c_draw_heading_triangle.c` and
  `0051fd40_fx_pool10k_cb5c_rise_to_300_rotating_then_stop.c`: head orientation
  points 60 units apart vertically and a 10-unit heading reference; rise to
  terrain +300, rotate by 0.1 per effect tick, then stop after heading 10.9944093.
- `0051fa50_fx_pool10k_spawn_splat_drop_around_point_if_enabled.c`: blood drops
  below the head. The rebuild draws the falling drops; persistent blood decals
  are not modelled by this scene effect.
- `005beb90_script_handler_world_fx_sound_commands.c`: explosion removes the
  first type-0xfd head and emits 32 particles. This branch does not request the
  otherwise named `Hedbang.wav` sound. `00683ed0_gfx_init_sprite_uv_tables.c`
  supplies cloud page 68/row 4, explosion page 65/row 1 and drop page 88.

The rebuild previously rejected the six-word Capture entirely, omitting both
motion and its removal notification. Capture and TDCapture now share notification
parsing. A notification temporarily suspends the script's current wait, executes
its vignette, then resumes that wait; otherwise DropCasket would wait behind
UUComplete. Skipping an active capture flushes its notifications before continuing
the scene, preserving Reveal-before-DeleteObjectsInWorld order.

The carried model and head/particles use platform renderers; Game and Formats
retain no MonoGame reference. Inventory removal, reward and original save record
updates use the existing script handlers and OriginalSave, without a casket-specific
save flag or asset patch. JakeCasketTests runs the authored conversation and frame
notification, checks commands in order, normal and skipped paths, sound requests,
head/explosion state, and overwrites a save made while the hero still owned the
casket, then reloads the resulting bytes. ScriptTests separately checks notification
interruption and restoration of a waiting caller. Interactive visual/audio playback
and comparison with original rendered frames remain unverified.

Resume verification: `dotnet build -m:1 --no-restore` succeeds. The focused
in-process xUnit run passes all 32 casket, script, script-coverage, held-item,
vignette-skip, save-game and cutscene-sheathe cases, including both original-data
casket scenarios (none skipped).

The broader in-process run completed 667 tests (none skipped): 666 passed and
the script-coverage check caught a stale `SetObjInLeftHand` deferred entry.
That entry was removed; the final 32-case regression run includes that check
and passes. The separate 28-case run also passed hero save and post-cutscene
control tests; its only failure was the same pre-fix deferred entry.

Paper-doll regression (2026-10-25): a saved game has hero equipment slot 8 (feet) referencing entity
222, group 1 / record 104 (`casket`, image `JakeCask`). Both held render slots
are already -1. `PaperDoll` therefore draws the casket's inventory picture over
the feet rectangle; this is not a leaked capture pose or 3D attachment. The
historical write that produced that invalid equipment index is not established.

The original `ui_run_inventory_screen` (0x429160, `crs_draw_equipment_slots`)
draws nine equipment pictures and never reads the scripted held-model slots.
`inv_screen_handle_item_drop` (0x62d638) maps armour body types to equipment
slots and rejects miscellaneous items such as the casket. Restore now applies
those same rules to visible equipment slots; invalid references are discarded
and the next save writes -1. Valid equipped items continue to draw normally.
Deletion also discards matching invalid equipment references and clears a
removed scripted-hand attachment, following `inv_actor_detach_item` (0x48a9e8).
Saving clears the original second render-slot index when its item was removed,
before that entity record can be reused. No casket-specific save flag is added.

`CasketPaperDollTests` covers the malformed feet reference, the supplied local
save when present, removal without an explicit SetNoObjInLeftHand, valid armour,
and serialization/reload. `JakeCasketTests` also checks the inventory draw list
after normal/skipped authored openings and after reload. Original game execution
and an interactive rendered comparison were not performed.
