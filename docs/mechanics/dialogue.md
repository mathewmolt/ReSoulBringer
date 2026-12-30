# Dialogue, speech and subtitles

Part A is the original (from inspecting its program), part B the rebuild (`src/Soulbringer.Game/Dialogue`,
platform side `DialogueOverlay`), part C the API the script interpreter binds. Data files: section A1.

## A. The original

### A1. Data

| file | contents |
|---|---|
| `data/lang.dat` | `English e`: the language directory and its key letter (`sys_load_lang_dat` 0x686c00). Only this one language is used at run time. |
| `data/lang/<language>/<l>_Stage1.uni` | **all script texts**: speech lines (`ah0014`, `Hx0001`) and choice texts (`tx0003`). The conversation widget's table (`ui_init_fonts_and_conv_widgets` 0x67f950, global 0x35565e8). 1227 keys in every language. |
| `<l>_qltext.uni` | quest log titles/bodies (`qlt001` / `qlb001`), 104 keys; read by `CNewQuestLog` (`quest_log_ctor` 0x600d20) |
| `<l>_cinfo.uni` | character names and titles (`na0007`, `ukn077`), 158 keys |
| `<l>_panel.uni` | UI strings (docs/formats/ui.md); the EpiText subtitle widget uses this table (`gfx_subtitle_setup` 0x672fe0) |
| `<language>_wavs_stage1.uni` | `(ad0001a.wav) "text"` per clip: the speech test's list (`wtstart`), not used in play |
| `<l>_*.ppu` | the game's cached index of the .uni (filetime, count, 0x18-byte records); rebuilt when stale. Not needed. |
| `data/wavs/vo/<language>/<id><letter>.wav` | voice clips, one per text page: `ah0014a.wav`, `ah0014b.wav` ... 22050 Hz 16-bit mono. **Only English ships clips** (1265 files, 1055 of the 1227 ids have an `a` clip; the other language folders are empty). |
| `data/ports/<name>.bin/.b16` | portraits, 256x256 (8-bit RPG.PAL / 16-bit 1555), framed art; imported to `assets/textures/ports/<name>.png` |
| `data/cinfo.dat` | `START <archetype> <name id> <title id> <flag> <model> <speech prefix> <portrait> ... END` per archetype (195); the prefix (lower-cased on load, `char_profile_load_from_stream` 0x644650) and the portrait pick a line's portrait |
| `data/script/chars.s` | `AddCharacter <PERSON> <archetype>` (913): the person -> archetype list `g_npc_info_list` |
| `data/wavs/screams/<voice>/{short,long,death}/*.wav` | pain/death screams per voice group (`snd_sfx_group_list_load_screams` 0x6749f0) — combat, not dialogue |

`.uni` index (`script_lang_text_load_index` 0x618214): UTF-16 LE after the BOM; the scan slides one unit at a time
for `<l>_` (low byte, lower-cased), the next 6 units are the key, the text starts after the next `"` and ends at
the following `"` (lookup `text_table_read_wide_string_by_name` 0x640d64, case-insensitive, max 9999 units).
Speaker notes (`e_ad0001 - Arad Dhom Vo: "..."`) and comments are ignored. The scan resumes inside the text, so
an `e_` inside a text would make a bogus key (none in the shipped files: no duplicates). Reader: `Soulbringer.Formats.Text.LangText`.

### A2. Starting a conversation

Clicking a character in talk cursor mode (5, it has a dialogue node) queues `i<NAME>` as a script message;
the level script's `VIG TalkToJake MSG-iJAKE ...` block runs and uses the commands below
(docs/mechanics/interaction.md, `script_handler_character_dialog_door_commands` 0x5eb490).

### A3. Speech lines (`ui_portrait_speech_start` 0x5444ac, `ui_portrait_speech_advance` 0x454e34)

- Returns at once while cutscenes are skipped (0x355910c) or 0x2b92004; with `force` 0 (UnimportantSay) also while
  a line runs (flag 0x213f46c).
- Base clip name = the id (0x213f44c), clip letter 'a' (0x6b84dc); plays `<id>a.wav` on the stream voice
  0x20081e0 (`snd_stream_voice_play_named_wav` 0x54b1b8, chdir `data/wavs/vo/<language>`), replacing the last one.
- Ids starting with `Hx`/`hx`/`HX` are the hero's (0x213f470 = 1): portrait left, text right of it.
- Portrait (`g_portrait_tex_id`): with a speaker word, the person's archetype portrait (`g_npc_info_list` ->
  cinfo profile +0x1c); a speaker not in the list is itself loaded as a portrait file (`Say ha0010 HAMMER.BIN`);
  no portrait -> slot 0x4e. Without a speaker: a profile whose prefix starts with the whole lower-cased id, else
  the first whose prefix starts with the id's first two characters (`ah0014` -> AH -> allis.bin, `Hx..` -> HX -> pc1.bin).
- `ChangeProfilePortrait arch file` (0x5e9d30 -> `misc_char_archetype_list_set_str_1c` 0x5f3ae4) replaces that +0x1c
  string of any archetype, at once: the next speech line, choice menu (`npc_get_archetype_tpage_file` 0x544b34), shop
  (`shop_ui_create_screen` 0x6460b0) or epilogue panel (`ui_portrait_load_for_npc` 0x5f5064) of the profile shows the
  new file. The scripts change only the hero's (`P`): PC1 eriv, PC2 shadpass, PC3B thard, PC4 tpalace, PC5 lilith
  (moon.s's PC3 is commented out). The string is saved in s_script.sav's CHAR_PROFMAN record (u16 strlen + 1, the
  name and its NUL; `char_profile_save_to_file` 0x6024a4, `char_profile_manager_load` 0x602604). There is no hero
  portrait on the HUD: `ui_portrait_load` (0x54a5f4) has no other callers. Rebuild: `ScriptWorld.CmdChangeProfilePortrait`
  on `CombatSystem.Profiles` (the speaker table shares that list), saved through `World.Profiles`.
- Text: the id's Stage1.uni text, paged by `gfx_object_take_next_text_chunk` (0x621af4): at most 200 characters
  (+10 slack), break after the last `.`, else `,?!`, else at a space; a blank/unknown id shows
  `TEXT ERROR: Script ID <id> has a blank text field`.
- **Timing** (`snd_begin_wave_timing` 0x4513c4, `snd_update_wave_timing` 0x452fe0, both GetTickCount ms): page
  duration = the clip's `(filelength - 44) * 1000 / 44100` ms; with no clip `max(page chars * 60, 3000) * f`,
  f by **Text Delay** (0x6b8118: 0 Low 0.7, 1 Medium 1.0 (default), 2 High 1.5, 3 Click 1000). When
  elapsed/duration reaches 1 the page advances by force; the speech key (index 0x202f565 into the keyboard
  state; in Click mode also the mouse button) advances after it was released and pressed again (0x21404e8:
  0 -> 1 armed -> 2). Each advance takes the next page, clip letter + 1 (`<id>b.wav` ...) and restarts the timing;
  no text left -> voice released, letter 'a', flag cleared. So with voice clips the line follows the audio and
  Text Delay only matters for unvoiced pages (all of them outside English).
- **Layout** at screen w x h (`ui_update_global_widget_layout_and_command_rects` 0x683040,
  `ui_draw_screen_scaled_tex_quad(_b)` 0x629b24/0x629894): portrait `trunc(0.225 w) x trunc(0.3 h)`;
  NPC at `x = w - pw - w/25 - w/6, y = h/15` (with the script's Widescreen bars 0x357dba4: `w - pw - w/25, h/25`),
  text anchored at `(x - 0.01 w, y + ph/2)` right-middle, lines right-aligned, rect 0..x; hero at
  `x = w/25, y = h/15` (bars: `w/50, h/25`), text at `(x + pw + w/100, y + ph/2)` left-middle, left-aligned.
  At 640x480: portrait 144x144 at (365, 32) / (25, 32). Font magc.fnt; wrap width chosen among 6 candidates
  for a width/height ratio closest to 4.0 (`ui_widget_refresh_layout` 0x411634); a box behind the text
  (margin w/200, h/154, `game_run_frame` 0x5edbd4).
- `ui_show_voiced_text_and_wait` (0x54ab20, "No text driver") is an older modal centred variant.

### A4. Choices

- `AddChoice tag textId` (`ui_text_driver_push_script_text` 0x4d88b8): text into widget slot 0x213f3f0[n]
  (16 widgets), tag into 0x213f430[n]. `ClearChoices` sets the count 0x213f448 = 0.
- `GetChoice PERSON [portrait]`: portrait = the given file or the person's archetype tpage file
  (`npc_get_archetype_tpage_file` 0x544b34); a person not in the level prints
  `warning, UUChosen() - no player with name %s found` and CHOICE = 0. Else waits for the mouse button to be
  released, sets the menu flag 0x213f444 and pumps frames until a click sets 0x2140478; CHOICE (0x213f3d4) = it
  (0 when skipped).
- Drawn by `ui_text_driver_draw_entries` (0x549e40): entries from y = 10, each below the last (+ font spacing + 1);
  x = 20, or while the pointer is on an entry 30 for it and 10 for the others; the portrait at the NPC position.
  Click: the entry whose rect holds the pointer y (`ui_mouse_press_handle` 0x58def0).
- `ResetChoice` CHOICE = -1, `SetChoiceToExit` CHOICE = 0. Scripts loop `SWITCH CHOICE / CASE n`.

### A5. EpiText subtitles (`gfx_subtitle_show_script_text` 0x5f4be4, `gfx_subtitle_update_and_draw` 0x608240)

Epilogue/cutscene text widget `g_gfx_subtitle_obj`, magc.fnt, panel.uni table, aspect 10.0: rect
`x0 = w/50 + 0.225 w + w/160 .. x1 = w - w/25 - w/160 - 0.225 w`, anchor y = `h/25 + 13 h/100`, alignment
`EpiAlignLeft/Right/Centre` (0x6b86f4, default centre). Deadline **0x1e7868c** = now + `max(4000, chars*60) * f`
(timeGetTime ms), shown flag 0x1e78688. Per frame: the speech key (released then pressed, 0x1e786b4) or the
deadline takes the next page with a new deadline — note the later pages use the factor table reversed
(0x369b8a0: Low 1.5, High 0.7); no page left clears it. `EpiTextHide`, `UUEpi` (wait while shown),
`EpiLoadLeft/Right npc`, `EpiShow/HideLeft/Right`, `EpiNextPortLeft/Right` (portraits from `ports\*.bin`).

### A6. Quest log

`QLAdd title desc details` (`quest_log_add_quest` 0x5a04e0; ids into qltext.uni, posts message 0xdd),
`QLAddScroll title obj`, `QLRemove title` (marks done, message 0xde, runs the `CompleteQuest` VIG),
`QLDelete title`. Screen: `ui_run_quest_log_screen` 0x439570. The rebuild imports the texts (QuestLog table);
the log itself is not built yet.

### A7. Script commands that drive dialogue

| command (argc) | effect | blocks |
|---|---|---|
| `Say id [person\|portrait]` (2/3) | speech line, force | until the line ends (not when skipping) |
| `QuickSay id [person]` (2/3) | same, force | no |
| `UnimportantSay id [person]` (2/3) | same, dropped while a line runs | no |
| `UUSay` (1) | wait for the current line | yes |
| `AddChoice tag textId` (3) | add a menu entry | no |
| `GetChoice person [portrait]` (2/3) | show the menu, CHOICE = picked tag | until picked |
| `ClearChoices` / `ResetChoice` / `SetChoiceToExit` (1) | count 0 / CHOICE -1 / CHOICE 0 | no |
| `EpiText id` (2), `EpiTextHide` (1), `UUEpi` (1), `EpiAlignLeft/Right/Centre` (1) | subtitle | UUEpi |
| `EpiLoadLeft/Right npc`, `EpiShow/HideLeft/Right`, `EpiNextPortLeft/Right`, `EpiResetMouseClick` | epilogue portraits | no |
| `QLAdd t d x` (4), `QLAddScroll t obj` (3), `QLRemove t` (2), `QLDelete t` (2) | quest log | no |
| `AddCharacter person profile` (3), `ChangeProfile npc arch` (3), `ChangeProfilePortrait arch file` (3) | speaker list / portrait (saved, CHAR_PROFMAN) | no |
| condition `CHOICE` | the CHOICE value (0x213f3d4) | |

Usage in the shipped scripts: Say 1070, AddChoice 394, QuickSay 198, UUSay 118, QLAdd 101, GetChoice 65,
ClearChoices 65, ResetChoice 63, QLRemove 59, SetChoiceToExit 17, EpiText 8, UnimportantSay 5, QLDelete 5.

## B. The rebuild

- `sbtool import dialogue` (validate: `sbtool validate dialogue`) writes `assets/dialogue/<language>.json`
  (Speech, QuestLog, Names) for all six languages and `assets/dialogue/speakers.json` (cinfo profiles + chars.s
  AddCharacter list). Every language: 1227 speech, 104 quest log, 158 name entries.
- `DialogueSystem` (engine free): speech state machine (pages, clip letters, timing, advance key), choices,
  EpiText subtitle, on a millisecond clock. The game tick advances it (`ScriptWorld.Tick` -> `Step(dt)`), as the
  original's frame does (game_run_frame 0x5edbd4 -> ui_portrait_speech_advance 0x454e34); the host only `Feed`s the
  speech key and mouse (latched until a tick has seen a press). A driver may still call `Update(dt, keyDown,
  mouseDown)` itself (tests); the next tick then skips its step. Before, only the host's UI update advanced the
  clock, so a headless driver that ticked the session alone held every Say until the 2-minute script watchdog
  (the eriv ferry intro took ~17 minutes). Voice through `IAudio`
  (`vo/<language>/<id><letter>.wav`, one voice at a time, volume = option Speech); page durations from
  `assets/audio/audio.json` frame counts with the original's bytes/44100 formula.
- `DialogueView` builds a `UiDrawList` at the original's 640x480 positions (portrait `../textures/ports/<stem>`,
  magc font, dark box); `DialogueOverlay` (platform) draws it in the HUD's placement, Space/Enter = speech key,
  mouse for choices.
- Console: `say <id> [speaker]`, `vo <file>`, `choice <person> tag:textId ...`, `epitext <id>`.
- Shots: `dotnet run --project src/Soulbringer.Host -- eriv --menu game --script "_:1.2" --shots DIR
  --size 1280x960 --console "say ah0014 ALLIS"` (build/shots/dialog/{npc,hero,choice}).

### Gaps

- Text wrap: greedy wrap + line height = font height + 1; the original's measure (`ui_text_measure_wrapped_height`)
  and kerning gap differ slightly. Box colour/alpha is a guess (set at run time in the original).
- The speech key is fixed to Space/Enter (the original's is bindable). GameSettings.TextDelay uses another order
  (0 Click, 1 Low, 2 Medium, 3 High, default Click) than the original (0 Low .. 3 Click, default Medium);
  `DialogueSettings.Delay` maps it. Settings default should probably be Medium.
- Choice clicks also reach the world/HUD (no input capture yet); script-run mouse positions don't hover.
- No language switch at run time (english); no quest log screen; epilogue portraits; screams.

## C. API for the script interpreter (rw-script)

`DialogueSystem` (one instance, `DialogueOverlay.Dialogue` in the viewer):

```
bool Say(string lineId, string speaker, bool force)  // Say / QuickSay: force true; UnimportantSay: false
bool IsBusy()                                         // Say and UUSay wait while true
void StopSpeech()
void AddChoice(int tag, string textId)
void ClearChoices(); void ResetChoice(); void SetChoiceToExit()
bool BeginChoice(string person, string portraitFile, bool personPresent)   // GetChoice; wait while Choosing
bool Choosing; int Choice                             // CHOICE condition / SWITCH CHOICE
void ShowSubtitle(string id); void HideSubtitle(); bool SubtitleBusy()     // EpiText / EpiTextHide / UUEpi
int SubtitleAlign                                     // EpiAlignLeft 0 / Right 1 / Centre 2
SpeakerTable Speakers: AddCharacter(person, profile)  // AddCharacter
bool SkipWaits                                        // cutscene skip (0x355910c)
```

Blocking commands should pump frames (game_run_frame(2)) while `IsBusy()` / `Choosing` / `SubtitleBusy()`.
