# Data map: every file of the install, and how the data connects

What each file of the original install is, who reads it, and how the pieces join into a world: level -> placed
characters -> profile -> behaviour -> scripts -> dialogue -> triggers -> cutscenes -> quest flags -> items. The
catalog and the joins are code, not a hand list:

| command | what | output |
|---|---|---|
| `sbtool catalog` | every install file sorted into the rows of section 1 | `build/data_catalog.tsv` |
| `sbtool validate data` | runs the rebuild's reader over every file of each row that has a validator | `build/data_validate.txt`, exit 1 on an unclassified file or a failure |
| `sbtool dossier [level ...] [--out DIR] [--lang L]` | per-level world dossier + cross-level index (section 4) | `build/dossier/<level>.json`, `build/dossier/index.json` |
| `sbtool dossier show <level> <ID>` | one character as text (spot checks) | stdout |

Code: `src/Soulbringer.Game/WorldData/` (`DataCatalog`, `DataValidator`, `ScriptSet`, `ScriptFacts`, `DossierBuilder`,
dossier classes), `tools/sbtool/DossierTool.cs`; tests `tests/Soulbringer.Tests/WorldDataTests.cs`. The format
readers are the existing ones in `Soulbringer.Formats` and `Soulbringer.Scripting.ScriptFile`; this layer only joins
them. Format details stay in the other files of this folder (linked per row).

## 1. Catalog

Measured on the Steam install (2026-10-23): **14,783 files, 1,339 MB, 0 unclassified**. 14,465 files (94.2 % of the
bytes) have a rebuild reader; `validate data` parses 7,940 of them (every text table, script, model, collision
file, point table, language file) with **0 failures**. Binary pages, terrain, audio and motion clips are checked
by their own validators (`validate textures | terrain | audio | characters | models | col | objects`).

Status: **parsed** = a rebuild reader understands it; **partial** = read but not every field is understood;
**none** = the game reads it, the rebuild does not yet; **unused** = no reader in any binary (leftover);
**foreign** = not game data (executables, DRM, installer). Loader = the original's reader (game.exe unless noted).

### Root and `data/` global tables

| files | pattern | status | holds | original loader | rebuild reader |
|---|---|---|---|---|---|
| 1 | `flags.dat` | none | engine switches `KEY=value` (EDITOR, FRONTEND, MUSIC ...) | `sys_load_flags_dat` 0x58c4f0 | - |
| 1 | `data/maps.dat` | parsed | level list: code, directory, map, start point ([level-points.md](level-points.md)) | `file_level_list_load_file` | `MapsDat` |
| 1 | `data/oldmaps.dat` | unused | older list with cut levels (guildhq, lake) | - | - |
| 1 | `data/paths.dat` | none | count + 58 level directories (search paths) | `sys_init_data_paths` 0x6871a0 | - |
| 1 | `data/cinfo.dat` | parsed | 195 character archetypes: name/title ids, model, speech prefix, portrait, hp, held item, loot, macro, skills, armour | `char_profile_load_from_stream` 0x644650 | `CharacterInfoFile` |
| 1 | `data/obj.dat` | parsed | item archetypes in 8 groups | `objmgr_load_obj_dat` 0x5e52b0 | `ObjDat` |
| 1 | `data/nwobj.dat` | parsed | world items per level: label, template, x/y, auto-place, container children | `world_obj_list_load_nwobj_dat` 0x600120 | `NwobjDat` |
| 1 | `data/iobjs.dat` | partial | interactive object model list | `map_entity_models_load_iobjs_dat` 0x540e40 | `PlaySession` |
| 1 | `data/globalob.dat` | none | global `.ob` list (weapons / items drawn in hand) | not located (name built at run time?) | - |
| 1 | `data/swobj.dat` | none | one special object (anvil of Horath, BarrowIn) | not located | - |
| 1 | `data/actions.dat` | parsed | item / weapon action table | `action_list_load` 0x40d8d0 | `ActionsDat` |
| 1 | `data/dam.dat` | parsed | damage tables | `combat_load_dam_dat` 0x691480 | `DamDat` |
| 1 | `data/vigmcap.dat` | parsed | script capture name -> `mcap/SPECIAL` clip (`cM_POINT` -> `RNFEba3`) | `vig_mcap_list_load_file` 0x5f9fb0 | `MotionLibrary` |
| 1 | `data/tnames.dat` | parsed | place names: point -> `tnames.uni` key, map icon, flags | `misc_tnames_create_and_load` 0x674220 | `PlaceNames` |
| 1 | `data/fig.dat` | parsed | character-screen figure rectangles | `ui_char_screen_load_fig_dat` 0x664010 | `PaperDoll` |
| 1 | `data/icrot.dat` | parsed | inventory icon rotations | `misc_icrot_dat_save` 0x4c7390 (+ loader) | `ItemIcons` |
| 1 | `data/doors.dat` | unused | binary dump of the door table (count + 0xe0-byte records); the game builds the table from `levels/*/doors.dat` | none found | - |
| 1 | `data/lostdoors.dat` | parsed | lost doors (empty; read then discarded) | `door_load_all_levels` 0x482290 | `DoorTable` |
| 1 | `data/doorsfx.dat` | parsed | door -> sound kind | door sounds | `KeyUse` |
| 1+1+8 | `data/wavs.dat`, `wsfx.dat`, `eax*.dat` | parsed | sound ids, world ambience, reverb per place ([audio.md](audio.md)) | snd tables | `SoundTable`, `WorldSfxTable`, `PlaceSoundTable` |
| 1 | `data/custeax.dat` | none | custom EAX preset (floats) | snd eax | - |
| 1 | `data/proportions.dat` | parsed | hero proportions | ai.dll | `ProportionsDat` |
| 1+1 | `data/gmats.dat`, `grmats.dat` | unused | editor material grids | - | - |
| 1 | `data/cloud.dat` | none | 64 KB cloud shadow map (?) | not located | - |
| 1+1+1 | `data/save.dat`, `soul.opt`, `devopt.ini` | parsed | slot index, options, dev options ([savegame.md](savegame.md)) | save / options | `SaveSlotIndex`, `GameSettings`, `DevOptions` |
| 1 | `data/pos.txt` | unused | camera debug position | `gfx_camera_save_pos_txt` 0x4c4e90 (writer) | - |
| 4 | `data/FONT.{DAT,TAB,WID,BIN}` | none | the old bitmap font | `gfx_font_load_font_bin` 0x518500 | - |
| 16 | `data/*.fnt` | parsed | UI fonts ([ui.md](ui.md)) | `font_load_file` 0x628394 | `FontFile` |
| 1+7 | `data/RPG.PAL`, `alpha*.tab` | parsed | palette, blend tables | `gfx_load_rpg_palette_and_build_tables` 0x511c60, `file_load_alpha_tables` 0x593cb0 | `Palette`, `AlphaTables` |
| 6 | `data/t?.tab` | none | translucency tables | `file_load_alpha_tables` | - |
| 1 | `data/intro.bik` | none | intro movie (Bink 1) | `video_bink_play_intro` 0x58b1a0 | - |
| 1 | `data/logo.bmp` | none | logo | - | - |
| 3 | `data/*.ty7` | parsed | dove / wing / body billboards | `gfx_level_load_dove_models` 0x478820 | `TyFile` |
| 128 | `data/*.ob` | parsed | item and held-object models ([ob-models.md](ob-models.md)) | `model_load_ob_file` 0x55e4e4 | `ObModel` |
| 148 / 567 | `data/tpage*`, other `data/*.bin/.b16` | parsed | texture pages, UI screens, panels, map pieces ([texture-pages.md](texture-pages.md)) | `gfx_tex_load_b16` 0x492868 / `_bin` 0x4929b8 | `TextureCatalog` |
| 262 / 448 | `data/ports/*`, `data/raw/*` | parsed | dialogue portraits; inventory images | `gfx_tex_load_*` | `TextureCatalog` |
| 133 | `data/PCStage*/**` | parsed | hero model + pages per chapter | ai.dll | `CharacterDir` |
| 18 | `data/save/**.sav` | parsed | shipped saves | `save_read_game_file` 0x598190 | `SaveMainFile` |

### Scripts and text

| files | pattern | status | holds | original loader | rebuild reader |
|---|---|---|---|---|---|
| 69 | `data/script/*.s` | parsed | the whole story: placement, behaviour, dialogue, cutscenes, quests ([scripts.md](scripts.md)) | `script_load_file` 0x603840 | `ScriptFile` |
| 36 | `data/script/*.ser` | unused | dev-tool dumps | - | - |
| 6 | `data/lang/*/?_stage1.uni` | parsed | spoken lines (Say keys) | `script_lang_text_load_index` 0x618214 | `LangText` |
| 54 | `data/lang/*/*.uni` | parsed | cinfo names, obj names, quest log, panel, tnames, credits, hwdialog | `str_table_load_wide_string_by_key` | `LangText` |
| 54 | `data/lang/*/*.ppu` | parsed | UI string tables | `text_table_read_wide_string_by_name` | `TextTable` |
| 6 | `data/lang/*/?_credit.dat` | partial | credits layout | credits | `Game.Ui` |
| 1 | `data/lang.dat` | partial | languages and key letters | `sys_load_lang_dat` 0x686c00 | (DialogueImport uses the folder name) |
| 2380 | `data/wavs/**.wav` | parsed | sfx, voice-over `vo/<lang>/<key>a.wav`, music | `snd_channel_load_wav` 0x698eb0 | `WavFile` |

### `levels/<dir>/` (58 levels)

| files | pattern | status | holds | original loader | rebuild reader |
|---|---|---|---|---|---|
| 59/58/58/58/58 | `*.hed .map .spt .spg .rom` | parsed | terrain ([terrain.md](terrain.md)) | `map_load_header` 0x4c4ba0, `map_load_level_files` 0x4c2a00, `map_load_features` 0x4c3f30, `misc_load_rom_tables_or_reset_defaults` 0x4c4d40 | `HedFile`, `MapFile`, `FeatureFile`, `RomFile` |
| 58 | `bins.bin` | parsed | level texture pack | `gfx_tex_load_level_page_pack` 0x4c40d4 | `PagePack` |
| 1614 / 891 | `*.ob`, `*.col` | parsed | object models, collision ([col-shapes.md](col-shapes.md)) | `model_load_ob_file`, `xform_load_collision_shapes_file` 0x67e8a0 | `ObModel`, `ColFile` |
| 76 | `*.dat` (other) | parsed | `<map>.dat` placements; 4 leftovers (`lost.dat` x3, `passe.dat`) are not placement lists ([level-objects.md](level-objects.md)) | `map_dat_load_object_placements` 0x55dc34 | `ObjectsDat` |
| 58 | `rtr.dat` | parsed | object id / click message: `c_r_<label>` container, `c_x_` sign, `c_i_X` click posts X | `xform_set_message_and_id_by_pos_and_model_name` 0x49ea2c | `RtrRecord` |
| 58x3 | `tele.dat spos.dat hexstone.dat` | parsed | named points: travel triggers (`t_`/`m_`), script positions (`pNAME`), hex stones | `map_load_tele_spos_hexstone` 0x4a2700 | `PointRecord` |
| 58 | `areas.dat` | parsed | named areas (unions of rectangles) | `area_load_table_from_file` 0x688d60 | `AreaRecord` |
| 38 | `cam.dat` | parsed | named static cameras | `level_load_cam_invis_models` 0x598bf0 | `CamNode` |
| 58 | `doors.dat` | parsed | doors | `door_table_read_records_from_stream` 0x4824b0 | `DoorRecord` |
| 58 / 32 / 57 | `hcoll.dat invis.dat gmats.dat` | parsed / parsed / unused | collision overrides; editor grid | `FUN_0049f040`, `level_load_cam_invis_models` | `CellTable` |
| 58+58 | `pathfind.tyy/.tyz` | `PathfindGraph` (formats/pathfind.md) | ai.dll path graph: wander paths (person-control.md D); routes still the rebuild planner | `ai_pathfind_load_or_build_for_map` ai 0x10003d30 | - |
| 29+1 | `*.txt`, `rock1.coln` | unused | editor notes, stray file | - | - |
| 4,613 | `<chardir>/**` (`.ty7 .ty9 proportions scaling skirt type .bin/.b16`) | parsed | character models per level ([characters.md](characters.md)) | ai.dll character load, `ai_load_character_type_data` 0x1003e3f0 | `CharacterDir` and parts |

### `mcap/` (motion capture)

| files | pattern | status | holds | loader (ai.dll) | rebuild reader |
|---|---|---|---|---|---|
| 6 | `mcap/*.txt` | partial | capture types, version, log | `ai_load_keywords` 0x1001d340 | - |
| 6 / 50 | `*/*.ty8`, `**.txt` | parsed | skeleton per type; Info.txt / Derive.txt | `ai_load_character_type_data` | `LimbSkeleton`, `MotionInfo` |
| 982+982 / 20+20 | `**.cc0 .rft` / `**.mpb .trk` | parsed | clips + distance tables / raw frames + root track ([animation](../mechanics/animation.md)) | `ai_load_capture_by_name` 0x100391b0, `ai_construct_mapped_mpb_trk_resource` 0x10044380 | `MotionClip`, `MotionDistanceTable` |

Foreign (not catalogued further): 7 executables, 17 dlls, the manual, licence, installer, SourceSafe `vssver.scc`
(66), `data/Stealth/**`, Steam cloud config.

## 2. How the data connects

There is **no actor placement file**: every person (and monster) in the game is created by a level script.
`<map>.dat` places only static models; `nwobj.dat` places items. People come from `PlaceC` lines.

```mermaid
erDiagram
    MAPS_DAT ||--|| LEVEL_DIR : "code, dir, map, start point"
    LEVEL_DIR ||--|| LEVEL_SCRIPT : "<dir>.s (+ shared setup/chars/common/... via LoadScript)"
    LEVEL_SCRIPT ||--o{ VIG_BLOCK : "SETUP / VIG name condition"
    VIG_BLOCK }o--o{ VIG_BLOCK : "RunS name (subroutines: VIG name FALSE)"
    VIG_BLOCK ||--o{ PLACEC : "PlaceC ID pPOINT"
    PLACEC }o--|| SPOS_POINT : "spos/tele/hexstone.dat name -> x,y,angle"
    PLACEC }o--|| CHARACTER_ID : "script id (MG_PATA)"
    CHARS_S ||--o{ CHARACTER_ID : "AddCharacter ID profile"
    CHARACTER_ID }o--|| CINFO_PROFILE : "cinfo.dat START <profile> ..."
    CINFO_PROFILE }o--|| CINFO_UNI : "name id / title id"
    CINFO_PROFILE }o--|| PORTRAIT : "data/ports/<file>"
    CINFO_PROFILE }o--o| OBJ_DAT : "held item, loot lists"
    CINFO_PROFILE }o--o| MACROS_S : "attack macro"
    CINFO_PROFILE }o--|| CHAR_DIR : "model -> levels/*/<model>/ ty7 parts"
    VIG_BLOCK ||--o{ CONTROL : "AddControl / Wander / MoveC / Capture / SwitchOnSightOfPlayer / Sequence*"
    CONTROL }o--o{ SPOS_POINT : "waypoints"
    CONTROL }o--o{ VIGMCAP : "capture name -> mcap/SPECIAL clip"
    VIG_BLOCK ||--o{ SAY : "Say key PORTRAIT"
    SAY }o--|| STAGE1_UNI : "key -> text"
    SAY }o--o| VOICE_WAV : "wavs/vo/<lang>/<key>a.wav"
    VIG_BLOCK }o--o{ TRIGGER_ATOM : "condition atoms"
    TRIGGER_ATOM }o--o| CHARACTER_ID : "MSG-i<ID> (click / E), ISDEAD-, DAMAGED-"
    TRIGGER_ATOM }o--o| AREA : "INAREA-who-area -> areas.dat"
    TRIGGER_ATOM }o--o| DOOR : "MSG-od_<door>, DOOROPEN-"
    TRIGGER_ATOM }o--o{ FLAG : "flag, flag=n"
    VIG_BLOCK ||--o{ CAMERA : "CamCut / CamPan name -> cam.dat"
    VIG_BLOCK ||--o{ FLAG : "Add / Set / Remove; SetScriptFlagControl"
    VIG_BLOCK ||--o{ QUEST_LOG : "QLAdd key -> qltext.uni"
    VIG_BLOCK ||--o{ REWARD : "Gold+, AwardOb, AwardEP (xp.s)"
    VIG_BLOCK ||--o{ SHOP : "ShopPanel / Stock (shops.s)"
    TELE_POINT }o--o| LEVEL_DIR : "t_<CODE>_<POINT> travel; m_ within level"
    RTR_DAT }o--o| NWOBJ_ITEM : "c_r_<label> container contents"
    RTR_DAT }o--o| VIG_BLOCK : "c_i_X click posts X -> MSG-X"
    NWOBJ_ITEM }o--|| OBJ_DAT : "template -> obj.uni name"
```

Join keys (all case-insensitive unless noted):

| link | key | where |
|---|---|---|
| level -> script | `maps.dat` directory = `data/script/<dir>.s`; shared files stay loaded across levels (scripting.md A) | `ScriptSet.ForLevel` |
| block -> block | `RunS` / `TryToRunS` name, first block of that name in list order | `ScriptSet.Walk` |
| script -> position | point name in the level's `tele.dat`, `spos.dat`, `hexstone.dat` (that order) | `LevelObjects.FindPoint` |
| character -> profile | `AddCharacter ID profile` (chars.s, `InitChars`); `ChangeProfile` swaps it later | `DossierBuilder.CharacterProfiles` |
| profile -> name | cinfo name id (shown once identified, `Known` flag) else title id -> `<l>_cinfo.uni` | `FillProfile` |
| click -> vignette | the click posts `i<ID>`; `MSG-i<ID>` matches it, and `MSG-<ID>` too (message minus its first letter). **Case-sensitive prefix** | `ScriptFacts.ClickedCharacter` |
| object click | rtr.dat `c_i_X;` posts `X` (e.g. `ALLISBELL`), so `MSG-iALLISBELL` is an object, not a person | `ObjectClicks` |
| line -> text | `Say key [PORTRAIT.BIN]`, key in `<l>_stage1.uni`; voice `data/wavs/vo/<lang>/<key>a.wav` | `DialogueLine` |
| camera | `CamCut` / `CamPan` name in `cam.dat` | `TriggerDossier.Cameras` |
| capture | `Capture who clip`, `AddControl who Capture clip` -> `vigmcap.dat` -> `mcap/SPECIAL/<clip>.cc0` | `TriggerDossier.Captures` |
| travel | tele.dat message `t_<CODE>_<POINT>` -> maps.dat code -> level; `m_` stays in the level | `TeleEffect` |
| items | nwobj.dat level = directory; template -> obj.dat -> `<l>_obj.uni`; rtr `c_r_<label>` opens that nwobj label | `AddItems` |
| quest log | `QLAdd key ...` -> `<l>_qltext.uni` | `WorldIndex.QuestLog` |

### Behaviour: how people move and react

The original never gives a character a "type" of behaviour in a data table. Each level script builds an ai.dll control
list per person, and that list *is* the behaviour:

- **Patrols**: `MoveC ID p1` then `AddControl ID MoveC p2`, `... p3`, then `AddControl ID Capture cM_GUARD_STAND1..3`
  (idle fidgets), then `SequenceRandomlySelects ID` (pick the next control at random) or `SequenceLoops ID` (cycle).
  Example: the Madrigal guard `MG_PATA` (faith.s `MadGuardPatrolAOrders`) walks pMG_PAT1..4 (15400,23160 ->
  15574,26486 -> 11428,26659 -> 11446,22734) and stands between them, at random.
- **Wandering**: `Wander ID`, `WanderNotFar ID a b` (dragon soldiers: `4 12`), `RestrictedWanderButAttackOnSight`.
- **Reaction to the hero**: `SwitchOnSightOfPlayer ID LookAtTurnFollow P` (guards watch you) or `... AttackDemo2`
  (attack); `AddFilter ID CompletesOnDamaged` + `AddControl ID MeleeAttackBlands` = peaceful until hit;
  `GiveSightOfPlayerTo` makes allies join. The dossier classifies this as `hostility`: **hostile** (unconditional
  attack), **provoked** (attack only after damage / a DAMAGED- trigger), **hostile-when** (attack under a flag
  guard), **friendly** (has a talk vignette), **neutral**.
- **Talk**: a VIG on `MSG-i<ID>` letterboxes, turns the two to face (`EngageAndFace`, `LookAtTurn`), says lines chosen by
  IF / SWITCH (`RAND-3` for the dragon soldiers' three random lines in `common.s TalkToDragonWarrior`; story flags
  such as `mj_SLEPT_AT_ANDRUS` for the guards' hints), may open a choice menu (`addchoice`, `getchoice`, `SWITCH CHOICE`),
  give rewards / quest entries, and then **re-issues the behaviour** (`RunS MadGuardPatrolAOrders`, `WanderNotFar ...`),
  because talking replaced the control list.
- **Cutscene walks**: `MoveC` / `MoveC_1tel` with `UUComplete` waits inside letterboxed vignettes.

## 3. Triggers: what starts what

Every VIG condition is classified from its atoms (`TriggerDossier.Kinds`): `talk` (MSG-i<ID>), `object`
(rtr `c_i_` click), `door` (MSG-od_<door>, DOOROPEN-), `message` (other MSG-), `area` (INAREA-, DISTFROM-),
`death` (ISDEAD-), `damage` (DAMAGED-, HPLESSTHAN-, INCOMBAT-), `item` (POS-, ISEQUIPED-, ISEXAMINED-, AFFORD-),
`timer` (ONESEC ...), `level` (THISLEVEL-), `flag`, `always`, `subroutine` (FALSE), `setup`, `query:<X>` (other).
A block is a **cutscene** when it moves the camera (`CamCut`/`CamPan`/`CamNLock`/`CamCentre`) or letterboxes outside a
talk. 160 cutscenes over 58 levels; the index lists each with its condition, cameras and characters.

Level transitions are data, not script: a `tele.dat` record whose message is `t_<CODE>_<POINT>` sends the hero to
that point of the level with that maps.dat code when he enters its rectangle; scripts can also `PostMsg t_...`.

## 4. The world dossier

`build/dossier/<level>.json` (format version 1, `LevelDossier`):

- `Npcs[]`: `Id`, `Profile`, `Name`/`Title`, `Model`, `Portrait`, `SpeechPrefix`, `Hp`, `Held`, `Macro`;
  `Hostility` + `HostilityWhy` (the lines that decide it); `Placements` / `Removals` (point, resolved x/y, trigger,
  guard = the enclosing IF conditions, `Via` = RunS chain, file:line); `Routes` (mode once/loop/random, steps: walk /
  idle / play / wander / controls, resolved waypoints, on-sight reaction); `Talk` (the VIG, every line with text and
  the condition choosing it, choices, shop lines, rewards, identify, flags set, quest entries, behaviour re-issued);
  `Actions` (every other command naming the person); `ProfileChanges`.
- `Triggers[]`: every block of the level script and every shared VIG naming `THISLEVEL-<dir>`: condition, kinds,
  cutscene / letterbox, characters, cameras, captures, lines, flags read / set / cleared, quest, rewards, PostMsg,
  music, RunS targets, areas.
- `Teleports[]` (with the travel target level), `Points[]` (spos/hexstone points the scripts use), `Areas[]`
  (bounding box, users), `Cameras[]`, `Doors[]` (state, users), `Items[]` (nwobj placements with contents and
  names, rtr click objects), `FlagsRead`, `FlagsSet`, `Quest`, `Unresolved`.

`build/dossier/index.json` (`WorldIndex`): `Flags` (every flag: file:line of each set / clear / read over all 69
scripts, `SetScriptFlagControl` counted as a set), `FlagsNeverSet`, `FlagsNeverRead`, `Cutscenes` (level, where,
condition, cameras, characters), `Characters` (id -> levels that place it), `QuestLog` (key -> text).

Measured (2026-10-23): 942 character entries (902 placed), 243 with talk vignettes, 1,003 talk lines (all keys
resolve to English text), 114 people with a patrol of two or more waypoints, 317 wanderers; hostility 208 hostile,
120 provoked, 317 hostile-when, 163 friendly, 134 neutral; 907 flags (11 read but never set by a script, 130 set but
never read), 160 cutscenes, 100 quest-log keys; 31 unresolved references over all levels.

Spot checks (WorldDataTests): Madrigal guard `MG_PATA` (faith): msoldier_guard "Guard", patrol of 4 waypoints + 3
idle captures, random; watches the hero (`LookAtTurnFollow P`) until `gt_MG_CAPT_FIGHT` (set when either guard is
damaged), then attacks; click: mg0001 "You'd best get indoors, stranger. There are brigands..." before the night at
Andrus's, mg0008 "Everything's in order here... take it up with Elric in the town hall." after. `SS_DRAGON_1`
(southsq, after `mj_DEFEAT_GARGOS_2`): Thardolin Soldier, `WanderNotFar 4 12`, provoked only by damage, says one of
dsak01..03 at random ("Al'Kadath is in the alchemist's house..."). eriv: `ErivFerryVig` is a cutscene
(`!gd_PLAYED_INTRO && gg_PLAY_INTRO`, cameras pos100 / chat / jetty04 / p); `ALLIS` placed at pALLIS_START
(20065,4153), 20 talk lines chosen by story flags and a 6-way choice menu.

## 5. Unknowns and caveats

- Flags written by the engine, not by scripts, show up as "never set": `BKSTAT_1..8_BURNT`, `ELSBETH_BURNT` (statues
  burnt by a spell; the writer is not located), `gg_TELEPORT_TALEN`, `gt_KNOCK_TEST` (test flag).
- Guards are textual: `ELSE` is written `!(cond)`, `SWITCH x` / `CASE n` as `x = n`. WHILE loops are treated like IF.
  The walk follows RunS 6 deep and never re-enters a block on its chain.
- Hostility is a classification of script lines, not a simulation: a person attacked through an AI control the list
  does not name (e.g. ai.dll defaults) is not seen. Controls are ai.dll's; their exact semantics (how long an idle
  capture lasts, wander radius units of `WanderNotFar a b`) are open (AI spec R26).
- 31 unresolved references: script positions missing from the level (e.g. eriv `MeetChant` places Laen's guards at
  southsq points `pSS_DRAGON_1` / `pSS_BRIG_1_START` that eriv lacks: the original's PlaceC then fails too), and
  ids without a cinfo profile (shown by their script id).
- Not located: readers of `globalob.dat`, `swobj.dat`, `cloud.dat` (names probably built at run time); `data/doors.dat`
  appears to be a stale binary dump.
- The catalog's loader column is from the study's names; rows marked "(not located)" need a search there.

## 6. Gaps

What the data holds that the rebuild's runtime does not consume yet, ranked: docs/mechanics/scripting-coverage.md.
