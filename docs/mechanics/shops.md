# Shops

Spec from inspecting the original, then the rebuild. Code: `Soulbringer.Items.Shop` / `ShopTable` / `ShopPrices`,
`Soulbringer.Ui.ShopScreen`, `ScriptWorld` (Stock, Restock, DelStock, ShopPanel), `OriginalSave` (SHOPSSTART).
Tests: `ShopTests`, `SaveGameTests`.

## 1. Shop table

`g_shop_table` 0x200f548, 0xfd8-byte records, count 0x202f048 (`shop_init_default_shops` 0x593cf0); lookups by name
are case-insensitive, a missing name exits ("No shop with this name found").

| off | field | default |
|---|---|---|
| +0x00 | name char[0x20] | |
| +0x20 | byte | 0xff |
| +0x21 | flags (no reader found) | 0 (HAMM/ELRI/POWD/CRUC 0x7f) |
| +0x22 | flags: 1 Buy/Take tab, 2 Sell/Give tab; 0x04/0x08/0x10 unread | 3 (HAMM, POWD +0x10; ELRI +0x04; CRUC +0x18) |
| +0x24 | float sell multiplier (what the shop pays) | 0.6666667 (0x3f2aaaab) |
| +0x28 | float buy multiplier (what the hero pays; scales repair) | 1.0 |
| +0x2c | MapEntity* items[1000] | |
| +0xfcc | item count | 0 |

The 20 shops in order: HAMM, HEXK, ALPH, WILL, EMMA, BART, CAND, POWD, ELRI, CURT, DELG, CRUC, MELI, ADMP, MM_A, MM_G,
MM_S, TM_F, TM_W, TM_A (`_SHOP`). Each has one mask bit (`shop_get_item_type_mask` 0x63de24) in the order HAMM 0x1
(also the default), ALPH, WILL, EMMA, ELRI, BART, CAND, POWD, CURT, DELG, CRUC, HEXK, MELI 0x1000, ADMP, MM_A, MM_G,
MM_S, TM_F, TM_W, TM_A 0x80000. An item's obj.dat use masks say which shops deal with it: +0x74 buy/accept
(sell, give), +0x7c identify, +0x80 repair/recharge. MELI (0x1000) hides the Sell tab. Quest items (lore_staff,
bloodmaster, or a container holding one) are never sold (`shop_item_sellable` 0x634c54, sound 0x1ca).

## 2. Script commands (`script_handler_world_fx_sound_commands`)

- `Stock shop item qty` (`shop_add_item_by_name` 0x5a861c): a new item, label "err", 100 % condition, quantity qty,
  identified; `shop_add_item` 0x5a8a78 merges it into an entry of the same template when stackable (keeping the
  identified bit), else appends (full: overwrites entry 999).
- `Restock shop item min` (scripts write `ReStock`; `shop_add_item_by_name_if_stock_below` 0x5a7d2c): counts
  matching **entries** (not units) and stocks min - count when positive. Original bug kept: the do-while ends at
  `rec + n*4` instead of `rec + 0x2c + n*4`, so only the first max(1, n - 11) entries are looked at. A stackable item
  thus gains min - 1 units on every Restock.
- `DelStock shop item` (0x5a7eb8): removes every entry of the template.
- `ShopPanel shop buyPct sellPct npc MODE` (`shop_begin_trade_session` 0x5a8200): buy = buyPct x 0.01 (+0x28), sell =
  sellPct x 0.01 (+0x24), npc for the portrait, MODE BUYSELL 2 / IDENTIFY 3 / REPAIR 4 / GIVETAKE 6 (else 2); runs the
  trade screen inline (the script waits). Example: `ShopPanel EMMA_SHOP 90 65 EMMA BUYSELL`.

## 3. Prices (all truncated, at least 1 unless the multiplier is 0; V = template value +0x4c)

- Buy (0x63d374): V x buy.
- Sell (0x63cfe4): max durability 0: V x sell; else sell x ((cond / max, integer) + 1) x (V / 2): full condition pays
  V x sell, any damage half of it.
- Repair (0x63d584): V x 0.5 x buy x (max - cond) / max (0 with Crucibus' power active).
- Recharge (0x63d754): V x 0.01 x missing charges. Identify (0x63d914): V x 0.05.
The multipliers are single floats: 0.9f x 100 = 89.99999 -> 89.

## 4. Actions and messages (`shop_dispatch_item_action` 0x63e0b4)

Modes: 2/7 buy, 9 sell, 3/11 identify, 4/13 repair, 6/8 give, 10 take, 12 recharge (5 has no action).
- Buy: gold (trad01 "You have insufficient funds"), carry (trad00 "Too heavy"), one unit to the hero, sound 0x1c9.
- Sell: a non-empty container is browsed into; the shop must buy the kind (trad02 "I do not buy that item", 0x1ca);
  gold += price, one unit to the shop.
- Give/store: no payment, +0x74 mask required (trad02). Take: carry check, no cost.
- Repair/recharge/identify: gold check; condition / charges refilled, identified bit; sounds 0x1c8 / 0x1c7 / 0x1c9.
- Lists (`shop_collect_container_items` 0x63bc78): 9 every hero item of the shown container; 6/8 masked by +0x74; 11 by
  +0x7c and unidentified; 12 by +0x80 and charges < max; 4/13 by +0x80 and condition < max (4/11/13 flatten
  containers). Buy/take lists show the shop's stock.

## 5. The screen

Art `trd_u`/`trd_d` (768x512; tiles trdtlu..trdbru = pages 0x66..0x6b up, trdtld..trdbrd = 0x60..0x65 down,
`gfx_load_door_textures` 0x641510). Layout from `shop_ui_create_screen` 0x6460b0, `shop_ui_build_item_list` 0x63e910,
`shop_ui_create_gold_and_weight_text` 0x641b10, `shop_ui_queue_container_path_slots` 0x63c0c0 and `ui_run_shop_screen`
0x435650; constants read from the exe (.data1 0x36a12e4..0x36a1b90, 0x3679138..). Every coordinate is a fraction
of the screen (or art px x W/768, H/512) truncated to whole pixels; at 640x480:

| element | where (640x480 px) | font / anchor |
|---|---|---|
| bottom bar buttons (cmds 0..2) | (112,448)-(172,512), (352,448)-(416,512), (596,448)-(660,512) art; results 1 inventory, 0 back to the game, 2 character | |
| merchant portrait | (79,79) 144x144 (.12370 W, .16602 H, .225 W x .3 H); `npc` -> npc info archetype -> cinfo portrait (`ui_portrait_load`, default slot 0x4e); its quad's u pairs are swapped: **mirrored** | |
| gold | pen (150,270) (.234375 W, .5625 H) | 5pxy, centred (anchor 1) |
| tabs 0..3 | x 91..205, y 312/333/353/374 .. 330/351/372/392 (.65039 + .04297 i .. + .03906); label centred on the rect's centre | selected (state 1) 5pxx, else 5pxy; Exit 5pxy |
| container path slots | x 300..337, art y 258 - 55 i .. + 43; the item centred at (318, (y + 21) art), 37x40; modes 9/11/12 only | |
| bag button | (295.8,300)-(345.8,358.1); in sell/give (8, 9) it shows trd_d's backpack (page 0x64 uv 96,64 63x62), else hidden over trd_u's "$" | |
| scroll arrows | up (480,31)-(506,57), down (480,322)-(506,347) | |
| grid cell i | centre art (472 + 60c, trunc(92.5 + 55r)); model rect 43x44 around (trunc(cx W/768), trunc(cy H/512)) | |
| price "G n " (pangld n pangpt) | pen (trunc((cx - 21) W/768), trunc((cy - 15.667) H/512 - 2)): top left of the cell | 5pxy, left/v-centre (anchor 3) |
| count "X n " (panmul n pangpt) | pen (same x, trunc((cy + 15.667) H/512 + 2)), quantity > 1, not in 3/4/5 | 5pxb, anchor 3 |
| charges "C n/max" (recharge 5) | same x, trunc((cy + 15.667) H/512) | 5pxy, anchor 3 |
| unaffordable backdrop | priced and not affordable: art (446 + 60c, 69 + 55r) .. +52 x 47, the dark quad (0x3556360) | |
| pan016 "Encumbrance" / "carried/max" | pens (450,386) / (519,386), list modes 2/7/9 only | 5pxy, centred |
| hover name | the item's name at the pointer: bottom-left 32 px below it in the top half, top-left 26 px above in the bottom half (`ui_label_place_near_point` 0x556de0), padded W/200 x H/154 on the dark quad; only with Tool Tips on | hbut |
| bought/sold item | the model at the bag (318, 329), radius step 5 -> 28 (buy, take) or 28 -> 5 (sell, give), one step a frame; buy shows it only while the stock entry remains | |

Fonts: the widgets' default is 5pxy (`0x35565dc`; 16xy at 1000+ px wide), 5pxx = `hud_set_slot_color_by_state` 1,
5pxb = 3 (`0x213f3e0`), hbut = the hover label (`0x213acf4`). A widget's width counts each glyph's advance plus the
pair's kerning or spacing + 1, the last glyph's too (`ui_widget_refresh_layout` 0x411634); anchors per
`ui_widget_compute_anchor_offset` 0x621774 (1 centre, 2 bottom centre, 3 left/v-centre, 6 top left, 7 bottom left).

Per cell (`shop_ui_build_item_list`): "priced" is set in sell, recharge, repair and identify (never in buy), "affordable"
cleared by too little gold, too much weight (buy), a kind the shop does not take or a non-empty container (sell).
In sell an unaffordable cell has no price. The hovered cell's model is drawn animated (`gfx_cmd_draw` 0x630cc4 ->
`inv_draw_item_model_animated_at_screen`), as the cursor item.

Input (`shop_ui_poll_input_and_dispatch` 0x437900, `shop_ui_handle_tab_click` 0x63e144): Esc plays 0x1cd and closes;
Exit (slot 3) closes; Buy <-> Sell (2/7/9) and Give <-> Take (6/8/10) switch with 0x1cd and go back to the backpack;
the single-tab modes' own tab does nothing (identify stays 3, repair 4/13, recharge 5). Scroll up -5 (not below 0),
down +5 only with more than 25 stock entries and while at least 15 stay in view; the hero's lists show their first
25. A path slot opens that container, the bag button the backpack. A right click on an item opens the item info
screen (result 0xd). Tabs and the bottom buttons show their trd_d art while held, the tab label 1 px lower.

Sounds: buy/sell/give/take/identify 0x1c9, any refusal (gold, weight, kind) 0x1ca, repair 0x1c8, recharge 0x1c7,
tab switch and Esc 0x1cd.

Reference: the manual's trade screen picture (p. 23, a beta build) shows the same arrangement: portrait in the ring,
gold disc, Buy Item / Sell Item / - / Exit, "$" button, stock icons in the grid.

## 6. Save

`SHOPSSTART`: u32 count, each shop's raw 0xfd8 record with the item pointers as map-entity indices; the stock items
are ordinary 0xc0 MapEntity records in `ISTART`.

## 7. The rebuild

All of sections 1-4 and 6. `ShopScreen` draws section 5 exactly at the 640x480 virtual space (pillarboxed and
bottom-aligned in taller windows like every panel): the original fonts untinted (`UiFonts.Hud` 5pxy, `HudLit` 5pxx,
`HudCount` 5pxb, `Button` hbut for the hover name), the traced pens and anchors (`ShopScreen.DrawAt`), the mirrored
portrait (`UiDrawCmd.FlipX`; the host maps the NPC through `SpeakerTable.PortraitForPerson`), item models in the grid
and path slots (ItemIcons; names only without models), the backpack button art in sell/give, the bag animation,
the dark backdrop, "carried/max" encumbrance (`UiFlow.CarryLimit`). Shop records load from the save with their stock;
a changed shop is rewritten (its entity records are reused from the pool shared with the hero's items, so buying
moves the record), unchanged shops keep their bytes (unmodified saves stay byte-identical). Rebuild additions (NF-006): a faint
hover fill on the cell (as the inventory), "trad05" when the backpack is full. NF-042: the
repair modes (4, 13) list the damaged equipped items first, then the backpack; selling, giving, identifying and
recharging list the backpack only, as the original (test `RepairWornTests`). Open: the bottom bar's left/right buttons
(inventory / character from the trade screen), the plural name in the hover label, Crucibus' repair power
(f_CRUCIBUS_POWER). Console: `script <command>` runs any script line
(shots: `--console "script Stock EMMA_SHOP ham 3;script ShopPanel EMMA_SHOP 90 65 EMMA BUYSELL"`).

## 8. Mel's seeing cards

The shipped `card_facedn` template costs 25 gold and is **not stackable** (MaxStack 1);
`shops.s` stocks 16 separate cards. `southsq.s` CASE 8 opens Mel's shop, then consumes each
bought facedown card with the four-word counted deletion command before awarding one
random, previously unseen spirit card. The counted deletion is essential: ignoring it
leaves the outer condition true, exhausts the 16 unique flags, and makes the random-selection
loop impossible to finish. See [freeze investigation](../research/shop-freeze.md)
for original addresses, regression replay and the interpreter's cooperative loop budget.
