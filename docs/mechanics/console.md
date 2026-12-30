# Developer console

Part A is the original's hidden dev console, from its program (
strings read from `orig/SoulbringeVC.exe`). Part B is the rebuild's console (`src/Soulbringer.Game/DevTools`).

## A. The original

- **Enabling:** `misc_load_devopt_and_cv` (0x493a00) reads `cv.txt`; when its word equals `Steven.James.Lovesey`
  it sets 0x34fa154. Only then does `input_poll_global_hotkeys` (0x58d900) let the console key (a rebindable
  DirectInput code in the key table, byte 0x202f567) call `console_toggle_input` (0x49e590).
- **Input/parse:** `console_poll_split_input` (0x496e50) / `console_split_input_words` (0x5dafd4) and
  `console_tokenize_and_run_command` (0x49e3f4) split the line on spaces into argc/argv;
  `console_dispatch_command` (0x49e250) runs them once per frame. Output: `console_print_line` (0x4d8864).
- **Dispatch:** a long chain of `crt_stricmp(argv[0], "...")` tests (case-insensitive), no table:
  `console_exec_game_command` (0x496ea8) -> `console_cmd_fx_test` (0x4c6018), `console_cmd_camera` (0x44e938),
  `console_cmd_water` (0x4c5a28), then `console_exec_game_command_ext` (0x4c8ab0, ~180 keywords). AI commands go
  to ai.dll.
- **help** (0x4c8ab0) prints a fixed 21-line list, mostly story/script tools: `mcap <character> <capture>`,
  `interact <flag>`, `say <textid>`, `vo <textid>`, `face <char1> <char2>`, `nextstage`, `whatstage`,
  `skip <flag>`, `jump <flag>`, `demo <flag>`, `inn`, `raal`, `andrus`, `initmap`, `colour <index>`,
  `fc <on/off>`, `allis`, `exit`, `debugnames|dbn <on/off>`, `qlog`.

### Testing-relevant originals

| command | effect | ref |
|---|---|---|
| `cheat` | prints "OK."/"Done.", toggles 0x355632c; when set, damage that would kill the player refills hp instead | 0x496ea8; `combat_apply_hp_delta_to_obj` 0x45e1ac |
| `bigcheat` | cheat flag on, stats/skills 0xff/1000, **gold = 100000** | 0x496ea8 |
| `mana` | mana = mana_max, "Remember kids, cheats dont prosper." | 0x496ea8 |
| `spells` | adds the f_ATTUNED_* flags (all spells) | 0x496ea8 |
| `knowall`, `fight` | toggles 0x1e4adf8 / 0x35590f4 | 0x496ea8 |
| `tel <dest>` | "tel <destination> or ?"; unknown -> "unknown teleport", else "off we go..." and queues script `t_<dest>` | 0x4c8ab0 `cmd_tel` |
| `gotomap <level>` | teleport to another level's entry teleport | 0x4c8ab0 |
| `gotoxy x y` / `gotosq cx cy` | camera/cursor to world units / map cell (world = cell << 8) | 0x496ea8 |
| `whereami`, `where` | position; `console_print_current_coords` 0x493c00 prints world X Y | 0x4c8ab0 |
| `freecam` / `normalcam` | "The camera is now in FREE/NORMAL mode" | 0x4c8ab0 |
| `fps` | toggles counter 0x34fa0fc, prints "fps N W H" | 0x496ea8 `cmd_fps` |
| `snow` / `rain` / `hail` | weather on/off ("It starts to snow." / "The snow is stopping.") | 0x496ea8 |
| `music <file>`, `musicloop`, `stopmusic` | music stream | 0x496ea8 |
| `wtstart [file]`, `wtnext`, `wtprev`, `wtrepeat`, `wtset n`, `wtsetid id`, `wtend` | speech test: walks `<l>_wavs_stage1.uni` showing each line and playing its clip | 0x4c8ab0, `speech_test_*` 0x613120.. |
| `cmtstart` / `cmtnext` | conversation test: up to 8 `tx..` texts as a choice menu | 0x4c8ab0 `cmd_cmt` |
| `togglecollision` | collision bit of the selected object | 0x496ea8 |
| `quit`, `quitgame` | `misc_error_exit` | 0x496ea8 |
| `cls`, `exit` | clear / close console | 0x496ea8, 0x4c8ab0 |
| `listtele`, `checktele`, `listlevels`, `whatlevel`, `whatmap`, `loadmap`, `kill`, `listpeople`, `sfxinfo`, `flags`, `addflag`/`removeflag`/`checkflag`, `save`/`load` | listings and editor tools | 0x4c8ab0 / 0x496ea8 |

Also: camera tools (`camsave camadd camon* camoff* camlist camvel camper cammode safecam`), water
(`waterclear setwater watertest dbwater`), door/area editors, sfx editor (`sfx*`), text tests (`wt* nt*`),
object placement (`po pic obj*`), `mcap`, `scale*`, `bound*`.

## B. The rebuild (developer tool, see new-features.md "Developer tools")

- **Key:** the key left of 1 (`§` on Swedish/Nordic, `` ` `` on US), layout-independent: the typed character
  from `Window.TextInput` (`§`, `½`, `` ` ``), plus the physical key `Keys.OemTilde` (SDL backquote scancode;
  `Oem8`/`OemPipe` too) as fallback. Those characters are never typed into the line. Esc or the key closes.
- **Pause:** while open, `PlaySession.Paused` stops the fixed tick (mover, animation, camera, NPC), water
  stops; audio keeps playing (music/ambience) but footsteps cannot fire.
- **UI:** translucent panel over the top half of the 640x480 virtual HUD space, scaled uniformly; 5x7 font,
  scrollback (PgUp/PgDn), input line with cursor (Left/Right/Home/End/Backspace/Delete), history (Up/Down),
  Tab completes command names and arguments (point names, on/off; several matches are listed).
- **Syntax:** `--name args` or `name args`, case-insensitive; `"..."` keeps spaces.
- **Host:** `--console "cmd;cmd"` runs commands at start and leaves the console open (used for shots).

| command | does | original |
|---|---|---|
| `help [cmd]` | list / usage | help |
| `invulnerable [on\|off]` (alias `cheat`) | flag `PlaySession.Invulnerable` (no damage system yet) | cheat |
| `iamrich [n]` | gold += n (100000); placeholder `PlaySession.Gold` until the inventory exists | bigcheat |
| `teleport <point \| x y>` (alias `tel`) | point from tele/spos/hexstone.dat (another level's `XX_` point loads that level), or world units | tel, gotoxy |
| `gotomap <dir \| code>` | load a level at its start point | gotomap |
| `points` | list the level's point names | listtele |
| `gotosq cx cy` | to cell centre | gotosq |
| `pos` (alias `whereami`) | position, heading, cell, region | whereami |
| `speed [x]`, `alwaysrun`, `noclip` | MoveParams | – / togglecollision |
| `cartpush [on\|off]` | debug: let the hero push mine carts along their unlocked axis; default off, no argument toggles; not saved | – |
| `freecam`, `normalcam` | F1 debug camera | freecam / normalcam |
| `timescale [x]` | simulation speed | – |
| `fps [on\|off]` | fps overlay | fps |
| `togglefog`, `togglesnow` | `DevOptions.FogEnabled/SnowEnabled` (atmosphere renderer binds) | snow |
| `lightning` | the thunderstorm's strike (flash, bolt, thunder) near the camera at the next weather update, where the region has weather; weather levels themselves come from `script CueRain 5 0` etc. (atmosphere.md 2) | – |
| `togglelights`, `lights`, `addbigfire x y`, `fxtorch x y z` | point lights on/off, list, add (`DevOptions.LightsEnabled`; mechanics/lighting.md) | `AddBigFire` / `FX_Torch` (script) |
| `togglegod [on\|off]` | alias of `invulnerable` (`PlaySession.Invulnerable`) | cheat |
| `togglefps [on\|off]` | alias of `fps`: frame rate overlay | fps |
| `togglehud [on\|off]` | `DevOptions.HudEnabled`: hides the in-game HUD frame (no HUD clicks; Classic mode's 3D view and picking use the whole window); cursor, console and menus stay | |
| `use <template>` | a new item of that template used at once like a backpack click (ale, ptn_booze, mshrm_trippy, mshrm_sick...; potions.md) | – |
| `give <template> [n]`, `door <name> open\|closed\|locked`, `identify` | items into the backpack, door states (all levels), identify everything carried (hud-actions.md, identify.md) | –, IDoor*, identify |
| `kill <person>\|target`, `persons` | kill a placed person at once (hp to 0 through `CombatSystem.Damage`: falls, drops its loot, `ISDEAD-` true); list the level's placed persons (archetype, hp, AI, position, heading; script task with its target, controller, `(done)`, `busy`: what a `UUComplete` waits on) — quest tests (scripting-coverage.md D) | kill, listpeople |
| `level` | level info | whatlevel |
| `sound [0-10]`, `music [0-10 \| file]`, `stopmusic` | volumes / music | music, stopmusic |
| `say <lineId> [speaker]`, `vo <file>`, `choice <person> tag:textId ...`, `epitext <id>` | dialogue tests (docs/mechanics/dialogue.md) | Say, wtstart, cmtstart, EpiText |
| `clear` (alias `cls`), `exit`, `quit` | | cls, exit, quit |
