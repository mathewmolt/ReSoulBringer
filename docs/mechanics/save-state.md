# Save state: what outlives a level

Spec from inspecting the original, then what the rebuild keeps. Code: `Soulbringer.World` (`WorldState`, `DoorTable`,
`DoorEntry`), `PlaySession.World` / `EnterLevel` / `SetDoorsByName`. Tests: `WorldStateTests`.

`WorldState` is the rebuild's save-game root: a plain, engine-free data object, created by `WorldState.NewGame(fs)`.
It holds the door table, the script flags, the hero's inventory / purse / hp-mana (`Player`), the quest log, the level,
entry point and position, and `Base`: the original save files it was loaded from. Saving and loading use the original
file format (docs/formats/savegame.md 6: `OriginalSave`, `SaveService`). The text form below (`Write`/`Read`, doors
only) is a debug dump, not the save format.

## 1. Doors

### The original  // was: door_reset_and_load_all_with_lost (0x688290), door_load_all_levels (0x482290), door_table_sync_states (0x4873c0), level_unload_objects_to_limbo (0x58eec0), door_bind_transforms_and_apply_pose (0x487714), save_write_world_state (0x59a0a0), save_load_world_sections (0x5998a0)

- **One table for all levels**: `g_door_table` (records really start at 0x34fac20, 0xe0 bytes each, count `g_door_count`
  0x3532c20). Filled once at game start (`game_init_and_run_main_loop` -> 0x688290): for each level of the level list
  (maps.dat order, names at 0x35376fc stride 0x100) it reads `levels/<dir>/doors.dat` and appends its records. No
  per-level offsets: every lookup scans the whole table and filters on the record's own level string (+0xbd, as written
  in doors.dat, case-insensitive). `lostdoors.dat` is read first but the count is reset right after (and the shipped file
  is empty). 182 records ship.
- **Record** (0xe0): +0x00 four 0x24-byte parts (xform index, pose A xyz, pose B xyz, angle A, angle B), +0x90 part
  count, +0x91 state, +0x92 flags (bit 0: no animation calls; script `NotADoor` sets it), +0x94 name, +0xb4 speed
  (`SetDoorSpeed`/`SetDoorSpeedAll`), +0xb8 progress, +0xbc extra byte, +0xbd level. States: interaction.md A1.
- **Leaving a level** (`level_unload_objects_to_limbo` -> `door_table_sync_states`): every door in a transient state
  snaps to its end (closing -> closed p 1, opening -> open p 0, locking -> locked p 1), then every door of the level being
  left copies its state byte (not progress) to **every door with the same name in any level**. Doors that stand on both
  sides of a level boundary share a name (e.g. `deriv_faith` in eriv and Faith, `dalph` in faith and Faith1), so opening
  one side opens the other.
- **Entering** (`level_finish_load_and_init` -> `door_bind_transforms_and_apply_pose` per door of the level): progress is
  re-derived from the state (0 -> 0.0, 1/2 -> 1.0; a transient keeps its progress) and the parts are posed.
- **Scripts and other levels**: the instant commands work by name over the whole table, any level: `IDoorOpen` ->
  `door_reset_closed_by_name` (0x488f94, state 0 p 0), `IDoorClosed` -> `door_set_open_by_name` (0x488874, state 1 p 1),
  `IDoorLocked` -> `door_force_open_by_name` (0x488144, state 2 p 1) (the study's names are inverted; the stores are
  as listed). Current-level doors are also re-posed. The animated `RDoorOpen/RDoorClosed/RDoorLocked`
  (`door_start_transition_by_name`, `door_trigger_state_by_name`, `door_toggle_by_name`) only find doors of the current
  level: on another level they do nothing. `SetDoorSpeed`/`SetDoorSpeedAll` also span all levels.
- **Save games**: section `DSTART`, u32 `g_door_count`, `DBODY`, then the whole table as raw 0xe0-byte records, `DEND`.
  Loading reads them back and re-poses the current level's parts at the saved progress (so a save taken mid-animation
  resumes mid-animation).
- Note: the table is only loaded at program start, not per new game (a second new game in one session would inherit
  door states unless the new-game path loads a save; not checked).

### The rebuild

- `WorldState.Doors` (`DoorTable`, list of `DoorEntry`: Level, Name, State, Flags, Speed, Progress; the parts stay in
  doors.dat). `WorldState.NewGame(fs)` loads every level's doors.dat in maps.dat order; `PlaySession.Start` makes one.
- `EnterLevel` first leaves the current level (`DoorSet.Store` + `DoorTable.Sync`, as above), then binds the new level's
  doors from the table (`DoorSet.Bind(objects, table)`; a door missing from the table is added). Live doors are written
  back to the table after every tick, so `Get` on the current level is at most one tick behind.
- **API for scripts** (rw-script):
  - `World.Doors.Get(level, name)` -> `DoorEntry` or null (first match, case-insensitive). Queries: `dooropen` = state
    Open or Opening on the current level; `doorstill` = not Closing/Opening/Locking.
  - `PlaySession.SetDoorsByName(name, state)`: the `IDoor*` commands (all levels, instant, live doors re-posed).
  - `World.Doors.Set(level, name, state)` / `SetAll(name, state)`: table-only edits (do not use for the current level
    while it is live; go through `SetDoorsByName` or the live `Door` in `PlaySession.Doors`).
  - `RDoor*` commands: act on `PlaySession.Doors.Find(name)` (current level only) by setting `Opening`/`Closing`/
    `Locking`; nothing on other levels.
- **Serialized form** (version 1, text, LF, invariant culture, floats round-trip "R"):
  ```
  SBWORLD 1
  DOORS <n>
  DOOR <level> <name> <state> <flags> <speed> <progress>     n lines, table order
  END
  ```
  State is the original's byte value (0 open, 1 closed, 2 locked, 4 closing, 8 opening, 0x10 locking).

## 2. Replacing a world after death

`save_read_game_file` (game `0x598190`) unloads the old level, reads the world sections
(`0x5998a0`), reloads `s_ai.sav` through renderer slot `+0x210`, and rebinds actor handles
through `+0x218`. Playback belongs to the loaded actor, not the hero who died in the old
world. `level_finish_load_and_init` (`0x58f810`) clears the message queue and calls
`fx_reset_state`; it places the player if absent and settles the camera on the player.
`obj_on_death_drop_items_and_play_anim` (`0x455f4c`) is the separate death path.
The new-game branch in `game_init_and_run_main_loop` (`0x58a100`, level state 0)
loads eriv/east.map and calls `0x58f810`; absent players are freshly spawned there.
`obj_create_from_model` (`0x681670`) initializes fresh actor/inventory state and HP/mana
100. These references are from static inspection of the imported original C; no original
game was run. The exact return from the death menu to that new-game branch and the
original death-screen presentation have not been dynamically verified.

The rebuild retains its `PlaySession`, hero fighter, mover, animator, camera, script host,
and TerrainViewer across both menu actions. `LoadWorld` now discards old-world transient
requests, messages, sounds, controllers, notifications, fade/vanish state and combat effects.
`HeroRestore` restores saved HP and equipment, clears combat locks and timers, and resets
animation playback with no blend from the fall pose. Standing uses the normal `stopl`
terminal pose, also used when a hero animator is first constructed. New Game uses this
same path with a fresh `WorldState`; saved games use their own HP, not a forced heal.
The new world's entry scripts can then deliberately choose a capture or combat stance.

`EnterPendingLevel`, shared with TerrainViewer, completes loading: the NPC cache is
replaced from the new world's persons, doves are recreated, strikes cleared, item meshes
rebuilt and the camera snapped. TerrainViewer also clears hover and mouse-drag state. Its existing `LevelRevision` checks rebuild
NPC/dove/effect renderers and terrain/water even when the level name is unchanged.
Weather retains its host object but its old particles are cleared. UI New/Load actions
already switch to `UiScreen.Game` and clear navigation; there is no separate death-screen
flag, death camera mode, or hero death timer in the current rebuild. Global host settings
(pause ownership, time scale, invulnerability, camera zoom preference and movement settings)
remain host settings. Neither Formats nor Game acquires a MonoGame reference.

Regression: `HeroSaveTests.DeathThenNewGameThenSavedWorldUsesCleanHostEntry` kills the
hero through combat damage, holds the terminal fall pose, starts New Game in the same
session, kills again and loads a healthy save through SaveService plus the host's pending
level path. It checks standing playback, alive/HP, cleared locks/root state/effects, then
finishes authored entry vignettes and verifies normal movement.

## 3. Minecarts

The Diamond Iron Mines' seven live carts, collision interlocks and sparks are described in
[minecarts.md](minecarts.md). `WorldState.MineCarts` preserves their MINESTART records across
levels and restores direction, signed acceleration and positions from the original s_main
section. Its active EMSTART emitters also retain lifetime and fractional emission phase;
puzzle flags remain in s_script. Level entry binds fresh runtime poses without editing the
shipped placements. The following transform tail stays with the level being saved.

## 4. Persons' side and timed modifiers across levels and reloads

### The original  // was: npc_set_alignment_by_name (0x5f6588), misc_save_charinfo_block (0x673f90), char_info_list_load_from_file (0x673d50), level_unload_objects_to_limbo (0x58eec0), save_read_game_file (0x598190), save_load_world_sections (0x5998a0)

- **Alignment** is a field of the npc info node (`g_npc_info_list` 0x35565c4, +0x18: 1 good, 0 bad), one node per
  person name for the whole game. `CScriptCharInitMan::AddChar` 0x675460 sets it from the archetype; `SetGoodBad
  <person> good|bad` sets it by name (stricmp "good" / "bad"; any other word does nothing), whether the person is on the
  current level or not, and refreshes a placed person's AI side. It is saved in s_script `CHARINFO` (savegame.md 4) and
  read back on load, so a turned person stays turned (`jake.s` ALKADATH bad; `tortoise.s` FayFriendly / FayHostile,
  FAY_CHAMPION bad in the vignettes).
- **Stat modifiers** (0x35559a4, 32 records of 0x4c, owner name at +0, the hero "P") are saved in MISCSTART for every
  owner. Leaving a level drops every record not named "P" (0x58eec0 compacts the list as it does the object-effect
  queue): the persons left behind lose their buffs and curses. A load keeps them with their owners: the strcpy-"P"
  loops of `level_load_cam_invis_models` 0x598bf0 rename the tables of the game being left *before* MISCSTART is read
  (0x5998a0), and `level_finish_load_and_init` 0x58f810 does not run. A record whose owner is not on the loaded level
  is removed on the first frame by `obj_stat_modifiers_tick_and_apply` 0x46aa80 (no object of that name).
- **Object-effect queue** (0x2092f68, poison / regeneration, owner name at +0): the same load order, so every loaded
  entry stays its owner's. An entry whose owner is not on the loaded level waits under its saved name, applied to no
  one, until its kind's first open gate, where `fx_tick_object_effect_entries` 0x5839d0 finds no object of that name
  and removes it. A level change drops every entry not named "P" (0x58eec0). (OB-009 had assumed a rename on load; it
  is withdrawn, docs/original-bug-fixes.md.)
- **Effect pool** (EMSTART): every level entry empties it (fx_reset_state from 0x58f810); a load restores the saved
  records.

### The rebuild

- `WorldState.Alignments` (name -> good, case-insensitive): filled from CHARINFO by `OriginalSave.Load`, updated by
  `CombatSystem.SetGoodBad` (also for persons not on the level), applied over the archetype's side wherever a person is
  made (`CombatSystem.Spawn`, `PlaySession.RestoreFighter`, persons parked on a level when it is entered again), and
  written back into CHARINFO +0x18 in place (`SaveScriptFile.SetCharAlignments`).
- `WorldState.NpcModifiers`: the current level's persons' modifier records (`CombatSystem.ExportNpcModifiers`, on
  every `SyncWorld`); a load puts the file's non-"P" records back on the persons of those names when the level is
  entered (`ImportNpcModifiers`, strength / speed recomputed over the base the person had before its first record).
  `MagicSave.Apply` writes hero and NPC records in the file's record order (an unchanged list is byte-identical), new
  ones after them, at most 32; a file record whose owner is neither live nor in the file's PSTART is not written
  again (0x46aa80 has dropped it). `PlaySession.LeaveLevel` clears the persons' records and restores their stats
  (`DropNpcModifiers`).
- Object-effect queue: `CombatSystem.ImportObjectEffects` keeps every saved name ("P" is the hero's);
  `ResolveLoadedObjectEffects` (in `EnterLevel`, once the level's persons are back) binds the others to the persons of
  those names, and an absent owner's entry keeps its name (`ObjectEffect.OwnerName`) and is written with it until the
  tick's gate finds nobody. `PlaySession.LeaveLevel` drops the non-hero entries (`DropNpcObjectEffects`); a load does not.
  Tests: `LoadedObjectEffectTests`.
- `WorldState.LeftLevelSinceBase`: set by every travel, cleared when a save is loaded or written. While it is set the
  base file's records that belonged to the level it was saved on are not written again: other owners' stat modifiers
  (`MagicSave`) and EMSTART records of effects the rebuild does not simulate (`OriginalSave.DropStaleEmitters`); before,
  a save made two levels later still carried them, and the original would have restored them on the wrong level.
- Tests: `SaveContinuityTests` (CHARINFO in every sample and in-place write; SetGoodBad for a present and an absent
  person through save + load; an NPC curse through save + load and dropped by a level change; the one sample with an
  NPC modifier (NF_HEX_SEEKER `auto4`) back on its owner and written byte for byte; unsimulated emitters kept on the
  level and dropped after travel).
- Not kept (savegame.md 6.2): NPC cooldowns and attack state, the kraken controller, timed script emitters,
  CHARINFO +0x14 (spawned once).
