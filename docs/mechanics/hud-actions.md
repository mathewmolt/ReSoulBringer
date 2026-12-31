# HUD item selector and action column

The right side panel of the HUD: the selected item, the six category buttons, and the action column (five action
slots, COMBO, ten sequence slots). Part A is the original (from its program; the manual pp. 9-11 agrees), part B
the rebuild. Frame, art and coordinates: hud.md and docs/formats/ui.md. Item info screen actions: inventory.md 4c.

## A. The original

### A1. Lists and the selected item  // was: inv_switch_list_mode (0x422ed4), hud_step_hovered_item, hud_process_button_and_hotkey_input (0x4204f0)

- Six lists, one per category button (HUD cmds 9..14, `g_inv_list_mode`); each keeps its own selected item
  (`0x357dbdc[mode]`, "g_hovered_item") and selected action slot (`0x357dbf4[mode]`):

  | mode | button (manual) | contents | key |
  |---|---|---|---|
  | 0 | potions and scrolls | carried items of obj.dat kind (+0x32) 4 | Insert |
  | 1 | magic books | the attuned spellbooks (`spell_get_attuned_spellbooks` 0x4201f4: flag `f_ATTUNED_<SCHOOL>` -> `<school>_book`, 13 schools) | Home |
  | 2 | ranged weapons | kind 5 | Page Up |
  | 3 | melee weapons | kind 3 (the HUD starts here: `hud_rebuild_base_gfx_cmds` calls mode 3) | Delete |
  | 4 | food | kind 2 | End |
  | 5 | miscellaneous (keys ...) | kind 1 | Page Down |

  The list = the hero's own item slots of that kind, then recursively the backpack and containers. Switching keeps
  the list's item if still carried, else the last entry; the first when none was selected; none for an empty list.
- The selected item is drawn in the top frame (`gfx_queue_rect_cmd_centered` with the item: its 3D model like an
  inventory slot, radius 22/768 of the screen width); an empty frame otherwise. Hover shows its name.
- Arrows (cmds 7/8) and the keys `=` / `-` (manual "cycle forward / backwards") step through the list, wrapping, and
  reset the action slot to 0. (Original bug: stepping back with the item missing reads `buf[-2]`.)
- The selected item is not the item in the hero's hand: performing an action draws the selected item (manual).

### A2. The action entries  // was: ui_build_hovered_item_spell_menu_entries (0x41ea30), spell_init_all_defs (0x68f430)

- The menu table (0x365aebc, 16 x 0x208 bytes: wide label, spell id, group, record, disabled flag) is rebuilt with the
  HUD for the selected item from its per-template action list (`0x359f50c[group][record]`: count + ids, filled at
  startup in id order by `misc_record_queue_index`): item actions 0..0x51 (actions.dat, bound by item name), weapon
  specials 400..0x19b (`spell_init_def_record_kind40`) and weapon moves 0x200..0x2b5
  (`spell_def_init_action_from_table`). Spellbooks list their school's spells (0x100..0x14c, actions.dat +0x28 =
  school, `spell_register_in_spellbook` 0x41a484). Bows / crossbows / kind-5 launchers (+0x56 = 1, 2, 5) instead list
  the carried ammo types (`ui_build_player_arrow_ammo_menu_entries` 0x422b68, bolt 0x4226e8, 0x422928).
- Label: `<l>_objact.uni` text of actions.dat +0x24 ("act035" Eat, "act032" Drink, "act144" Unlock, "act100" Read,
  "act142" Underarm Smash ...). Moves labelled `ad0000` ("#") are hidden finishing moves (gate 9999, e.g. longsword 685/686: blank rows after the visible ones; an ungated "#" record is skipped by the rebuild).
- Spellbook order: a book's list is filled in `spell_init_all_defs` (0x68f430) call order, not id order:
  `spell_init_def_runtime` (0x416664) -> `spell_register_in_spellbook` (0x41a484) -> `misc_ushort_list_push`
  (0x41a83c) appends. Order: 0x12f 0x104 0x13e 0x110 0x121 0x11f 0x102 0x13b 0x105 0x10a 0x11c 0x124 0x10e 0x115
  0x130 0x10c 0x12b 0x144 0x12d 0x10b 0x140 0x122 0x112 0x11a 0x134 0x147 0x131 0x107 0x103 0x108 0x126 0x132 0x111
  0x113 0x117 0x129 0x11e 0x13c 0x106 0x136 0x109 0x143 0x139 0x146 0x120 0x145 0x142 0x119 0x118 0x10f 0x123 0x141
  0x116 0x125 0x13f 0x12e 0x114 0x127 0x11b 0x10d 0x133 0x128 0x101 0x100 0x11d 0x12a 0x12c 0x135 0x137 0x138 0x13a
  0x13d 0x148..0x14c (`ActionsDat.SpellRegistrationOrder`).
- An entry is removed (blank) when the hero's attr[8] combat (or attr[9] magic for records with a mana cost +0xe)
  is below the record's +0xa (actions.dat +0x20; the level gate of moves and spells, 0 for item actions; the same rule
  for every kind in the list, `HudItems.EntriesFor`)
  (0x41ea30: name, id, group, record zeroed, disabled = 1). The entry keeps its index, so a spell above
  the hero's magic is an empty row in its place, not a greyed label; `ui_try_select_slot` (0x422434) cannot select
  it and the selected slot is not moved when it goes blank; disabled when `spell_caster_has_required_items` fails,
  the hero lacks the mana (+0x30 < +0xe), or a required item (+6/+8) is not carried.
- The column shows five entries from `0x357e18c`; the selected slot (starts at 1, `ui_try_select_slot`: only an
  enabled entry can be selected) is drawn in the highlight font (manual: "highlighted in blue ... used by default in
  combat"); labels use the 5pxy HUD font.

### A3. Choosing an action  // was: ui_activate_menu_entry, spell_use_by_index (0x4168cc), spell_cast_from_str (0x417fc0)

- Click (cmds 16..20) or key: `ui_activate_menu_entry(slot)` (if enabled) then `ui_try_select_slot`.
  `spell_use_by_index`: refuses when `spell_can_cast` fails (hp > 0, item carried); actions with a target mode
  (actions.dat +0x1e: 2/8 target, 6 door) need a target: the cursor becomes the targeting cursor (mode 10; manual:
  animated over a valid target, still otherwise; RMB over the sidebar cancels). Others queue the hero's Special
  animation (actions.dat +0x18: MOAL1 eat, RNMECA1 drink, MOAH2 unlock, MS2JA1 scroll, RNmed* flute); its event
  runs `spell_cast_from_str`: pays the cost, plays the event sound, calls the handler (code table 0x68f5c8, one
  20-byte entry per record, record = id + 1).
- **Event sound** (`snd_3d_request_event_sound_at_obj` 0x41a878): ids <= 0x31 play wavs.dat `0x33 + 2*id`
  (`WAV_DA<id>`: eat1/eat3/eat2/eat1/eat2 for apple..ham, glug2 ale, w-cure1/3/5/6 healing potions, s-h1/2 m-h1/2
  mana potions, ...), delayed by that entry's 4th column (ms, 0 for most); spells 0x100.. use `0xfb + 2*(id-0x100)`;
  specials 400..0x199 are remapped to spell sounds. `WAV_SA<id>` (glug1, 700 ms) is not played by this path.
- **Consumables**: inventory.md 4c (table of effects and consumption).
- **Keys** (ids 32..44, "Unlock", target mode 6). Each key's handler is a fixed door (`misc_dispatch_<door>_record`
  0x401f60..0x4023e0; data/script/doors.s `AddDoorKey` lists the same pairs, read by nothing):

  | id | key | door | level |
  |---|---|---|---|
  | 32 | tower_key | nf_tdoor | nforest |
  | 33 | voc_key | voc!_bar | |
  | 34 | fay_key | dmels_key | |
  | 35 | asm_key | dinf (also queues `FREE_FARANGIS`) | |
  | 36 | alvaris_key | no-op (doors.s: "RTR used instead") | |
  | 37 | ashs_key | guild_door | |
  | 38 | jakes_key | djake_cellar | |
  | 39 | shadows_key | dpos | |
  | 40 | mines_key | dcart | |
  | 41 | allis_key | dallis (Allis Ham's hut, eriv) | eriv |
  | 42 | ravcar_key | ttop_7 | |
  | 44 | crux_key | guildtemp_2 | |

  The handler compares the target's name (record 0x357e1e8) with its door and has the hero walk to it (renderer
  vtbl+0x170, reach 103) and run `u_<door>` (right door) or `f_<door>` (anything else). `u_` =
  `door_unlock_by_name_consume_key` (0x4894b4: only a Locked door of the current level: state -> Closed, message
  0xe1 `pan225` "Unlocked.", `door_play_random_sound_by_type`: doorsfx.dat type 1/3 -> KEY_SL1/2 (0x1ee/0x1ef), else
  KEY_SS1..3 (0x1f0..0x1f2); removes one key, `obj_clear_last_render_slot`) then `door_activate_by_name` (opens).
  `f_` = `ui_post_named_message_unless_dwell` (0x688250): message 0xe0 `pan224` "Locked." and
  `ui_play_named_sound_by_type` (type 1/3 KEY_UL1 0x1f3, else KEY_US1 0x1f6). No target: nothing.
- **Spells, weapon moves, specials**: cast / attack the target (combat; not specified here).
- Scrolls (act100 "Read", actions 45..54 and 65..67) now release their original effect or script message
  through the Special animation, without mana or learning gates: [scrolls.md](scrolls.md). Wands
  (55..59) work the same way, but they need a charged copy, spend one charge per use and are consumed at zero
  (scrolls.md, Wands). Bombs (22..25): their handlers are listed in the code table; not specified yet.
- **Flutes** (`dummyflute` 43, `flute` 60..64; kind-2 item actions, target mode 0, cost 0, release frame 160).
  `spell_can_cast`: a living hero carrying the flute. The Special clip plays on the hero; at its start
  `spell_play_cast_effects_from_str` (0x4180c0) -> `snd_play_or_queue_spell_sound` (0x41aa38) plays the tune
  (wavs.dat `WAV_SA<id>` = `0x32 + 2*id`); at the release `spell_cast_from_str` calls the handler (no release sound:
  0x41a878 stops at id 0x31). Nothing is consumed. The handler posts the message into `g_misc_strtab` wherever the
  flute is played (inlined `misc_strtab_append`, no area check):

  | id | item | label | clip | tune | handler | message |
  |---|---|---|---|---|---|---|
  | 43 | dummyflute | act089 "Play Flute" | RNmedc1 | flute1.wav | 0x4023d0 no-op | - |
  | 60 | flute | act089 "Play Flute" | RNmedc1 | flute1.wav | 0x403b60 no-op | - |
  | 61 | flute | act029 "Desert Rain" | RNmedc2 | flute2.wav | 0x403b70 | FLUTE1 |
  | 62 | flute | act096 "Prelude in D minor" | RNmedc2 | flute3.wav | 0x403ba0 | FLUTE2 |
  | 63 | flute | act075 "Majesty" | RNmedb1 | flute4.wav | 0x403bd0 | FLUTE3 |
  | 64 | flute | act055 "Free Spirits" | RNmedc2 | flute5.wav | 0x403c00 | FLUTE4 |

  Only well.s reads them: `FluteTune_1..4` (`MSG-FLUTEn || MSG-iFLUTEn`, `INAREA-P-NEAR_WELL`, once each, not while
  `gt_CUE_CULTIST_ATTACK`): 1 rain of beetles, 2 and 3 `SummonChimera` (2 also sets its hp 1250), 4 turns the
  cultists good and the cult master on the hero. Elsewhere the message is read by nobody and dropped. No script
  or code posts `iFLUTEn` (the exe has no such string; `MSG-iFLUTEn` also matches `FLUTEn` by the first-letter
  skip of 0x5f0e90). `NEAR_WELL` (areas.dat, 27 inclusive rectangles in map units, tested at the actor's map x / y by
  0x4870c8 -> 0x688f40) rings the well but leaves out its whole 4x4 terrain-cell block (cells 103..106 x 21..24, the
  walkable platform ring and the walled shaft), so in the original a tune played on the platform does nothing.
  The rebuild adds that block to the runtime `NEAR_WELL` (approved
  [OB-017](../original-bug-fixes.md#ob-017--the-flute-does-nothing-on-jaards-well-platform-usability-fix);
  `PlaySession.OriginalNearWellArea` off switch), which also lets `MeetCultists` start on the platform.
  The dummy flute becomes the flute when the flute scroll is read ([scrolls.md](scrolls.md)).

### A4. Keys (manual p. 11; the binding table 0x202f52d.. is configurable)

Insert / Home / Page Up / Delete / End / Page Down: list 0..5; `=` / `-`: next / previous item; Q W E R T: action
slots 0..4; 1..0: the ten combo (sequence) slots; I / C / M / J inventory / character / combo / journal screens.

## B. The rebuild

- `HudItems` (Game/Items): the six lists (`ModeKind`), per-list selection and slot, `Refresh` (every HUD frame: the
  inventory changes under it), `Step`, `SwitchMode`, `EntriesFor` (actions.dat `ForItemAll` / `ForSchool`, "#" labels
  hidden, at most 16), `KindOf` (Consume / Key / Spell / Move / Other). Lists hold the equipped items, the loose items
  of the backpack, then those in its bags (0x41ae30: matching slots first, containers after).
- `Hud`: the category button of the current list is lit; the selected item's 3D model in the top frame
  (`ItemIcons`, as the inventory) with its stack count; slot labels from the entries in the original's three fonts
  (0x41e910: the selected slot blue 5pxb, one that cannot be used 5pxx, the others 5pxy). Clicks: arrows, category buttons, action slots (`Activate`: select if enabled, then
  `Run`). `ui_try_select_slot`'s rule kept: empty/disabled slots are not selectable.
- `HudActions.Run` (Game/Interaction), used by the HUD and the item info screen: consumables via `ItemUse` plus the
  event sound (`ItemUse.EventSound`, no delay; the item info screen's actions go the same way, so eating there
  plays it too); the hero plays the action's Special clip from the shared `mcap/SPECIAL/` directory (not under a
character type, so the per-type sets never had them): MOAL1 eat (316 frames), RNMECA1 drink (400), MOAH2 key /
unlock (686, played when the key is used on the door). `PlaySession.PlayHeroSpecial`. actions.dat's int after the
clip name (`RNMECA1 260`) looks like the event frame; the effect and sound are not delayed to it yet; keys arm `PlaySession.ArmedAction` (the targeting
  cursor `CursorMode.Spell`) until a door is used (click, with walk-to, or E) -> `KeyUse.Apply` (A3 table, messages,
  sounds by doorsfx.dat type, key consumed, door state into the game-wide table so it persists). **Design:** using
  anything that is not a door, or a right click on the HUD frame, cancels the armed key. Weapon moves join the hero's attack queue (combat-melee.md B3;
  A2 gate: a move above the hero's effective combat is a blank disabled row in its place, `HudEntry.Hidden`). Spellbooks: A2 order and gate; a spell above
  the hero's effective magic is a blank disabled row (`HudEntry.Hidden`), spells merely lacking mana are greyed. Item
  specials whose handler is a spell's cast that spell (`Magic.ItemSpecials`, 2026-11-03): the fire sword's 400 Flame
  Strike = Fire Bolt 0x122 (handler 0x40a8f0, the code of 0x407530) and 401 Flaming Sword = 0x129 (0x40a910 -> 0x407c0c),
  through the special's own clip, gated only by carrying the item (no attunement; cost 0). Carrying means the 25 backpack
  slots and their bags (0x418f18, +0x100), the same rule as for the moves; a drawn weapon stays there (the two hand discs of
  the inventory screen take rings only, inventory.md). Their names in the column: Flame Strike and Flaming Sword
  (firesword), Earth Strike (katana), Purify (mess4 = Galdobah, bloodmaster), Plague Strike (plaguemace), Soul Seeker and
  Pathfinder (hexseekstaff), Heal and Fireball (lore_staff), Chain Strike (both blade chains). Since 2026-12-30 the others
  too, each by its handler: 402 katana = Boulder 0x11e, 403 mess4 and 405 bloodmaster = Purify 0x144, 404 plaguemace =
  Poison Bolt 0x13e, 406 / 407 hexseekstaff = Soul Seeker 0x133 / the Passage scroll's seekers (0x101, with 0x13f's
  sounds), 408 / 409 lore_staff = Minor Heal 0x140 / Fireball 0x121; 410 ebladechain and 411 bladechain throw their ball
  (combat-melee.md A9). A clicked special first takes its weapon in the hand and draws it (`HeroSpecialStarts`), as a
  combo's row does; any other order meanwhile drops it. **Checked in the running original on 2026-12-30** (private copy,
  genuine saves): all of these names stand first in their weapon's list; Chain Strike (both), Earth Strike, Fireball,
  Purify and Plague Strike were used on enemies, each with the weapon drawn first. Flame Strike, Flaming Sword, Soul
  Seeker, Pathfinder and Heal were seen in the list only. Scrolls now work through
  their authored animation release and script handlers (scrolls.md); flutes (A3) through the same cast path
  (`HudActionKind.Flute`, `CombatSystem.HeroUseFlute` / `ReleaseFlute`, `Items.FluteUse`: the clip, the tune at the
  start, the FLUTEn message at the release); wands too (`HudActionKind.Wand`, scrolls.md Wands); bombs remain listed.
- **Bindings** (NF-017; combat keys final in combat-melee.md B4: Q draw / sheathe, F selected slot, Ctrl+1..0 combos): mouse as the original; `1`..`5` = action slots 0..4 (the original's
  Q..T are walking / interact keys now), `[` / `]` = previous / next item (the wheel zooms the camera), Insert..Page
  Down = lists 0..5 as the original. Combo slots: Ctrl+1..0 (NF-017); the combo screen: K (NF-033), the HUD COMBO
  slot, or a right click on a sequence slot. Sequence slots show their names and run their combo
  ([combo-screen.md](combo-screen.md)).
- Dev console: `give <template> [n]` (into the backpack), `door <name> open|closed|locked`.
- Scripts: `M<x>/<y>` points on the HUD frame (x >= 536 or y >= 420) map through the HUD placement and click the HUD.
- Shots: `build/shots/hudactions/{apple,key,weapon}` (`SB_NO_SCRIPTS=1 ... eriv --console "give allis_key;door dallis
  locked" --script "_:0.3,M622/83:0.3,M622/83L:0.4,M587/110:0.3,M587/110L:0.5,_:0.3,E:2,_:0.5"`).

### The item in hand

An item action's Special clip (kind-2 record, ids 0..0x51: the flute, scrolls, wands) carries B_ at frame 0, S_ at
the action's frame and E_ at 4000 (`gfx_obj_apply_spell_special_model` 0x417810). B_ (`spell_play_cast_effects_from_str`
0x4180c0) puts the first carried copy of the template at GameObj +0x17c and enables render slot 1
(`obj_find_item_and_enable_render_slot` 0x41bbec), the second-hand slot `SetObjInLeftHand` uses, drawn on points
32..34. E_ never comes during the clip: the end of the motion flushes it (ai 0x100541a0), and
`spell_set_current_from_str` (0x418060) clears the slot (`obj_clear_last_render_slot` 0x41bb44), also when the clip is
cut short. Detaching the held item (a scroll used up at S_) clears it as well (`inv_actor_detach_item` 0x48a9e8).
Rebuild: `CombatSystem.TakeInHand` / `SyncHeldItem` set and clear the hero's `ScriptActor.LeftHand`.

### Gaps

the Special clip's event frame (effect and sound still at the click); ammo lists
of bows/crossbows; bombs; spell casting and attacks (combat); the action column's scrolling
past five entries (`0x357e18c`); hover tooltips; the walk-to-target for keys uses the door's approach like a click.
