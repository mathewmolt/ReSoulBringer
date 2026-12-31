# Save games: `data/save/`

Spec from inspecting the original plus the 67 distinct `s_main.sav` / 66 `s_script.sav` samples (the Steam install's
`data/save`, our sample saves). Code: `Soulbringer.Formats.Save` (`SaveMainFile`, `SaveScriptFile`,
`SaveSlotIndex`, `SaveGameFiles`, `MapEntityRecord`, `PersonRecord`), the bridge `Soulbringer.World.OriginalSave` and
`SaveService`. Tests: `SaveFormatTests` (every sample parses and writes back byte-identical), `SaveGameTests`
(load -> WorldState -> write back is byte-identical; the ferry gift), `InventoryTests` (an original eriv save loads at
the right place; a rebuild save reads back the same).

All values little-endian x86. "Tag" = the ASCII text written by `save_write_tag` (0x59d614) **without** a NUL;
"tag\0" = written with its NUL (`save_write_string` 0x616de8 or `write_tag` in the script writer).

## 1. Layout on disk

```
data/save/save.dat            5 x 0x88 slot headers (the save/load menu)
data/save/save<N>/s_main.sav  world state      (save_write_game_file 0x598880)
data/save/save<N>/s_script.sav script state    (save_write_saves_file 0x599400 -> save_write_greg_logic_section 0x59dab4)
data/save/save<N>/s_ai.sav    ai.dll state     (renderer/AI interface vtable +0x200 -> ai_save_state_file ai:0x100098b0)
```

`save_build_paths` (0x59d660) appends `_main.sav`, `_script.sav`, `_ai.sav` to the prefix `s`; `file_chdir_save_slot`
(0x534a80) goes to `<data>\SAVE\SAVE<g_save_slot>`. Menu slots are 0..4; the shipped install also has `save-1` (the
autosave written on level entry / new game) and empty `save-2`, `save5`, `save6`.

## 2. `save.dat` (0x2a8 bytes)

Five 0x88-byte headers (`save_menu_run` 0x4493d0 reads/writes exactly 5; `save_menu_poll_input_and_dispatch` fills them):

The Save/Load back control is the embedded bottom-middle `ls_u` orb, hit-tested at
art (350,452)..(415,511), not a text Back button. See [the UI audit](ui.md#back-control-audit-2026-10-24)
for original addresses, art states and the rebuild's shared art-button rendering.

| off | size | field |
|---|---|---|
| +0x00 | i16 | slot number, -1 (0xffff) = empty |
| +0x02 | 64 x u16 | slot name (UTF-16, NUL-terminated; typed in the menu, default `pan189`-based) |
| +0x82 | i16 | the player's level (GameObj +0x38, sign-extended byte) |
| +0x84 | i32 | `time()` when saved |

## 3. `s_main.sav`

| # | section | content (writer -> reader) |
|---|---|---|
| 1 | `HEADERSTART` | level dir (0x100 bytes, maps.dat name, row `g_level_names[cur]`), map file name (0x14, e.g. `east.map`), `HEADEREND` (0x59c3c0) |
| 2 | `LASTTELE_START\0` | dword 0x1e786a8, counted string (u16 strlen, then string + NUL; nothing when 0): the tele.dat entry the player last arrived by (`ER_JETTY`), `LASTTELE_END\0` (0x5a06b4) |
| 3 | (no tag) | 0x100 bytes of 0x2092cec, compared case-insensitively on load (`save_read_header_and_compare`) |
| 4 | `ISTART` | u32 count, count x 0xc0 MapEntity records (3.2) |
| 5 | `IMID` | map width x height dwords: per map cell, the first entity index (-1 none). **Length not stored**: it is the level's cell count (128x128 = 0x10000 bytes everywhere so far); the reader takes the bytes up to `IENDPSTART` |
| 6 | `IEND` `PSTART` | u32 g_obj_count, `PBODY`, per person: 0x1d0 GameObj (3.3), u32 n, n dwords (ActualCharacter +0x38 slot_enabled), dword +0x3c (rand seed), dword +0x40; `PEND` (0x59c8f0 / 0x59ce40) |
| 7 | `DSTART` | u32 g_door_count, `DBODY`, count x 0xe0 door records (the whole `g_door_table`, doors.dat layout: state +0x91, flags +0x92, name +0x94, speed +0xb4, progress +0xb8, level +0xbd; docs/mechanics/save-state.md 1), `DEND` |
| 8 | `CAMSTART` | 20 dwords: camera A cur/goal, B cur/goal (floats x, y, height), 0x3575f7c, f80, **f84 target object id**, f90, f9c, f94, f98, fa0; `CAMEND` (0x59c140) |
| 9 | `MISCSTART` | 3 x u16 0x36710d8 (x, y of the ground point clicked for a combo's spell, 1 when there is one: combo-screen.md A5b), target id 0x6b80d8, u32 n + n x 0x4c (stat modifiers 0x35559a4), double `g_game_time`, 4 compass dwords, byte compass jammed, byte `g_hud_flags`, dword 0x3532c24, u32 n + n x 0x54 (doves 0x3540560), `g_obj_serial_counter`, u32 n + n x 0x24 (0x2092f68), shake intensity/phase, 5 dwords (0x359f4f8, 0x2a98750, 0x359f4fc..504); `MISCEND` (0x59bc70) |
| 10 | `EMSTART` | u32 n, n x 0x34 fx particles (handler ids remapped through a table at +0x28/+0x2c/+0x30), `EMEND` |
| 11 | `LSTART` | per level slot 0..`level_count` (paths.dat order, byte 0x34fac14; **count not stored**, read until `LEND`): u32 n, n x 0x278 "limbo" person records, the persons of every level but the current one (3.4) (0x59b4b0 / 0x59adb0) |
| 12 | `MACSTART` | 16 x 0x208 action slots (0x365aebc), 10 x 0x2b0 sequence slots (0x365cf3c), u16 stat points 0x6b84b4, u16 0x202f528; `MACEND` |
| 13 | `MINESTART` | 7 x 0x18 mine records, then per transform (`g_xform_count`, **not stored**: the reader takes the bytes up to `MINEENDLINTERSTART`) two dwords (+0x3c/+0x40 of the 0x44 transform), dword 0x6b8384; `MINEEND` |
| 14 | `LINTERSTART` | u32 `g_misc_strtab_count`, 0x1000-byte string table, `LINTEREND` |
| 15 | `SHOPSSTART` | u32 n, n x 0xfd8 shops (item indices at +0x2c, count +0xfcc), `SHOPSEND` |
| 16 | `ADSTART` | hovered item index, `g_inv_list_mode`, 6 x (item index, dword) per list tab, `g_ui_selected_action_slot`; `ADEND` |

Pointers in records are saved as indices: map entities `(ptr - 0x359f52c) / 0xc0`, model records `(ptr - [0x2142740]) /
0x2c`, NULL = -1.

### 3.2 MapEntity (0xc0): every item

`g_map_entity_table`: placed world items, carried items, container contents and shop stock alike.

| off | field |
|---|---|
| +0x00 / +0x02 / +0x04 | u16 map x, u16 height, u16 map y (world units; 0 when carried) |
| +0x08 | model record index: the place of the template's `<Model>.ob` in `data/iobjs.dat` (122 records, one list for the whole game; 0 = `VialR.ob` when not in it). Gold keeps the pile last drawn (6 / 7 / 5 by amount). Checked 2026-12-29: 253189 records in 396 original saves follow it, the 1653 others are all gold with 6 or 7 |
| +0x0c | u16 charges |
| +0x0e | u16 condition (durability left; template +0x44 is the max) |
| +0x10 | byte obj.dat group (0xff = **free record**) |
| +0x12 | u16 record within the group (obj.dat file order) |
| +0x14 | next entity in the same map cell (index) |
| +0x18 | label (0x20): the AwardOb / placement label (`key-to-allis-hut`, `P` for the starting kit) |
| +0x38 | level (0x10): the level a placed item belongs to; `new` for created items, `Someone` for NPC kit |
| +0x48 | byte position in the owning container (not always its array index) |
| +0x49 | flags: bit0 inside a container, bit1 identified (bit1 also excludes from shop mode 0xb) |
| +0x4a | u16 quantity (stack count) |
| +0x4c | 25 child indices (containers) |
| +0xb0 | byte child count (= the container's slot count, not the number used) |
| +0xb4 | three floats: drop scatter offset |
| others | unknown (+0x06, +0x11); kept verbatim |

### 3.3 GameObj (0x1d0): persons

`name[24]` ("P" = the player; `save_load_pstart_section` sets `g_player_obj_id` from it), attr[10] +0x18, hp/hp_max/
mana/mana_max shorts +0x2c..+0x32, experience +0x34, level byte +0x38, armour/resistances +0x3a..+0x7b, school XP floats
+0x7c, **gold +0xa4**, flags +0xa8, actor/render pointers +0xac/+0xb0 (stale on disk), +0xb4 inventory container header
(same layout as a MapEntity's first 0x4c bytes), **items[25] +0x100** (backpack, indices) with count byte +0x164 (= 25,
the capacity), held item +0x174, render slots +0x178/+0x17c (item indices), **19 equipment slots +0x180**, serial
+0x1cc. Person positions are **not** here: they live in the AI's `s_ai.sav` (5.2).

PSTART holds the whole `g_obj_table` of the current level in table order: the hero ("P"), every placed person, and
**the dead too** (they stay in the table with hp 0 until the level is left). Per person after the 0x1d0 bytes: u32 n,
n dwords ActualCharacter +0x38 `slot_enabled` (one per model part), +0x3c rand seed, **+0x40 the fallen flag** (1
once `obj_on_death_drop_items_and_play_anim` 0x455f4c ran; also set in the dead brigands of every sample).

| GameObj | field |
|---|---|
| +0x00 | name[24]: the script person name (`ER_BRIG_2`), "P" for the hero; the only identity (no id is stored) |
| +0x18..+0x2b | attr[10] shorts (base +0x18..+0x20, effective +0x22..+0x2a) |
| +0x2c / +0x2e / +0x30 / +0x32 | hp, hp max, mana, mana max (shorts). **Alive = hp > 0**: `ISDEAD-` is `objmgr_person_name_not_alive` (0x5f6d64) = no table entry with hp > 0 |
| +0x34 / +0x38 | experience, level byte |
| +0x3a..+0x7b, +0x7c..+0xa3 | armour / resistances, school floats (stats.md) |
| +0xa4 | gold |
| +0xa8 | flags: bit0 damaged (`combat_apply_hp_delta_to_obj`), bit1 script flag (`objmgr_*_flag_2`), bit2 hidden from `obj_get_render_handle_by_name`; the upper bytes hold leftovers (0x9e200f9 in a dead brigand) |
| +0xac / +0xb0 | ActualCharacter / AI render handle pointers (stale on disk; the AI file is re-linked by order, not by these) |
| +0xb4..+0xff | inventory container header (MapEntity layout) |
| +0x100 / +0x164 | 25 backpack entity indices / capacity byte |
| +0x174 / +0x178 / +0x17c | held item, two render-slot items (entity indices; the held item is -1 once a person died and dropped it) |
| +0x180 | 19 equipment entity indices |
| +0x1cc | object serial |

Not in the file: the person's cinfo archetype / profile (looked up by name: `AddCharacter` in chars.s ->
cinfo.dat), its model (`model_find_index_for_character(name)`), AI controller and task state (s_ai.sav).

### 3.4 Limbo person (0x278): a person on another level

`level_unload_objects_to_limbo` (0x58eec0) copies each person of the level being left into the level's store
(0x12b3a50 + slot * 0x17258: count, then 0x278-byte records); `obj_restore_saved_person` (0x545d88) re-creates them
(GameObj + actor) when the hero comes back, once `g_game_time` has passed the stored time. Code:
`LimboPersonRecord`.

| off | field |
|---|---|
| +0x000..+0x1cf | the GameObj (3.3), entity pointers saved as indices like PSTART |
| +0x1d0..+0x24f | ActualCharacter `slot_enabled`, 32 dword slots (the first `+0x250` are used) |
| +0x250 | slot count (the model's part count; restored only if it still matches) |
| +0x254 / +0x258 | actor map x / map y (int, world units) |
| +0x25c | heading (actor +0x10 as float, radians) |
| +0x260 | level slot index (= the LSTART group, paths.dat order) |
| +0x264 | 0 in every sample (padding before the double) |
| +0x268 | double `g_game_time` when parked |
| +0x270 | rand seed (ActualCharacter +0x3c) |
| +0x274 | fallen flag (ActualCharacter +0x40, 1 = dead body) |

10951 records in the samples: every one sits in the group of its own +0x260.

## 4. `s_script.sav`: `GREG_LOGIC_START\0` .. `GREG_LOGIC_END\0`

Strings are "lp": u16 (strlen + 1), then the bytes with the NUL. Order (0x59dab4):

1. dword version (0x6b8704, 3), dword 0x1e786a0, 7 timers stored relative to `timeGetTime()` (order f0, d8, dc, e0, e4,
   e8, ec), 6 option dwords, the player model stage (u16 strlen, string + NUL), dword n + (n != 0: 0x20 bytes).
2. `FLAGS_START\0` u32 n, n x (lp name, u16 value), `FLAGS_END\0`: the script flags (`g_flags`), **sorted with
   crt_stricmp** (lower-cased compare, so `_` sorts before letters). A flag present with value 0 is "set" (`Add`).
3. `CHAR_WOBJ_MAN_START\0` u32 n, n x (lp template, lp label, u32 enabled (+0x24), u32 placed (+0x28)),
   `CHAR_WOBJ_MAN_END\0`: the nwobj.dat world objects (placed items and containers), see 7.
4. `CHARSET_START\0` .. `_END` (named string pairs), `CHARINFO_START\0` (u16, per char `CHAR_START`..`CHAR_END`,
   `misc_save_char_record`) `CHARINFO_END`, `SCRIPT_START` unique script-name block (`script_write_unique_name_block`),
   (u16 n, n x lp file name, `SCRIPT_END\0`: the ten scripts every game has loaded and the level's own, first or last; a load
   drops all scripts and reads these files, so the level's must be there, `SaveScriptFile.SetLevelScript`. Until 2026-12-30
   rebuild saves kept the template's `eriv.s`: opened in the original, no other level had its scenes until the hero left it and
   came back. A save made since then is right, also one of a game that was loaded from an older save),
   `DOORKEY_START\0` (u16 n, n x lp pairs: door -> key), `CHAR_PROFMAN_START\0` (profiles: lp name, `CHAR_PROF_START`,
   dword, lp/0 string, dword, `CHAR_PROF_END`), `CHAR_MACRO_MAN_START\0` (macros). Kept raw (`SaveScriptFile.Gap2`); `CHAR_PROFMAN` is decoded by
   `SaveScriptFile.Profiles` (u32 count; per profile lp name, `CHAR_PROF_START\0`, u32 +0x10 identified, u16 n + n bytes
   portrait +0x1c (0 = NULL), u32 +0x28 destiny, `CHAR_PROF_END\0`) and its two flags are rewritten in place
   (`SetProfileFlags`: ChangeProfileTo(Not)Identified / (Not)Destiny).
   `CHARINFO` is decoded by `SaveScriptFile.CharInfos` (`SaveCharInfo`): the npc info list `g_npc_info_list` 0x35565c4
   (writer `misc_save_charinfo_block` 0x673f90 / `misc_save_char_record` 0x6713b0, reader `char_info_list_load_from_file`
   0x673d50 / `char_data_load_from_file` 0x671150): `CHARINFO_START\0`, u16 n, per person `CHAR_START\0`, lp name (+0),
   lp +4 (length 0 = NULL; a vignette name such as `cM_V5_GET_OFF_BED1` on scripted bodies), lp archetype (+8), u32 +0xc,
   u32 +0x10, u32 +0x14 (spawned once: `obj_spawn_npc_from_info` 0x613ff0 gives kit and archetype stats only the first
   time), u32 +0x18 **alignment** (1 good, 0 bad; set from the archetype by `CScriptCharInitMan::AddChar` 0x675460 and by
   `SetGoodBad` through `npc_set_alignment_by_name` 0x5f6588, stricmp "good" / "bad", any other word changes nothing),
   `CHAR_END\0`; then `CHARINFO_END\0`. 897 records in every sample. The reader prepends, so the order flips on every
   load + save in the original. The rebuild reads +0x18 into `WorldState.Alignments` and writes it back in place
   (`SetCharAlignments`, only where it changed); the other fields are kept as they are.
5. `QUESTLOG_START\0` u32 n, n x (lp id, lp title key, lp body key, u32 active (+0xc, 0 after QLRemove), u32 +0x10),
   `QUESTLOG_END\0`.
6. `HEX_STONE_START\0`.., `HEXCOMPLIST_START\0`.., `MESSAGEPUMP_START\0` (on-screen messages, wide text, times relative to
   now), `CSWAPMODELLIST_START\0` (swapped models), `GREG_LOGIC_END\0`. Kept in `Tail`; `ModelSwaps` / `SetModelSwaps` decode the model overrides without changing surrounding bytes.

## 5. `s_ai.sav`

ai.dll's object graph, written through the renderer/AI interface (ai.dll vtable at 0x1007c308) by
`save_write_game_file` (0x598880) and read back in the same order by `save_read_game_file` (0x598190). All little-endian;
ai.dll strings are u32 length + bytes, no NUL (`sys_file_write_string_checked` ai:0x10031d10). Sizes: 0.25 to 10 MB.
Code: `Soulbringer.Formats.Save.Ai` (`AiSaveReader` / `AiSaveWriter` / `AiSaveFile`, 5.3) parses every section; the older
`SaveAiFile` keeps the raw bytes, decodes the header and locates the person snapshots (5.2).

| # | writer (vtable slot) / reader | content |
|---|---|---|
| 1 | `ai_save_state_file` ai:0x100098b0 (+0x200) / `ai_load_level_file_create_level_and_map` ai:0x10009c40 | u32 0xc; u32 level obj +0x64 (mcapver.txt, 7); double level obj +0x10 (AI clock); u32 +0x18 (4); u32 0x10085b4c, 0x10085b50 (0.2f), 0x10085b54; 4 x u16 0x10085b60..66 (200, 200, 400, 400); string 0x10085b20 (empty); the motion cache list (`ai_named_entry_list_save` ai:0x1005df30: u32 n, n x (string `special\MHRa1`, u32 refcount +0x10, u32 +8, u32 +0xc stale pointers)) |
| 1b | same (`ai_pathfind_write_all_groups` ai:0x1003fcd0 / `ai_load_world_pair_ids_from_save` ai:0x1003f9f0) | the pathfind nodes' key pairs (5.5): **402 pairs (3216 bytes) in every sample**; the count is not stored |
| 1c | same (`ai_obj_save_3_arrays` ai:0x10031810) | u32 w, u32 h (the map object's grid, 127 x 127 .. 255 x 127; 16 x 16 .. 80 x 112 on small levels), three w*h dword arrays (map +0x60, +0x64, +0x68), then u32 **the byte count written so far** (= this dword's own offset, `g_ai_out_bytes_written` 0x100a8d3c) |
| 2 | `ai_save_shared_polymorphic_node` ai:0x10009a20 (+0x204) / `ai_load_optional_spatial_object_and_register` ai:0x10009ed0 (+0x214) | one **spatial entry** (5.4) per transform (`g_xform_count` = the level's `<map>.dat` placements), then two per teleport of the current level (tele.dat records whose target starts `t_` or `m_`, case-sensitive: `file_level_load_teleports` 0x6427b4; record +0x70 then +0x6c) |
| 3 | `ai_save_object_state` ai:0x10009a80 (+0x208) / `ai_load_actor_with_optional_spatial_link_and_register` ai:0x1000a0d0 (+0x218) | **per person**: g_obj_table order (= PSTART), then every LSTART record in group order: a spatial entry for the actor's collision link (actor +0x98); when it is 0, u32 actor +0x114 (its list node; 0 = off-map, the loader then puts the person at 100, 100); then the actor record (5.1) |
| 4 | `ai_save_run_cell_walk_and_close_file` ai:0x10009af0 (+0x20c) / `ai_level_load_from_open_file` ai:0x1000a290 (+0x21c) | u32 n (the first walk counts, `ai_obj_inc_field_0x4`), n keys (the second walk, `ai_obj_write_optional_pair`: every map-cell object's non-zero +0xc and +0x10), u32 the byte count so far, u32 0 |

No person name is stored: records are matched to persons purely by order. A reference to an object is its pointer value
at save time; the loader only uses it as a key (5.4).

### 5.1 Actor record (`ai_save_actor_full_state_record` ai:0x10051390, read by `ai_actor_load_from_file` ai:0x10051a60)

In write order (offsets in the 0x1e0-byte actor):

| field | content |
|---|---|
| +0xa4 | resource ref (5.4): the character's motion resource |
| +0xc0, +0x128 | strings (empty in the samples) |
| u16 +0xe0, +0xe2 | map x/y the loader gives an actor without a link |
| +0x00..+0x24 | 10 dwords |
| +0x28, +0x2c | **state snapshots**: where the actor is, where it is going (below) |
| +0x30..+0x5c, +0x70..+0x90 | 12 + 9 dwords; +0x70..+0x84 = the weapon in hand (5.8) |
| u16 +0xf4, +0xf6; +0xe4, +0xec | two shorts; the two array pointers (equal = not swapped: the loader sets +0xec/+0xf0 from it) |
| arrays | 2 x (3 floats per **capture point** of the character type): world positions of the skeleton points |
| +0xf8, +0xfc, 3 x +0x100, +0x120, +0x124 | dwords |
| +0x12c, +0x130, +0x134 | optional poly refs (dword, then when non-zero the poly ref, so the pointer appears twice); +0x134 is the priority slot the hero's daze sits in (6.1) |
| +0x138, **+0x13c**, +0x140..+0x158 | dwords; **+0x13c = the character type** (index into mcap/ctypes.txt: 0 male, 1 female, 2 spider, 3 girl, 4 kraken, 5 tentacle; `ai_pathfind_rebuild_runtime_group` picks the ctype group with it) |
| +0xc4, +0x15c, string pair +0x160/+0x164, +0x168..+0x174, +0xa8, +0xa0, +0xac..+0xb8 | dwords; +0x168 is clamped to the resource's frame count on load; +0xa0 is a pathfind aux key when +0xa8 != 0 |
| string +0x178, +0x17c, +0xbc | |
| +0x60 | n; when n != 0: +0x64, n dwords (+0x68), n x (string + 3 dwords) (+0x6c) |
| +0xc8, string pair +0xcc/+0xd0, +0x180 | |
| +0x190 | optional resource ref (dword, then the ref) |
| +0x194..+0x1b8 | 10 dwords (+0x194: a pathfind aux key when non-zero) |
| +0x1bc | optional resource ref |
| +0x1c0, +0x1c4 | dwords |
| +0x9c | u32 n, n x (string, 8 bytes): a log of named entries with a double (often "P" + a time; up to ~20000 per actor) |

The arrays are why the record cannot be read without the type: they come before +0x13c and their length is 3 floats
per capture point of the type's skeleton (the +0xa4 resource's vtable +0xc chain ends at the type's skeleton; +4 is the
point count = `SET.TY8`'s highest point index + 1: male, female, girl 35, spider 61, kraken 27, tentacle 8).

State snapshot (`ai_state_snapshot_save` ai:0x10033d80 / `ai_load_keyed_record_fields` ai:0x10033e60): resource ref +0
(the motion being played), u32 +4, +0xc, +0x10 (non-zero: three more dwords +0x14), u32 +0x20 (changes as the actor
walks; meaning unknown), **float +0x24 heading (radians, not always in [0, 2pi): 10.99 in one sample), u16 +0x28 map x,
u16 +0x2a map y**, u32 +0x2c (non-zero: a resource ref + u32 +0x34 follow), u32 +0x30, +0x38, +0x3c.
The poly ref +0x130 holds the person's orders (5.10); the fields a new record needs are in 5.9. The others' meanings
are unknown.

LSTART actors: their snapshot x/y matches the limbo record's map x/y in only 39 % of the records (4367 of 11198); the
limbo record is what the rebuild uses for them.

### 5.2 Locating the persons (rebuild, `SaveAiFile`)

Before the parser (5.3) the rebuild **located** the actor records by their snapshot pair (two snapshots back to back with
the same leading reference, +0x10 any, +0x2c = 0, heading in [0, 2pi), x/y not 0/0xffff) in file order. The candidates
before the first one standing on a limbo record's x/y are the current level's persons in PSTART order; the match is
accepted only when the hero's candidate lies within 400 units of the camera B goal (the followed hero), else only when
the counts are equal; actors at (100, 100) (off-map) are dropped on a retry. Located: 64 of 67 distinct samples.
Checked against the parser: 61 of them agree person for person; in **3 the locator is one record off** after a person
whose snapshots it does not recognise (wizards-building-4 ST_SKEL_13: the goal snapshot defines a new motion resource,
so the two leading references differ; madrigal-mansion and -2 DEAD_ADV_1: heading 10.99), so every later person got
the next actor's position (the last one an off-map 100, 100 accepted by the retry). The 3 it misses (fight, pathway,
seven-bourrows-2) are parsed. This path is still the default (`OriginalSave.CurrentActorPositions`); the parser is
gated (5.3). Limbo persons need none of this: their position is in the LSTART record.

### 5.3 The sequential parser (`Soulbringer.Formats.Save.Ai`)

`AiSaveReader.Read(bytes, AiSaveLayout)` reads every section into `AiSaveFile`; `AiSaveWriter.Write` writes it back. All
67 distinct samples (6 of them original) parse to the last byte and write back byte-identical (`AiSaveParserTests`).

- **What the file does not store** (`AiSaveLayout`): the transform count (`<map>.dat` placements; equals the s_main MINE
  tail's pair count in every sample), the teleport count (tele.dat), the actor count (PSTART + all LSTART records), the
  capture points per character type (mcap `SET.TY8`) and the pathfind pair count (0 = found from the file: the first
  count after which w, h, 3 w*h dwords and a byte count equal to its own offset follow; 402 for the shipped data).
  `AiSaveLayout.FromGameData(fs, main)` takes them from the game files; `FromSave(main, teleports)` from s_main and the
  shipped type table.
- **The actor type**: the arrays' length depends on +0x13c, written after them. The reader tries each distinct point
  count (an optional per-actor hint first), accepts one only if +0x13c then names a type with that many points, and
  backs up to an earlier actor when a later one or the closing walk section (whose count must account for every byte
  to the end) does not fit. Needed because an actor with all-zero arrays (LSTART actors that never ran) also reads as
  a male with +0x13c = 0 (the misread +0x13c lands in the zeros); such actors occur in the samples (a spider in the
  install's first save). Kraken and tentacle actors do not occur in the samples, so 27 and 8 points are untested.
- **The model**: records are ordered field lists (`AiRecord`, fields named by their offset in the original object,
  `+0x14`), so unknown fields are kept as read and a record can be built field by field. Shared objects are `AiShared`
  (family, key, class id, body) referenced by `AiRef`; the writer writes a body at the first reference of a key, as the
  original's registries do. The byte counts and the walk count are recomputed by the writer.
- **Positions**: `OriginalSave.ParsedActorPositions` gives the current level's persons (the first PSTART-count actors) as
  `AiActorPosition`s with the snapshot offsets in the raw file, so `SaveAiFile.SetPosition` moves them in place.
  `OriginalSave.UseFiles(fs)` (called by `SaveService` and `PlaySession.Start`) makes `CurrentActorPositions` use them,
  falling back to 5.2 when the parse fails; `OriginalSave.LocatorOnly = true` keeps the locator alone.

### 5.4 Shared objects, spatial entries, class ids

Every shared object is written once per file: the first reference writes the pointer value, then (except KeyedName)
the class id and the body; every later reference only the pointer (the save registries are cleared by
`ai_save_registries_clear` ai:0x1005d230 at the end of section 4; the loader keeps a key -> object list per family).
A field that holds an optional reference is written as the pointer and then the reference, so the pointer appears twice.
Families (each has its own key space):

| family | writer / reader | after the key (first time) |
|---|---|---|
| Poly | `ai_save_obj_ref_once` ai:0x1005d2c0 (vtable +0xc id, +8 body) / `ai_file_read_shared_polymorphic_node` ai:0x1005d320 | u32 class id, body (table below) |
| Resource | `ai_save_obj_ref_once_b` ai:0x1004a780 (vtable +0x30) / `ai_file_read_shared_named_resource` ai:0x10049ab0 | i8 type, string name (+0x18), u32 +0x14, u8 nested; nested = 0: u32 the source motion's pathfind key, else a nested resource ref; then the type's fields |
| KeyedNode | / `ai_file_read_shared_keyed_node` ai:0x10070560 | u32 tag, body |
| TypedNode | / `ai_file_read_shared_typed_node` ai:0x10070860 | u32 tag, body |
| KeyedName | / `ai_load_keyed_object_b` ai:0x100704c0 | string, u32 |

Not shared (written inline each time): spatial objects, `ai_load_object_ref` ai:0x1004e4a0 (u32, non-zero: u32 type +
fields) and `ai_file_read_kind_param_obj` ai:0x1001cd90 (u32 kind; 2: 2 dwords, 3: 3 dwords).

**Spatial entry** (sections 2 and 3): u32 the object pointer (0 = none); then the object (`ai_file_read_obj`
ai:0x10066f20; written by its vtable +0x2c) and one u32 key per leaf its vtable +0x1c visitor reports (the object; for a
group each child). Object = u16 kind + fields; kinds 0, 1, 2 start with the base (`ai_file_record_load_fields`
ai:0x10067260: 3 dwords position, +0x58, +0x74, u16 +0x78, u16 +0x7a, +0x44):

| kind | writer | after the kind | samples |
|---|---|---|---|
| 0 | 0x100672c0 | base, u32 size (+0x98, the loader builds a box of size >> 6) | 2963 |
| 1 | 0x10067470 (polygon) | base, u32 n, n x (x, y) | 3309 |
| 2 | 0x10067780 (box) | base, 8 dwords (four corners) | 1954 |
| 3 | 0x10067a80 | 4 dwords (no base) | 0 |
| 4 | 0x10067ba0 (group) | u32 n, n child objects; the visitor writes each child | 7270 |

**Poly classes** (body after the class id; "gated" = u32 +4 then a poly ref +8, `ai_gated_obj_ctor_read` ai:0x1006e6d0;
"buffers" = `ai_two_buffer_record_ctor_read` ai:0x1004f210: u32 n, u32 pointer (non-zero: n dwords), n x 2 u16 when n != 0;
"sub4" = `ai_obj_with_sub4_ctor_read` ai:0x10068e70: buffers, then +0x14..+0x24, +0x2c, +0x28;
"owner" = `ai_load_buffer_owner_record_with_reference` ai:0x1006b4e0: buffers, +0x18, +0x1c, +0x20 (-1: +0x14 and +0x20
again), non-zero +0x20: poly ref, +0x24; "component" = `ai_load_entity_component_record` ai:0x1001f260: owner, +0x28,
string +0x54 (non-empty: u16 +0x58, +0x5a, u32 +0x5c), u64 +0x30, +0x38, +0x68, +0x6c, +0x3c, +0x40, +0x44, +0x70,
+0x74, +0x78, +0x48, +0x60 (non-zero: +0x64), +0x4c, +0x50, u16 +0x2c, +0x2e). Count = definitions in the 67 samples;
the classes a person's orders are made of are explained in 5.10, the others' meanings are **unknown** except where named:

| id | reader | body | count |
|---|---|---|---|
| 0, 1, > 0x42 | `ai_reversed_two_interface_owner_ctor` 0x10017810 | keyed ref +4, poly ref +8 | 375 |
| 2 | `ai_child_node_obj_ctor_read` 0x100179b0 | keyed ref +4 | 121 |
| 3, 0x33 | 0x10017a80, 0x100256e0 | +8, keyed ref +4 | 0 |
| 4, 6, 0x1b | 0x10017be0, 0x10017d50, 0x10068cc0 | +4 | 2 (6) |
| 5 | `ai_string_pair_load_constructor` 0x10017c80 | 2 strings | 0 |
| 7 | 0x10017dd0 | +4, +8, +0xc, u64 +0x10 | 573 |
| 8, 0x40 | 0x10017ec0, 0x1002e600 | string +4, +8 | 194 (0x40) |
| 9, 0xa, 0xc, 0xd, 0x16, 0x18, 0x39 | gated (0x39 `ai_gated_obj_load_derived_record` 0x1002b920) | gated | 1853, 2, 82, 0, 6, 107, 168 |
| 0xb, 0x17 | 0x1006e760, 0x1006f530 | gated, +0xc | 60, 0 |
| 0xe | `ai_obj_list_owner_base_load_ctor` 0x1006e980 | u32 n, n poly refs, +0xc | 54 |
| 0xf | `ai_owned_object_list_ctor_from_file` 0x1006eda0 | current index, u32 n, n poly refs, +0xc | 3592 |
| 0x10, 0x2f, 0x41 | | nothing | 0 |
| 0x11 | `ai_gated_interface_load_from_file` 0x1002b420 | gated, u16 +0xc, +0xe, +0x10, +0x14 (= -1.0f: two more dwords), optional poly +0x1c | 1760 |
| 0x12 | `ai_load_two_interface_owner_record` 0x1006f230 | poly ref +4, poly ref +8, +0xc | 2289 |
| 0x13 | 0x1006f290 | as 0x12, string +0x10 | 0 |
| 0x14, 0x15 | 0x1006e7d0, 0x1006e890 | gated, string +0xc | 0, 6 |
| 0x19 | 0x10068420 | buffers, +0x14, +0x18, +0x1c | 0 |
| 0x1a | 0x10068910 | gated, +0xc, +0x10 | 84 |
| 0x1c, 0x1d | sub4 | sub4 | 3639, 168 |
| 0x1e | 0x10069d90 | sub4, buffers-count dwords | 78 |
| 0x1f, 0x20, 0x21 | 0x1006a350, 0x1006a730, 0x1006ab60 | sub4, +0x30 (non-zero: resource ref, aux key +0x34, then 1 / 2 / 3 dwords) | 0, 49, 4 |
| 0x22 | 0x1006afb0 | sub4, poly ref +0x30 | 212 |
| 0x23 | `ai_obj_list_owner_load_ctor` 0x1006b040 | as 0xe, buffers +0x10, u64 +0x18, +0x20 | 2842 |
| 0x24, 0x25 | 0x1001d830 | +0xc, keyed ref +8, +0x14, +0x18 | 587, 0 |
| 0x26 | `ai_string_pair_record_ctor_read` 0x1001ded0 | u32 n (non-zero: n dwords, n x (string + 3 dwords)), +0x10, 2 strings, +0x1c, +0x20, string +0x24, +0x28 (non-zero: +0x2c, +0x30) | 6824 |
| 0x27 | 0x1001e520 | +4, +8, u64 +0x10 | 0 |
| 0x28 | 0x1001e6d0 | +8, poly ref +4 | 0 |
| 0x29 | 0x100207d0 | component, +0x80, u16 +0x84, +0x86, +0x88..+0x94, buffers | 4806 |
| 0x2a | 0x10021050 | component, +0x80..+0x8c, buffers | 1240 |
| 0x2b | 0x10021980 | component, 4 x u16 +0x80, +0x88..+0x94, buffers | 189 |
| 0x2c | 0x10022340 | component, typed ref +0x88, u64 +0x80, +0x8c..+0x98, buffers | 4 |
| 0x2d, 0x2e | 0x10022f20, 0x10023a50 | owner, KeyedName ref +0x40, optional poly +0x2c, u64 +0x30, +0x38, +0x3c (0x2e: +0x48) | 676, 0 |
| 0x30 | `ai_resource_load_from_file` 0x10023ca0 | optional poly +4, u32 n, n dwords, +0x10, string +0x14, +0x18, +0x1c (non-zero: +0x20) | 0 |
| 0x31 | 0x10023fe0 | +8, KeyedName ref +4, +0xc, +0x10, kind param +0x20, +0x1c, +0x14 | 78 |
| 0x32 | 0x10024ff0 | +8, +0xc, +0x10, u16 +4, +6 | 6 |
| 0x34 | 0x10025800 | u16 +4, +6, +8, +0xc, string +0x14, +0x18, +0x1c, +0x20, +0x10 | 6 |
| 0x35 | 0x10025ae0 | +0xc, typed ref +4, poly ref +8 | 0 |
| 0x36 | 0x10025c10 | u16 +4, +6, +8 (0: +0xc; else a KeyedName ref), +0x20 | 90 |
| 0x37 | `ai_script_node_ctor_from_file` 0x10026b30 | +4, u64 +8, +0x10..+0x18, string +0x1c, +0x2c, +0x20, +0x28, +0x24, (+0x28 = 2 or 3 or +0x20 != 0: u16 +0x30, +0x32, u32 +0x34), (+0x28 = 3: u16 +0x38, +0x3a), +0x3c, +0x40 (non-zero: +0x44, string +0x48), +0x4c..+0x58, +0x5c (non-zero: poly ref, +0x60, +0x64), optional poly +0x68, two object refs +0x6c, +0x70 | 2118 |
| 0x38 | 0x1002b0e0 | 5 dwords | 0 |
| 0x3a | 0x1002bb60 | gated, u16 +0x10, +0x12, +0x14, +0x18 | 436 |
| 0x3b | `ai_load_object_collection` 0x1002be40 | gated, +0x1c, string +0x18, u32 n, n x 8 bytes, n entries (string, +4 (non-zero: +8, +0xc), string, 3 dwords, string) | 286 |
| 0x3c | 0x1006f340 | gated, +0xc, u64 +0x10 | 157 |
| 0x3d | 0x1002c4a0 | string +4, 3 dwords | 0 |
| 0x3e | 0x1002c5b0 | as 0x12, u16 +0x10, +0x12, +0x14..+0x28 | 6 |
| 0x3f | 0x1002c920 | +0x10, +4, +8, +0xc, +0x14, 4 x u64 +0x18..+0x30, +0x38 | 0 |
| 0x42 | 0x1001e9b0 | owner, +0x28, u16 +0x2c, +0x2e, +0x30, u64 +0x38, +0x40, +0x44 | 0 |

In the samples: 0x01, 0x02, 0x06, 0x07, 0x09, 0x0a, 0x0b, 0x0c, 0x0e, 0x0f, 0x11, 0x12, 0x15, 0x16, 0x18, 0x1a, 0x1c,
0x1d, 0x1e, 0x20, 0x21, 0x22, 0x23, 0x24, 0x26, 0x29, 0x2a, 0x2b, 0x2c, 0x2d, 0x31, 0x32, 0x34, 0x36, 0x37, 0x39, 0x3a,
0x3b, 0x3c, 0x3e, 0x40. **Supported but in no sample** (read as their loaders do, never checked against a file): 0
(and > 0x42), 3, 4, 5, 8, 0xd, 0x10, 0x13, 0x14, 0x17, 0x19, 0x1b, 0x1f, 0x25, 0x27, 0x28, 0x2e, 0x2f, 0x30, 0x33, 0x35,
0x38, 0x3d, 0x3f, 0x41, 0x42. The rebuild writes 0x2e (`Follow`, 5.10).

**Resource types** (after the common part): 3, 4, 5, 0x14..0x18, 0x1b, 0x1c, 0x1f: u32 +0x1c; 0x19: +0x1c, +0x20; 6: u32 n,
3n dwords; 7: u32 n, 3n + 3n + n dwords; 8, 9: u32 n, 3n dwords, aux key, u32 k, k dwords; 0xa: the same with a dword
before the aux key; 0xb (`ai_record_ctor_from_file` 0x1004b5f0): aux key +0x34, +0x1c..+0x2c; 0xc: aux key +0x1c, +0x20,
+0x24; 0xe: u32 (a count, no data), 7 x 8 dwords; 0x12: +0x6c, 20 x 8 dwords; 0x13: +0x28, u32 n, 3n + n + 3n dwords; the
others nothing. In the samples: 0, 1, 3, 4, 0xa (7130), 0xb, 0xc, 0x10, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18,
0x19 (11860), 0x1d, 0x20; not: 2, 5, 6, 7, 8, 9, 0xd, 0xe, 0xf, 0x11, 0x1a, 0x1b, 0x1c, 0x1e, 0x1f.
**KeyedNode tags**: 2, 7: u32; 3: string, 2 dwords; 4: 2 x u16; 5: u32, keyed ref, u32, keyed ref; 6: u32, typed ref; 8:
u32, KeyedName ref; 9: nothing; 10: keyed ref, u32; 11 / default: string, u32. In the samples: 2, 4, 11.
**TypedNode tags**: 2: string, 2 dwords; 3: 2 x u16; 4: u32, typed ref; default: string, u32. In the samples: 1 (default).

### 5.5 The pathfind pairs and where their count comes from

`ai_pathfind_write_all_groups` writes, for each **character type** (level object +0x28, one group per line of
mcap/ctypes.txt, built at DLL start by `ai_load_character_type_data` ai:0x1003e3f0 + `ai_level_record_init_from_dir`
ai:0x1003d030 from `mcap/<type>/`), every node's two keys: the pointer of its motion object (registered as a source key
for resources, table 0x100aa128) and of its auxiliary object (the "aux" keys of resources and actors, list 0x100aa118).
Per group (`ai_pathfind_group_write_nodes` ai:0x1003f7f0; S = stances.txt lines (4), level +0x44 = 6, +0x4c = 8):

1. per stance with an area (`ai_info_txt_load_lists_and_mean_heading` ai:0x1003c7a0: the stance's `info.txt` lines by kind)
   the pairs of its lists +0x10, +0x08, +0x18 (+0x24/+0x28) and +0x20, +0x28 (+8/+0xc) (`ai_pathfind_area_write_nodes`);
2. per motion subset that exists (`haswalks`; the 6 walk sets norm, long, back, run, stealthy, march that have a directory: `ai_anim_set_init_from_dir` ai:0x1003a5b0)
   16 dwords and six node arrays (`ai_pathfind_link_write_nodes`);
3. the S x S stance transitions present, then per stance 1..S-1 the draw and undraw motions;
4. the `norm\info.txt` pick/action list (count at group +0x18);
5. the named motions fall1..fall8 of the first stance that resolve (level +0x48 list);
6. the step motion pair (+0x34 / +0x38), and the bite motion when it resolves.

So the count depends only on the install's mcap data (ctype.txt `haswalks` / `hasstances` / `ishumanoid`, the
info.txt / derive.txt contents and which motion files exist), **not on the level**: 402 pairs in every sample, on every
level. The rebuild does not re-derive the per-group split (it would need the info.txt / derive.txt parsers of steps 1-5);
the reader takes the total from the layout or finds it from the file.

### 5.6 Writing persons back (NF-031, rebuild)

What the **original loader** takes a person's place from (`ai_load_actor_with_optional_spatial_link_and_register`
ai:0x1000a0d0, after `ai_actor_load_from_file` ai:0x10051a60):

- **Map x/y**: with a collision link, the link object's position >> 6 (`pos`, 1/64 map units); without one and with a
  non-zero list node (+0x114 as written), the actor's u16 +0xe0/+0xe2; with neither, 100, 100 (off-map). The
  person's map x/y (record +0x11c, +0x14/+0x16) is set from that.
- **Heading**: `ai_obj_angle_0_2pi` ai:0x10054700 = (the motion +0xa4's vtable +0x10 at frame +0x168) + float **+0x16c**,
  wrapped to [0, 2pi).
- **Snapshots are not read for the place**: `ai_obj_restart_snapshots_and_point_buffers` ai:0x100582c0 rebuilds both
  (+0x28, +0x2c) with `ai_obj_create_state_snapshot` ai:0x10052e10 from the actor (+0x20 = frame +0x168, +0x24/+0x28/
  +0x2a = the heading and map x/y just set, +0xc/+0x10/+0x14.. = +0xf8/+0xfc/+0x100.., +0x2c/+0x34 = +0x1bc/+0x1c4,
  +0x38/+0x3c = +0x20/+0x24). So before NF-031 the rebuild's in-place snapshot patch (`SaveAiFile.SetPosition`) moved
  persons for the rebuild only; the original put them back where the link was.
- **Collision**: the link is registered in the map (`ai_obj_register_in_map_cells_and_list` ai:0x10009fe0); when its box
  overlaps another collider (`ai_obj_test_bbox_overlap_any` ai:0x1001a930; persons have flags +0x58 = 0, so they collide
  with each other) the object is deleted and 0x10085a90 set while the loader goes on with it. Every living person's
  link in the samples is kind 0 (`ai_obj_init_box(x, y, +0x98 >> 6)`: a square of half side +0x98 / 64 = 50 map
  units, +0x98 = 3200 in every sample), and **no sample has two linked persons closer than 100 on both axes**.

Samples (67 parsed files): `pos >> 6` = the snapshot x/y for every linked actor; snapshot +0x24 = the motion term +
+0x16c (same frame, same term); +0x20 = +0x168. A **dead person** (s_main hp 0) has no link, a non-zero list node and
+0xe0/+0xe2 = its place (= snapshot x/y); its motion is the death motion at its last frame (+0x168 e.g. 487 for male
types). Living persons have +0xe0/+0xe2 = 0 (one 65535/65535, one 85/0: stale).

**The writer** (`AiActorPlacement`, used by `OriginalSave.ApplyPersons` when the files' PSTART is the header's level,
the person order is the one the file was written for (`AiMatchesPersons`) and the file parses): every person whose place
changed (and the hero when he only turned) is moved on the parsed model, then `AiSaveWriter` writes the file:

| field | written |
|---|---|
| link `pos` [0], [1] | x << 6, y << 6 (kept when the map unit is the same); [2] (height) kept |
| +0xe0/+0xe2 | x, y for a link-less dead body (list node != 0) |
| +0x16c | + (new heading - snapshot heading), wrapped: the loader's heading becomes the new one |
| snapshots +0x24, +0x28, +0x2a (both) | heading, x, y (what the rebuild reads back) |
| capture points (`array+0xe4`, `+0xe8`) | x, y (floats [0], [2] of each point) shifted by the move; not rotated; all-zero arrays kept |

Nothing else changes (tested: every changed byte lies in those fields; the file keeps its size).

**Collision check** (every destination, including the fallback spots), against the colliders the original has registered
when it loads the actors:

- **Grid obstacles** from section 1c, built first (`ai_level_load_from_open_file` ai:0x1000a290 ->
  `ai_grid_create_all_obstacles` ai:0x10031750 -> `ai_grid_cell_create_obstacles` ai:0x10031690): per cell (column j,
  row i, index i * w + j) type = +0x60, sx = +0x64, sy = +0x68 (a 1 becomes 2; in cells of type 0 and 9 the two
  size arrays hold stale pointers, unused). With X = 256 j, Y = 256 i, `ai_grid_cell_create_primary_obstacle` makes
  types 1/5 (X, Y, X+255, Y+sy-1), 2/6 (X+256-sx, Y, X+255, Y+255), 3/7 (X, Y+256-sy, X+255, Y+255), 4/8 (X, Y,
  X+sx-1, Y+255), 9 the whole cell; `_secondary_obstacle` adds 5 (X+256-sx, Y+sy, X+255, Y+255), 6 (X, Y+256-sy,
  X+256-sx, Y+255), 7 (X, Y, X+sx-1, Y+256-sy), 8 (X+sx, Y, X+255, Y+sy-1) (`ai_obj_init_rect`, map units; flags
  0x60c1, which collide with persons). Checked: none of the 4112 linked person boxes in the samples overlaps one,
  while 125 of them stand in partly blocked cells.
- **Placed colliders** (section 2, groups expanded; flags +0x58 without 0x800/0x300): pos plus the geometry's offsets
  (1/64 units; kind 0 +-(+0x98 >> 6), kind 1 points, kind 2 corners) as an axis-aligned hull, a square of the
  farthest offset when the angle +0x78 is non-zero. This is **conservative**: 23 of the 4112 sample boxes touch such a
  hull (rotated or concave shapes), so some legal spots are refused, never an illegal one accepted.
- **Other persons' boxes** (no two linked persons closer than 100 on both axes in any sample).

A refused move is retried after the others moved, then tried at the nearest free spot 101 or 202 units away
(8 directions); with none free the person keeps the file's place. **The hero** goes first and is handled the same
way (a spot beside the wall is closer to where the rebuild left him than the file's old place); the place he was
written to is returned in `SaveGameFiles.HeroPlaced` and `SaveService.Save` writes the camera B goal from it, so the
rebuild (which reloads him from the camera focus) and the original (from the link) agree. Other persons reload in the
rebuild from the snapshots, which carry the written place. Left alone, and why:

- **Section 1c** (the map's three grid arrays) and **section 4** (the cell-walk keys): they belong to the static grid
  obstacles (`ai_grid_create_all_obstacles` ai:0x10031750 builds the cell objects from them at load; the walk writes
  their sub-objects' keys, `ai_load_keyed_object_auxiliary_entries` ai:0x1000dc90). Within one level +0x60 and the walk
  count are the same in every sample; +0x64/+0x68 differ between sessions (stale heap pointers), never with the persons.
  No link key or link visit key occurs among the walk keys.
- **Section 2** (transforms, teleports): the level's placements; identical field for field in every sample of a level.
- **Snapshot +0x20** (the frame), **+0x0** (motion ref): rebuilt by the loader from +0x168 / the actor; unchanged.
- **AI task tree** (+0x12c..+0x134 poly graphs): holds map x/y goals (poly 0x29 +0x2c/+0x2e and +0x84/+0x86, poly 0x11
  +0xc/+0xe, poly 0x3a +0x10/+0x12) that often equal the person's own spot (a guard post, a walk target). Kept as long as
  the person still has the orders the file says: it may walk back there, as in the original after its own move. A person
  with other orders gets a new record (5.10).
- **Persons who died in the rebuild**: written as dead bodies since NF-032 (5.7).

Switch: `OriginalSave.AiWriter` (`SB_AI_WRITER=0`) = false keeps the old in-place snapshot patch. When the writer does not
apply (level changed, person order changed, parse failed) the behaviour is as before (6, aistale).

### 5.7 Level changes and dead bodies (NF-032, rebuild)

Evidence (67 parsed samples, 6 of them original; ai.dll loader `ai_load_actor_with_optional_spatial_link_and_register`
ai:0x1000a0d0, `ai_file_read_shared_named_resource` ai:0x10049ab0):

- **Actor forms.** Current level living: a kind-0 link. Current level dead body: no link, list node != 0 (the loader only
  tests it for 0, then puts the actor on the bodies list map+0x48 and takes x/y from +0xe0/+0xe2), no task
  (+0x12c..+0x134 = 0 in all 503 PSTART bodies), +0xa8 = 1, +0xa0 = the death motion's aux key, the death motion
  (an unnamed resource on a pathfind fall motion) at its last frame (+0x168 = 423, 461, 487, 595, 601, 719, 773, 791, 403
  for males, 47 for spiders). LSTART (any level not current): no link, list node 0; the record is otherwise kept as it
  was: a person parked from PSTART keeps task, motion and frame (cave -> nextday, same session: MEL, LAEN), only the
  snapshot reads 100, 100 after a reload; restored to PSTART it gets a link again with the same task
  (ravenscar-cleanup-6 -> at-hammers-smithy: HAMMER, ALLIS, MAD_FARMER_2; the dead ER_BRIG_2 comes back as a body).
  "Never ran" actors (all-zero arrays) are just LSTART records of levels not visited yet; nothing else is special.
- **Static keys.** Every non-nested resource `source` is a pathfind pair A key or a motion cache entry's +8 key; every
  aux key (resource aux, poly aux+0x34, actor +0xa0 when +0xa8 != 0, +0x194) is a pair B key or a motion cache +0xc key
  (all samples, no exception; +0x194 is always 0). The 402 pairs have 343 distinct keys, repeated at the same indices in
  every file. No actor field holds a section 2 or link key (one coincidence in 67 files): actor graphs are self-contained.
- **The AI clock** (level +0x10) is not tied to s_main's game time: AI clock - game time is 1010 in the install's fresh
  save-1 (game time 0.01) and grows to 1030..5690 (ratio 1.03..1.11) in the others, so the original does not keep them
  equal. The writer uses the source file's clock plus the game time elapsed since it was loaded.

**The writer** (`AiLevelAssembler`, called by `OriginalSave.ApplyPersons` when s_ai.sav no longer matches the person
or the level): the files' s_ai.sav is parsed at the first level change (`SaveGameFiles.AiSource`: model, person order, dead
flags, level, game time). At the save, sections 1c, 2 and 4 are built from the header level's own data files
(`AiLevelBuilder`, 5.8) and 1, 1b (not tied to a level) come from the source; no original save of the level is needed
(until 2026-12-30 one was, and most levels have none). Section 3 is
written in the s_main order (PSTART, then every LSTART record by group), each person from its own record in the
source (`OriginalSave.MatchOrder`: same key, else same name), copied by `AiKeyRemap`: every shared object and link gets
a fresh key (unique against every key value of the output, per source object, so sharing inside the source is kept;
a dword repeating a reference's key right before it is renamed too), source/aux keys are translated by pair index or
by motion cache name (a missing entry is appended, a merged one gets the count added). Then the form: PSTART living ->
a kind-0 link (+0x98 = 3200, pos[2] 0: stale in the samples) and `AiActorPlacement.Place` to the rebuild's position
(a person with no free spot is put there anyway and the save is marked incomplete); PSTART dead -> body; LSTART ->
no link, list node 0 (dead: +0xe0/+0xe2 = the limbo record's x/y). CAMSTART dword 14 (the followed g_obj_table index) is set
to the hero's new index. The result is parsed back before it is used.

**Killed in the rebuild** (also on the file's own level): the living record is replaced by a new one in the fall the
person died in (5.9). Only when the data files do not describe it (a girl has no fall in the original) an original dead
body is copied instead (`AiDeadBodySample.Pick`), and without one the save is marked incomplete.

Falls back to the old behaviour (s_ai.sav kept, `aistale`, save marked incomplete) when the persons' records are lost
(below), the level has no data files, a key cannot be translated, or the result does not read back.

**The mark of who is where** (actor +0x0 / +0x4): current level -1 / -1; away and alive 0 / the level's slot; away and
dead 1 / -1; taken off the map by a script (the group past the levels) 0 / -1 and no orders. Until this was written
(2026-12-30) a living person of a level left in the same session kept -1 / -1 and was missing in the original when the
hero came back there: Hammer's smithy was empty.

**In the original** (2026-10-27, checked in the unmodified game):
- killed person (nextday, V1_SKEL_3, through SaveService): loads, no crash (`gkill-*`);
- there-and-back (nextday voc1 -> southsq -> voc1, rebuilt over its own sections): loads (`back-*`);
- real level change (nextday voc1 -> southsq over cave's sections, through SaveService/PlaySession): first **crashed**
  (`inv_refresh_list_selection` 0x41ae76, g_player_obj_id = -1); with the old copied s_ai.sav it failed with R6025.
  **Root cause: s_main, not s_ai.** IMID (map cell heads) kept the old level's size (voc1 128 x 128 = 65536 bytes)
  while the original reads width x height dwords of the header level (southsq 64 x 64 = 16384 bytes,
  `save_load_world_sections`), so PSTART and every later section were read shifted: no record named P, no hero.
  Evidence: every sample's IMID is 4 x the `<map>.hed` width x height of its header level
  (`ImidMatchesTheHeaderLevelInEverySample`); variants that changed only the camera index, the MINE tail, the AI clock,
  the hero's record or the PSTART order all still crashed. Fixed in `WriteMapItems` (SaveService passes the level's
  size); the same save then **loads** in the original with the hero on southsq (`fix-*`); with the switch off it still
  fails (R6025: the old level's s_ai.sav), as expected. Only this one level change was tried, and its LASTTELE was set
  by hand to a southsq teleport because the test session entered the level without one.

### 5.8 The level's part, stale files and the hand (rebuild, 2026-12-30)

**The level's part from the data files** (`AiLevelBuilder`): the grid arrays from the map's cell shapes, one spatial
entry per `<map>.dat` placement from its model's `.col` shapes (a group of rectangles, polygons and circles, angles in
units of 325.98386 per radian), the door colliders' flags from s_main's door records (0x4cf closed, +0x400 open,
+0x1fc00 locked), two strips per teleport (far, then near), the walk keys per cell. All 66 distinct original saves
(24 levels) are reproduced (`BuiltLevelPartIsTheOriginals`), except values the original never set (stale pointers) and
the order of the shapes inside 5 of 114 groups.

**Which level a file is for.** The writer used to compare only the persons' order. Late in a game few persons have
records in the files (the hero, everybody else parked), so the order is the same on every level, and the old level's
s_ai.sav was kept as if it were right: the original stops with R6025 or crashes in ai.dll. Now the level is compared
too (`SaveGameFiles.AiLevel`).

**Slots that already have a wrong file** are not repaired (test saves; the rule is to fix the writer). They load in the
rebuild as before, are tagged incomplete by their next save (`OriginalSave.AiFitsPersons`: the file reads as the
header level's and has an actor on the map exactly for each PSTART person, as every original save does) and are never
the source of a new file.

**The weapon in the hero's hand** (`AiHeldWeapon`). Actor +0x70/+0x74/+0x78 = group, number and stance class of the
held item, repeated in +0x7c/+0x80/+0x84; +0x88..+0x90 = -1; +0x20/+0x24 = angle and distance (-185, 265 for class 3,
else 0, 160). `ai_obj_init_anim_slots_and_rebuild_pathfind` (ai:0x100531d0) sets them, `ai_obj_reset_anim_slots`
(ai:0x10053190) clears them to -1; the class is `objmgr_item_max_spell_kind_stdcall` (0x532250). In every original save
they name the item in GameObj +0x174. Now the actor follows the hand at every save, on the same level too.

**The hand as drawn** (`HeroSave.ShowHands`) is s_main's: the person's `slot_enabled` part 12 draws the item of render
slot +0x178, part 13 that of +0x17c. In all 6549 human persons of the original saves a part is on exactly when its slot
has an item. The rebuild never changed the flags, so they stayed as in the file the game was begun over: on with empty
hands, the original crashes when the hero is drawn (`gfx_draw_actor_held_item_model` 0x41c91c, eip 0x41c9e9, the first
playthrough's saves); off with a weapon in hand, the weapon cannot be seen there (the second's).

**In the original** (2026-12-30, a private copy, hidden; screenshots looked at). Two journeys played with this build
through the game's own code, each level entered by a teleport, scripts run, weapon in or out of the hand, saved, and
loaded again after every second save: a new game (12 saves) and on from an original save (12 saves). Eight of them
(eriv, emoors, thard, wsoul1; eriv, ravcar, dune, lilith) load without a crash, the hero where he was saved in seven;
in the eighth (eriv) the camera shows a roof at his place. A drawn hammer is seen in his hand. Control: the ravcar save
with only the hand part switched on (one byte) crashes at 0x41c9e9; a save of the first playthrough that crashed there
loads with only that byte switched off. The persons first placed in the rebuild were still missing there: 5.9.

### 5.9 Persons first placed in the rebuild (2026-12-30)

A person a script places for the first time after the game's first save has no record in the files. It used to be kept
in s_rebuild.sav only, so the original had an empty level where the rebuild had 30 brigands (252 persons after 12 levels
of a new game). Now `OriginalSave.AddPlaced` makes the records from the player's data files, as the original makes them
when it places the person:

- **s_main.sav** (`PersonRecordBuilder`): the GameObj from the cinfo archetype (skills, health, armour, elements,
  level), the next object serial, the drawn parts (a hand part only with an item in it; none for a skeleton that fell
  apart); its items as for any person (`WriteKit`). On the header's level it is added to PSTART (at most 99), else to
  its level's LSTART group (at most 150).
- **s_script.sav**: the character's `spawned` mark.
- **s_ai.sav** (`AiNewActor`): the actor as ai.dll makes one that has not moved: the motion (standing, the fall it died
  in, the end of a capture, or the frame of a `PlaceC ... mcap` body) as a motion table pair or motion cache entry, the
  wrappers for the model's proportions and the weapon's reach, both snapshots, and its orders (5.10).

`NewPersons` reads cinfo.dat itself, so a rebuild fix of an archetype stays out of the save. The heading written is the
way the person faces **as drawn**: a motion can end turned (a fall by up to 67 degrees, Elsbeth's and Horath's captures),
the original adds that turn itself, so it is taken off +0x16c. Checked: both builders reproduce every person of all 66
distinct original saves, except pointers and leftovers of earlier motions (`NewPersonRecordTests`).

A person that cannot be made is named in the save's `Incomplete` reasons and kept in s_rebuild.sav as before.

**In the original** (2026-12-30, screenshots looked at): Elsbeth on her table and Horath on his bier lie as in a game
played there; the dead adventurers of tert1, a skeleton of stemple, brigands and guards stand or lie where saved.

### 5.10 Orders (actor +0x130)

What a script told a person to do is a tree of ai.dll objects at actor +0x130, built by the factory each command calls
(0x5c4130 -> ai.dll). `AiOrders` builds the same trees, `PersonOrders` reads them off the script lines the rebuild keeps
for the person (`ControlRecord`, person-control.md G). +0x14 = 1: the orders are carried out. The classes of 5.4:

| class | what it is | fields |
|---|---|---|
| 0xf | sequence | items, current item, +0xc: 0 once, 1 for ever (`SequenceLoops`), 2 at random (`SequenceRandomlySelects`) |
| 0x12 / 0x13 | switch on sight of the hero / on a script flag | +0x4 when it holds, +0x8 when not; 0x13: +0x10 the flag |
| 0x29 | go to a point (`MoveC`, `Engage`, the walk of a `TDCapture`) | +0x84/+0x86 the point, +0x6c with a heading, +0x68 it, +0x48 stop this far off, +0x60 1: +0x64 is the way to move (0 walk, 3 run) |
| 0x2a / 0x2b / 0x2c | wander / in a rectangle / run away from (+0x88) | 0x2b: +0x80..+0x86 the rectangle |
| 0x26 | play a capture | +0x24 `special\<file>`, frames and script flags to set there |
| 0x37 | fight | +0x28 1 and +0x24 2: the hero; +0x70 type 5 / 8: `MeleeAttack` / `MeleeAttackBLands`; +0x10 1: standing still; +0x6c the archetype's macro (weapon group, record, class, move), +0x28 of it where the macro repeats |
| 0x3b | use the archetype's abilities while +0x8 runs | +0x18 at whom, entries `S_<action>`: the launcher it is shot with (group, record, from the things it carries), kind, delay, nearest, farthest, condition |
| 0x1a(0x2d), 9(0x2e) | a spider's fight; `Follow` (Barthelago in talen, Laen in manorext; ai 0x10008090) | +0x40 whom; 0x2e: +0x48 1 near enough, waiting |
| 0x11 | leash | +0xc/+0xe the place, +0x10 near, +0x14b far |
| 9, 0xa, 0xb, 0xc, 0x16, 0x18 | for ever; until the hero is seen; until damaged; a failure counts as done; until it succeeds; back to the start | +0x8 the order inside |
| 7, 0x3c | wait; at most so long | seconds, the AI clock at which it is over |
| 1, 2 | look at (head / body) | |
| 6, 0x3a, 0x40 | wait until damaged; hold a position; set a script flag | |

A `TDCapture` is a sequence [walk, capture] inside a second sequence of one; `AddControl` on it adds to the inner one's
place, without the second. `SequenceLoops` / `SequenceRandomlySelects` put a single order in a sequence of one.
`AttackDemo` is the fight on a leash (near 1200, far 2500) at the person's place.

**When orders are written.** For a new person always. For a person of the files only when they are others than its record
says (`AiOrderCompare`: the same objects with the same settings, down to the flags a capture sets and the way to face; planned paths, clocks and the place of a loop are
running state): then the whole actor is made anew (`NewPersons.OrdersChanged`, `AiLevelAssembler.Renew`). `StopC`: none.
So a save nothing happened in keeps its bytes (all 66 original saves, loaded and saved). The persons of an original
save without s_rebuild.sav run the routine SETUP would give them; that is a guess, kept as `assumed` in s_rebuild.sav,
and never written over the file's own orders.

Checked against the original's saves: on five levels' saves of new games 172 persons have exactly the orders they have
in at least one original save; the others were at another point of the story there, or walking home
(`PersonOrdersSaveTests`).

**In the original** (2026-12-30, a private copy, hidden; screenshots looked at): the revolutionaries' camp guards saved
beside the hero kill him; a moor hunter (`Filter Timeout 15 AttackDemo2`, then run away) strikes and is gone; saved
unseen, the camp's guards walk their patrol, also when the hero comes there by a teleport from the level he was saved
on; Hammer, told to `Wander` after an original save was loaded, walks about his smithy. The last save of a journey over
12 levels (351 persons) loads.

## 6. The rebuild and the original files

- **Round trip**: `SaveMainFile` / `SaveScriptFile` keep every section as bytes (records as raw arrays with accessors), so
  any file reads and writes back identically (all samples). Section lengths that depend on level data the file does not
  store (IMID cells, MINE transforms, LSTART level count) are found by the next tag.
- **Load** (`OriginalSave.Load`): level + last teleport from the header, the door table, flags, quest log, the player's
  gold / hp / mana, backpack, equipment and held item (with container contents) from the GameObj and its entities. The
  position comes from the camera's B goal when the camera follows the player (`gfx_camera_set_b_goal_to_target` sets
  it to the followed person's map x/y): exact for normal play, off during a cutscene. Everything else stays in
  `WorldState.Base` (the parsed files).
- **Save** (`OriginalSave.Apply`, `SaveService.Save`): written over `Base` (the files the game was loaded from) or, for a
  game begun in the rebuild, over a template: an original save, the same level's least advanced first, never a broken or
  incomplete slot (`SaveService.TemplateDir`, docs/save-provenance.md "Templates"). Rewritten:
  flags (sorted), quest log, door records' state/flags/speed/progress, the header's level / map / last tele when the
  level changed, the player's gold, hp/mana, items (each item reuses its old entity record; new items take a free
  record (group 0xff) or a new one at the end; dropped ones are freed), the camera B vectors (hero position). An
  unmodified load + save is byte-identical (tested on all samples).
- **Persons** (`OriginalSave.LoadPersons` / `ApplyPersons`, `WorldState.Persons`): every PSTART (current level,
  positions from 5.2) and LSTART (other levels) person by level + name: hp, mana, dead (hp <= 0), position, held
  item and backpack. The session turns them back into live persons per level (fighters for archetypes with a weapon
  or macro, the scripted NPC slot for Allis; dead ones lie in a fall pose); the others stay in the store and answer
  `ISDEAD-` / `ONMAP-`. Saving writes hp, the fallen flag (+0x40 = 1 when a person died in the rebuild) and positions
  (limbo x/y/heading in s_main; the current level's actors and the hero in s_ai.sav through the parsed model, so the
  original places them there too: 5.6, NF-031) only where they changed, and the backpack when it changed
  (`WriteKit`: AwardOb items, a death in the rebuild empties it; inventory.md 3). RemoveC / KillC / PlaceC move the
  record as the original does (since 2026-12-06): RemoveC to the LSTART group past the levels (group = level count,
  `SaveLimbo.SendToLimbo`), PlaceC from any group into PSTART (`TakeFromSlot`), KillC / ResetStats delete it
  (`SaveLimbo.Delete`); s_ai.sav is rebuilt for the new order as for a level change. Persons the file has
  no record for get one (5.9), and changed orders are written (5.10).
- **Level changes** (`SaveLimbo`, `OriginalSave.MovePersons`, called by `PlaySession.EnterLevel` on every travel and by
  `Apply` when the files' PSTART is another level's): as `level_unload_objects_to_limbo` 0x58eec0, every PSTART
  person (hero included), last to first, becomes a 0x278 record appended to the left level's LSTART slot (GameObj copy,
  slot_enabled + count, actor x/y/heading from the live person, slot index, time = T + 40 x 0.25 - 10, seed, +0x40;
  +0x264 and unused slot dwords 0, as in all 53112 sample records). As `level_finish_load_and_init` 0x58f810 /
  `obj_restore_saved_person` 0x545d88, the entered slot's records come back last to first over 40 steps from T - 10
  (only records older than the step's clock; last pass T + 0.01), then the hero is taken from his limbo record and
  appended (`obj_place_or_spawn_by_name` 0x5c9640). So a save on B after A has B's persons + hero in PSTART and A's
  in A's slot.
  **s_ai.sav is rebuilt** for the new level and person order since NF-032 (5.7, 5.8); when it cannot be (records lost,
  switch off), as before: once the level or the
  person order (PSTART, then LSTART by group) differs from the one it was written for (`SaveGameFiles.AiLevel`, `AiOrder`), its
  positions are neither read nor written, the sidecar says `aistale` and carries the PSTART persons' positions as
  `body` lines. The original exe would mis-read such an s_ai.sav (this was already so for any save whose level
  changed).
  Old rebuild saves (2026-10-26) with a sidecar `pstart <level>` line (or inferred: `OriginalSave.InferPersonsLevel`)
  still load with those persons on their level; their next save moves them as above and drops the line. Every sidecar
  written since 2026-12-30 without that line has `pheader` instead: the persons are the header level's, nothing is
  inferred (a person alone on a level whose script does not name it was moved to the level that does). The MINE
  transform tail is reused only on the level it was loaded from (`MineCarts.SavedLevel`); IMID is rebuilt for the
  header level whenever the level changed (`WriteMapItems`).
- **Compatibility**: the rebuild reads every original save. A rebuild save is a valid original file set; when the game
  was loaded from an original save on the same level the original can load it with the rebuild's inventory, flags,
  quests and doors, and (since 2026-10-27, NF-031, 5.6) with the current level's persons and the hero where the rebuild
  left them, persons first placed in the rebuild (5.9) and everybody's orders (5.10) included. Not carried over: a fight in
  progress (the attack begins again), shops. World items (picked up, found,
  dropped) and the nwobj flags are written since 2026-10-22 (world-items.md B).
- Save dir: `SB_SAVE_DIR` (use a writable copy of `data/save`), default
  `<LocalApplicationData>/ReSoulBringer/save`; the load menu falls back to the install's `data/save` (read only).

### 6.1 The hero: coverage (audit 2026-10-23)

Tests: `HeroSaveTests` (every sample's loaded hero = the values decoded from the file; every field changed ->
Apply -> reload; a live PlaySession saved through SaveService and loaded into a fresh session). Code:
`OriginalSave`, `HeroSave`, `Combat.HeroRestore`.

| state | where in the original | rebuild read | rebuild write | notes |
|---|---|---|---|---|
| hp / hp max / mana / mana max | GameObj +0x2c..+0x32 | yes | yes | |
| alive | hp > 0 | yes | yes | **fixed**: a loaded save now revives the hero fighter (`Dead` used to stick after a death) |
| six stats (base / effective) | +0x18 / +0x22 | yes | yes | effective rewritten only when equipment/modifiers change it |
| stat points | MACSTART u16 0x6b84b4 | yes | yes | |
| experience / level | +0x34 / +0x38 (+ save.dat +0x82) | yes | yes | |
| RememberEP copy | s_script head dword 0x1e786a0 (+21) | **fixed** | **fixed** | was always 0 after a load |
| position | camera B goal (s_ai snapshot when moved) | yes | yes | |
| heading | s_ai actor snapshot +0x24 | **fixed** | **fixed** | was never loaded (hero faced 0) and only written with a move |
| level / entry | HEADERSTART, LASTTELE | yes | yes | |
| backpack (25 slots, positions) | +0x100, entity +0x48 | yes | yes | slot index = array index |
| equipment / paper doll (19) | +0x180 | yes | yes | |
| bags / containers contents | entity children +0x4c / +0xb0 | yes | yes | |
| gold | +0xa4 | yes | yes | |
| identified, condition, charges, quantity, label | entity +0x49 / +0x0e / +0x0c / +0x4a / +0x18 | yes | yes | |
| held / drawn weapon | +0x174, render slot +0x178 | yes | **fixed** | the combat fighter's drawn weapon was never copied to `Held` nor restored from it; +0x178 now follows +0x174; sheathing writes -1; since 2026-12-30 the shown hand part and the actor record in s_ai.sav follow too (5.8) |
| HUD selection (list mode, item + action slot per list, selected slot) | ADSTART | **fixed** | **fixed** | `WorldState.HudItems` (the Hud uses it); unchanged words kept verbatim |
| combo / sequence slots | MACSTART 10 x 0x2b0 (+0x204 count, +0x208 action ids) | **fixed** | **fixed** | `WorldState.Combos` = `CombatSystem.Combos`; the whole records (names, loop row, group/record/flag arrays) are `ComboBook`, written raw (combo-screen.md A4) |
| game clock / time of day | MISCSTART double g_game_time | **fixed** | **fixed** | `ScriptEngine.GameTime` restarted at 0 on load |
| timed stat modifiers (potions, effects) | MISCSTART 0x4c records | yes | kept | the rebuild never changes them; no sample has any |
| journal / quests | s_script QUESTLOG | yes | yes | |
| flags | s_script FLAGS | yes | yes | |
| hex stones activated | s_script HEX_STONE | yes | yes | |
| map knowledge (compass list) | s_script HEXCOMPLIST, MISC compass dwords | yes | yes | (compass work, 2026-10-23) |
| drunken camera roll | MISCSTART shake intensity / phase (after the 0x24 queue), CAMSTART dwords 12 / 13 roll / roll goal | **fixed** | **fixed** | `HeroSave.ReadShake` / `WriteShake` -> `WorldState.Shake*` -> `FollowCamera.Shake` (`PlaySession.LoadWorld` / `SyncWorld`); before 2026-10-27 a load kept the previous game's roll |
| scripted fire / burn boxes, daze sparks, vomit | EMSTART records: init 0x4f3470 / 0x4f2970 (ids 0x19 / 0x1a) / 0x4f27d0 (raw pointer, not in the table), 0x4e64e0 (0x21), 0x51d9d0 (0x63); timer 0x4f3d40 (2), spawn 0x4f2490 (5) / 0x4f14f0 (0xd) / 0x4f11a0 (0x15) | **fixed** | **fixed** | `Fx/FxEmitterSave.cs`: owner byte +0x1d (PSTART index) <-> person name; restored after the level's persons exist (`ParticleSystem.ImportSaved`), written back in place (`ExportSaved`, unchanged records byte-identical). The pool10k particles themselves are not saved (as in the original) |
| hero's daze (mshrm_trippy confusion) | s_ai priority slot +0x134 (a poly ref, parsed; class meaning not decoded) | rebuild sidecar | sidecar | `s_rebuild.sav` `daze <seconds>` line (`CombatSystem.HeroDazeLeft` / `RestoreHeroDaze`); an original save: inferred from the hero's EMSTART daze record as 1.5 * timer / 33 s (`FxEmitterSave.InferHeroDaze`). The restored sequence restarts its random wander / stagger step. NPC dazes (spell 124) are not carried |
| hero's position when the camera focus cannot give it | CAMSTART B goal (dwords 9/10), read only when CAMSTART dword 14 is the hero's PSTART index | rebuild sidecar | sidecar | `s_rebuild.sav` `hero <level> <x> <y> <heading>` line, written when `OriginalSave.FocusHolds` is false (an aistale save keeps its template's camera, which follows another index) and preferred on load when its level is the save's. Without it such saves reloaded at the level's start point (playtest 2026-11-03) |
| other poisons / spell effects in progress | EMSTART particles, s_ai | no | kept | not modelled |
| 16 action slots | MACSTART 16 x 0x208 | no | kept | meaning not decoded |
| armour / resistances, school XP, GameObj flags | +0x3a..+0xa3, +0xa8 | no | kept | a new game written over a template inherits the template's values |
| attack queue, target, combat stance mid-move | s_ai / not saved | no | no | a load resets them |

### 6.2 Continuity audit: every saved state, by file and tag (2026-12-07)

What the original keeps per save, and what the rebuild does with it: **R** read on load into live state, **W** written
back from live state, **K** bytes kept as they were (round trip), **L** lost (the rebuild neither restores nor keeps
it). Tests: `SaveContinuityTests`, `SaveGameTests`, `HeroSaveTests`, `StatusEffectSaveTests`, `OriginalSaveFixtureTests`.

| file / tag | state | rebuild |
|---|---|---|
| s_main HEADERSTART, LASTTELE | level, map, last teleport | R W |
| s_main 0x2092cec block | compare block | K |
| s_main ISTART / IMID | map items, cell chains | R W (IMID rebuilt on a level change) |
| s_main PSTART | current level's persons: hp, kit, fallen flag; the hero (6.1) | R W; other GameObj bytes K |
| s_main DSTART | door table | R W |
| s_main CAMSTART | camera A/B, followed object | B goal R W (hero position), hero index W on a level change, rest K |
| s_main MISCSTART stat modifiers (0x35559a4) | hero ("P") records | R W |
| | other persons' records | R W since 2026-12-07 (were K, never on the person, kept after a level change); an owner not on the level (not live, not in PSTART) is not written again (0x46aa80 drops it on the first frame) |
| s_main MISCSTART | game time, compass, jammed | R W |
| | object-effect queue 0x2092f68 | R W (`ObjectEffects`): each entry on its saved owner; an absent owner's entry kept under its name until its kind's gate (0x5839d0) |
| | shake intensity / phase | R W |
| | doves 0x3540560 | K; the live doves are placed again by SETUP's dove lines (`ScriptWorld.NeededOnLoad`) and TempSetup |
| | the combo spell's ground point (0x36710d8, 3 x u16) | R W |
| | target id, hud flags, serial counter, 0x3532c24, 5 dwords | K |
| s_main EMSTART | fires, daze, vomit, puzzle, lock-door, glow fountains, cart sparks | R W |
| | effects the rebuild does not simulate | K on the save's level; dropped since 2026-12-07 once a level was left |
| s_main LSTART | other levels' persons | R W (`SaveLimbo`) |
| s_main MACSTART | action / sequence slots, stat points | R W (6.1) |
| s_main MINESTART | carts, transform tail | R W (`MineCarts`) |
| s_main LINTERSTART | pending string commands (`od_`, `t_`, ...) | K (consumed within a frame) |
| s_main SHOPSSTART | shop stock | R W |
| s_main ADSTART | inventory panel selection | K |
| s_script part 1 | timers, options, player model stage | 6.1 / K |
| s_script FLAGS, CHAR_WOBJ_MAN, QUESTLOG | flags, world objects, quest log | R W |
| s_script CHARINFO +0x18 | alignment (SetGoodBad) | R W since 2026-12-07 (was L: reload restored the archetype's side) |
| s_script CHARINFO +0x14 | spawned once | K (not tracked: a second spawn in the rebuild gets kit and stats again) |
| s_script CHAR_PROFMAN, HEX_STONE, HEXCOMPLIST, CSWAPMODELLIST | profiles, hex stones, compass list, model swaps | R W |
| s_script CHARSET, DOORKEY, CHAR_MACRO_MAN, SCRIPT | static data from the .s files | K |
| s_script MESSAGEPUMP | messages on screen | K (not shown again) |
| s_ai.sav | persons' positions, dead bodies (5.6, 5.7) | R W |
| | AI tasks, controllers, attack state, the kraken controller (class 0x3f) | K in the file; the rebuild's own controllers are s_rebuild.sav lines |
| s_rebuild.sav | controllers, poses, daze, bodies, carry, aistale | R W (rebuild only) |

Not saved by the original, or saved but rebuilt by the scripts on load:

- **Script effects and fauna** (docs/mechanics/script-fx.md). The 10000-pool fauna is never saved: both games place it
  again from TempSetup. The permanent script emitters (FX_WellOfSouls, FX_WaterFountain) are 100-pool records the
  original saves *and* starts again in TempSetup after a load, so the original shows two (as OB-016 for fires); the
  rebuild does not save them and TempSetup makes one. Timed script emitters (finite lifetime) are lost on a reload in
  the rebuild (the original keeps them). Not fixed (fidelity: no OB entry; a proposal would mirror OB-016).
- **Kraken controller** (class 0x3f, docs/mechanics/kraken.md): in s_ai.sav in the original; the rebuild starts it
  fresh on a load. NF-037 refuses saves near bosses, so this is reached only by a save made before the fight.
- **NPC cooldowns, ability clock, attack state, leash** (`Fighter.Cooldown`, `AbilityNext`, `FighterAi`): s_ai.sav in
  the original (not decoded); reset on load in the rebuild. NF-037 refuses saves in a fight.
- **NPC attributes**: the rebuild restores them from the archetype (`RestoreFighter`), the original from GameObj
  +0x18..+0x20. Equal in every sample (12492 person records, 0 differ): `obj_spawn_npc_from_info` 0x613ff0 copies the
  archetype's and nothing else changes them except the stat modifiers, which are now restored on top.
- **Scripts**: a load runs EnteringMap and TempSetup only, in the original (script state comes from the SCRIPT block) and
  since 2026-12-29 in the rebuild (`ScriptWorld.EnterLevel`). Before, the rebuild ran SETUP too: a save made in
  lilith's domain came back at its start with the hero's equipment taken again. Two kinds of SETUP lines still take
  effect on a load, because the original has the state in its files and the rebuild's load does not: the dove
  commands, and, for a save without `s_rebuild.sav`, the routines of persons without a controller record. The new game
  is entered like a load but runs SETUP (`gd_RUN_STARTUP` is not set yet). Music an area's SETUP starts is not started
  by a load, as in the original.

- **Item records** (s_main entities): every item has one of its own (none of 396 original sample saves shares one). The
  rebuild writes an item over the record it was read from and gives new items a free one. Until 2026-12-29 the record of
  a dropped item could go to a new item and then be written over by the dropped one, an item picked up and put down
  elsewhere came back at its old spot, and a used-up item could cut off the others of its map cell (+0x14 chain). Now a
  record goes to one item only (`OriginalSave.WriteItem`), moved items are written again (`MovedOnMap`) and gone ones
  leave the chains first (`UnlinkAll`). A save that already has two items on one record gets them parted on the next
  save. Tests: `ItemRecordSaveTests`.

Level changes in the original (`level_unload_objects_to_limbo` 0x58eec0) drop every stat modifier and object-effect
queue entry not named "P"; `level_finish_load_and_init` 0x58f810 empties the effect pool (fx_reset_state). The
rebuild now does the same with its live state (`CombatSystem.DropNpcModifiers`, `PlaySession.LeaveLevel`) and with
the base file's records (`WorldState.LeftLevelSinceBase`: `MagicSave.Apply` drops other owners' records,
`OriginalSave.DropStaleEmitters` drops unsimulated EMSTART records). On a load the original runs the strcpy-"P" loops
of `level_load_cam_invis_models` 0x598bf0 (lines 129-133) over the tables of the game being left, *before*
`save_load_world_sections` 0x5998a0 reads MISCSTART (`save_read_game_file` 0x598190 lines 72 and 74), and does not
call `level_finish_load_and_init` 0x58f810. So loaded modifiers and effect entries keep their owners. Resolved
2026-12-07: OB-009, which assumed the opposite, is withdrawn, and the rebuild matches the original
(docs/original-bug-fixes.md OB-009, `LoadedObjectEffectTests`). An entry whose owner is not on the loaded level stays
under its name and is removed by the tick at its kind's first open gate (0x5839d0); a modifier record of such an
owner by 0x46aa80 on the first frame.

## 7. Placed items, containers, picked-up / opened state

- Items lying in the world are MapEntity records with a map position (+0/+2/+4), their level (+0x38) and label, linked
  into the per-cell lists (IMID heads + `+0x14` next). Picking one up unlinks it from its cell and moves its index into the
  person's items / a container (`inv_pick_up_map_item` 0x540668); the same record lives on, so "picked up" = the entity
  is no longer in a cell list / is referenced from an inventory. Stacks split into a clone record (`inv_pick_up_one_from_map_stack`).
- Containers (chests, boxes, sacks, corpses' loot) are MapEntities whose template has flag 0x1000 (`IsContainer`,
  `ContMaxSlots` +0x52): their children (+0x4c, count +0xb0) are the contents. Taking an item clears its child slot;
  there is no separate "opened" flag in the entity. Lids/animations of chest models (if any) are not in the save.
- `nwobj.dat` (CNewWorldObjectManager) lists the scripted world objects: template, label, level, x/y, z offset,
  condition, quantity, children. On level entry `world_obj_list_spawn_for_level` (0x5f36c4) spawns every enabled
  (+0x24) not-yet-placed (+0x28 = 0) one as a MapEntity (with its child items) and sets placed = 1;
  `world_obj_list_enable_and_spawn_by_label` (0x535ca4) is the script side. Both flags are saved in s_script
  `CHAR_WOBJ_MAN` (decoded: `SaveScriptFile.WorldObjects`), so a placed object is never spawned twice and its state is
  thereafter the MapEntity's.
- Items dropped at runtime (dead persons' kit, `inv_drop_item_at_person`) are MapEntities too; there is no separate list.
  Placed items are fixed (nwobj.dat); the only random loot is the kit rolled for characters/creatures when they are
  first spawned (docs/mechanics/world-items.md A1).
- Level field +0x38 of map items: the level name for a cell chain's head, `"DN" + level` for the other entries of the
  chain, `"Someone"` once unlinked (picked up, burst sacks) (`map_cell_link_entity` 0x53bd1c). The nwobj order in
  `CHAR_WOBJ_MAN` is the reverse of the file; some template + label pairs repeat. Rebuild: world-items.md B.

## 8. Unknown / not decoded

- s_ai.sav (5): every section is parsed and round-trips, but most field meanings are unknown: the poly classes (AI
  tasks / controllers), the resource types beyond "motion wrapper", the actor fields other than the snapshots, the type
  and the point arrays, the pathfind per-group split (5.5). Only snapshot x/y/heading are rewritten.
- GameObj +0xa8 upper bytes; limbo +0x264.
- MapEntity bytes +0x06..+0x07, +0x11; GameObj +0x34..+0xa3 meanings beyond
  the names above; MISC dwords 0x3532c24, 0x2a98750, 0x359f4f8..504; MINE records; MAC records; the 0x278 limbo records
  beyond the GameObj-like pointer fields; 0x2092cec compare block; LASTTELE dword. All round-trip verbatim.
- s_script parts 4 and 6 are tag-delimited and kept raw (their writers are known, listed above). Decoded: CHAR_PROFMAN,
  CHARINFO (alignment written), HEX_STONE, HEXCOMPLIST, CSWAPMODELLIST. Not modelled: CHARSET (level -> model folder,
  static), DOORKEY (doors.s, never read back by the original), SCRIPT (loaded script names), CHAR_MACRO_MAN (macros.s),
  MESSAGEPUMP (messages on screen at the save), CHARINFO +0xc / +0x10 / +0x14.

## 9. Scrollable save list and testing library (NF-022, NF-023)

The Save and Load menus retain the original `ls_u` / `ls_d` background, five row frames,
fonts, title and Back button positions. Rows now show a window into an unbounded list.
Use the wheel, trade-screen arrow buttons, drag the gold scroll rail, or Up/Down and
PgUp/PgDn. Enter activates the selected row; Escape/Back returns. Labels and notes are
shortened to fit the existing frames. Save includes a final **New save** row.

Slots 0..4 retain the original `save.dat` headers and empty/used states. Additional
slots are `save5`, `save6`, etc., each containing the same original-format `s_main.sav`,
`s_script.sav`, `s_ai.sav` and optional rebuild controller sidecar `s_rebuild.sav`.
Their `entry.json` stores rebuild-only labels, notes, time and library provenance;
`save.dat` remains exactly five headers. To use an extra slot in the original game's
fixed menu, copy its files into an original numbered slot and update that index.
Existing format compatibility limits described in section 6 still apply.

Import a library root (all entries) or an individual entry:

```sh
export SB_SAVE_DIR="$PWD/local-saves"
dotnet run --project tools/sbtool -- savelib import /path/to/savelib
# or .../savelib/cave for just one entry
```

`local-saves/` is gitignored. Without `SB_SAVE_DIR`, imports and saves go outside the
repo in the existing user-data save directory. Start the rebuild with the same
`SB_SAVE_DIR`. Reopen the game to discover imports made while it was running.
The Load list marks imported entries **Library:** and displays their note. They
load through `SaveService.Load` exactly like ordinary saves. Import copies every
file from the slot named by `meta.json` (`save/saveN`), preserving original bytes
and any sidecar; the source library and its `save.dat` are never written. Each
import allocates fresh slots; repeating the command creates independent copies.
The Load menu splits the list with two header tabs (left and right of the title):
**Saves** (the default: everything not marked `Library`, i.e. the player's saves, the
quicksave, slots 0..4 and old slots without `entry.json`) and **Library** (the imports).
Left/Right or a click on a tab switches; the choice is kept for the session, not saved.
The Save menu has no tabs and lists own saves only, so an imported entry is not offered
for overwriting there (load it, then save to a new slot). `SaveListTabTests` covers this.
The importer also works without a game installation; loading requires game data.

`SaveLibraryTests` exercises 120+ list entries, wheel/arrows/drag, keyboard paging,
multi-digit selection, new-save allocation, two real library imports with byte
comparisons, normal imported-save loading, and saving/loading slot 105. Real-data
checks use `SB_SAVE_SAMPLES` or the default sample folder and skip when unavailable.

### Provenance (2026-10-27)

Every `entry.json` has a `Provenance`: `original` (written by the unmodified original exe), `decompile` (the original
exe running the study's hook DLL in a playtest: untrusted) or `rebuild` (written by this rebuild: untrusted until
checked in the original). Rules and evidence: [save-provenance.md](../save-provenance.md).

- Writers: `SaveService.Save` and the F6 quicksave write `rebuild`; `savelib import` writes the library class
  (`SaveProvenance.FromLibraryMeta`: only `note: pristine-Steam-save` saves are `original`).
- Old entries without the field are read as `decompile` when `Library` is set, else `rebuild`
  (`SaveProvenance.Infer`). Slots 0..4 have no entry.json of their own in older dirs: `rebuild` when SaveDir has the
  files, `original` when the list falls back to the install's `data/save`.
- `sbtool savelib classify [--apply] [--library dir] [--backup dir]` re-derives the class of every slot in
  `SB_SAVE_DIR` (dry run by default). A library entry keeps its library class only while its three files equal the
  library copy and it has no `s_rebuild.sav`; otherwise it was re-saved by the rebuild. `--apply` rewrites only
  existing entry.json files (backups in `build/entry-backup/<stamp>/saveN/`); save files are never touched.
- The Save/Load list's second line starts with **Original**, **Decompile** or **Rebuild** and is tinted: the original
  parchment yellow (220,200,150) for original saves, a warmer dimmer tone (200,160,120) for decompile, grey
  (180,180,165) for rebuild (`SaveLoadMenu.ProvenanceColour`).

### Player-entered save names (2026-10-25)

Choosing a Save row opens inline editing; Enter writes the chosen description,
Escape cancels without writing. See `ui.md` for original behavior and the rebuild
extensions. For slots 0..4 the name is stored in the original UTF-16LE description
at header +2 (64 code units including NUL), and also in `saveN/entry.json` `Name`.
For additional slots `entry.json` is the name source; `save.dat` stays five headers.
The menu editor retains the original 32-character limit; the service also enforces
the header's 63-code-unit capacity for other callers, truncating without splitting
a surrogate pair and stopping at NUL. The same normalized name goes to the sidecar.
Unedited header names and padding after their terminator remain byte-identical.
The gameplay save files gain no new fields. Load displays the persisted name.

## Quicksave slot (NF-013, rebuild)

The rebuild's quicksave (F6/F9, docs/formats/ui.md) is an ordinary rebuild slot `save<N>` (N >= 5, the first free
number when first made) with the original `s_main.sav` / `s_script.sav` / `s_ai.sav` files; only its `entry.json`
sidecar has `"Quick": true` (and `"Name": "Quicksave"`). There is at most one; F6 reuses it. It never uses
save.dat's five original slots.
