# Retro look (NF-030)

An optional display mode that brings back the original's low-resolution, 16-bit "pixly jaggedness" in the 3D
view. **Off by default**; with it off nothing is drawn differently (the code path is skipped entirely).

## What the original did (D3d7Lib.dll / Soulbringer.exe)

| Aspect | Original | Where |
|---|---|---|
| Display mode | 640x480, **16 bpp**, set at startup | `sys_startup_init` 0x67c580: `crt_find_display_mode(640, 480, 16)`, width/height globals 0x2080864 / 0x2080868, bpp byte 0x6b813c = 0x10 |
| Other modes | dev console `mode1..mode5`: 320x200, 640x400, 640x480, 800x600, 1280x1024, same bpp | `console_exec_game_command` 0x496ea8 |
| Mode list | D3d7Lib keeps only 16/24/32-bit hardware modes; 640x480x16 is remembered as the default | `d3d_enum_devices_callback` 0x10001ee0 |
| Z buffer | 16-bit unless the mode is 32 bpp (then a 32-bit z format is chosen) | `d3d_initialize_display` 0x10001180 |
| Dithering | `D3DRENDERSTATE_DITHERENABLE` (0x1a) = TRUE by default (value table 0x10020514 = 1); per state block bit 7 of +0x24 | `d3d_device_reset_default_states` 0x1000be60, `d3d_apply_render_state_block` 0x1000c5a0 |
| Antialiasing | never: `D3DRENDERSTATE_ANTIALIAS` (2) and edge AA are not set anywhere; no supersampling | 0x1000be60 sets only states 4,7,8,9,0xe..0x1d,0x34..0x3b,0x89 |
| Texture filter | MIN/MAG = `D3DTFG_LINEAR` (2) by default (table 0x100204b0); state blocks may pick point / linear / anisotropic via table 0x100204a8 = {0, POINT, LINEAR, ANISOTROPIC} | 0x1000be60, `d3d_state_block_set_stage_state` 0x1000cea0 cases 10/11 |
| Mip filter | `D3DTFP_NONE` (1) by default (table 0x100204b8 = {NONE, POINT, LINEAR}) | 0x1000be60, 0x1000cea0 case 12 |
| Texture texels | 16-bit (`.b16`, RGB565 / 1555 / 4444), surfaces built square power-of-two; optional half / quarter size from descriptor bits | `d3d_create_system_texture` 0x1000e930, converters 0x10011440 / 0x10011af0 (2x2 average halving) |
| Gamma / brightness | display gamma ramp scaled by percent | 0x10007650 |

So the original looked like: a 640x480 frame, bilinear but un-mipmapped textures (shimmer and aliasing on
distant ground), hard polygon edges, and a 16-bit back buffer whose gradients (fog, lighting, sky) show RGB565
steps broken up by the hardware's ordered dither.

## What the rebuild does differently (without the retro look)

- Native window resolution (1920x1080 default, desktop resolution in fullscreen; NF-025), 32-bit colour.
- No MSAA (`PreferMultiSampling` is never set), no anisotropic filtering, no mipmaps (all `Texture2D`s are created
  without mip chains), so filters already match the original: terrain / water / spells `LinearClamp`, characters
  and particles `PointClamp`. The "flat, too clean" impression comes from resolution and colour
  depth, not from filtering.

## The mode

- The 3D view (terrain, objects, characters, water, effects) is drawn into a render target `RetroHeight` lines high
  (480 by default; 600 / 1024 = the original's mode4 / mode5) with the window's aspect (Hor+: 853x480 at 16:9,
  640x480 at 4:3), then copied over the view rectangle with **point sampling** (`RetroLookPass`). A view already
  at or below the height is drawn as is.
- **16-bit** (default with the mode): before the copy the frame goes through an RGB565 render target; a 4x4 Bayer
  ordered dither of +/- half a 5/6-bit step is blended in first (scene + offset, minus half a step, in 8 bits;
  the 565 write rounds to nearest). No shaders, only SpriteBatch blend states. A one-time probe checks that the
  driver really stores the `Bgr565` target at 16 bits; if not the dither/quantise part is skipped (logged).
- The HUD, menus, floating numbers, console, cursor and dialogue stay at full resolution: they are 2D art scaled
  from the original's 640x480 virtual space, and the widescreen HUD (NF-025) has no 640x480 counterpart, so
  low-res text would only blur them; in the original they were drawn at 640x480 but from pixel-exact art.
- Not emulated: half-size texture uploads, 16-bit z-buffer precision, 16-bit texture formats (the rebuild's
  textures are decoded from the same 16-bit `.b16` data, so their texel colours already match).

## Controls

- Options screen row **Retro look**: Off / Pixels (low resolution only) / 16-bit (low resolution + RGB565 dither).
- **F4** in game toggles it (was F10 until 2026-10-28).
- Console: `retro [on|off|pixels|16bit|<height>]`, e.g. `retro 600`.
- Saved in `options.ini` (`retro_look`, `retro_height`, `retro_16bit`; `SB_OPTIONS_FILE`, default
  `<LocalApplicationData>/ReSoulBringer/options.ini`, beside the save folder). Scripted runs (`--script`)
  ignore the default file so screenshots never depend on it; `--console "retro 16bit"` turns it on for one run.

Code: `src/Soulbringer.Game/Render/RetroLook.cs` (sizes, dither maths), `src/Soulbringer.Platform.MonoGame/RetroLookPass.cs`
(the pass), `TerrainViewer.DrawScene3D`, `GameSettings` / `GameSettingsStore` / `OptionsMenu`, `GameCommands.Retro`.
Tests: `tests/Soulbringer.Tests/RetroLookTests.cs`.
