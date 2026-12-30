# UI graphics, fonts, strings, layouts

The HUD and menu art, the bitmap fonts and the UI strings, and where the original puts them on screen.
Readers: `Soulbringer.Formats.Ui` (`FontFile`, `TextTable`), `Soulbringer.Formats.Gfx` (`ScreenSet`,
`TextureCatalog`). Importer: `sbtool import ui` -> `assets/ui/`. Behaviour: docs/mechanics/hud.md.
All 8-bit art uses `RPG.PAL`; pages are the texture formats of docs/formats/texture-pages.md.

## Coordinate spaces

The original builds every UI rectangle as `screen_width * k` / `screen_height * k` with `.data1` double constants
(truncated to int), so layouts are resolution independent. The constants are written against a **768x512**
art space (the six-page screens are 3x2 pages of 256): e.g. the frontend New Game slot is
`289/768 .. 478/768` x `81/512 .. 130/512` of the screen. On a 640x480 screen that is a non-uniform stretch
(x * 0.8333, y * 0.9375); the art was drawn for it. The rebuild lays everything out in a 640x480 virtual
space (design.md, "Modern display") using exactly those products, and scales that space uniformly to the window.
`UiRect.FromArt` converts 768x512 art coordinates.

## In-game HUD pages (texture slots 0x49..0x4d)

Loaded with the terrain pages (`gfx_tex_load_tpage_range(0, 0x70)` in `game_init_and_run_main_loop`), so slot N
is `tpageN`. UV presets: `ui_init_panel_uv_presets` (0x689cd0). Imported as `assets/ui/hud/*.png`.

| slot | file | asset | contents (u, v, w, h) |
|---|---|---|---|
| 0x49 | tpage73.b16 | hud/panel | side panel: (132,0,124,256) top half, (0,0,124,192) bottom half |
| 0x4a | tpage74.b16 | hud/bar | bottom bar strips 256x64 at v 192 (left), 96 (middle), 16 (right); tabs (33,177,61,15), (161,1,61,15) |
| 0x4b | tpage75.b16 | hud/buttons | item arrows (143,9,25,35) (219,9,24,35); six list icons 33x22 at (140/176/212, 53/78); action slots 87x15 at (140, 108+18i); COMBO (140,204,105,17); sequence slots 105x17 at (140,230) x2 and (8, 14/34/54/74/94/114/134/155) |
| 0x4c | tpage76.b16 | hud/circles | round frames 56x57 at (85,17), (114,193); 64x64 at (96,96) (not drawn by the base HUD) |
| 0x4d | tpage77.b16 | hud/fills | bar fills 148x14: red (0,0) = hp/target, blue (0,17) = mana; (1,201,253,54) |

Layout at 640x480 (`hud_rebuild_base_gfx_cmds` 0x68a3a0; all values = constants x 640 / x 480; full table in
`Soulbringer.Ui.HudLayout` and `assets/ui/layout.json`):

| element | rect (x0,y0,x1,y1) |
|---|---|
| side panel | (536,0,640,240) + (536,240,640,420) |
| bottom bar | (0,420,213.3,480) (213.3,420,426.7,480) (426.7,420,640,480) |
| item arrows / held item | (545.8,8.4,566.7,41.3), (609.2,8.4,629.2,41.3); item centred at (587.5,25.3) |
| list icons | x (543.3,570.8) (573.3,600.8) (603.3,630.8), y (49.7,70.3) (73.1,93.8) |
| 16 action column slots | x 543.3..630.8, y pairs 101.25..400.3 (slot 5 = "COMBO", slots 6..15 = sequences) |
| hp / mana bar | (163,432,285,446) / (163,456,285,470) (one-pixel shrink of the stored rects) |
| target bar | (355,456,476,470); plain rect above it (355,432,476,446) |
| round buttons (hit rects) | (95,420.9,141.7,474.4) inventory; (497.5,420.9,544.2,474.4) screen 2; (293.3,420,346.7,480) options; (36.7,423.8,70,461.3) compass |

The 3D view is what the frame leaves: 536x420 at 640x480 (other docs quote 520x398 from the camera's
projection constants; the frame itself covers x >= 536, y >= 420).
`UI.BIN` / `UI2.BIN` (640x400, see texture-pages.md) are an older, unused layout mock-up with labels.

## Seculorum wheel

`assets/ui/seculorum/`: `fire`, `spirit`, `air`, `earth`, `water` = `sec0`..`sec4.bin` (texture slots 0..4; four 128x128
animation frames each), `rim` = `charsecb.bin` (slot 6), `parts` = `charico2.bin` (slot 0x0b): bar (0,128,64,10), pointer
(64,128,48,32), hub (2,195,30,30). Drawn as free polygons (`UiDrawKind.Polygon`): docs/mechanics/seculorum.md.

## Menu screens

Six-page 768x512 sets, see texture-pages.md "Six-page screens"; imported as `assets/ui/screens/<set>.png`.
`u` = idle, `d` = pressed. Used here: `fe_u` (frontend, `gfx_tex_load_frontend_set` 0x631a00), `opt_u`/`opt_d`
(options, `gfx_load_options_menu_textures` 0x637a50), `ls_u`/`ls_d` (save/load, `gfx_load_loadscreen_tiles`
0x6356e0). `screens/confirm.png` = `qu.bin`, the quit-confirmation panel: `gfx_tex_load_frontend_set` loads `qu` into
texture slot 0x0b and `qd` into 0x0c (names at 0x36a0410 / 0x36a040c). UV preset 0x1e4cd24 (page 0x0b) =
0,0 256x192, queued by `gfx_queue_rect_cmd_with_ptrs` (flags 4|1) and drawn by `gfx_cmd_draw` as a plain
textured quad (`gfx_draw_textured_quad_tex_info`, list 2): opaque, only palette index 0 is keyed (the
rounded corners); no screen dim behind it. Yes/No use `qd` UV 0,120 / 129,120 127x72 (presets
0x1e4cd48..0x1e4cdb4, page 0x0c); `qd` is byte-identical to `qu`, so the panel already contains them.
While the panel is up the Load Game / Options entries are replaced by plain rects (hidden under the panel).
(`options.bin`, used here before, is an unrelated sprite sheet with mostly keyed texels; it showed the menu
through the panel.)

| screen | rects (768x512 art space) | source |
|---|---|---|
| frontend | 5 entries x 289..478, y 81+75i..130+75i (New Game, Load Game, Options, Credits, Quit); copyright right-aligned to 768, bottom at 510 | `ui_build_frontend_menu_screen` 0x6647b0 constants |
| quit confirm | panel 256..512 x 128..320, text centred at (384,180) width 200, Yes 256..383 / No 385..512 x 248..320 | same |
| options | 5 rows y 46+42i..60+42i (label x 256..356, value x 412..512); 3 sliders y 288+42j..306+42j (label 120..190, bar 210..558, value 593..633); buttons (640x480): Load 83.3..175, Save 275..366.6, Quit 465..556.6 at y 384.3..420, Resume / Back 275..366.6 x 440.6..476.2, frame art opt_d 330,434 110x38 | rows and sliders measured from the art; buttons from `ui_build_options_screen` 0x64f040 run with stubbed queue calls (hud.md) |
| save/load | title y 21..43; 5 slots x 174..594, y 55+75i..105+75i; bottom-middle back orb hit rect 350..415 x 452..511 | art; `ui_build_save_menu_screen` 0x65dfd0 uses y 51+75i..108+75i; orb constants 0x36a3300..0x36a3318 |

### Back control audit (2026-10-24)

Save and Load use the orb already painted into `ls_u`, not a lower-left text button.
The first command built by `ui_build_save_menu_screen` (0x65dfd0) is its hit rectangle:
the original executable's doubles at 0x36a3300/308/310/318 are 350/768, 452/512,
415/768 and 511/512. `save_menu_poll_input_and_dispatch` (0x44b0a0), clicked command 0,
plays 0x1cd and returns 0xe (frontend) or 0xf (options). The original queues an invisible
flag-7 hit rectangle (`gfx_queue_rect_cmd`, 0x44c8dc); `gfx_cmd_draw` (0x630cc4) skips its
art. The background supplies the idle orb. In the rebuild `MenuItem.ArtOnly` suppresses
text and hover highlighting; while held inside it uses the shared `MenuScreen.PressedImage`
crop of `ls_d`, following `ShopScreen`'s existing held-inside orb convention.

All implemented screens were checked for replacement text controls:

| Screens | Finding |
|---|---|
| Save / Load | Lower-left `pan167` text replaced with the bottom-middle art control. Scroll controls remain the documented rebuild extension (NF-022). |
| Title / New Game | New Game starts play directly; there is no intermediate creation screen in the rebuild or original frontend handler (0x425f10, page 0, command 0 loads slot -1 and returns 0). |
| Options / pause menu | Text Back / Resume is intentional: `ui_build_options_screen` (0x64f040) builds labelled opt_d frames; it is not an orb replacement. Load / Save / Quit and confirmation labels are also intentional. |
| Inventory / character / journal / map / spell book / trade | Already hit-test the embedded bottom-middle orb; no text Back replacement. Inventory, character and journal use art x 352..416, y 448..512; trade uses the same bar geometry and draws d art while held. |
| Item information | Bottom controls already use embedded exa artwork, without text Back. |
| Title and pause quit confirmations | Labelled Yes / No over the original qu panel, not orb controls. |
| Gameplay HUD / dialogue | HUD buttons use the original page crops; dialogue uses text choices and portraits, without a text Back control. Credits has no implemented screen (`UiFlow` leaves its title entry inactive). |

`UiOverlay` already forwards virtual pointer coordinates and the held button state to
`UiFlow`; no platform changes or additional MonoGame dependencies are needed.

## Fonts: `data/*.fnt`  // was: font_load_file (0x628394), ui_font_draw_glyph_clipped (0x433714)

| off | size | meaning |
|---|---|---|
| 0 | short | glyph count n (202 in the full fonts, 24 in numg/numr) |
| 2 | n x 32 | glyph: +0 ushort code, +2 pad, +4 int texture slot (78..81 = tpage78..81; 0 = no image, e.g. space), +8 u, +0xc v, +0x10 width (= advance), +0x14 height, +0x18 rotated flag (u along the height; 0 everywhere), +0x1c short y offset below the pen |
| 2+32n | ushort | kerning entry count e (optional: EOF = none) |
| | e x ushort | pair count per entry |
| | pairs x 8 | ushort first, ushort second, int adjust (added to the advance) |

Codes are Latin-1 plus 338/339 (OE/oe). Several glyphs share code 32 (the first wins). Line height = max(y offset
+ height) (Font +0x18). All fonts share the four pages tpage78..81; imported as `assets/ui/fonts/page78..81.png`
and `<name>.json` (the FontFile fields).
Fonts and users (`ui_init_fonts_and_conv_widgets` 0x67f950): `magc` frontend menu (yellow script), `hbut` buttons,
`5pxy`/`16xy` HUD default (5px at low resolutions, 16px above), `5pxb`/`16xb`, `5pxx`/`16xx`, `5pxr`, `numr`/`numg`
numbers, `cred` credits, `phil` panels, `mgrn`/`mred` (green/red).
Slot 81 (`tpage81.bin`) holds the 5-pixel glyphs: 5pxy draws correctly from it (checked 2026-10-22, inventory
text); whether the `X` fonts (`16xx`, `5pxx`) also do is unchecked. Kerning: a pair without an entry advances by
the font's spacing + 1 (`ui_text_measure_word_width` 0x4345a4; `UiFont.UnpairedGap`, set for the inventory text).

## Item pictures: `data/raw/<name>.b16|.bin`

256x256 per item, named by the obj.dat 2D field (`lthjerk`, `apple`): 16-bit A1R5G5B5 (`.b16`, D3D) or 8-bit RPG.PAL
(`.bin`). Shown on the inventory figure and the item info screen (docs/mechanics/inventory.md 4b, 4c). Imported as
`assets/ui/raw/<name lower case>.png`.
`FONT.BIN` / `FONT.TAB` / `FONT.WID` / `FONT.DAT` are the software renderer's / editor's font
(`gfx_font_load_font_data` 0x682f50), not used by the D3D UI.

## Strings: `data/lang/<language>/<p>_panel.uni`

UTF-16 LE with BOM; lines `<p>_<key> "text"`, then tabs and `// comments`; other lines are headings. The game
looks entries up by key without the language prefix (`text_table_read_wide_string_by_name`), e.g. `opt0ng`
"New Game", `opteax` "Always Run", `pan189` "COMBO". The `.ppu` beside it is a precompiled index of the same
file. Imported as `assets/ui/text/<language>.json` (key -> text).

## `assets/ui/layout.json`

Written by the importer from the code tables (HUD pieces with image/src/rect/command, bar rects, and each menu's
item ids/rects/labels) for tools and modders; the game builds its layouts from code.

### Confirmation popups (NF-001) — deliberate rebuild choices (2026-10-24)

The in-game options Quit confirmation now says **Quit to main menu**, matching its
existing action. The original options builder (`ui_build_options_screen`, 0x64f040)
uses `optqqt`, a quit-game label, although Yes in `ui_options_poll_input_and_dispatch`
(0x448260) returns to the frontend (0xe). The frontend builder (0x6647b0) uses
`optqt2` and actually exits on Yes; its imported text stays unchanged. The rebuild
adds the localizable key `rb_quit_to_main_menu` with an English default, so importing
the original table cannot restore the misleading label. The host currently loads
English only. Both labels retain the original `magc` bitmap font and centring.

Both implemented modal confirmations now dim the entire physical window, including
pillarbox/letterbox margins, after the underlying menu and before the panel, label
and buttons. This is an intentional change: the original confirmation draws no
screen dim (see above). The reference look is the original tooltip backdrop:
`ui_text_list_draw_padded_backdrop` (0x617020) pads its text rect by screen width/200
and height/154 and samples UV record 0x3556360. Its initializer,
`map_edit_tile_uv_tables_init` (0x685c60), selects a 1x1 texel at (250,1) on page
0x4d (tpage77, imported `hud/fills`); that imported texel is opaque black RGBA
(0,0,0,255). The modal layer uses the same black with alpha 160/255, matching the
rebuild message/tooltip-like dark fills. `UiDrawList.ModalBackdrop` supplies the
shared full-window fill for confirmations. It disappears on cancel or leaving the
menu. Load acts directly; Save edits the name inline before writing (see below). No overwrite/delete modal is implemented.

### Inventory hover names (NF-002) — deliberate rebuild choice (added 2026-10-24)

The inventory's hovered item name below the grid keeps its existing text position and
font, and now receives the shared shaded tooltip backdrop, sized to the measured
name. Padding follows `ui_text_list_draw_padded_backdrop` (0x617020): integer
screen width/200 and height/154, or 3 pixels each way in the 640x480 virtual space.
`UiDrawList.TooltipBackdrop` shares the HUD active-item and trade tooltip fill;
confirmations use the same `BackdropShade` colour (black, alpha 160).

This is an intentional readability choice for the rebuild's fixed below-grid label.
The original inventory loop (0x429160) instead draws its delayed item-name tooltip
near the cursor in `crs_draw_tooltip`, with the same padded UV backdrop at 0x3556360;
`hud_update_hover_tooltip_e` (0x42bee0) supplies the name after 800 ms. It does not
establish a backdrop for the rebuild's fixed below-grid name. We retain the rebuild's
immediate hover timing and placement. No original asset or save bytes change.

Screen audit: trade (`ShopScreen`, original item hover updater 0x437b20) already
pads its pointer-relative name and now uses the shared helper. Character (0x42cb10,
builder 0x66b750), spell book (0x430730, builder 0x648dc0), and journal (0x439570,
builder 0x64d410) have no separate item hover-name text in their rebuild screens:
they draw persistent stats, spell/quest lists and selected details. No additional
hover backdrop is needed there. The inventory pad is emitted immediately before
the name, only for a nonempty hovered item's name; empty slots, navigation and
leaving the item remove it on the next frame.


## Save-name entry (2026-10-25; extensions NF-024)

The original already has inline name entry: `ui_save_slot_label_init` (0x65ff60)
selects `magc.fnt` and a 32-character maximum; `save_menu_slot_name_input_update`
(0x44baf0) accepts keyboard-layout `ToAsciiEx` characters >= 0x20, disallows a
leading space, and checks glyph width against the row. Backspace and Delete both
remove the final character. Existing names are prefilled; empty input uses the
current localized message. `ui_textbox_draw` (0x442e94) draws a `|` glyph caret,
toggling every 0xfa (250) milliseconds. The description goes into the UTF-16LE
field in `save.dat`, not the gameplay `s_main.sav` header. These findings come
from source inspection; the original game was not run.

The rebuild restores inline typing on the existing save-row art with the same
`magc` font and 250 ms `|` blink. Deliberate extensions: a new/empty slot starts
with the existing rebuild default `<level> HH:mm`; Left/Right/Home/End move the
caret; Delete removes the next character; Enter saves immediately for both new
and occupied slots; Escape or the back orb cancels the edit and leaves the list
open. Empty input falls back to the default. The field uses the shared shaded
tooltip backdrop. The existing scroll controls and five visible rows remain.
Text is limited to 32 UTF-16 characters and available row width; Latin-1 printable
characters are accepted, controls and characters beyond U+00FF are ignored
(the original obtained single-byte layout characters before widening). Existing
Unicode descriptions remain readable. A long prefilled name scrolls horizontally
to expose its caret. WASD, Space and console toggles are text while editing;
menu and gameplay shortcuts do not consume them. MonoGame `Window.TextInput`
collects text in Platform and passes a per-frame `UiInput.Text` buffer to Game.

## Item info text scrolling (2026-10-25; arrows and dragging NF-010)

The examine/read panel uses the complete `obj.uni` description, wrapped before choosing
visible rows. Opening another item constructs a new `ItemInfoScreen`, starting at row zero.
The text rectangle is art (460,115)..(670,315); the bar is (687,108)..(700,325).
Bitmap glyphs and optional vector text both carry this rectangle as a virtual-space
clip; `UiRenderer` applies a physical scissor after the virtual-screen transform.
This also clips oversized glyphs, glyph offsets, and the partial last row.

Evidence from the program (no original game was run):

- `ui_show_item_read_screen` (0x62fe14) / `ui_item_read_text_box_setup` (0x667160)
  rebuild/reset the text and reset its scroll fraction when an item opens.
- `ui_list_scroll_forward` (0x413de4), `ui_scroll_back_sync_thumb` (0x630290):
  one laid-out row per step, clamped at zero and the last visible page. The source
  stores the last line index, so its `lastIndex - visibleRows + 1` is equivalent
  to the rebuild's `rowCount - visibleRows`. Short text has no scroll range.
- `ui_build_item_examine_screen` (0x667490), constants 0x36a3ef8..0x36a3f30:
  fixed 13-art-pixel thumb, independent of text length. `ui_scrollbar_set_thumb_pos`
  (0x6302e4) positions it by scroll progress, originally between art y=108 and 312.
  Its texture preset is page 0x62, UV (176,124), size 10x12 (0x679710).
- `ui_run_item_examine_screen` (0x443cd0) handles command 4 (the track) by
  comparing pointer Y with thumb Y and stepping one row in that direction.
  `gfx_cmd_poll_mouse_hit` (0x44cb30) / `gfx_cmd_handle_mouse_release` (0x62c6f4)
  dispatch this on release. The examine loop contains no wheel or scrolling-key
  path, and neither step helper plays a sound. Escape/back retains close sound 0x1cd.
- `notebook_redraw_surface` (0x586e10) renders from the top row into a surface
  sized to the text rectangle; `notebook_draw_text_range` (0x587620) clips glyphs.

The original's active examine loop does **not** wire separate arrow controls or
continuous thumb dragging: the fraction helpers at 0x6301e4 / 0x4150a4 exist,
but no callers of 0x6301e4 or the forward-sync helper 0x630240 were found in the
source or as absolute code pointers in `SoulbringeVCnoeax.exe`. Therefore working
arrows and dragging requested for the rebuild are explicit UI additions, rather
than a claim of exact original input parity. Track clicks retain one-row steps.
The rebuild reserves 13 art pixels at each track end for arrow buttons and moves
its fixed-size thumb through the remaining space. Arrows repeat after 250 ms,
then every 30 ms; dragging captures the pointer until release, maps track progress
to the nearest row, and clamps at both ends. The 250 ms threshold comes from
`ui_track_click_target` (0x62c794), and 30 ms is the examine loop's tick quantum;
the repeating arrow behavior itself is an addition. No wheel/key scrolling or
scroll sounds are added. Inactive controls are dimmed and ignore input.

`ItemInfoScrollTests` covers row steps, track clicks, held arrows, captured drags,
clamping, fixed thumb height, clipped bitmap/vector commands, reaching the final
book lines, short text, ignored wheel/keys, and reset on a newly opened item.

## Ground item names on Left Alt (NF-003) — deliberate rebuild feature (2026-10-25)

Holding Left Alt displays an immediate name tag with the shared shaded hover-name
backdrop for each on-screen pickable ground item in the visible ROM region.
This is a requested rebuild addition, not original-game behavior. Names use the
HUD bitmap font and normal identified/unidentified item naming. Platform forwards
the held key through `UiInput.LeftAlt` and projects item bounds into the world
viewport; Game owns tag layout and hit testing, without MonoGame dependencies.

Placement follows stable item-mesh order: start at the projected item top, clamp
the padded rectangle inside the viewport, stack down past collisions, then scan
from the top and across columns if needed. Rectangles never overlap. A viewport
that is physically full cannot hold further tags; those have no tag until space
is available. Very long names are clipped to their bounded tag. No leader lines
are added. Releasing Left Alt hides the tags. Menus, dialogue choices, inactive
windows, camera dragging and `WorldClicksLocked` suppress them. Normal world
hover remains active. A tag hit takes precedence over the terrain/item under it
and uses the existing item dispatcher, including Shift pickup and `PickAction`'s
walk, turn and pick animation. Original assets and save bytes are unchanged.

## Quicksave / quickload (NF-013, 2026-10-26)

**Rebuild feature, not in the original.** The original has no quicksave key or quick slot: its in-game screen keys
(`hud_process_button_and_hotkey_input` 0x4204f0) are F5 (bind 0x202f56b) -> save screen (0x11) and F6 (0x202f56c)
-> load screen (0x10); the manual's "Panel Shortcuts" list the same. No quicksave string or code exists.

- **F6** saves to the quicksave slot without a prompt and posts "Quicksave" on the message line (`PlaySession.Post`,
  the original's red message line). **F9** loads it immediately; without one it posts "No quicksave" and changes nothing.
- Gate (`World.QuickSave.Allowed`): the same as the original's screen hotkeys: only in the game screen (no menu
  up, never while typing a save name) and not while a vignette runs (cutscene or scripted talk; the original skips
  all HUD hotkeys while 0x35767e4 / 0x357dbd0 are set, `gfx_refresh_player_effect` 0x420490). Blocked presses do nothing.
- The save / load screens are no longer on a key; they open from the Esc game menu (Load / Save) as before.
- Lists: the quicksave entry is labelled "Quicksave" (with its usual Level / time line) and is always the first row
  in both screens. Saving over it from the save screen is allowed; it stays the quicksave ("Quicksave: <name>").
