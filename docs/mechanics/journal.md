# Journal (quest log screen), item-gain popup, Allis's bell

Part A is the original (from inspecting its program), part B the rebuild.

## A. The original

### A1. Quest log screen  // was: ui_run_quest_log_screen (0x439570), ui_build_quest_log_screen (0x64d410), gfx_load_quest_tile_textures (0x637ef0), gfx_draw_six_tile_screen_layout (0x427290)

- Opened from the character screen's Journal pill (620..730 x 310..370, result 5) and the J key (manual p. 11).
- Art: pages 0x66..0x6b = qsttlu qsttmu qsttru qstblu qstbmu qstbru (normal), 0x60..0x65 the `d` set (scroll
  arrows); a 3x2 grid of 256x256 tiles = 768x512 art space (assets/ui/screens/qst_u, qst_d).
- Font: 0x1e4b06c = `phil.fnt` (`ui_create_widget_slots_and_font` 0x66b400, string 0x36a41f0).
- Commands: cmd0 (112,448)-(172,512) -> result 1 (inventory); cmd1 (352,448)-(416,512) -> 0 (game); cmd2
  (596,448)-(660,512) -> 2 (character); cmd3 (662,0)-(752,446) hotspot, nothing; cmd4 (0,0)-(90,446) the left page
  edge: sound 0x1cc, detail -> list, list -> result 2.
- **List** (mode 1): header `pan182` ("Journal"); 13 rows from the scroll index, row n = x 125..640, y 93+20n ..
  108+20n, title (entry +4, qltext.uni `qlt###`; kind +0x10 = 1: the scroll text table) centred, fitted to 280 px;
  insertion order. **Done quests** (+0xc = 0 after QLRemove) are **struck through** (`draw_entry_boxes`: a ~2 px
  band through the text's middle, 2 px past each end; colour = tpage77 texel (250,1), black, times the vertex colour 0xff808080, so black), not recoloured. Prev (600,68)-(632,87) / next
  (600,374)-(632,393) arrows (qsttrd UV 90,70 30x18 / qstbrd UV 90,118 30x20) scroll one row, 0 .. count-13.
  Scroll thumb (qsttrd UV 92,219 26x24) at x 604..628, y 80 + f*285 (f only non-zero past 26 entries: a quirk).
- **Detail** (mode 2, row click, sound 0x1cc): title centred in (125,75)-(640,130); body `qlb###` left aligned at
  (140,130), wrap width 460.
- Keys: 0x202f565 and 0x202f52d (Esc / toggle) play 0x1cd and return to the game.
- Persistence: the quest list is the `QUESTLOG_START..END` block of s_script.sav (already round-tripped,
  `OriginalSave`).

### A2. "Item acquired" popup

There is no separate popup with art, model or sound: `inv_give_item_to_person` (0x542898) posts the ordinary
message line (world-items.md A6): "Gained object: <name>[ x n ]" (pan204, kind 1 green), "Gold gained: n" (pan208),
"Backpack full!" (pan210, red). Every gain path posts it: AwardOb (`game_obj_checked_template_action` 0x53b3dc), the
pick-up, shops, `inv_copy_item_to_player`. Queue: oldest first, 1500 ms while others wait, 3000 ms for the last.
No item picture was found on this path (only the call chain to the draw was traced; a different popup elsewhere is
not ruled out).

### A3. Allis's bell (eriv)

- A level object with the click command `c_i_ALLISBELL;` (level-objects.md): the hero walks to it and the name is
  posted to the scripts (`script_zone_cmd_dispatch` 0x544d28 `i_`).
- eriv.s:
  ```
  VIG AllisBellRing FALSE
      PlaySFXPerson IG_52.WAV P
  END
  VIG ErivRingAllisBell   MSG-iALLISBELL
      TDCapture P cM_RING_BELL2 pRING_BELL 120 9 notifies 3 150 AllisBellRing 190 AllisBellRing 230 AllisBellRing
      AddControl P SetScriptFlagControl gg_RUNG_ALLIS_BELL
  END
  VIG RungAllisBell gg_RUNG_ALLIS_BELL
      Remove gg_RUNG_ALLIS_BELL
      IF mj_SLEPT_AT_ANDRUS && INAREA-ALLIS-er_allis_hut   (brigand alive: ah005a; else ah025i, Allis comes out ...)
  ```
- So: the hero plays `cM_RING_BELL2` (vigmcap.dat: Mgc2) at `pRING_BELL`, the bell sound IG_52.WAV plays three
  times (capture frames 150, 190, 230 -> AllisBellRing), and at the capture's end `gg_RUNG_ALLIS_BELL` is set:
  Allis answers only after the hero slept at Andrus's and while Allis is in his hut. No bell model animation.
- `misc_update_bell_rings_from_clock` (0x596fe0) is unrelated (the town clock: `VIG Bell` in common.s, faith/newshad).

## B. The rebuild

- **Journal**: `QuestScreen` (Game/Ui) over `WorldState.Quests`; `UiScreen.Journal`; character screen Journal pill,
  J key, `--menu journal`. List, strike-through, prev/next arrows (also Up/Down keys), detail with the wrapped body,
  left page edge back, the bottom buttons (inventory / game / character), Esc/Enter close (0x1cd). Texts from the
  dialogue tables (`DialogueText.QuestLog`, host `UiFlow.QuestText`). Saved through the existing s_script.sav path.
  Not done: the scroll thumb, the scroll-text table (entry kind 1, `QLAddScroll`), the hover tooltip.
- **Item popup**: the message line (`ItemActions.GiveToHero`). It was hidden while the letterbox was up (the HUD and
  the whole UI draw list were skipped), so the ferry's gains never showed: now `UiOverlay` still draws the message
  line with the HUD hidden, centred on the full width (`UiFlow.MessageFullWidth`). Script texts fixed to the
  original's: `Gold-` "Gold lost: n" (pan209, red; was "-1 gold"), `Gold+` "Gold gained: n" (pan208, green), `QLAdd`
  "A new quest has been added to your journal." (pan221, green, 5000/10000 ms: `ui_post_message_by_id_long`),
  `QLRemove` "A quest has been completed." (pan222; `CompleteQuest` still not run).
- **Bell** (the click path `c_i_ALLISBELL` -> `ScriptMessages` was already there): `PlaySFXPerson wav person` (one-shot at the person through `PlaySession.Sounds`), `TDCapture who clip
  point a b notifies n (frame vig)*` (the actor faces the point's angle and plays the capture; each listed frame of
  the capture's playhead runs the vignette once, leftovers at its end; 30 frames/s without a clip), `AddControl who SetScriptFlagControl flag` (the flag is set when the
  actor's current capture ends). Any other `AddControl` form is logged. Tested (`--load 4` eriv, `--console "script
  RunS ErivRingAllisBell"`): special/mgc2 plays, `sfx IG_52.WAV at P` at capture frames 153/195/234, then
  `RungAllisBell` runs (its `INAREA-` query is not implemented, so Allis does not answer yet). The hero walks to the
  stand point that TDCapture's a/b (frame 120, point 9) give (person-control.md, `TDCaptureStandTests`). Not done:
  the blacksmith's TDCapture (HAMMER is not a rebuild character).

Shots: `build/shots/journal/{load1,detail}` (`--load 1 --menu journal`, a click on row 1), `build/shots/journal/
ferry/play_215.png` ("Gained object: Allis Ham's Key" during the handover), `play_220.png` (quest message),
`play_108.png` ("Gold lost: 1"), `build/shots/journal/bell` (the capture; the sound is logged).
