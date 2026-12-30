# Map: the hex-stone travel map and the world map

Part A is the original (from inspecting its program). Part B is what the rebuild keeps, adds and changes.

## A. The original

### A1. There is no player map

The original has **no map key and no map of the hero's surroundings**. Its only map screen is screen 6, the hex-stone
travel map (`ui_run_map_screen` 0x43bbc0). It opens only through the script command `DoHexStone <stone>`
(`script_handler_character_dialog_door_commands` 0x5eb490 -> `ui_run_ingame_screen_loop(6)`), which the hex-stone
vignettes run when the hero touches a stone (`hexstns.s`: `VIG ClickFaithHex MSG-iFAITH_HEXSTONE` ...). The
HUD's hot keys (`hud_process_button_and_hotkey_input` 0x4204f0) have no map entry.

The map item `mad_map` (Allis Ham's map, "the way to Andrus' home", manual p. 2) is in the hero's start kit
(`cinfo.dat` `START P ... mad_map 1`). Nothing reads it: it has no action, no screen and no script use (the
`DeleteObjectsInBackpackWithID P mad_map` / `AwardOb P mad_map "map-again"` lines in `eriv.s` are commented out).
The travel map does not need it.

### A2. Hex stones (data, script, save)

- `script/hexstns.s` `VIG InitHexStones` (run by `setup.s`): `AddHexStone name earth|elemental x y text point`, 15 stones:
  earth FAITH 278 404, RAVENSCAR 159 377, OBELISK 203 390, RAINBOW 424 373, SHADOW 380 361, TALENDRAH 553 591,
  FENS 395 448, JAARD 657 434, DHEX 525 113, MIRES2 525 136; elemental HEX 512 120, WELL 364 574, RIM 660 574,
  MINE 750 294, CHAOS 274 294.
- Record (0x20 bytes, `misc_hex_stone_record_list_add` 0x5f3260): +0 name, +4 level directory (maps.dat code = the
  point's first two letters), +8 kind (0 earth, 1 elemental), +0xc/+0xe x/y (the marker's top-left on the map art),
  +0x10 text key (`hs000N`, unused), +0x14 active, +0x18 arrival point (`FS_HEXSTONE`). New records go to the list
  head, so the list is in reverse script order. Duplicate names and other kinds are errors.
- `ActivateHexStone name` sets +0x14; the condition `HSACTIVE-<name>` tests it.
- Save: `s_script.sav` after `QUESTLOG_END`: `HEX_STONE_START\0`, u32 n, n x (lp name, lp level, u32 kind, u16 x,
  u16 y, lp text, u32 active, lp point), `HEX_STONE_END\0` (`misc_load_hex_stone_record_list` 0x5fdb20; lp = u16
  strlen+1, bytes, NUL). The loader pushes each record at the head, so every load/save cycle reverses the order
  (visible in the sample saves). This is the map's only saved state: there is no fog of war, no visited areas, no
  notes.

### A3. The screen

- Art (`gfx_load_map_frame_and_ui_textures` 0x6361f0): `ea1..ea12` (earth, flag 0x6b8900 = 1, the default at every
  open) or `el1..el12` (elemental) into texture slots 0..11, 256x256 8-bit each, laid out 4 x 3 (`ea1` top left): a
  1024x768 map. The frame is the six-page set `maptlu/maptmu/maptru/mapblu/mapbmu/mapbru` (`screens/map_u`); the
  top-middle page is `maphrt` (a gem) instead of `maptmu` (a pentagram) when `mj_DEFEAT_GARGOS_2` is set
  (0x1e485bc). `uihex` (slot 12) holds the stone marker, UV (184, 0, 30, 30).
- Layout (`ui_hex_map_draw_panel_and_stone_buttons` 0x43e2e0): page q at x = ofsX + (q % 4) W/3, y = ofsY + (q / 4)
  H/2, i.e. one map texel = one 768x512 art pixel, the map 4/3 W x 3/2 H. ofsX is clamped to [-W/3, 0], ofsY to
  [-H/2, 0]; they are globals that keep their value between openings (0 at start).
- Stones: on the earth art every active kind-0 stone is a button and gets the uihex marker at (x, y)..(x+30, y+30)
  art px; on the elemental art every active kind-1 stone is a button (not drawn: the art has the five stones).
- Stone hit test (`ui_button_find_under_mouse` 0x636970): an earth stone is hit inside (x, y)..(x+35, y+35) art px
  (0x23; the marker is drawn 30). On the elemental art the stones' (x, y) are not used: HEX, CHAOS, WELL, MINE and
  RIM each have a fixed rectangle over the whole painted orb (doubles 0x36a09b8..0x36a0a50: top/bottom x H, left/right
  x W, plus the pan offset), in art px about HEX 424,30-598,204, CHAOS 187,207-381,361, WELL 280,486-450,657, MINE
  663,206-837,380, RIM 576,488-740,655. HEX is not hit while the top-disc latch 0x1e4853c is set. The rebuild had
  used the 30-px marker box on both arts, so the orbs were hard to hit (playtest 2026-11-04); `MapScreen.StoneHitRect`.
- Pan: a left press held more than 250 ms drags the map: ofsX += dx/3, ofsY += 0.9 dy (screen px). The cursor is
  hidden while dragging and re-centred when it ends.
- Buttons (`handle_buttons`): bottom left round button -> inventory (screen 1), middle -> back to the game (10 in a
  shop), portrait -> character screen (2); the top disc: before `mj_DEFEAT_GARGOS_2` "Go to Hex" (queues the travel
  to the HEX stone unless standing at it, closes), after it toggles earth / elemental (sound 0x1cc). Esc
  (0x202f52d) and Space (0x202f565) close with sound 0x1cd; opening plays 0x1cb.
- A stone click: the stone the hero stands at closes the map; another queues `m_<point>` (same level) or `t_<point>`
  (other level) into the message table (`misc_hex_stone_record_list_queue_teleport` 0x61efc4) and closes; the game
  then teleports as for a tele.dat trigger.
- Tooltips (`hud_update_hover_tooltip_d` 0x43dea0): the top disc `tip016` "Go to Hex" / `tip014` "Otherworlds"
  (earth) / `tip015` "Rathenna" (elemental), at once; a stone after 200 ms: the location name of its arrival point
  (`tnames.dat` -> `e_tnames.uni`, e.g. FS_HEXSTONE -> tl0073 "Madrigal Town Square"), at the pointer + (8, 36) art
  px on a dark pad W/200 x H/154. The HUD bars and compasses are drawn on the frame; the music and 3D sounds keep
  running.

## B. The rebuild

### B1. What we keep

`Soulbringer.Ui.MapScreen` (`UiScreen.Map`), `World.HexStoneList` (`WorldState.HexStones`), the script commands
`AddHexStone`, `ActivateHexStone`, `DoHexStone` (blocks until the map closes, `HexMapWait`) and `HSACTIVE-`;
the save section (`SaveScriptFile.HexStones`, written back by `OriginalSave.Apply`; kept in file order so files round
trip, the original's per-cycle reversal is not reproduced). Art imported by `sbtool import ui` to
`assets/ui/map/{earth,elemental,uihex,maphrt,tpage89}.png`. Everything in A3 is reproduced except the HUD bars
on the frame and the hidden cursor while dragging. The compass needles follow [compass.md](compass.md).
Travel uses `PlaySession.UseTeleMessage` (the tele.dat
path). Pan offsets are in art pixels (the original's screen pixels at 768x512).

### B2. What we add: the world map (M) (NF-019)

- **M** opens and closes the map at any time in the game (the original's hot keys have no M). It needs no item (the
  original's map item does nothing, and many sample saves no longer carry it). Opened this way it is a view: stones
  are shown and named but not travelled to, and the top disc only toggles the art after `mj_DEFEAT_GARGOS_2`.
- **Hero marker**: the compass ring of `tpage89` (UV 12, 12, 40, 40; the HUD compass art), 24 art px, rotated to the
  hero's heading (level +x = map east, +y = map south; unverified, the levels share no common frame), with the place
  name under the map. The original has no level-to-map transform, so the marker is placed by the hex stones
  (`WorldMapPlacement`): on a level with a stone, the stone's centre plus the hero's offset from its arrival point at
  1/512 texel per world unit (clamped to 48 texels); on any other level, fixed at the stone of the nearest stone level
  in the tele.dat exit/door graph (fewest hops), labelled "Near <place>". The map opens centred on the marker and
  on the hero's art (earth / elemental).
- Developer console: `hexstone <stone> [activate]` opens the travel map as DoHexStone does.
- Script runs: step `N` opens the map.

Shots (1920x1080): `build/shots/map/ferry/play_222.png` (new game after the ferry, eriv: near Madrigal Town Square),
`build/shots/map/{newshad,ravcar,shdock}/play_009.png` (`--load`, savelib church 4 / madrigal-cave 3 / church 0),
`build/shots/map/travel/play_002.png` (`hexstone SHADOW`, hovering FAITH; the click travels to faith).

### B3. Using a stone in play

**Original** (hexstns.s, faith.s, rtr.dat, vigmcap.dat). The stone is a placed object whose rtr.dat message is
`c_i_<NAME>_HEXSTONE` (faith: the `stone` obelisk at 13572,24581, `c_i_FAITH_HEXSTONE`; newhex `c_i_HEX_HEXSTONE`; one
per stone level). A click (use cursor, walk-to) runs `i_FAITH_HEXSTONE`, which queues `FAITH_HEXSTONE` for the
condition `MSG-iFAITH_HEXSTONE` of **ClickFaithHex**: `MoveCDir P pP_FAITH_HEX`, `AddControl P SetScriptFlagControl
gd_GOT_TO_FAITH_HEX` (the flag is set when the walk ends). **ReachedFaithHex** then branches on `mj_BEEN_TO_HEX`:

- **not set** (before the Festival of Lights): `Capture P cM_POINT` (RS1mn1: the hero points at the stone),
  `AddControl P DelayControl 0 1`, `AddControl P Capture cM_SHRUG1` (MS2De1: a shrug), `AddFilter P FilterToStart`.
  That is the whole "no idea what this does" response: **no text and no sound** (no generic "can't use" message exists
  in the click path or the .uni texts; the scripts' only sound line, `PlaySFXPerson M-H1.WAV`, is commented out).
- **set** (faith.s FestivalOfLights ends with `Add mj_BEEN_TO_HEX`, `Add gg_JUST_AFTER_FEST` and `PostMsg
  i_FAITH_HEXSTONE`, so the ceremony itself "clicks" the stone): point, `FX_Invisible P`, `Add gg_PLAYER_INVIS`; the
  first time (`!HSACTIVE-FAITH`) `ActivateHexStone FAITH`, `AwardEP xp_HEXSTONE_FAITH`, `PlaySFX
  hex-stone-activation.wav`, `GainMP P 1000`, `Wait 2000`, `UUComplete P`, **`PostMsg t_NX_HEXSTONE`**: the hex room
  (newhex, maps.dat code NX) at its `NX_HEXSTONE` record, where MeetHexKeeper starts. Later clicks: `DoHexStone FAITH`
  (the travel map). `f_DISABLE_HEXSTONE_FAITH` (set and removed by later faith.s vignettes) sends it to the shrug branch.
  The other stones follow the same pattern without the first-time teleport (activate, then DoHexStone).
- The stone's walk-on tele record (faith `FS_HEXSTONE` -> `t_NX_HEXSTONE`) is switched off by the level's TempSetup
  `DisableTeleport FS_HEXSTONE`, which turns its tag `t_` into `tx` (`EnableTeleport` turns it back).
  was: misc_rect_record_restore_tx_by_name (0x546394), misc_rect_record_mark_tx_by_name (0x546304)
- `PostMsg <x>_<arg>` goes into the same 16-slot message table and is run as a command by
  misc_strtab_process_pending_commands (0x5468d0): `t_` level change (hero alive), `m_` local teleport, `i_` re-queue
  `<arg>` for the `MSG-i` conditions, `p_`/`u_` doors, `f_`/`r_`/`x_` as an object click, `b_`.

**Rebuild.** The Interactor already sent `i_` (it queues `FAITH_HEXSTONE`); what was missing were the commands of the
two branches. Now: `AddControl` queues `SetScriptFlagControl`, `DelayControl` and `Capture` on the character
(`ScriptActor.Controls`, `ScriptControl`), started one by one as the current task ends (before, the flag was set at
once and the point clip cut the walk short); `AddFilter` is accepted without effect; `FX_Invisible` / `FX_Visible`
(the hero and held item darken for 1.26 s, then hide; arrival restores them), `PlaySFX`, `GainMP`, `DisableTeleport` / `EnableTeleport`; posted `t_`/`m_`/`i_`/`f_`/`r_`/`x_`
messages run as commands each tick (`ScriptWorld.RunPendingCommands`; other messages stay for `MSG-`). The click's
walk-to now plans a route (`PathPlanner`, as scripted walks do), since the ring of standing stones blocks the straight
line. Test: `HexStoneClickTests` (usable stone and disabled tele record; point then shrug, no travel; after the flag:
FAITH active, hero hidden, `newhex` / `NX_HEXSTONE` pending).

Shots (faith, 1280x720; `script LoadScript hexstns.s;script RunS InitHexStones` because the run starts in faith, not
via eriv's setup; click on the obelisk):
`build/shots/hexclick/before/play_009.png` (pointing), `play_013.png` (shrug), and with `script Add mj_BEEN_TO_HEX`
`build/shots/hexclick/after/play_008.png` (hero vanished at the stone), `play_014.png` (arrived in the hex room,
MeetHexKeeper's letterbox).

### B4. Open

- The HUD bars on the map frame; the cursor hidden during a drag.
- The hero's position on levels without a stone is only "near" a stone; a hand-placed table of level rectangles on
  the art would place it properly. The axis orientation is a guess.
- The other stones' flows run through the same commands but only the Madrigal one is verified in play (shots
  below); Rainbow / Shadow / later stones depend on their levels' scripts.
- `DelayControl a b` is read as min..max seconds and waited as their mean (ai.dll's controller not decoded).
- The hero's vanish is a plain hide (`FX_Invisible`), not the original's effect; MakeVis (`FIVESEC`) fires soon after
  arrival in the hex room. A letterboxed scene that starts first shows the hero itself (OB-030).

Hex fade timing, sounds and dust are traced in [UI/world polish](../research/ui-world-polish.md#hex-departure-and-arrival)
(0x522d94, 0x522f40, 0x5223d4, 0x522e70).
