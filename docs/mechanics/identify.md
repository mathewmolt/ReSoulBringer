# Unidentified items

Part A the original (from inspecting its program), part B the rebuild. Related: inventory.md 4c (info screen texts),
shops.md (identify masks, prices, the trade screen), hud-actions.md (actions).

## A. The original

- **State**: MapEntity +0x49 bit 1 (identified). An item counts as identified when that bit is set **or** its
  template has flag 0x100000 (obj.dat 2nd number after the two name keys: "always identified").
- **Which items start unidentified** (`map_entity_create_from_template` 0x53b5dc, used by placements, nwobj.dat
  spawns, AwardOb, loot): flags = 1, plus bit 1 only when the template has flag 0x2000 (obj.dat 1st number). In the
  shipped obj.dat (310 templates) that is: identified at creation (0x2000) = plain armour, keys and orbs, food and
  drink, ordinary weapons and bows, flutes, the scimitar (139); never identified but shown as such (0x100000) = scrolls,
  journals, books, quest notes, ammo (51); **unidentified** (neither) = magic armour and clothes (62), wands (5),
  herbs and mushrooms (20), magic weapons (13: firesword, plaguemace, fayrapier, hexseekstaff ...), potions (19),
  the ebow. Shop stock (`Stock`, `shop_add_item_by_name` 0x5a861c) is always identified; merging stacks copies the bit.
- **What an unidentified item shows**: the name key +0x2b instead of +0x24 (`objmgr_get_name` 0x536154: "Potion",
  "Strange Mushroom" ...; identified-at-creation templates have `ude999` "*" there), on the info screen the
  unidentified description +0x3b and the weight only (no charges, repair state, damage; inventory.md 4c).
  Opening the info screen of an "always identified" template sets the bit (`ui_item_read_text_box_setup` 0x667160).
  Actions are **not** disabled: the HUD lists and uses an unknown potion's "Drink" like a known one.
- **Identifying**:
  - Shops in IDENTIFY mode (`ShopPanel <shop> .. IDENTIFY`; HAMM in eriv, ELRI and BART in faith1, CAND and POWD in
    shadow1): the Identify tab lists the hero's unidentified items (containers flattened) whose obj.dat identify mask
    (+0x7c, one bit per shop, shops.md 1) has the shop's bit; price 5 % of the value, at least 1 (0x63d914); gold
    check (trad01), bit set, sound 0x1c9 (`shop_action_identify_item` 0x63d824). E.g. BART, CAND, MM_A and TM_A
    identify healing potions but not rings; ELRI and ADMP rings but not potions; DELG both.
  - Script `IdentifyObject <template>`: the first carried item of that template (nforest: the trinkets book).
    `Identify <template>` is a no-op (`inv_player_touch_item_by_name` 0x5812e4 ORs 0).
  - Dev console `identify` (0x4c7110): every carried and equipped item.

## B. The rebuild

`Item.Create` sets the flags as A (identified only with 0x2000), and items placed by nwobj.dat keep them (until
2026-12-13 the placement cleared the bit; 402 original sample saves have it on all 11415 such items); `Item.IsIdentified`; `ItemCatalog.DisplayName`
picks +0x24 / +0x2b by it (inventory, shop, HUD names); `ItemInfoScreen` already showed the unidentified texts;
`ShopScreen` mode 11 lists and identifies by mask (shops.md); `ScriptWorld` `IdentifyObject`. Tests: `IdentifyTests`
(start state and names; BART-style shop identifies the potion, not the ring, charging 5 %). Console `identify`
(also identifies container contents).
