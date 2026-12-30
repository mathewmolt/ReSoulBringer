# Inventory, gold and quest log

Spec from inspecting the original; code: `Soulbringer.Formats.Items` (`ObjDat`, `ItemDef`), `Soulbringer.Items`
(`Item`, `Inventory`, `ItemCatalog`), `Soulbringer.World.QuestLog`, `Soulbringer.Ui.InventoryScreen`, script binding in
`ScriptWorld`. Tests: `SaveFormatTests`, `SaveGameTests`, `InventoryTests`. Save format: docs/formats/savegame.md.

## 1. Item templates: `data/obj.dat`

`CNewObjectManager::LoadObjectsTable` (0x5e37a0): whitespace tokens, records `START <group> ... END`; group 0..7,
records numbered per group in file order (group/record is what saves and items store). Shipped: group 1 (misc, 206),
5 (weapons, 46), 6 (armour, 58). `objmgr_record_read_from_stream` (0x5e3c50), in order:

| token(s) | field (0xf8-byte record) |
|---|---|
| name key, second key | +0x24 e_obj.uni key of the shown name ("na0004" = "Allis Ham's Key"); +0x2b second key (mostly "ude999" = "*") |
| 2 x 0/1 | flags 0x2000, 0x100000 |
| kind | +0x32: inventory tab kind (list mode 0->4, 2->5, 3->3, 4->2, 5->1; mode 1 = spell books) |
| name | +0 the id scripts use (`allis_key`) |
| 2D, 3D, 2 keys | +0x4 2D file, +0x14 model (`<model>.ob`), +0x34 / +0x3b unidentified name / description keys |
| 5 x 0/1, selector 0..5 | flags 1, 2, 0x10, 8, 4; 0x4000 << selector |
| max condition | +0x44 (durability; new items start at it) |
| 7 x 0/1 | flags 0x20..0x800 |
| weight, value | +0x48 (GetWeight), +0x4c (GetValue: price) |
| max stack | +0x50: > 1 = stackable (IsMultiple) |
| 0/1 | flag 0x1000 = container (IsContainer) |
| 5 bytes | +0x51, +0x52 container slots, +0x53 body slot (armour 4..10), +0x54 depth, +0x56 kind used by the find-by-type searches |
| u16, int, 3 floats, u16 | +0x58, +0x5c armour, +0x60..+0x68 resistances, +0x6c max charges |
| 80 x 0/1 | 20 rows of four columns into +0x74/+0x78/+0x7c/+0x80 |
| 2 ints | +0xe4, +0xe8 |
| 3 lists to `;` | up to 15 shorts each: +0xa6 (count +0x85), +0xc4 (+0x86, the original's loop tests the wrong count), +0x88 (+0x84) |
| int, 2 floats | +0xec, +0xf0, +0xf4 |

One shipped record (`mscroll_firefly`) is a number short; the original's stream drifts over it, the rebuild reads it
leniently. Names: `data/lang/<language>/<l>_obj.uni` (LangText).

## 2. Items (MapEntity)

Every item instance is a 0xc0-byte MapEntity (savegame.md 3.2): template group/record, quantity (+0x4a), condition
(+0xe), charges (+0xc), label (+0x18, the AwardOb label), level (+0x38), flags (+0x49 bit0 in a container, bit1
identified), container children (+0x4c, count +0xb0). Gold is the obj.dat `gold` template (`g_gold_item_group/record`);
its quantity is the amount, and in a person's hands it is always converted to the purse.

## 3. A person's belongings (GameObj)

- Purse: `gold` +0xa4 (`GainGold` / `LooseGold`; LooseGold has no floor).
- Backpack: 25 item slots (+0x100, count byte +0x164 = 25). The inventory screen's grid shows the open container's
  slots 5 x 5.
- Equipment: 19 slots (+0x180..+0x1c8); the screen's two hand discs are slots 9 (+0x1a4) and 10 (+0x1a8). Armour pieces
  go by template body slot (+0x53) in `inv_player_recalc_equipment_armour` (0x46b1e0). The rebuild maps the nine body
  rects to slots 0..8 (not verified against the original's drop handler `inv_screen_handle_item_drop` 0x62d638).
- Held item: +0x174 (the weapon in hand; render slots +0x178/+0x17c). It may lie in a bag: `ISEQUIPED-` (0x581ec8)
  and the save only follow the pointer (rebuild: `HeroRestore.HeldItem`, `Inventory.Contains`). The script command
  `MakeHeld` (0x542088) searches the 25 backpack slots only, not the bags.
- Weight: sum of template weight x quantity, containers recursively (`objmgr_ref_total_weight`); the screen shows
  "carried/max" with max = `misc_stat_triangular_bonus` of an attribute (the rebuild shows carried only).

### Giving (AwardOb, pick-up)

`inv_give_item_to_person` (0x542898): gold -> purse with a "+N gold" message; otherwise `inv_try_merge_or_add_item`
(0x542458): merge into a stack of the same template when stackable (`inv_find_stackable_match`, direct slots before descending through
containers), else the first free backpack slot, then recursively free bag slots; no room -> dropped at the person's feet. Removing by name
(`inv_person_remove_item_count_by_name` 0x539b0c) takes from stacks in order, destroying emptied ones (group = 0xff).

### Items other persons carry

`AwardOb person template label` on a person other than the hero (`game_obj_checked_template_action` 0x53b3dc: the
person must be on the level) puts a new entity in that person's backpack (+0x100; in the samples: label kept, level
"new", map x/y 0, +0x48 = its slot, next to the rolled loot labelled with the archetype, e.g. ER_BRIG_2's
`comoro-letter`). The rebuild keeps it in `Fighter.Carried` / `SavedPerson.Carried`. It travels with the person's
record: RemoveC to limbo and PlaceC back on any level (person-control.md A), level changes, saves. On death
`obj_on_death_drop_items_and_play_anim` (0x455f4c) drops the held item and every backpack item at the body
(`CombatSystem.Die`) and empties the record (held -1, render slots -1, backpack -1).

Saving (`OriginalSave.WriteKit`, 2026-12-06): a person with a record in the files gets its backpack written back only
when it differs from the record's (unchanged persons keep their bytes): items it no longer has are freed, new ones take
a new entity record in the first empty slot; a person that died in the rebuild loses its held item as above. A person
the files have no record for (a `body` line of s_rebuild.sav) gets `carry` lines (template, quantity, condition,
charges, flags, label; container contents are not kept). Before, neither was written: Kaldarath's flute (extras.s
`AwardOb HS_KALDARATH dummyflute`) was gone after a save and load (`NpcCarriedItemTests`). Equipment slots of other
persons (+0x180) are not modelled (not dropped, not written).

### New game kit

`data/cinfo.dat` profile `P` (char_profile_load_from_stream 0x644650): after the 11 ints and 6 numbers come the held
item (+0x64), an int, a string, an int, five (name, count) item pairs (+0x74), one name (+0x88), four more pairs
(+0x8c). For P: `gold 7, apple 2, mad_map 1, knife 1, bread 1, cpass 1` -> 7 gold, backpack apple x2, map, knife, bread,
compass (labels "P", level "new"), exactly as the original's first eriv save.

## 4. The inventory screen

Original art `inv_u`/`inv_d` (768x512, `ui_build_inventory_screen` 0x660990, constants 0x36a3660..0x36a3a24 read from
the exe): grid cell i at (456 + 60c, 20 + 55r) .. +52 x 47; body rects (156,81,185,110) (116,110,226,200)
(143,110,200,195) (143,195,200,204) (132,204,210,324) (128,324,151,355) (193,324,216,355) (120,200,140,230)
(204,200,224,230); hand discs (47,225,96,274) and (247,225,296,274); gold disc (232,8,312,92); round buttons
(30,8,112,92), three bottom buttons (471/571/671, 331, +61 x 61): backpack, hex-storage item target, drop (see [panel navigation](panel-navigation.md)). Caption `pan016`.
The rebuild (`InventoryScreen`): opened and closed by the HUD inventory button, `I` or `Tab` (rebuild key map; Tab is NF-018); closed also by the bottom bar's middle round button or its left button (cmds 1 / 0 of `inv_screen_poll_input_and_dispatch`, rects .45833...54167 / .14583...22396 x .875..1). Like every full-screen panel it is pillarboxed and **bottom-aligned** when the window is taller than 4:3 (`VirtualScreen.BottomAligned`); items drawn as their names with "xN"
(section 7), click picks a backpack
item, a click on another cell swaps, on an equipment rect equips (on a filled one with nothing picked: unequips).
A click on a container opens it in the grid; there a click takes an item to the backpack, the backpack button goes
back (docs/mechanics/world-items.md A7/B). Esc or either bottom exit button closes; the backpack button at root does nothing (0x42bad0).
The bottom portrait switches to Character (command 2), with the original hit area and held art;
see [panel navigation](panel-navigation.md) for all cross-screen links and sounds. Drag and drop: section 6. Not yet: tooltips.

**Inventory text font (2026-10-22, second decision):** like the original, all text on this screen and on the item
info screen (4c) is the HUD default font **5pxy** (the yellow 5-pixel font the original picks below 800 pixels wide,
`ui_init_fonts_and_conv_widgets` 0x67f950), untinted, at 640x480 pixel size (`Soulbringer.Ui.InvText`). Its glyphs
on page 81 come from `tpage81.bin`, which does hold the 5px glyphs. Character pairs without a kerning entry (all
digit pairs) get a 1-pixel gap, as in the original's widget text (`ui_text_measure_word_width` 0x4345a4: "spacing +
1 when no pair"; `UiFont.UnpairedGap`). Stack counts sit with their pen at (cell centre x - 18, centre y + 15.667)
art. The earlier Cinzel path (TrueType, `UiDrawKind.Text`) stays in the code: `InvText.Vector = true`.

**Encumbrance** reads "carried/max" (`pan016` + weight + "/" + limit), max = `misc_stat_triangular_bonus` of the
hero's strength, `(s^2 + s + 110) / 2 + 100` (world-items.md A5), with the strength from
`WorldState.EffectiveStrength()` (base + equipment bonuses, `Armour.AttrBonus[5]`), the one accessor the stat system
plugs into.

**Right click** on an item in the grid or on the figure (nothing on the cursor) opens the item info screen (4c)
(`inv_screen_poll_input_and_dispatch` 0x42bad0 -> `ui_gfx_cmd_click_dispatch` 0x62fba0 for slot widgets,
`hud_hover_stat_tooltip` 0x631da0 for the equipment). On the figure the equipment hit regions decide (4b). Script key `G` = right click, `K` = Esc (menus).

### 4a. The armour number (shield disc)

`hud_set_player_stat_and_gold_text_b` 0x62abe0 (called by `ui_build_inventory_screen`) draws two numbers every
frame the screen is up: the gold at art (280, 70) (0.3646 W, 0.1367 H) and, at (80, 70) (0.1042 W), the value of
`game_obj_calc_derived_stat` 0x46a6d4. That one is **always shown, also with nothing worn** (no blank):
`rating(speed) * 5 + a3a + 2 * a4c + a5c + a6c`, where speed is attribute 6 (GameObj +0x24, 9 for a new hero) and
`rating` is `game_obj_get_extrapolated_stat` 0x466154 over `g_stat_progression_table` 0x6b8260 (0, 0.5, ... 9.5 at
19, 10..19, then +2, +3, +4, +5 steps, 159 at 69; linear past 69; truncated). A new hero with nothing on shows 20.
The four armour shorts are the copies +0x3c/+0x4e/+0x5e/+0x6e of +0x3a/+0x4c/+0x5c/+0x6c, which
`inv_player_recalc_equipment_armour` 0x46b1e0 rebuilds each frame for the player (from `obj_snapshot_prev_frame`):
zero them and their float[3] resist maxima, then for each of the 19 equipped items add
`A * 0.5 + clamp(cond / maxCond, 0, 1) * A * 0.5` (A = ItemDef +0x5c; NaN ratio -> 0) to the parts of its body type
+0x53, truncating to short after each item: 4 -> +0x5c, 5 -> +0x6c, 6 -> +0x3a, 7 -> all four, 8 -> +0x4c, 9 -> +0x5c,
10 -> +0x6c; the resists keep the max of ItemDef +0x60..+0x68. Bonuses: rings (type 1) ring_spd/hlth/str +5,
ring_strb/spdb/hlthb +10, ring_mindb +5, ring_mind +10 (attrs 6/7/5/9); ar_ltr_ft_run speed +5; ar_plt_hd_str (Giant Gauntlets)
str +10, attr 8 -5 is coded only in the feet branch and never applies to the hands-type gauntlets (stats.md; the rebuild applies it, OB-025); ar_ltr_cl_wind/ghst +0.1 to +0x90[2]/[1], ar_ltr_cl_oil +0.1 to +0xa0; ar_ltr_bd_sala +0.1 to +0x90[0].
Rebuild: `Soulbringer.Items.Armour` (Compute / Rating, ring speed bonus included), `Inventory.Speed` (from the save's
attr 6); `InventoryScreen` centres the number in art (30, 56)-(112, 72) under the shield, the mirror of the gold.

### 4b. The dressed figure (paper doll)

The original does not draw 3D models on the body: `ui_run_inventory_screen` (0x429160) draws, for each of the nine
body slots 0..8 holding an item (not the one on the cursor), that item's **2D picture**: `data/raw/<obj.dat 2D
name>.b16` (256x256 A1R5G5B5; `.bin` 8-bit for the software path), loaded into texture slot = equipment slot by
`gfx_tex_load_player_slot_item_icon` 0x632f84 ("<2D>.raw" -> `gfx_tex_load_raw_with_fallback` 0x62ffb8 strips the
extension, falls back to `apple`) at screen build and after every equip. Each picture is stretched (UV 0,0..255,255)
over its slot's rect from **`data/fig.dat`** (`ui_char_screen_load_fig_dat` 0x664010: 44 ints = 11 groups of x, y,
w, h in 768x512 art space; values 37 and 41 stored 2 smaller), drawn at art (x, y + 2), w x h. File groups -> slots:
CHEST 3 (102,105,140,135), LEGS 5 (68,184,204,190), BELT 4 (163,129,71,71), FEET 8 (102,250,138,120), ARMS 6
(102,102,138,138), HANDS 7 (106,108,130,130), HEAD 1 (125,60,90,90), TALISMAN 2 (152,64,97,97), ROBE 0
(44,80,256,250), RING0 9 (47,223,51,51), RING1 10 (247,223,51,51). Layering: the quad's z = template depth
(+0x54) + 2 into the order table; the rebuild draws larger depth first (legs/arms 6, jerkins 5, hoods 4, plate 3,
plate arms 2, gloves/boots 1, cloaks 0 on top). The pictures are transparent around the garment (alpha bit), so the
figure printed in `inv_u` shows through. The ring discs (9, 10) keep the 3D model in the disc
(`ui_build_inventory_screen` `equip_slot`). Not ported: the equip flash (`ui_char_screen_draw_equipment_effects`
0x42c460, a growing quad for 20 ticks). Rebuild: `PaperDoll`, assets `assets/ui/raw/<name>.png` (`sbtool import ui`),
fig.dat read by the host (`UiFlow.Fig`), the shipped values as fallback. **Hit regions** are not the
pictures: cmd 8 (90,100,245,350) = cloak (slot 0), then the body rects of section 4 in order = head 1, arms 6,
chest 3, belt 4, legs 5, feet 8, feet 8, hands 7, hands 7, then the discs 9/10 (`ui_get_player_stat` 0x6347a4:
cmd 8..19 -> +0x180 +0x184 +0x198 +0x18c +0x190 +0x194 +0x1a0 x2 +0x19c x2 +0x1a4 +0x1a8). They overlap; the
last command containing the pointer wins (`hud_hover_stat_tooltip` 0x631da0 scans backwards), so the cloak only
catches the figure's margins and the arms only the strips beside the chest. Slot 2 has no region (no body type
equips there). The worn pictures overlapping one another is the original dressed figure. Rebuild: OB-007 lets
the scan pass over empty regions (`InventoryScreen.OriginalDollHits` turns it off).
**Hover feedback**: the original draws nothing on the figure for the hovered region (the regions are invisible
gfx commands; `gfx_cmd_draw` 0x630cc4 only animates a hovered command's 3D model, i.e. the ring discs). The rebuild
outlines the hovered worn piece's silhouette (NF-028, `PaperDollOutline`).

### 4c. The item info screen

`ui_show_item_read_screen` 0x62fe14 + `ui_run_item_examine_screen` 0x443cd0 / `ui_build_item_examine_screen`
0x667490, art `exa_u` (screen 13). Layout (art space, constants 0x36a3e98.. and 0x36a3df0..):

- the item's picture (texture 0x5d, the same data/raw image as the figure, for every item type) at (88,112)-(299,319);
- the name (plural form for stacks) centred at x 384, y 89, width 130 (the top centre slot);
- the text box (460,115)-(670,315), word-wrapped, scrollbar at x 687..700 (row scrolling, clipping and rebuilt arrow/drag controls: docs/formats/ui.md). Contents
  (`ui_item_read_text_box_setup` 0x667160, `objmgr_fill_out_obj_info` 0x5e53b4): **identified** (item +0x49 bit 1,
  or template flag 0x100000) = name (+0x24 key), blank, description (+0x34 key, or `hidetx` in a shop for
  +0xe8 items), blank, `pf0000` "Weight: " + weight; if max charges (+0x6c): blank, `pf0001` "Max Charges: " n; if
  max condition (+0x44): blank, `pf0002` "Repair State: " + condition/max >= 0.98 Perfect (`pf0005`), >= 0.8 Good,
  >= 0.6 Fair, < 0.35 Ruined (`pf0009`), else Worn (`pf0008`); weapons (group 5): blank, `pf0004` "Damage: " lo
  `pansep` hi from the weapon moves' damage table 0x366f0e0
  (dam.dat; `ItemCatalog.WeaponDamage`). Bows have no moves and show the start values, "100 - 0", as in the original. **Unidentified**: name +0x2b, description
  +0x3b (mostly `ude999` = "*"), weight;
- the item's **actions** in the centre column, one line each at x 321..446, y 110 + 21k .. 127 + 21k, label from
  `<l>_objact.uni`; clickable (not in a shop);
- three bottom buttons (112..172 / 352..416 / 596..660 x 448..512), acting on the release. Original (0x443cd0: command
  0 -> screen 1, 1 -> 0, 2 -> 2): left = inventory, middle = **the game**, right = character screen; Esc: sound 0x1cd,
  the game (the shop when opened from it). Rebuild (NF-040): middle and Esc lead back to the inventory; opened from the
  shop, every button leads back to the shop.

**Actions** (`data/actions.dat`, `action_list_load` 0x40d8d0: `START id item label desc cost 8xflag class n anim n
mode n group 4xflag END`; ids 0..0x51 are item actions, bound to the first template with that name by
`spell_init_def_record_kind2` 0x416044; the examine filter requires stat +0x2a / +0x28 >= +0xa, which is 0 for
every item action). Clicking one calls `spell_use_by_index` 0x4168cc (hp > 0 and the item carried), the screen
returns to the game (result -2) and the hero plays the action's Special animation (MOAL1 eating, RNMECA1 drinking);
its event runs the handler (`spell_cast_from_str` 0x417fc0, with the event sound for ids <= 0x31). Consumption:
`spell_consume_current_item_from_actor` 0x4817e4 takes one from the first carried stack of the template (two for
ptn_nomana and herb_bheal). Effects (HP via `obj_restore_stat_and_spawn_slotted_effect` 0x4585a8, capped, not while
dead; mana `npc_add_mana_with_marker` 0x458038, clamped):

| id | item | effect |
|---|---|---|
| 0..4 | apple, bread, fish, chicken, ham ("Eat") | +20, +35, +50, +75, +100 HP |
| 5 | ale | +2 HP, camera shake 1 |
| 6..9 | ptn_heal_l/m/g/f ("Drink") | +65, +125, +225, +2250 HP |
| 10..13 | ptn_mana_l/m/g/f | +75, +150, +250, +2500 mana |
| 14 / 15 | ptn_haste / ptn_strength | modifier auto7 speed +20 / auto8 strength +20, timer 1000 |
| 16 / 31 | ptn_curing / herb_cure | removes the hero's positive effect-queue entries |
| 17 | ptn_nomana | -15 mana, consumes 2 |
| 18 / 70 | ptn_poison / herb_poison | effect queue kind 10 / 1 (poison) |
| 19 | ptn_water | +1 HP |
| 20, 21 | ptn_trippy, ptn_booze | particles / camera shake 5 |
| 29, 71, 72 | herb_nothing* | consumed only |
| 30 | herb_heal | +20 HP |
| 68 | herb_bheal | +200 HP, consumes 2 |
| 69 | herb_hex | +15 mana, +15 HP |
| 73 / 74 | herb_str / herb_magic | modifier musha strength +3 / mushb, +40 mana; timer 1980 |

Other item actions: scrolls (act100 "Read", 45..54 mscroll_* cast their spell, 65..67 quest scrolls), keys (32..44,
door handlers), flutes (60..64), bombs (22..25), wands (55..59, charges). Rebuild: `ActionsDat`, `ItemCatalog.Actions`
/ `ActionName`, `ItemInfoScreen` (over `InventoryScreen.Info`), `ItemUse` (the table above: HP, mana and consumption
applied at once; see hud-actions.md for their animation/sound path). Scrolls now release their original
effects or script messages at the animation event: [scrolls.md](scrolls.md). The remaining modifier/effect-queue
potion gaps and bombs are separate work; wands cast and spend charges (scrolls.md, Wands); flutes play their tune and post FLUTE1..4 (hud-actions.md A3). The HUD bars now show `WorldState.Hp/Mana`.

## 5. Script commands (bound in `ScriptWorld`)

| command | original | rebuild |
|---|---|---|
| `AwardOb person template label` / `... count` | `game_obj_checked_template_action` (4 words), world_fx handler (5 words: count times) | new item(s) to the hero via Give; other persons logged |
| `Gold+ person n` / `Gold- person n` | `script_gain_gold` 0x5396d8 / `obj_lose_gold_by_name` 0x539768 (no floor) | hero's purse |
| `DeleteObjectsInBackpackWithID person template [count]` | no count: remove all, `inv_remove_all_items_by_name_from_named_actor` 0x53a208; count: `inv_person_remove_item_count_by_name` 0x539b0c (dispatch 0x5beb90) | any person on the level (`Inventory.Remove`, `Fighter.Remove`), containers included; count consumes only that many units |
| `AwardObjToContainerInBackpack template label [count] person container-template container-label` | `inv_person_add_new_item_to_container` 0x539d0c: container = a backpack slot of the template with the label, else the first of the template inside a container slot (0x53a69c); new item, quantity = count, merged or added (0x542458); full: nothing | the hero's backpack or a person's `Carried`; `OriginalSave` rewrites a kept container whose contents changed |
| `QLAdd id title body` | `quest_log_add_quest`: append; an existing id is re-activated (no message) | `QuestLog.Add`, "Quest log updated" |
| `QLRemove id` | clears +0xc (done), runs `CompleteQuest` | `QuestLog.Complete` (CompleteQuest not run yet) |
| `QLDelete id` | unlinks | `QuestLog.Delete` |
| query `POS-P-item` / `ISEQUIPED-P-item` | carries / has equipped (an equipment slot or the drawn weapon, 0x581ec8) | hero only |

Not yet: `Stock`/`ReStock` (shops), `AwardObjToContainerInWorld`, `AwardEP` (XP),
`Identify`, other persons' inventories.

**Ferry (eriv.s ErivFerryVig)**: `Gold- P 1` twice (the two coins), `AwardOb P allis_key "key-to-allis-hut"`, `QLAdd
ql001 qlt001 qlb001`, `QLAdd ql002 qlt002 qlb002` (the map lines are commented out in the shipped script). After it the
hero has 5 gold and the key in backpack slot 6, as in the original's saves.

## 6. Drag and drop, containers, breadcrumbs (the original)

From `inv_screen_handle_item_drop` 0x62d638 and its callers (`gfx_cmd_poll_mouse_hit` 0x44cb30, `ui_track_click_target`
0x62c794, `ui_drag_release_off_widget` 0x62c8d4, `inv_drop_dragged_item_on_ground` 0x633334, `inv_find_item_path_2`
0x64541c, `ui_container_queue_grid_slot_cmds` 0x6322f0):

- **Drag start**: the left button held on a filled grid cell or equipment rect for more than 250 ms, or moved more
  than 5 px; sound 0x1ba. The item's model follows the cursor (animated wobble, section 7). A short click is a click:
  a container in the grid opens, a breadcrumb opens that container, the backpack button (cmd 3) shows the backpack.
- **Shift** (config byte 0x202f549) on a stack: exactly one unit splits off onto the cursor (`map_entity_alloc`).
- **Release**, in this order: on the source = nothing; on the drop button (cmd 4, the third bottom button) = drop on the
  ground at the hero unless it is a quest item (`shop_item_sellable`: lore_staff, bloodmaster, or a container holding
  one), sound 0x1b6, no message; grid on grid of the same stackable template = merge (no sound); on a container (a bag
  in the grid or a breadcrumb) = into it by `inv_try_merge_or_add_item` (stack, sub-container stack, first free slot,
  free slots of sub-containers), sound 0x1b7; on an occupied non-container cell = **no swap** (from another place the
  item joins the shown container); on the backpack button = into the backpack (0x1b7); on an equipment rect = the slot
  by template body type +0x53 (1 rings: the hand disc dropped on or the first free of 9/10; 2->4, 4->7, 5->8, 6->1,
  7->0, 8->3, 9->5, 10->6; 0, 3, >10 refused), the old item goes to the shown container, sound 0x1b9; on an empty cell
  = placed there (any cell), 0x1b9. Released over no widget inside art rect (366,11)-(756,427): the nearest cell.
- **Containers**: any depth, no weight or carry-limit checks on moves (weight is only displayed), no guard against a
  bag going into itself or its own child (the rebuild refuses that move: the original loses the bag).
- **Breadcrumbs**: four slots at x 371..421, y 275 - 55 i .. +45 (art space): path[0] the top-level bag holding the
  open container, then deeper parents down to the open one; deeper than four is squeezed into the last slot.
- **Ground drop** (`inv_drop_item_at_person` 0x469778): at the person's map x/y, no position jitter; items lighter than
  25 get a scatter kick `trunc(rand() * k / 32768) - (25 - w) / 2` per axis (k = trunc(25 - w)) for the bounce
  physics. (`inv_drop_item_at_pos_jittered` 0x58195c, +-128 units, is another path, not the inventory's.)

The rebuild (`InventoryScreen`, `Inventory.AddTo/AddInto/EquipSlotFor/Droppable/FindPath`) does all of this; the
scatter kick becomes a position offset (no item physics yet); sounds go to `PlaySession.Sounds` at the hero. Script
keys for shots: `H` holds the left button through a step, `F` holds Shift (`--menu inventory --script
"M402/41L:0.05,M440/70H:0.1,M552/100H:0.5,M552/92:0.5"`). Drag start by time uses the frame's game seconds.

## 7. Item models in slots

`inv_draw_item_model_at_screen` 0x53d63c / `inv_draw_item_model_animated_at_screen` 0x53ef7c: the item's world model
(item +8 -> 0x2c-byte model record; gold < 50 / < 250 use the small / large pile), no separate inventory model.
Vertices (file units x 0.01) are recentred by `trunc(-(min + max) / 2)` per axis, turned by the record's three
angles (+0x20/+0x24/+0x28, the values `data/icrot.dat` lists per model: XY by a, then YZ by b, then XZ by c), scaled
orthographically to `22 / 768 x screen width / max radius` (0x6b84cc = 22 in the inventory; max radius starts at 1),
z = scale z + 8000, **y up**: the vertices are submitted at `screen height - y` (and the callers pass `height -
mouse y`), so in the UI's y-down space the rotated y is negated (the rebuild drew it unflipped: models upside down until
2026-10-22); back-face culling and shading stay in the y-up space (`gfx_tri_submit_if_front_facing_b` 0x41e3e0 keeps
`(y0-y1)(x0-x2) >= (y0-y2)(x0-x1)`); faces sorted by average z, flat-shaded per face by the angle between the normal and the vector
from the screen centre to the face (`(1 - angle / pi) x 64 - 32` into the colour ramp at 0x34fa31c + 0x80); faces
without flags & 3 are back-face culled. The cursor item wobbles: three phases advance by the frame tick x 0.019154,
0.013424, 0.005995 and add `sin(phase) x 0.3927` to the angles (reset when the item changes); it is drawn 1.1 times
larger. The rebuild (`ItemIcons`, `ItemIconMesh`, `UiDrawList.Mesh`, `UiRenderer.DrawMesh`) does this with the level's
texture pages; open: the colour ramp (a linear brightness stands in) and the tick unit of the wobble (taken as 1/60 s).

### Automatic bag filling (2026-10-25)

Static reference: `inv_pick_up_map_item` (0x540668) checks weight, unlinks the map
entity and calls `inv_give_item_to_person` (0x542898). The latter uses
`inv_try_merge_or_add_item` (0x542458), also used for gifts. Matching stacks are
searched in direct slot order before recursively searching each container in slot
order. A matching stack accepts the entire quantity (the template max-stack byte
marks stackability, rather than limiting the resulting count); identification is
propagated. If no stack matches, `objmgr_container_add_item` (0x67ce10) tries every
main slot first, then each bag in ascending slot order, recursively trying that
bag's direct slots before its children. Nested bags participate; equipment does
not. Thus an earlier bag's nested bag precedes a later main-grid bag.

Only exhausting all those slots drops the item at the hero and posts red `pan210`
("Backpack full!"). `ui_post_message_by_id` (0x420028) posts text only: this failure
path has no explicit sound. Weight checks still precede insertion, including the
original partial-stack pickup path. The rebuild now routes `Inventory.Give` through
`AddTo`, sharing that insertion order with manual container moves.

Bag contents retain the original save representation: MapEntity child references
at +0x4c, counted by +0xb0, with item flags at +0x49 and quantity at +0x4a;
`OriginalSave.WriteItem` recursively writes original entity indices through the
existing save pointer codec. No new save fields or sidecar bag storage are used.
`BagPickupTests` covers main/bag/nested order, stack precedence, full feedback,
weight refusal and pickup -> original-format save/load -> byte-identical reapply.
Original-game execution was not used for this investigation.
