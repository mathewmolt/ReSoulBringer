# Combo (sequence) screen

The player-built attack sequences: ten tabs, each a list of up to 15 moves dragged from the selected item's action
entries; the HUD's ten sequence slots run them. Part A is the original (from its program; addresses are
`game:`), part B the rebuild. Related: [hud-actions.md](hud-actions.md) (the action column, COMBO and sequence
slots), [combat-melee.md](combat-melee.md) B3 (the queue), [savegame.md](../formats/savegame.md) (MACSTART).

## A. The original

### A1. Opening it (screen code 0xc)  // was: hud_process_button_and_hotkey_input (0x4204f0), ui_run_ingame_screen_loop

- **COMBO slot** (HUD cmd 0x15, left click): `ui_run_ingame_screen_loop(0xc)`.
- **Right click on a sequence slot** (cmds 0x16..0x1f; the right-button command 0x6b8110, `gfx_cmd_poll_mouse_hit`
  0x44cb30): sets the start tab `0x357dc0c` = slot and opens the screen.
- **Key** binding 0x202f55e (manual: M) opens it on `0x357dc0c` (only the right click changes that; it is not
  saved, `misc_reset_slot_table` 0x664740 zeroes it).
- Entry sound 0x1cb (`ui_run_ingame_screen_loop` case 12); results: 0 game, 1 inventory, 2 character, 10 shop.

### A2. Layout (768x512 art; `ui_build_spell_sequence_screen` 0x657440, UVs `ui_init_screen_uv_presets` 0x679710)

Art: the "mac" six-tile set (`gfx_load_mac_tile_textures` 0x635d90): pages 0x66..0x6b = `mactlu mactmu mactru
macblu macbmu macbru` (idle, composite `screens/mac_u`), 0x60..0x65 = the `...d` set (lit parts, `screens/mac_d`).

| element | art rect | lit art (mac_d) | hit / notes |
|---|---|---|---|
| ten tabs | (3+64i, 0)-(65+64i, 61) | selected: (3,0 61x61) drawn on the tab | click or keys 1..0 (0x202f52e+i): select tab |
| item arrows | (655,9)-(680,44), (731,9)-(755,44) | | cmds 3/4: previous / next item (as the HUD) |
| six list icons | x 652-685 / 688-721 / 724-757, y 53-75 / 78-100 | current +0xc0 | cmds 5..10: `inv_switch_list_mode` |
| selected item | centred (705,27), radius 30 | | its 3D model (`gfx_queue_rect_cmd_centered`) |
| five sources | (647, 118+20i)-(762, 137+20i) | (647,118 116x18) | the item's first five action entries (0x365aebc, the HUD's offset 0x357e18c forced to 0); drag only |
| name label | (269,80)-(384,100) | | click: edit the tab's name |
| fifteen rows | (269, 107+21i)-(384, 127+21i) | filled: (269,107 115x20) | the move names; drop targets; drag |
| loop cells | (386, 111+21i)-(410, 126+21i) | marked: (386,111 25x14) | click toggles the record's +0x200 |
| count mark | (259, 116+21i)-(268, 121+21i) | at row count-1: (259,116 9x4) | not clickable |
| row item name | left at x 532, centre y 121+21i, width 200 | | the source item's name (+0x24 key when +0x274 set, else +0x2b) |
| row icons | y 111+21i..127+21i | | element flags (actions.dat +0x10): bit 8 x98, 2 x123, 1 x148, 0x10 x173, 4 x198 (22x16, mac_d row 0); damage type x57 (24x18): mac_d (57,131) f1 leads, (57,152) f3 leads, (57,110) else, from dam.dat's shares (table 0x366f0e0 +4/+8/+0xc); target mode 3/6/9: crosshair (28,110 24x18) |
| bracket | right line x 412-414 from the marked row (y 117+21n) to 432, bottom 271-414 at 432-434; left line x 256-258 from the last row to 428; corners (256,426)-(270,440), (244,426)-(256,440) | all mac_d | drawn when marked / non-empty: the "repeat from" loop-back |
| bottom bar | the shared inventory / close / character buttons | | cmds 0, 1 (0x1cd, close), 2 |

### A3. Editing  // was: ui_track_click_target (0x62c794), ui_activate_click_target (0x62ccf4), gfx_cmd_handle_mouse_release (0x62c6f4)

- **Drag start**: the left button held on a command for > 250 ms or moved > 5 px (0x36a0010). Mode 0xc allows the
  rows 0..count (the empty row just past the end too) and the sources with index < the number of non-empty entries
  (0x1e4cf40). Gated entries (above the hero's combat / magic, hud-actions.md A2) are blank rows and count as empty.
  While dragging, the cell's texture follows the cursor.
- **Drop on a row** (`ui_slot_list_drop_item` 0x62d1e8):
  - from a source: written at the row when the row is inside the list, else appended at `count`; the entry stores
    the action id (+0x208, int of the entry's ushort id), the item's obj.dat group (+0x244 byte) and record (+0x254
    ushort), and the item's +0x49 & 2 (identified, +0x274). Sound by the item's kind 1..5: 0x1bd 0x1bb 0x1bc 0x1bf 0x1c0.
  - from another row: the entry is **copied** (the source row stays; the target is overwritten, or appended past
    the end). Same sounds.
  - anything else (tabs, buttons, icons): nothing.
- **Drop off every widget** (`ui_drag_release_off_widget` 0x62c8d4, mode 0xc): a row is removed; the later rows'
  id/group/record move up (the loop reads one entry past the count); the +0x274 flags are **not** moved (original
  quirk, kept); the loop mark moves up with its row, and clears when its row is removed. Sounds by kind: 0x1c3
  0x1c1 0x1c2 0x1c5 0x1c6. So **reordering** = drag a copy, then drag the old row away.
- **At most 15** moves per tab; no level gating beyond the sources' (a move whose level the hero later loses stays).
- **Loop cell click** (`ui_sequence_screen_handle_input` 0x441580, SUB buttons): rows < count only; the marked
  row toggles off, another row becomes marked.
- **Tabs**: clicking or keys 1..0 store the label into the current record and select the new tab; an empty name
  becomes `<pan189 title-cased><tab+1>` ("Combo1") — written into the record, so visited tabs save their name.
  The first tab shown gets the same on opening (`ui_create_save_slot_name_label` 0x657010).
- **Name**: a click on the label edits it (nothing else reacts until Enter): printable characters, at most 16, no
  leading space; Backspace / Delete remove the last. Enter title-cases it (first letter and letters after a space
  upper, others lower, Latin-1 + oe) into the record, or writes the default when empty. Esc does not cancel.
- Keys 0x202f565 / 0x202f52d (Esc) close.

### A4. Storage (MACSTART, s_main.sav)

`0x365cf3c`, 10 x 0x2b0 bytes, after the 16 x 0x208 action-slot table (savegame.md): `+0x000` wchar name[256],
`+0x200` loop row (-1 none), `+0x204` count, `+0x208` int id[15], `+0x244` byte group[16], `+0x254` ushort
record[16], `+0x274` int identified[15]. New game: names empty, loop -1, count 0. Shipped saves: `Combo1` -1 3
(553 553 553), group 5, record 25, flag 2.

### A5. Running one  // was: spell_cast_sequence_slot (0x416b44)

- HUD click on slot 0x16+k, key 1..0 (`hud_hotkey_slot(5+k)`), or a click on the current target with sequence
  `k` as the selected slot (`ui_handle_world_mouse_click` 0x58a820) run sequence k, then `ui_try_select_slot(5+k)`
  selects it when its count is non-zero (0x422434).
- **No target (`g_target_obj_id == -1`): nothing.** No cost, no level re-check here.
- The list is built from the record, by the kind byte of each row's action record (0x3669638 + id * 0x20, filled by
  `spell_init_all_defs` 0x68f430); other kinds are skipped. Empty result: nothing.

  | kind | actions | need_item | group / record passed | name |
  |---|---|---|---|---|
  | 1 | weapon moves 0x200..0x2b5 | 1 | the row's (its weapon) | none |
  | 2 | item actions 0..0x51 (food, potions, herbs, bombs 22..25, keys, scrolls, wands, flutes) | 0 | -1 | `S_<id>` |
  | 0x10 | spells 0x100..0x14c | 0 | -1 | `S_<id>` |
  | 4 / 8 / 0x20 | arrows 220..224 / bolts 225..229 / ebow arrows 230..234 | 1 | the row's (its launcher) | `S_<id>` |
  | 0x40 | item specials 400..411 | 1 | the row's (its item) | `S_<id>` |

  Then the hero's renderer (vtbl +0x19c) gets the target's name, the count, the per-move arrays and the record's loop
  row (+0x200).

### A5a. The sequence player in ai.dll  // was: ai_obj_replace_slot_130_with_copied_arrays (ai 0x1000af80), ai_script_player_step_start_next_entry (ai 0x1004ecf0), ai_action55_update_build_approach_step_lists (ai 0x10029940)

The "renderer" at 0x357e1b4 is ai.dll's interface object; its +0x19c is ai **0x1000af80**. Stack args after
`this`: hero handle, target name, count, group[], record[], need_item[] (1 for weapon / kind 4, 8, 0x20, 0x40 rows),
name[] (`S_<id>` or NULL), def_a[] (spell def +2), def_b[] (def +4), loop row.

- **Order**: ignored when the interface's +0xb4 (ai 0x100046e0) reports the hero busy; otherwise it deletes the
  hero agent's current order (+0x130) and installs a new "action 55" object (vtbl 0x1007de4c, named after the
  target) whose child +0x6c is the sequence player (vtbl 0x1007c534: +4 count, +8.. the six arrays, +0x20 index = 0,
  +0x24 running, +0x28 loop row). **Any later order replaces it the same way** (a move click, another combo,
  +0x280 single moves, walking): that is what ends a looping combo.
- **Each update** (ai 0x10029940 calls the player's +0xc, ai 0x1004ecf0):
  - when the running row has finished (agent +0x4c): index + 1; **if the loop row is not -1 and index == count,
    index = loop row** (0x1004ed1c). So rows `loop..count-1` repeat forever, rows before the loop row play once.
    The update that advanced does nothing else (one update between moves); the next starts the row. No other delay:
    the next move starts when the previous one's animation has finished.
  - a row is **skipped** (index + 1, same wrap, one row per update) when need_item is set and the hero does not
    carry its group/record (host +0x118 = game `obj_has_item_of_record_stdcall` 0x532170, nested containers too), or
    when it has a name and the host's +0x138 (game 0x533530 = `spell_can_cast`: hp > 0, mana >= cost for the
    player, attribute / item requirements) fails.
  - a started row stores group/record (agent +0x54/+0x58; the update then calls host +0x114 = game
    `obj_set_effect_from_inventory_ref` 0x532150: **the hero takes that row's item in hand**), the name into +0x48,
    def_a +0x50, def_b +0x44.
  - without a loop row, index >= count marks the order done (agent +0x3c = 1).
- **Named rows** (everything but weapon moves) are cast, shot, eaten or read like the rest: A5b.
- **Target / range**: the target is looked up by name every update, after the player's step
  (`ai_lookup_entry_for_current_context` ai 0x10070010 -> `ai_lookup_entry_checked` ai 0x1006f750): host +4
  (game `obj_get_render_handle_by_name` 0x52ed30, not found when flags +0xa8 bit 2) and host +0xf0 (game
  `obj_ref_is_dead_stdcall` 0x531560: **hp == 0 counts as not found**), then the same area (+0x38) and the
  perception check (`ai_obj_accept_entry_with_recent_cache`, 15-unit memory). While it is not found no row starts:
  the order stays and the hero idles, and it resumes when the target is found again. A dead target is never found
  again, so a looping combo on it idles until another order. Without a loop, the step past the last row (before
  the lookup) still ends the order. The action's step (ai 0x10029150) walks to the target and retries a row that
  failed for range, so range does not end a combo. Nothing in the player checks the hero's stamina, damage taken or
  a weapon change (each weapon row re-takes its own item).

### A5b. Rows that are not weapon moves  // was: ai_action55_update_build_approach_step_lists (ai 0x10029940), the named branch

- **The check** (host +0x138 = game 0x533530, `spell_can_cast` 0x418f18), each update until the row's clip starts: the
  hero lives; mana >= cost; magic (cost != 0) or combat (cost 0) >= the action's gate (0x419678); a wand has a charge
  (0x4194b8); kinds 1, 2, 0x40 carry the action's item; kinds 4 / 8 / 0x20 carry a bow / crossbow / ebow and that
  ammunition. A row that fails is passed over, one an update, the loop wrap included: a loop in which nothing can be
  done runs round without a clip and without end, and goes on when a row passes again. No message, no sound. Book
  learning is not asked (the HUD does that when the row is dragged).
- **The target must be found for every row**, a spell on the hero himself and a potion too: no living target, no row.
- **No range, no approach**: a named row never fails for range and nobody walks; the hero does it where he stands.
- **Hands**: a row with need_item puts its item in the hand (host +0x114, 0x532150); a spell, potion, scroll or bomb
  row leaves what is there. The clip waits until the wanted weapon is the held one (ai 0x100566b0).
- **Stance**: a named row wants stance 0, NORM (+0xc8), and waits for it (ai 0x10056540). With the same weapon that is one
  `direct` clip and the weapon stays in the hand: COMB1/norm, then NORM/comb1 before the next weapon move (Info.txt's
  `norm direct`, `comb1 direct`; ai 0x1003a040, matrix read by ai 0x1003d030, chosen by ai 0x10063b10). A change of
  weapon goes through that weapon's stance and its undraw and draw clips (ai 0x10064110).
- **Whom it is for** (host +0x100, 0x5318d0, by the action's target mode):
  - 0, 1, 7: the hero himself (host +0x10c, 0x531d00), no turn;
  - 2, 4, 5, 8: the combo's target (host +0x108, 0x531b10) after a turn to it. The kind of person is not asked;
  - 3, 6, 9: the **cursor** (host +0x110, 0x531ef0). With no point stored (0x36710dc == 0) it raises the targeting
    cursor (0x359f4f8 = 1, 0x2a98750 = 1, 0x359f4fc = the action) and the row waits; clicking it away raises it again. A
    click with a mode 7 / 8 / 9 action (0x417354 person, 0x417438 ground, 0x4171d4 door -> 0x4174bc) only stores the
    point (0x36710d8 x, 0x36710da y, 0x36710dc = 1); the row then casts there, with a turn when it is more than 30 units
    away. **Nothing clears 0x36710dc**: of the program's references to it, 0x4174f2 sets it, 0x531f11 reads it, and the
    save sections read and write it (the first 6 bytes of MISCSTART). So the first click serves every later cursor
    row, of any combo, on any level, also after a load;
  - mode 3 (Death's Recollection): the click casts at once as an order of its own (0x4175cc) and replaces the combo;
  - mode 6 (keys): the click on a door calls the key's handler at once (0x4171d4), without a clip; the row then asks again,
    or is passed over when the key is used up.
- **Clip and events**: `Special\<the action's clip>` with `BS_<id>` at frame 0, `S_<id>` at the action's event frame and
  `ES_<id>` at 4000 (0x417e8c); bows by distance (0x417d7c), event 360; crossbow `MCB_SLN1`, event 200.
- **Cost**: once, at `S_<id>` (`spell_cast_from_str` 0x417fc0), after another `spell_can_cast`: if that fails there is no
  cost and no effect, and the clip plays on.
- **Next row**: the row counts as done when its clip is installed (+0x4c), but the update runs only the clip until it
  has ended; the update after that moves the index on and the one after it starts the next row. No other wait.

Read from the code, not watched in the running game.

### A6. HUD labels  // was: hud_rebuild_base_gfx_cmds (0x68a3a0)

Slots 6..15 show the record's name when its count is non-zero, else `pan190` ("-"). Slot 5 is `pan189` ("COMBO").

## B. The rebuild

- `Soulbringer.Combat.ComboBook` (Game/Combat): the raw 10 x 0x2b0 records with A3's operations (`DropNew`,
  `DropMove`, `Remove`, `ToggleLoop`, `EnsureName`, `CommitName`, `TitleCase`); `Lists` = `WorldState.Combos` =
  `CombatSystem.Combos` stay equal (`Sync`). `WorldState.Book()` binds it. `HeroSave` loads the records raw from
  MACSTART and writes back only the records that changed, so an unedited load + save is byte-identical and an
  edited one is the original's bytes.
- `Soulbringer.Ui.ComboScreen` (`UiScreen.Combo`): A2's layout on `screens/mac_u` with the mac_d parts, A3's drag
  rules (5 px / 0.25 s), tabs, loop cells, name entry, the shared item arrows and list icons (they change the HUD's
  selection, as in the original), the bottom bar. Opened by the HUD COMBO slot, a right click on a sequence slot
  (that tab), and **K** (NF-033; the original's M is the world map, NF-019). Esc or K closes.
- HUD: `Hud.SequenceLabel`, `Hud.ActivateSequence` (run, then select when non-empty; slot 6+k lit when
  selected); `Hud.Activate(5+k)` from F and from clicking the current target. The host runs
  `CombatSystem.HeroRunCombo(k)`: refused without a target, else the record's moves replace the hero's queue
  (combat-melee.md B3). Ctrl+1..0 (NF-017) go the same way. **Per-row weapon** (A5a): when a move reaches the
  queue head, the hero takes that move's weapon if he carries it (undraw / draw follow), else the move is skipped
  (`CombatSystem.HeroWeaponForHead`). A selected sequence (HUD slot 5..14) is kept when the HUD rebuilds its entries
  (`HudItems`), as the original's global selected slot.
- **Looping** (A5a): `HeroRunCombo` passes the record's loop row (`ComboLoopRow`, set by `PlaySession` from
  `World.ComboBook`); `HeroCombo(moves, loopRow)` queues every weapon-move row unfiltered, turns the order on
  (`HeroComboOn`, keyed on the target's name) and keeps rows `loopRow..end` in `HeroLoopMoves`. Each row is checked
  only when it reaches the head (`HeroWeaponForHead`: carried weapon, else skipped). `HeroComboStep` (in `Think`)
  looks the target up by name each update (living fighters of that name; dead = not found): not found, the hero
  idles with the order kept; found, it becomes `Hero.Target` again (so deselecting, picking someone else or the
  target leaving and coming back does not end it). A drained queue wraps to the loop rows, or ends the order
  without a loop. `HeroComboStop` ends it on every other hero order: `Enqueue` (HUD move, attack click),
  `HeroMoveInterrupt` (movement), `HeroUseSpell`, scrolls, ranged, sheathing, the script's sheathe, a new
  `HeroCombo`, and a script controller on the hero (`ScriptWorld.StartControl`, e.g. `Capture P` / `MoveC P`,
  which also drops the queued rows). Rebuild: the lookup's area / perception checks are not modelled.
- **Rows that are not weapon moves** (A5b): `Combat/CombatSequences.cs`, `HeroCastRow`, called from the hero's `Think`
  when such a row is the queue's head. It checks the row (`CastRowReady`: `CanCast`, the item, the launcher and its
  ammunition), sees to hands and stance (`PreparesCastRow`; `ChangeStance` plays the `direct` clips, `TakesStanceAgain`
  the way back before a weapon move), then uses the HUD's own code: `StartSpell` (spells, specials, scrolls, wands,
  flutes), `StartRanged` (missiles, bombs), `HudActions.Run` (food, potions, herbs, keys). The row leaves the queue when its
  clip starts. A cursor row arms `PendingSpell`; `HeroAimSpell` stores the point in `WorldState.ComboPointX / Y / Set`,
  which `HeroSave` keeps in MISCSTART. An arrow or bolt row takes the launcher its record names (+0x244 / +0x254).
  Movement, a HUD cast and every other order end such a combo as they end one of weapon moves (`HeroComboStop`), its
  cursor included.
- **Different from the original in these rows**, because they share the HUD's code:
  - food, potions and herbs take effect when their clip starts, not at its event frame (hud-actions.md);
  - a spell needs its book learned (`CanCast`), which the original asks only in the HUD;
  - the hero faces the target at once instead of turning at the original's rate;
  - a bow, crossbow or bomb appears in the hand without a draw clip, and a bomb takes the weapon's place, so the next
    weapon move draws it again;
  - the rows of spell ids without a handler in the rebuild are passed over;
  - Death's Recollection always asks for its body. In the original a stored point would be taken for the person: its x
    as the person's number.
- **Approximated / open**: the dragged cell also shows its label (the original draws the bare
  cell); hover tooltips are not drawn; the five sources do not scroll (neither does the original's screen). Not verified:
  what a blow taken during the clip does to the row (the rebuild drops it and goes on with the next), and whether the
  original plays the clips at a rate of its own there (ai 0x10055440; the rebuild uses the HUD cast's). A move clicked during a
  combo replaces the whole combo (`Enqueue`), and so does loading a save (`HeroRestore`).
- Tests: `ComboScreenTests` (record operations, raw round trip on the sample saves, drag/drop and gating on the
  screen, the HUD slots, running a sequence needs a target and queues its moves, looping); `ComboCastTests` (A5b: spells,
  potions, scrolls, missiles, bombs, keys and the fire sword between weapon moves, no mana, loops, a dead target, the
  cursor and its stored point, other orders, a save and load). Looked at in a hidden run (eriv, `combo 600 6 601` with a
  greatsword): COMB2/norm, the drink and NORM/comb2 follow each other with the sword in the hand.
- Shots (`build/combo/`): `hud_with_combos.png` (Steam save2: Combo1..3 in the sequence slots),
  `screen_dragging.png` (right click on Combo2 opened its tab, melee list, BASH dragged onto row 5),
  `screen_after_drop_and_loop.png` (BASH appended, row 2 marked: the loop bracket). Run (`build/combo/saves` = a copy of the install's `save.dat` + `save2`):

  ```
  SB_SAVE_DIR=$PWD/build/combo/saves dotnet src/Soulbringer.Host/bin/Debug/net10.0/Soulbringer.Host.dll --load 2 \
    --hud classic --size 1280x960 --shots build/combo/run --shot-every 0.25 --script "_:2,M587/242:0.3,M587/242G:1.0,\
  M566/83L:0.05,M566/83:0.5,M587/120L:0.05,M570/140H:0.2,M272/188H:0.6,M272/188:0.6,M332/134L:0.05,M332/134:0.6"
  ```
