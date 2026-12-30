# Texture pages, palette, alpha tables, HUD/menu graphics

Everything here is 256x256 pages of 8-bit palette indices (`.bin`) or 16-bit texels (`.b16`), plus a few
other fixed-size raw bitmaps. No headers, no compression. Readers: `Soulbringer.Formats.Gfx`
(`Palette`, `PixelDecoder`, `PagePack`, `TextureCatalog`, `ScreenSet`, `AlphaTables`); importer:
`sbtool import textures` (PNG, alpha baked in); check: `sbtool validate textures`.

## `data/RPG.PAL`  // was: gfx_load_rpg_palette_and_build_tables (0x511c60)

768 bytes: 256 RGB triplets of 6-bit VGA levels (0..63). Colour = level * 4, clamped at 256 (the original's
float scale + clamp; a 63 -> 252, a value above 63 would give 256 which the byte store wraps to 0; the shipped
file has no such value). Index 0 is the transparent key in 8-bit pages (the 16-bit palette copy sets entry 0
to 0 = alpha bit clear). The original also nudges pure black entries to blue = 1 and builds RGB565 / shade /
nearest-colour tables (`gfx_palette_find_key_color_indices` 0x511fb0): runtime-only, not imported.
All 8-bit graphics in the game use this one palette (HUD screens and portraits included).

## 8-bit page: `.bin`, 65536 bytes  // was: gfx_tex_load_bin (0x4929b8)

256x256, row-major, one palette index per texel, top row first. Index 0 = transparent. Loaded straight into
the texture slot (`OverWriteTexture`) in D3D mode; the D3D path converts to 16 bit through
`g_gfx_palette_16bpp` (`gfx_tex_convert_8bpp_to_16bpp` 0x4c48f8: texel = 0x8000 | RGB555 of palette[i], index 0
= 0x0000).

## 16-bit page: `.b16`, 131072 bytes  // was: gfx_tex_load_b16 (0x492868)

256x256 little-endian `ushort`, A1R5G5B5: bit 15 alpha (1 = opaque), bits 14-10 R, 9-5 G, 4-0 B. These are
the hand-authored true colour versions of the slot; the loader reads `<name>.b16` for slots whose
`g_tex_bpp_table[id]` is 16 and falls back to converting `<name>.bin` through the palette when no `.b16`
exists. Every one of the 515 `.b16` files in the install has an 8-bit `.bin` twin (a palette-reduced copy,
used by the software renderer). The importer converts the `.b16` and ignores the twin.
RGB expansion: `(v << 3) | (v >> 2)` (the D3D layer's `d3d_convert_argb1555_to_4byte_scaled` 0x100102b0). The
D3D layer maps alpha bit -> 128 in some modes (see unknowns); we bake 255 / 0.
Note: some 16-bit pages (e.g. `tpage65`..`77`, glow/particle sprites) have the alpha bit set on every texel
including black; they are meant for additive blending, where black is invisible, so alpha stays 255 there.
`g_tex_bpp_table` (0x347ce7c, 120 bytes, filled at runtime) is not in the file image; rule used here:
"has a `.b16` => 16-bit slot".

## Where the pages are (counts for the shipped install)

| location | what | `.bin` only | `.b16` + `.bin` |
|---|---|---|---|
| `data/*.bin|b16` | `tpageN` terrain/character/effect pages (ids 0..127, with `PCStage*` copies), UI sets, loading screens, logos, books, adventure panels | 445 total incl. UI.BIN ... | 135 |
| `data/raw/` | 2D item icons `<name>.bin|b16`, loaded by `gfx_tex_load_raw_with_fallback` (0x62ffb8) | 0 | 224 |
| `data/ports/` | character portraits (framed), `npc_get_archetype_tpage_file` 0x544b34; fallback `tpage78.bin` | 0 | 131 |
| `data/PCStage1..5`, `PCStage3B` | per-stage `tpage55..59` replacements, `model_reload_stage_model_and_tpages` | 0 | 25 |
| level dir `levels/<dir>/bins.bin` | level page pack, see below | | |

Importer output: `assets/textures/<path below data/, lower case>.png` (960 files: 580 in the root, 224 raw,
131 ports, 25 PCStage). The extension (and so the depth) is not kept; `.b16` wins over `.bin`.

## Other raw bitmaps (8-bit, same palette)

| file | size | meaning |
|---|---|---|
| `UI.BIN`, `UI2.BIN` | 256000 | 640x400 in-game HUD layout: side panel (portrait oval, "action roster", "Quick Draw" lists, scrollbars) and the bottom bar (hit/mana point bars, compass, virtue/hex compass discs). The play area is index 0. UI2 is the second layout. |
| `BACK*.BIN` (10) | 4096 | 64x64 tiles (button/background fills); size is the only evidence |
| `MOUSE.BIN` | 256 | 16x16 mouse cursor (not verified visually) |
| `FONT.BIN`, `*.fnt`, `FONT.TAB/.WID` | 4096 ... | fonts: docs/formats/ui.md (`sbtool import ui`) |
| `create.bin` | 68708 | NOT an image: text-ish character-creation data (starts `01 74 31 30 30...`). Skipped. |

## Six-page screens

Full-screen menu/HUD graphics are six pages `<prefix><t|b><l|m|r><u|d>`: top row `tl tm tr`, bottom row
`bl bm br`; `u` = idle, `d` = pressed/hover (buttons). `fetlu..febru` frontend, `exa*` / `sb1*` / `ea*`,
`inv*` inventory, `ls*` load/save, `mac*`, `map*`, `opt*`, `qst*` quest log, `trd*` trade, `char*`, `nci*`/`ncof/ncon`
etc. They are 768x512 when tiled and visibly seamless (checked on `fe_u`). Loaded by e.g.
`gfx_tex_load_frontend_set` (0x631a00), `gfx_tex_load_exa_set` (0x62f7f0), `gfx_tex_load_sb1_set` (0x6351b0),
`gfx_load_inventory_ui_textures` (0x633030), `gfx_tex_load_loading_screen` (0x629540: `load1..6`).
The importer also writes the composites as `assets/screens/<prefix>[_u|_d].png` (36 sets).
Pages with a different naming (`NLOGOn`, `LOGO1/2`, `BOOK1-4`, `TIP1-3`, `ADVENT1-6`, `PAGEn`, `sec0-5`,
`CHARICO`, `DIVIDE`, `SHTT*`, `fepan`, `T1/T2`, `G1/G2`) are single 256x256 pieces of other screens; their
layout is in the game code, not the files.

## Level page pack: `bins.bin` / `b16s.b16`  // was: gfx_tex_load_level_page_pack (0x4c40d4)

In `levels/<dir>/` and in story-state subdirectories (`eriv/ER1`, `ER2`, ...) which replace pages 0x1c and up,
picked from game state by a string map (`gfx_tex_load_current_level_pages` 0x615db0).

| off | size | meaning |
|---|---|---|
| 0 | byte | unknown (0 in every pack seen) |
| 1 | 128 x sbyte | slot of page `p` (texture id `p`), -1 = absent |
| 0x81 | n x slot | page data: 256x256 bytes (bins) or 256x256 ushort (b16s), slot = 0x10000 / 0x20000 bytes |

Up to 0x60 pages are loaded. `b16s.b16` is used only when every page is 16-bit (never, in practice); where both
exist (all 65 story subdirectories) the b16s is the 16-bit version of the same pages. Terrain cells and feature
faces index the page id directly (`MapCell +0x20`). Root directories (58) ship only `bins.bin`; the 65 story
subdirectories ship both. Slot count = (size - 0x81) / slot size (eriv: 35; eriv/ER1: 17, page ids 34...).
Rendering note: tiles are packed 64x64 into pages; bilinear filtering bleeds a texel of the neighbour tile
(faint seams); nearest filtering or a half-texel inset avoid it.

Importer output: root packs by `sbtool import terrain`: `assets/levels/<dir>/pages/page_NN.png`. Story subdirs
by `sbtool import textures`: `assets/levels/<dir>/<sub>/pages/page_NN.png` (from `bins.bin`) and
`.../pages16/page_NN.png` (from `b16s.b16`); 130 packs, 1936 pages.

## Alpha / lookup tables (8-bit software renderer only)  // was: file_load_alpha_tables (0x593cb0)

Loaded as raw bytes; the D3D renderer blends in hardware, so the game never needs them. Reader `AlphaTables`; not
converted to PNG.

| file | size | layout |
|---|---|---|
| `alpha.tab` | 655360 | 10 levels x `[a][b]` (256x256) -> palette index. Level 0 returns `b` (no blend); higher levels move towards `a` (nearest palette colour to a weighted mix; checked against `RPG.PAL`) |
| `alphad.tab` | 4096 | 16 x 256: palette index darkened by level (level 0 = identity, 15 ~ one third brightness) |
| `alphas.tab` | 65536 | 256x256, meaning unknown (row 0 = identity) |
| `t0.tab` | 65536 | loaded at start (`gfx_tex_alloc_buffers_load_t0_tab` 0x687e40) into the colour lookup used by `gfx_palette_lut_store_nearest`; layout unknown |
| `t1..t5.tab`, `alphab.tab`, `alphabd.tab`, `alphab16.tab`, `alphad16.tab` | 65536 / 4096 / 3072 | not referenced by the exe; unused leftovers (the exe strings contain only `alpha.tab`, `alphad.tab`, `alphas.tab`, `t0.tab`) |

## Not images but found next to them

`logo.bmp` (a standard BMP shown by GDI in windowed start) and the `StIISft8Dump*.tga` files (1228888-byte
dev screenshot dumps; we use them only for by-eye comparison) are not converted.

## Unknowns

- Whether the D3D layer's 128 alpha for a set 1555 alpha bit is real blending (50 %) or only the colour-key path;
  we bake 255.
- Pack header byte 0, `alphas.tab`, `t0..t5.tab` layouts, `g_tex_bpp_table` contents (derived by the
  "has `.b16`" rule), `BACK*.BIN` / `MOUSE.BIN` dimensions (from size only).
- The story-subdirectory choice (string map at 0x35376fc + level*0x100) is game-state logic, not here.
