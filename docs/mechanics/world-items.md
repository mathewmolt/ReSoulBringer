# World items: placed items, searchable barrels, signs, picking up

Spec from inspecting the original, then what the rebuild does. Code: `Soulbringer.Formats.Items.NwobjDat`,
`Soulbringer.Items.WorldObjectList` / `WorldObject`, `Soulbringer.Interaction.ItemActions`, `WorldThingMesh`,
`Interactor` (items, objects), `PlaySession` (`RebuildItems`, `BuildUsableObjects`, `Messages`),
`Soulbringer.Ui.MessageQueue` / `UiFlow.BuildMessage`, `InventoryScreen` (containers), `OriginalSave` (map
entities, `CHAR_WOBJ_MAN`). Tests: `WorldItemTests`, `SaveGameTests`. Save format: docs/formats/savegame.md 7.

## A. The original

### A1. Fixed or random? (the question that started this)

**Every item lying in the world at the start is placed by hand at a fixed position.** Evidence:

- The only source of world items at game start is `data/nwobj.dat` (609 objects, 58 levels; eriv 12). Each line has
  a fixed template, label, level, quantity, x, y, z offset, condition and fixed child items. Spawning
  (`map_entity_spawn_at_ground` 0x4c7a3c) puts the item exactly at (x, y) on the ground height + z offset. No
  `rand()` is involved anywhere in loading or spawning (`world_obj_list_load_nwobj_dat` 0x600120,
  `world_obj_list_spawn_for_level` 0x5f36c4, `world_obj_list_enable_and_spawn_by_label` 0x535ca4).
- The original's own autosave of a fresh game (savelib `firstday/save-1`) holds exactly the eight eriv herbs and
  mushrooms at those positions; the rebuild reproduces them (labels, order, x/y, height within 2 units: test
  `NewGameSpawnsErivHerbsLikeTheOriginal`).
- Barrels and crates do not roll their contents: the rtr.dat message names one nwobj object (`c_r_er_knife`), which
  appears at its own fixed nwobj position. `c_r_empty` names no object and always says "Empty.".
- `crt_rand` callers that create items are only these four (every function of the original that
  calls `crt_rand` and creates, gives or links an item): `inv_drop_item_at_person` / `inv_drop_item_at_pos_jittered` (a small
  position jitter when something is dropped), the sack burst (`map_entity_drop_contents_and_unlink` 0x5363b4:
  random kick velocities, cosmetic), the spark particles of a found item, and **`obj_spawn_npc_from_info`
  (0x613ff0), the kit of characters/creatures**.

**The random part is the loot carried by spawned characters and creatures.** When a person is created from its
cinfo.dat archetype the first time (`info +0x14` flag, so once per game), its item lists are filled like this:

- List 0 (the first of the five `(name, count)` pairs at +0x74, usually the weapon/armour it wears) always in full.
  This is the record's slot 0, not the first non-empty list: a `#` slot 0 (the brigands, skeletons, soldiers,
  the miners) has no guaranteed list. Its rarity and gold rolls are still drawn and then overridden.
  Its item's condition is then scaled by cinfo +0x70 percent when that is not 100 (`* 0.01` at 0x369e218, truncated):
  the assassins' rapiers 70, the bloodkin club 80, Asmodeus's breastplate 95, the brigand hunter's bow and the
  leader's cuirass 40, the zombie bowman's bow 20, Lilith's mess4 0. The miners' 10 has no effect (slot 0 is `#`).
- Every other unit of every other list (the remaining pairs and the four container-list pairs) is kept with
  probability `rarity / 10`, where rarity is the obj.dat template's int at +0xe4 (`roll = trunc(rand() * 10 / 32768)`,
  kept when `roll + 1 <= rarity`; rarity 0 = always, with no rand drawn). Shipped rarities: 10 (always) for most weapons, potions and
  scrolls; 9 gold; 6 ingots; 5 food; 4 small healing potions; 3 herbs and mushrooms; 1 most armour pieces.
- Gold lists below 40 units (also 0) then get a second roll in 0..4: 0 = four times the amount, 1 = unchanged, else none.
- The hero ("P") is exempt: always the full starting kit (eriv's 7 gold, apples, map, knife, bread, compass).
- Those items drop to the ground when the person dies (`obj_on_death_drop_items_and_play_anim` 0x455f4c ->
  `inv_drop_all_items_at_person`) with the jitter above. So enemy drops (e.g. `Mbrigand_Leader` gold 30 at r9,
  soldiers' armour at r1) differ between games; hand-placed items, barrels, sacks and signs never do.
- Shops (`Stock`/`ReStock`) take fixed lists from the scripts (no rand in the shop code).

### A2. The placement list: `data/nwobj.dat`  // was: world_obj_list_load_nwobj_dat (0x600120), misc_named_object_collection_read_from_stream (0x600370)

```
609                                                    object count
sack crate1 tpalace 1 17881 21524 200 0 3 100           template label level quantity x y z auto children condition
	ptn_booze tpal9 1 100                               child: template label quantity condition
```
- `auto` (+0x20) is copied to `enabled` (+0x24); `placed` (+0x28) starts 0. `nwobj_report.txt` beside it calls
  auto=1 "AUTO-PLACE" and auto=0 "SCRIPT-PLACE".
- The loader **prepends** each node (and each child), so the list runs in reverse file order: spawning, the
  order children enter their container and the save's `CHAR_WOBJ_MAN` list are all last-line-first.
- A node is the 0x34-byte CNewWorldObjectManager record: template +0, label +4, quantity +8, level +0xc, x +0x10,
  y +0x14, z offset +0x18 (-1 = none), condition % +0x1c, auto +0x20, enabled +0x24, placed +0x28, children +0x2c.
- Children: created at 100 % condition, then quantity = child +8 and **condition = child +0xc written raw**
  (not a percentage), merged into the parent with `inv_try_merge_or_add_item` (stacks merge).

### A3. Spawning

- **Level entry** (`script_load_map_script_and_enter` 0x596d04, after loading the level script): every node of
  this level with enabled != 0 and placed == 0 becomes a map item; placed = 1. So auto objects appear on the first
  visit, and never again once placed: the item then lives on (or not) as a MapEntity.
- **`c_r_<label>`** on a barrel / crate (A4) and the script command **`Reveal template label`** (jake.s casket,
  newhex.s scrolls): enable that node, then spawn as above (Reveal re-runs the whole level pass;
  `c_r_` spawns only that node). `enable_and_spawn` sets enabled even when the node is on another level or already
  placed, and then reports failure.
- A spawned item: `map_entity_create_from_template(template, label, condition%)`, x/y from the node, height =
  `map_get_height_at(x, y)` + z offset, quantity, linked into its map cell (`map_cell_link_entity` 0x53bd1c), level
  field +0x38 = the level name. The original's fresh autosave shows flags +0x49 = 1 for them.
- Each frame `map_entity_rename_matching_to_someone` (0x53fa40) unlinks every live, not-at-rest (+0x49 bit 0 clear)
  entity of the current level, runs its bounce physics (`map_entity_update_physics` 0x53fc58: gravity, ground
  friction, wall stop; bit 0 set when it comes to rest) and relinks it. Quirk: the linker writes the level name only
  into the new chain head and `"DN" + level` into every other entity of that chain; unlinked entities become
  `"Someone"`. A save therefore shows "eriv", "DNeriv" and "Someone" in +0x38.

### A4. Hover, click, distance, animation

- Hover (A2 of interaction.md): items by their screen rect + 2 px (kind 8), objects by their triangles (kind 1).
  Cursor: item -> mode 3 (grabbing hand) with the **item's name as the hover label** (`objmgr_get_name`, plural
  when +0x49 bit 1); an object whose message is `c?...` with a third char other than `b` -> mode 6 (pointing hand),
  **no label** (`ui_update_hover_cursor_and_tooltip` 0x555140, `door_cursor`).
- Click on an item (mode 3): `inv_trigger_item_pickup` (0x540a68) asks the renderer (vtable +0x11c) to **walk the
  hero to the item and play the pick-up action**, which calls back `"pickupall"` (`"pickupone"` with Shift).
- Click on an object: each `c<x>_...` entry of its message goes to `script_zone_cmd_dispatch` (0x544d28):
  `r_<label>` -> `gfx_player_render_place_at_nearest_point` (0x537518): the nearest vertex of the object's model to
  the hero becomes the walk target, and on arrival the action `"z_<label>"` runs; `x_<key>` -> the `_h` twin
  (0x536bf8), target raised to at least ground + 300, action `"h_<key>"`; `i_<name>` posts the name to the scripts;
  `f_<key>` posts a named message; `p_`/`u_`/`o_` are doors; `b_` applies a table pair (no cursor).
- **The ai.dll side** (decoded 2026-10-22): the interface object from `exchangeinterfaces` (exe 0x357e1b4) has its
  vtable at ai 0x1007c108; slot +0x11c (71) is ai 0x10008ad0 for all three callers (pick-up, `z_`, `h_`), called
  `(factory, actor, x, y, height, name, a, b, c)`. Unless the actor is busy (factory slot +0xb4) it replaces the
  actor's task list (+0x130) by two tasks: **walk-to** (`ai_two_interface_owner_ctor_at_pos` 0x1002c630 with x, y,
  the stop distance = float +0xc of the actor's motion-group entry `0x100a9f0c[actor+0x13c]`, a reach parameter =
  actor scale +0x1c x entry +0x10, plus 60.0 and 0.349 rad (20 deg) arrive tolerances) and an **action** record (vtable
  0x1007cec4, run = `ai_task_start_closest_anim_entry_once` 0x100258d0). On arrival the action picks, from the
  actor's motion-group list (count +0x18, entries +0x14), **the entry whose key (`ai_obj_get_anim_key_float`) is
  closest to the target's height above the actor's floor**: when record +0x10 is set, subtract host slot
  +0x24 (`map_get_height_at_float_cb`, exe **0x52f110**) at the actor's current x/y (ai globals 0x100a5c08/04,
  installed from actor +0x10c/+0x110 by **0x10055300**). This happens **after walking**, not at the item position.
  `inv_trigger_item_pickup` passes the stored entity x/height/y words (+0/+2/+4), not its model bounds. The entry's clip (+0x18, +0x1c) plays once, and the callback name ("pickupall",
  "pickupone", `z_<label>`, `h_<key>`) is queued with the entry's +8 (its event frame).
- **The pick entries** (decoded 2026-10-23): `mcap/<type>/norm/Info.txt` lines with the action word `pick`
  (code 0xd) -> `ai_parse_pick_action_line_add_entry` (ai 0x1003d900), called by `ai_level_record_init_from_dir`
  into the type record's +0x14 list (count +0x18). Per entry: +8 the event frame (Info.txt int), +0x18/+0x1c the
  clip, +0xc the **hand height at the event frame** (the key), +0x10/+0x14 the hand's planar offset from the start
  (root travel plus the point turned by the heading channel, `ai_vcall_rotated_offset_vec` ai 0x10043c60). The type
  record's +0xc = atan2 of the mean offset, +0x10 = its length: the walk-to's approach angle and distance (arrive
  within 60 units / 20 degrees). Male NORM (hand point 10, the left hand; the original's point index at +0xa0 of the
  set object is not traced):

  | clip | event frame | hand height | forward | right |
  |---|---|---|---|---|
  | pickl | 146 | 19.6 | 79.3 | -4.9 |
  | pickm | 84 | 140.3 | 53.6 | -70.7 |
  | pickh | 148 | 312.8 | 69.7 | 10.7 |

  Female: pickl 168, pickh 204, pickm 224. The pick clips store their points in the frame of the clip yaw, which
  swings by about 190 degrees in pickl while the body bends (frames 114..198): the drawn pose turns by the heading
  channel. No sound is played by the pick itself; the item is not attached to the hand (it leaves the world at the
  event frame). Signs (`h_`) target at least ground + 300, so they get pickh.
- **Raised-item regression (2026-10-23):** the shipped inn interior is `market1` (eriv auto-places eight outdoor
  herbs/mushrooms). `nwobj.dat` places `iale1` (16672,2908) and `iale2` (17133,2927) at terrain height **608**,
  with zero z offset: the counter is a raised terrain feature. The surrounding floor is **448**, so the pick key
  is **160**, selecting `pickm`. Subtracting terrain at the item erased the counter height and selected `pickl`.
  `ibread` (14942,3892) and `iknife` (15063,3881) instead have z offset **155**, giving stored height **603**.
  There is no static-mesh raycast in spawning (`0x4c7a3c`): shelves, barrels and altars use the authored terrain
  features and/or z offsets in exactly the same way. Saved entity heights remain absolute (`+2`); drawing and
  reaching use that same stored position. Male clip boundaries are the midpoints, about **79.948** and
  **226.548** above the actor's floor; exact ties keep the first entry in Info.txt order (low, high, mid).
  The rebuild now uses the type's mean planar hand offset for walking and reselects the clip at arrival.
  Its alignment/hand correction refinement checks collision so it cannot slide the actor into the counter.
  Dropping (`0x469778`) starts at terrain +128 with a kick and settles through item physics (`0x53fc58`);
  the rebuild still omits that flight and settles immediately at terrain height at the scattered drop point.
  It does not infer a supporting static mesh; arbitrary mesh-only support/drop physics remain unimplemented.
- The nearest vertex (0x537518): every model point scaled per axis (+0x18/+0x1c/+0x20 of the 0x44 placement record)
  and turned by its yaw, `hypot` on the ground plane to the hero, the strictly nearest kept; no offset or limit.

### A5. What happens

- **Pick-up** (`script_cb_run_action_tag` 0x530b10): `"pickupall"` -> `inv_pick_up_map_item` (0x540668): if the
  whole stack fits the carry limit (`player_can_carry_entire_stack` 0x536904: backpack + equipment weight + the
  stack's weight <= `(s^2 + s + 110) / 2 + 100`, s = GameObj +0x22, 200 for a new hero; weightless items always fit)
  the entity is unlinked from its cell and given (`inv_give_item_to_person` 0x542898); else
  `inv_pick_up_partial_stack` takes `(free - contents) / unit weight` units into a new record (none: "Too heavy",
  `trad00`) and also says "Too heavy". `"pickupone"`: one unit split off (`map_entity_alloc`) if it fits, else
  "Too heavy".
- **Give**: gold -> purse, "Gold gained: n" (pan208 + amount); a container hands its first gold stack to the purse
  first; else merge into a matching stack or the first free backpack slot, **"Gained object: <name>"** (pan204,
  plus " x n " for n > 1, pan211/pan212); no room -> dropped at the hero's feet, **"Backpack full!"** (pan210).
  Gold piles (`gold`, weight 0, max stack 255) never enter the backpack; the purse shows on the inventory screen
  (`WorldItemTests.PickingUpGoldFillsThePurse`; dev console `spawn gold 30` drops a pile at the hero).
- **Search** (`"z_<label>"` -> `world_obj_spawn_by_label_with_burst` 0x535474): enable_and_spawn; failure ->
  **"Empty."** (pan227, red); success -> **"Found an item!"** (pan226, green), sound 0x2e7 (wavs.dat 743
  `WAV_FX_Reveal`, twink1.wav) at the item, 50 spark particles; if the item is a `sack` it bursts at once: every
  child moves to the sack's spot as a map item with a random kick (< 25 weight; `map_entity_drop_contents_and_unlink`)
  and the sack record is freed. Searching again: the node is placed, so "Empty.".
- **Sign** (`"h_<key>"` -> `ui_post_named_text_message(key, 1)` 0x41ff88): the e_panel.uni text `<key>` in the
  green font. eriv: `c_x_sign01` "Madrigal", `c_x_sign02` "Shadowguard" (both on the `P2` post by the road),
  `c_x_shop03` "Blacksmith" (`signed` board); e_panel holds sign00..08 (Ravenscar, Madrigal, Shadowguard, Temple
  of Wisdom, Path of Shadows, Tortalaran, Docks, Thardolin, "Ravenscar and Madrigal") and shop03.. shop names.
  There is no separate hint panel or art: signs use the ordinary message line.

### A6. The message line  // was: ui_post_text_message (0x44d1ec), ui_text_list_update_and_draw (0x5967a0), gfx_viewport_set_cinematic (0x61dc54), ui_font_panel_rebuild (0x6746f0), ui_text_list_draw_padded_backdrop (0x617020)

- A queue (newest prepended, the oldest shown). Each message has two times: `ShortMs` 1500 and `LongMs` 3000
  (0x5dc / 0xbb8 for item, sign and id messages; `ui_post_message_by_id_persistent` uses 3000 / 3600000). Both are
  made absolute when it first shows; it goes after LongMs when it is the only one, after ShortMs while others wait.
- One widget: font `mred.fnt` for kind 0 (refusals: "Empty.", "Backpack full!", "Too heavy", locked doors) and
  `mgrn.fnt` for kind 1 (gains, "Found an item!", signs). Anchor mode 2 = bottom centre, at x = (W/2)·646/768, y =
  7H/8 − H/32 (the play area left of the side panel); text wrapped toward a 20:1 aspect inside 646/768·W; a
  backdrop quad padded by W/200, H/154. Cinematic mode moves it to x = W/2 with the full width.

### A7. Containers

- Containers are items with obj.dat flag 0x1000 (`sack`, `sack2..7`, `bag`...), slots = template +0x52. World
  sacks with children (talen `tlsack1`, guild `glsack`, `mxsack`...) lie on the ground like any item and are
  **picked up whole**; their gold goes to the purse on pick-up.
- The inventory screen opens a container in the 5x5 grid when its slot is clicked
  (`inv_screen_poll_input_and_dispatch` 0x42bad0 sets the shown container 0x1e4cf6c; empty slots up to the child
  count are drawn, `ui_container_queue_grid_slot_cmds` 0x6322f0); breadcrumb buttons go back to parent containers,
  the backpack button to the backpack. Items move by drag and drop.
- No world object opens a container window: barrels and crates are searched (A5), sacks are carried.

### A8. Save

Map items are MapEntities (savegame.md 3.2/7): on the save's own level the IMID cell chains list them; items on
other levels keep their level name ("eriv" or "DNeriv") in +0x38 (how at-rest items are relinked into the cells
when their level is entered again was not traced). `CHAR_WOBJ_MAN` stores every node's enabled / placed flags (template, label, two dwords) in list
order. The loader (`world_objmgr_load_from_savegame` 0x5ffb14) reloads nwobj.dat and gives each saved entry's
flags to the **first** node with that template + label (nwobj.dat repeats a few pairs).

### A9. Ground-item twinkle  // was: gfx_draw_map_entity_model (0x505fa8), fx_pool10k_spawn (0x541f4c), gfx_draw_record_billboard_frame_plain (0x47c5f0)

Every item lying on the map gets a little star that flashes on it. The roll sits in the item's draw, so only
items that are actually drawn (in view, past the near-plane check) twinkle; container and inventory contents
never do (they are not map entities).

- Chance: per drawn item per frame, `n = trunc(50 / clamp(g_frame_dt, 1, 10))`, twinkle when
  `trunc(rand * n / 32768) == 1`: about 1 in 50 per 30 ms tick, so each item flashes every ~1.5 s on average.
- Position (`rand` order): x + trunc(rand*17/32768) - 8, y + trunc(rand*17/32768) - 8 (the `dz` roll), height +
  trunc(rand*8/32768): within +-8 units sideways and 0..7 above the item's map position.
- Effect record (`fx_pool10k_spawn`): sprite set = `0x2b90360 + variant * 0xfc` with variant =
  trunc(rand*3/32768) (0..2); lifetime 7 frames (+0x34), age += g_frame_dt * 0.2 (+0x3c, `fx_desc_age_tick_expired`
  0x4f6f60), frame = trunc(age); size 30.0 (+0x44, billboard half-size as for snow); +0x40 = 0xfe. So one flash
  lasts 35 ticks (~1 s).
- Art: `gfx_init_sprite_uv_tables` (0x683ed0) fills those records as 4 rows x 7 frames of 16x16 cells at
  u = frame*16, v = 64 + row*16 of texture page 0x59 = **tpage89** (rows: gold star, white star, gold dotted burst,
  white dotted burst; the ground twinkle uses rows 0..2). Drawn as a screen-aligned billboard,
  `gfx_draw_billboard_sprite` (0x5d84cc); the page is black-backed and added (like the snow glow pages).
- The same chance-per-frame twinkle also exists in `gfx_draw_entity_model_at_world` (0x53784c), gated by the map
  cell's shade > -100; that path is not the map-item draw.

## B. The rebuild

- **Data**: `NwobjDat.Parse` (file order); `WorldObjectList.Load` keeps the original's reverse order. A new game's
  `WorldState.WorldObjects` comes from nwobj.dat; map items are `WorldState.MapItems` (`Item` with `Level`, `X`,
  `Height`, `Y`), game-wide like the original's entity table.
- **Spawning**: `PlaySession.EnterLevel` -> `SpawnForLevel` (A3), `ItemActions.Search` -> `EnableAndSpawn`, script
  `Reveal`. Heights from `LevelGround` (eriv herbs match the original's autosave within 2 units).
- **Drawing**: `PlaySession.RebuildItems` builds one mesh per item of the current level: the template's model (gold by
  amount: GoldSm < 20, GoldLg < 100, GIngot) at **1/100 of its file units** (item models are read with a 0.01
  factor, `map_entity_models_load_obfile` 0x5410d4; level objects are not), unrotated, region-filtered like
  objects; `TerrainViewer.SyncItems` draws them with the level pages and lights. Not done: the bounce physics
  (items stay where spawned), the 50-spark burst.
- **Usable objects**: `BuildUsableObjects` gives every rtr.dat `c_?_...` message (except `c_b_`) to the first
  placement at its x, y with its model name; its posed triangles are picked like doors. eriv: 6 barrels/crates to
  search (er_knife, erarrow, erfish, erstone, 2x empty), sign01/sign02, shop03, the bell (`i_ALLISBELL` -> scripts).
- **Interaction**: the cursor picks items (box + 8 units, the original's rect + 2 px) and objects (triangles); the
  hand cursors and the item-name label as A4. Click or E: in reach (103 + hero radius from the hero to the thing) it
  happens now, else the hero walks there first (the existing walk-to). Usable objects (barrels, crates, signs) are
  approached at **their posed model's nearest vertex** as the original (`Interactor.NearestVertex`); items at the
  nearest point of their box for cursor reach. Shift = take one. **Pick animation** (`PickAction`, `PickMotion`):
  items target their stored x/y/height; searches/signs target the object's nearest vertex. Walking uses the type's
  mean planar hand offset. On arrival the clip is chosen by target height minus terrain at the actor's stand point
  (closest key), plays with root step/clip yaw, and the action fires at the event frame. Movement keys cancel only
  the walk; control returns when the clip ends. Rebuild refinement: the transition offset is predicted and eased
  out before the event frame where collision permits, so unobstructed reaches meet the target within a unit
  (`PickAnimationTests`). Alignment and this cosmetic correction cannot force the actor through a blocking counter.
  Sheets: build/shots/anim/pick/.
- **Actions** (`ItemActions`): pick-up with the carry limit (`CarryLimit`, `WorldState.Strength` from GameObj +0x22,
  9 for a new hero), partial stacks, gold, full backpack drop, the original's message texts from e_panel.uni; Search
  with "Found an item!" / "Empty.", the reveal sound (`PlaySession.Sounds` -> `LevelAudio.PlayIndexed`); a found
  `sack` bursts into its contents set down in a 24-unit ring (rebuild decision instead of the random kicks);
  ReadSign. `AwardOb` now gives through `GiveToHero` too (messages, full-backpack drop).
- **Messages**: `MessageQueue` (A6 timing, real time) drawn by `UiFlow.BuildMessage` in mgrn/mred at (269, 405)
  of the 640x480 space, wrapped greedily to 538 wide, on a translucent black backdrop (the original's backdrop
  texture is not identified). `PlaySession.Post(text)` is red, `Post(text, true)` green.
- **Containers**: picked-up sacks keep their contents; `InventoryScreen` opens a clicked container in the grid,
  a click on an item there moves it to the backpack (instead of drag and drop), the backpack button goes back (or
  closes on the backpack). No breadcrumbs.
- **Save / load** (`OriginalSave`): Load reads every map entity (`MapEntities`: the file level's IMID chains, plus
  unreferenced live entities whose +0x38 is another level or "DN" + level) into `MapItems` with its record index,
  and the `CHAR_WOBJ_MAN` flags (matched by occurrence of template + label, so duplicates round-trip; the
  original gives duplicates to the first match). Apply writes only what changed: picked-up items move their record
  into the hero's slots (unlinked from the cell chain), new items (spawned, dropped, burst) get records linked at the
  head of their cell when on the file's level, changed stack sizes, changed flags; when the save's level changed
  the IMID chains are rebuilt for the new level. A game begun in the rebuild replaces the template save's world
  items. Unmodified loads still write back byte-identical (every savelib / install sample, now with the nwobj flags loaded).
- **Open**: enemy loot rolls (A1) wait for NPC spawning from cinfo archetypes; drag and drop and breadcrumbs in the
  inventory; the item bounce physics and drop jitter; corpse search (no corpses yet); walk-to the nearest model vertex.

### Ground-item twinkle (rebuild)

`Soulbringer.Items.GroundSparkles` (owned by `PlaySession.Sparkles`, advanced in game ticks with the atmosphere,
fed the map items of the visible regions) and `SparkleRenderer` (page 89, additive, drawn after the world with no depth test so a twinkle inside a bush or box still shows; rebuild choice). Same art, frame
rate, size, offsets and variant roll as A9. **Deliberate change (NF-026, docs/design.md):** each ground item
twinkles once per independent random interval of 8..16 s of game time instead of every ~1.5 s; a newly seen item
first waits a random part of 0..16 s so items never flash in step. While the spell Spot Item runs (NF-045,
`GroundSparkles.Spot`, 10 s) every one of them has a star all the time instead. Tests: `GroundSparkleTests`. Shot:
`SB_NO_SCRIPTS=1 SB_NO_AUDIO=1 dotnet run --project src/Soulbringer.Host -- eriv --menu game --console
"teleport 18585 14700;togglehud off" --script "_:20" --shots build/shots/sparkle --size 1280x720`
(play_008 / play_020: stars on eriv herbs).

Dropped items retain terrain height and their original rest orientation. Their modern depth-buffer renderers
use a depth bias to reproduce the original's item/terrain draw ordering; see [UI/world polish](../research/ui-world-polish.md#ground-items)
(0x58195c, 0x505fa8, 0x50cf60).
