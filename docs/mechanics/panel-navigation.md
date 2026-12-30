# Inventory, character, spell book, journal and map navigation

Source: the original's program (the study's `src/game/`);
coordinates below were also checked in the `.data1` constants of `orig/SoulbringeVC.exe`.

The original uses screen result codes in `ui_run_ingame_screen_loop` (0x4248c4), not a
back stack. Screen 0 resumes play. Switching panels then closing must not reopen an earlier panel.

| Source | Bottom left | Bottom middle | Bottom portrait | Other navigation |
|---|---|---|---|---|
| Inventory (1) | Game (0) | Game (0) | Character (2) | Backpack control returns to the root container |
| Character (2) | Inventory (1) | Game (0) | Game (0) | Journal pill -> journal (5) |
| Spell book (3) | Inventory (1) | Game (0) | Character (2) | Left page edge: detail -> list; list -> game |
| Journal (5) | Inventory (1) | Game (0) | Character (2) | Left page edge: detail -> list; list -> character |
| Map (6) | Inventory (1) | Game (0) | Character (2) | Top disc and stone buttons operate the travel map |

This audits all 25 source/destination pairs: there are no direct buttons from these panels
to the map or an individual spell book, and only character has a direct journal button.
The map opens through DoHexStone (plus the documented rebuild M binding). An individual
spell book opens from the HUD's selected book. The affinity overview is original screen 4,
not the individual spell-book screen 3; it is outside this set of implemented panels.
The original has a shop-context return code 10 instead of 0; shop navigation is outside this audit.

Original handlers:

- Inventory: `inv_screen_poll_input_and_dispatch` (0x42bad0), commands 0/1 -> 0,
  command 2 -> 2, command 3 resets the shown container and remains on screen.
  `ui_build_inventory_screen` (0x660990), constants 0x36a3660..0x36a36b8,
  builds the three bottom controls. The portrait handler was missing in the rebuild.
- Character: `ui_run_character_screen` (0x42cb10), commands 0 -> 1, 1/2 -> 0,
  3 -> 5; builder 0x66b750, constants 0x36a4278..0x36a42f0. Journal pill:
  (620,310)..(730,370). Leaving commits the working stat pool.
- Spell book: `ui_run_item_spells_screen` (0x430730), commands 0 -> 1, 1 -> 0,
  2 -> 2; command 3 is the left page edge. Builder 0x648dc0,
  constants 0x36a1cd8..0x36a1d40.
- Journal: `ui_run_quest_log_screen` (0x439570), commands 0 -> 1, 1 -> 0,
  2 -> 2, 4 is the left page edge. Builder 0x64d410, constants 0x36a2200..0x36a2280.
- Map: `ui_run_map_screen` (0x43bbc0), `handle_buttons`: commands 0 -> 1,
  1 -> 0, 2 -> 2. `ui_draw_menu_panels_and_button_frames` (0x656270),
  constants 0x36a2cc8..0x36a2d20.

All bottom bars use art-space (768x512) rectangles (112,448)..(172,512),
(352,448)..(416,512), (596,448)..(660,512), scaled by the existing virtual UI placement.
The original poller (0x44cb30) checks inclusive bounds and activates a matching held target
on release (0x62c6f4). Panel controls include the maximum edges locally without changing
the shared `UiRect` convention or adding hit padding. Tests cover the edges and outside the portrait and cancelling
when released outside. `PanelButtons` centralizes the three rectangles, release handling
and held art for the screens that previously activated bottom buttons on press. The journal
pill and page edges also wait for release; their invisible rectangles have no held overlay.

Inventory's three controls below the grid are **not three screen tabs**:

- (471,331)..(532,392), command 3: return to backpack; at root it does nothing.
- (671,331)..(732,392), command 4: item drop target.
- (571,331)..(632,392), command 5 / global 0x6b88c0: hex-storage drop target (the pentagram),
  gated by the flag `mj_BEEN_TO_HEX` (name at 0x36a0070) and sellability (`inv_screen_handle_item_drop`, 0x62d638):
  without the flag the item stays; `lore_staff` / `bloodmaster` (also inside a bag) are refused with 0x1ca; anything
  else goes whole into `HEXK_SHOP` (`shop_hexk_add_item`, 0x634ab4) with sound 0x1ce. A stackable joins its entry
  without passing on the identified bit, another item is appended and its level name (+0x38) becomes `HEXK_SHOP`.
  It is taken out at Malkuth's Tree Room (newhex.s:407, GIVETAKE). Rebuild: `InventoryScreen.HexButton`,
  `ItemActions.SendToHexStore`, `Shop.Store`; `OriginalSave.MapEntities` does not take such an item for one on a map.
  It has no simple-click screen transition. The old inventory spec called it “spells”.

## Art and sounds

`ui_init_screen_uv_presets` (0x679710) sets the bottom texture descriptors:
left UV (112,192,60,64), middle (96,192,64,64), right (84,192,64,64), on
bottom pages 0x69/0x6a/0x6b (normal), 0x63/0x64/0x65 (held).
`gfx_cmd_draw` (0x630cc4) uses the alternate descriptor while pressed; idle hover keeps
normal art, with no added tint. Full-composite held crops are at the bottom hit rectangles:
`inv_d`, `ncon` (character), `qst_d` (journal and spell book). The character normal set is
`ncof` (`gfx_load_char_screen_textures`, 0x62eba0). The map builder passes the *same*
normal descriptor twice, so map bottom controls retain `map_u` even while held.
The journal pill is an invisible rectangle over the background, without alternate button art.

The loop (0x4248c4) plays 0x1cb entering inventory or map, 0x1cc entering spell book or
journal, and 0x1cb on returning to the game. Character plays 0x1cb itself except when
coming from journal (0x42cb10 checks prior mode 5). Page turns play 0x1cc. Esc/Space
(the rebuild feeds its existing Enter/toggle input) play 0x1cd before the final 0x1cb.
Bottom-button clicks have no additional click sound; in particular the spell-book middle
button does not play the keyboard close sound.

`PanelNavigationTests` checks every bottom transition, the 25-pair navigation matrix,
entry/exit sounds, held-art UV crops, release cancellation, portrait hit bounds,
stat preservation through journal, backpack reset and spell-book page-edge behavior.

## Not verified

Visual rendering and audible sound playback
  have not been playtested; tests verify the draw commands and requested sound IDs.
