# HUD and menus

Part A is the original (from inspecting its program), part B the rebuild (`src/Soulbringer.Game/Ui`, platform
side `UiOverlay` / `UiRenderer`). Graphics, fonts and coordinates: docs/formats/ui.md.

## A. The original

- **HUD frame** (`hud_rebuild_base_gfx_cmds` 0x68a3a0): a right side panel (item selector with arrows, six list
  icons, a 16-slot action column: 5 action/spell entries of the hovered item, "COMBO", 10 sequence slots) and a
  bottom bar (hp and mana bars, target bar, round buttons). Draw commands are kept in `g_gfx_cmds`; hover is a
  reverse scan of flagged commands (`hud_update_hover_tooltip` 0x42ed50).
- **Clicks** (`hud_process_button_and_hotkey_input` 0x4204f0): cmd 7/8 previous/next item, 9..14 list mode 0..5,
  16..20 activate + select action slot 0..4, 21 opens the sequence screen, 22..31 cast + select sequence 0..9,
  then the four round buttons: inventory (screen 1), screen 2, options (screen 0xf), compass roll.
  Key bindings poll the same actions.
- **Bars** (`hud_update_bars` 0x4234b0, `ui_bar_ratio_approach_target` 0x4235f8): the shown ratio of mana, hp and
  the target's hp rises by 0.005 per 30 ms tick (about 6 s from empty to full) and snaps down at once; within
  0.001 it snaps; clamped to 0..1. The fill (`hud_draw_bar_fill` 0x423bc0) is `trunc(width * ratio)` wide with
  the texture's u range cut by the same ratio (the art is cropped, not squashed).
- **Selected slot** starts at 1; its label uses another font colour (`hud_set_slot_color_by_state` 0x424758).
- **Frontend** (`ui_frontend_menu_run` 0x424ca0, `ui_frontend_menu_handle_click` 0x425f10): New Game, Load Game,
  Options, Credits, Quit; Quit switches to a page with "Quit the game?" and Yes/No on the opaque `qu` panel (no dim; see ui.md); Yes plays `garble.wav`, fades
  out and exits. Mouse driven (hit test of the command list); there is no keyboard focus.
- **Options** (`ui_run_options_screen` 0x447020, `ui_options_poll_input_and_dispatch` 0x448260): five settings
  cycled by clicking (tool tips, blood, text delay, effects, always run), three 0..100 sliders (sound fx, speech,
  music; drag or arrow buttons, step 10, with a test sound), saved to `soul.opt`. **This is the game menu:** the
  HUD's options button and Esc (binding 0x202f52d = DIK 1) both run `ui_run_ingame_screen_loop(0xf)` (sound 0x1cb in
  and out). In game (0x6b8138 = 0) it adds Load / Save / Quit in a row and Resume bottom centre; from the title
  only Back (`pan167`) at the Resume spot. Rects (640x480, traced by running the lifted `ui_build_options_screen`
  0x64f040 with stubbed queue calls): Load 83.3..175 / Save 275..366.6 / Quit 465..556.6 x 384.3..420, Resume
  275..366.6 x 440.6..476.2; each is opt_d's middle button frame (preset 0x1e4cb74: optbmd UV 74,178 110x38)
  stretched over the rect, the label centred in the rect inset by (16.6, 9.4, 18.3, 9.4) over the frame's inner
  art (presets 0x1e4cbbc / 0x1e4cbe0). Results: Resume -> back to the game (cmd 0/1), Load -> 0x10, Save -> 0x11,
  Quit -> "Quit the game?" (`optqqt`) on the `qu` panel 213.3..426.6 x 120..300, Yes 213.3..319.1 / No
  320.8..426.6 x 232.5..300; Yes -> 0xe (the frontend menu, not the desktop), No plays 0x1ca. Buttons click 0x1cd.
  Space (0x202f565) resumes; Esc is only tested after a click that frame, so in practice it does nothing there.
  F5 / F6 (0x202f56b / 0x202f56c) open save / load directly from the game (the rebuild uses F6 / F9 for quicksave / quickload instead, NF-013, docs/formats/ui.md). Row order: Blood, Effects, Tool Tips,
  Text Delay, Always Run; sliders Music, Sound FX, Speech.
- **Save/load** (`save_menu_run` 0x4493d0): five slots with names (typed in), headers in `save.dat`.
- **Keys** (manual pp. 8-11; the key map is `byte[256]` at 0x202f52c indexed by DIK, identity unless remapped).
  Global, every game frame (`input_poll_global_hotkeys` 0x58d900): **F1** console / named message; **F2** darker,
  **F3** brighter: the percent 0x6b8574 (starts at 100, never saved) moves by 10 *each frame* the key is held, with
  no limit, and the display gamma ramp becomes the start-up desktop ramp times percent / 100 (D3d7Lib
  `d3d_gamma_ramp_apply_scaled_by_percent` 0x10007650: a factor below 0 is 0, entries clamp at 0xffff), i.e. a
  brightness scale, black at 0 % and washing out above 100 %. (Not F3/F4; F4 toggles the NF-030 retro look.) **.** runs a
  cutscene out and **,** is the dev skip ([scripting.md](scripting.md) "Skip"). Camera: numpad 2 / 8 / 4 / 6 and Z
  ([camera.md](camera.md) A4). HUD hotkeys (`hud_process_button_and_hotkey_input` 0x4204f0, not polled during a
  vignette or with the `keys` dev toggle): Q W E R T action slots 0-4, 1..0 combos, - / = previous / next item,
  Insert / Home / PageUp / Delete / End / PageDown list tabs, Enter uses the selected slot, I, C, M, J, F5, F6,
  Esc screens.

## B. The rebuild

- `UiFlow` owns the screen (Game, Title, Options, Save, Load, ...), `GameSettings`, the `Hud`, fonts and strings.
  The game is paused while any menu is up. The platform feeds `UiInput` (pointer in virtual coordinates, key
  edges) and draws the `UiDrawList` the flow builds.
- **Start:** interactive runs start at the title screen (`--menu game` skips it; `--script` runs start in game).
  New Game resumes the already loaded level (no new-game setup yet).
- **Input** (keyboard part NF-021): mouse as the original (hover focuses, click activates, drag sliders) plus the keyboard: Up/Down
  (or W/S) move the focus, Left/Right (A/D) change a value, Enter/Space activate, Esc goes back.
- **Keys:** F2 / F3 brightness as the original (`DisplayGamma`: 10 % steps every 30 ms held, no upper limit, factor
  0 below 0 %, not saved; the platform multiplies the finished frame, HUD and menus included, by the factor in
  `TerrainViewer.ApplyGamma`, since a window cannot own the display ramp). **.** runs a cutscene out, Esc while
  letterboxed skips it at once (NF-027), Space ends a line (NF-004 beyond that). Numpad 2 / 8 / 4 / 6 and Z: the
  original camera keys. The rest of the play keys: [movement.md](movement.md) B1.
- **Esc in game** and the HUD's options button open the options screen = the original's game menu (`OptionsMenu`:
  settings, Load / Save / Quit, Resume at the original's rects; from the title only Back). Quit asks first and Yes
  goes to the title screen. Esc in it resumes the game (the original's Space; its Esc test there is dead code in
  practice). Shots: `build/shots/gamemenu/game_menu.png`, `game_menu_quit_confirm.png`.
- **Options:** the original's eight settings plus HUD mode, fullscreen and Retro look (NF-030, [retro-look.md](retro-look.md)). Always Run -> `MoveParams.AlwaysRun`,
  Music / Sound FX -> `AudioSettings` (0..100 -> 0..10, also for the music that is playing), fullscreen toggles.
  Effects has no effect in the original either: 0x6b80f0 is only used by the options screen itself (searched in the
  program file, 2026-12-30).
- **Kept between starts:** every row, in `options.ini` (`GameSettingsStore`; `blood`, `effects`, `tool_tips`, `text_delay`,
  `always_run`, `music`, `sound_fx`, `speech`, `hud`, `fullscreen`, `retro_*`, `menu_music`), written at every change and by F11
  and F4. The original reads `soul.opt` when the title and the options screen open (0x631b80) and writes it when the options
  screen closes (0x637d40). Its text delay is read from the row's index 0x6b8118, which only the options screen sets from the
  file, so there a saved text delay counts again only once that screen was opened; the rebuild uses it from the start.
  `--hud`, `--always-run`, `SB_MUSIC` and `SB_EFFECTS` hold for one run and are not written.
  F11 works in the menus and in the game, Alt+Enter only in the game (Enter would pick the menu's row).
- **HUD:** the original frame and art at the original positions; the bars ease as the original. Hero hp/mana
  do not exist yet: `HudVitals` holds full placeholder values and the bars say "PLACEHOLDER". The action column
  shows "COMBO" and "-" (the original's empty labels). The item selector (selected item, list buttons, action
  entries, using them) is in hud-actions.md; the compass needles and disc click follow [compass.md](compass.md); the sequence slots are hit-tested.
- **Widescreen** (NF-025; `HudMode`, option "HUD", `--hud widescreen|classic`):
  - *Widescreen* (default): the 3D view fills the window (Hor+ FOV); the HUD keeps the original's size relative
    to the window height (640x480 space scaled by height / 480) and is anchored to the right edge, so the side
    panel sits at the right of the screen as in the original. On screens narrower than 4:3 (1280x1024, portrait
    windows) it scales by width instead and is anchored bottom-right, so the bar always sits on the screen's
    bottom edge. The 3D view shows through everywhere the frame isn't.
  - *Gap fillers* (`HudLayout.Fillers()`, `HudFill`; exported by `sbtool import ui` as `hud_fill` in
    assets/ui/layout.json; not in the original; NF-009): plain sections of the frame art tiled from the 640x480 frame
    out to the screen edge, the last tile cut (keeping the texels next to the frame), so no gap or seam:

    | name | art | where | tile |
    |---|---|---|---|
    | `rail_left` | tpage74 u 4..84 v 96..160 (middle strip's double rail) | left of the bar, y 420..480 | 80 texels = 66.67, leftwards from x 0 |
    | `cap_left` | tpage74 u 0..20 v 192..256 (left strip's end cap) | at the left screen edge | once |
    | `rail_top` | tpage73 u 0..124 v 174..185 (one rail of the left panel column's bottom band) | above the side panel, x 536..640 | 11 texels = 10.31, upwards from y 0 |

    Fillers are HUD for hit testing (`Hud.OnFrame`: x >= 536 or y >= 420, however far off the frame), so world
    clicks never go through them; the world viewport is the whole window.
  - *Classic*: the original 640x480 frame, pillarboxed (black sides; letterboxed below 4:3), no fillers, the 3D view only inside its 536x420 window.
    While the frame is hidden for a scene (`Widescreen TRUE`) the view is the whole 640x480 width between the bars, as in the
    original (0x4dc540, 0x4224e0). Until 2026-12-30 it kept the 536x420 window, with black to the right and below.
  - Menus are always the 640x480 space centred and pillarboxed (their art is a full 4:3 picture).
- **Fonts:** the original bitmap fonts at 1 texel = 1 virtual pixel (magc for menus, hbut for option labels,
  5pxy for HUD labels), point sampled; art is linearly filtered like the original's D3D stretch.
- **Shots:** `dotnet run --project src/Soulbringer.Host -- eriv --menu title --script "_:0.6" --shots DIR --size 1920x1080`
  (also `--menu options|save|game` (`pause` = options), `--hud classic`).

### Gaps

Credits screen, save/load (stubs), settings persistence, tool tips, target name/bar source, the round
buttons' screens, the slot-81 font page, the quit fade/sound, mouse picking in Classic mode (the world
viewport is smaller than the window).

Selected-item hover names now use the original hbut bitmap tooltip; the four bottom round buttons retain
plain hit rectangles without a hover fill. Source addresses and placement: [UI/world polish](../research/ui-world-polish.md#hud).
