# The Well of Souls epilogue, credits and the remaining world switches

wsoul.s `VIG JumpIntoTheWell` (MSG-od_dWELL) runs `RunS Epi` once Skorn is defeated (`mj_DEFEAT_SKORN`); otherwise the
hero dies in the well. `VIG epi` is the whole ending. Rebuild: `ScriptWorld.Ending.cs` (commands),
`Dialogue/Epilogue.cs` (state), `Dialogue/EpilogueView.cs` (drawing), `TerrainViewer` (GameOver to the menu).
Tests: `tests/Soulbringer.Tests/EpilogueTests.cs`. Coverage: scripting-coverage.md.

## A. The ending vignette (wsoul.s `VIG epi`)

1. `widescreen true`, `freecam`, `camcut epi`, `SetInsideLightRadius 512 0`, `SetOutsideLightRadius 1024 0`
   (only the well stays lit), `playloopedmusic rpg05.wav`.
2. `sglcredit centre 4000 theend` ("THE END"), then `eplog0` ("Epilogue"), 5 s apart.
3. Six portrait pages: `epiloadleft/right`, `epishowleft/right`, `epitext eplogN` (panel.uni), `UUepi`, then
   `epihideleft/right`. Hammer (eplog1, or eplog2 with `f_HAMMER_DEAD`), Will and Emma (eplog3 with `f_WILL_DEAD`, else
   eplog4; in the original a hero who entered the inn during the rat siege and comes back after Bart's defeat gets eplog3
   whatever happened to Will; OB-018 keeps eplog4 for a Will who survived the cellar), Laen Chant and Candice (eplog5), Melissa right-aligned (eplog6), Elric left-aligned (eplog7, eplog8).
4. The hero (`pc5.bin`) and the Harbinger, `playloopedmusic rpg21.wav`, `creditsunpause`, `HideMouse`, 5 s,
   `EpiResetMouseClick`, then `WHILE !CREDITSPAUSED && !CREDITSSKIP`: after the first 250 ms wait and then every nine (2.25 s; `gg_PORT` counts to 8)
   `EpiNextPortLeft` / `EpiNextPortRight` alternately.
5. `creditsreset`, `Fade 100 5` / `UUFade`, the reset block (`widescreen false`, hide both panels, `playmusic 0`,
   `normalcam`, `Restore*LightRadius 0`, `EpiTextHide`, `SglCreditClear`, `ShowMouse`) and `gameover`.

`newhex.s` also uses `sglcredit` and `gameover`: `VIG FuckedUpHorribly` (`ONESEC && mj_DEFEAT_SKORN`), the **bad ending**. A hero
who has struck Skorn down but goes back to the Hex instead of jumping into the well is taken over by him (`Hxeg03`
.. `Hxeg05`, "I, Skorn, am victorious"), then "GAME OVER"; no epilogue. Skorn's taunts (`common.s SkornTaunting`) are the hint.

## B. Commands (script_handler_profile_quest_epilogue_commands 0x5e9d30)

| command | original | semantics |
|---|---|---|
| EpiLoadLeft / EpiLoadRight name | 0x5f5064 / 0x5f5174 | texture slot 0x35 / 0x36 from data/ports: a person's archetype portrait (g_npc_info_list -> archetype +0x1c) or the name itself, the last 4 characters cut |
| EpiShowLeft / EpiHideLeft / EpiShowRight / EpiHideRight | 0x1e786ac / 0x1e786b0 | panel flags, drawn every frame by 0x608950 / 0x6086b0 |
| EpiNextPortLeft / Right | 0x5f4b14 | the next name of the data/ports `*.bin` list (FindFirstFile order, gfx_subtitle_setup 0x672fe0) into that panel; the index 0x1e78678 wraps and is never reset |
| EpiResetMouseClick | 0x1e786b4 = 0 | the subtitle advance key's edge state (wait for release) |
| EpiText id | 0x5f4be4 | the subtitle widget, text from **panel.uni** (`eplog1` ..); the rebuild looked it up in the speech table before |
| GameOver | 0x357dbd0 = 6 | game_run_frame (0x5edbd4): once no vignette pumps frames, misc_reset_camera_fade_state (0x455eb0) unloads the level and runs the front-end menu |
| CreditsPause / CreditsUnpause | credits +0x28 / +0x24 / +0x20 | pause stores the time; unpause adds the paused time to the start |
| CreditsReset / CreditsSpeed n | 0x5f8530 / 0x5f83f4 | reload lang/<l>/<l>_credit.dat: paused, speed 50, start 0 (CreditsSpeed then sets the speed) |
| SglCredit pos ms id [id [id]] | 0x5dfae4 | a caption of 1..3 credit.uni lines: centre, topleft, bottomleft, topright, bottomright; an unknown position does nothing |
| SglCreditClear | 0x5df8c4 | drops the caption |
| HideTeleportNames / ShowTeleportNames | 0x1e786a8 | saved in LASTTELE_START (WorldState.HideTeleportNames); hides the teleport banner (not drawn by the rebuild) |

Queries: `CREDITSPAUSED` (0x5f1500) = credits +0x28; `CREDITSSKIP` (0x5f1540) = the skip key 0x355910c
(`ScriptEngine.Skipping`), the interpreter abort flag 0x100 (`Aborted`) or the '.' run-out 0x2b92004 (`FastSkip`).

## C. The credits roll (0x5e2034, 0x5e09c4)

- credit.dat: pairs of credit.uni ids per row, `*` = none (175 rows in English). Font cred.fnt; line height = max
  extent + the font object's +0x20 (= 1): 36; row pitch = 36 + (int)(36 * 0.2) = 43.
- Row y = row * 43 + screen height - scroll, scroll = (now - start) ms * 0.001 * speed (50): 50 pixels per second.
- A row with two ids: the left one right-aligned ending at w/2 - h/3, the right one left-aligned from w/2 + h/3; one id:
  centred at w/2. Alpha ramps over 5 % of the height at the top and the bottom (0 above y < 0 and below h - line).
- A row's widgets exist while -36 < y <= height; the **last** row losing them pauses the roll with start and paused-at
  0: that is CREDITSPAUSED. In 640x480: (174 * 43 + 480 + 36) / 50 = 160 s.
- The caption: 500 ms fade in and out (0.002), gone after its duration; outside the letterbox positions are scaled by
  0x286/0x300 and 7/8.

The roll is timed in screen pixels, so the original's duration depends on the resolution; the rebuild uses the 640x480
virtual screen.

## D. Camera, sound and world switches

| command | original | rebuild |
|---|---|---|
| FreeCam / NormalCam | 0x6b8130 = 0 / 1 (initially 1, not saved) | `FollowCamera.KeepAboveTerrain`: the follow eye is not lifted above the ground while 0. The rebuild's cam.dat node camera is never lifted |
| CamNLock deg | 0x5f0990 | follow camera orbit yaw goal = deg * 0.0174514433 (gfx_camera_set_orbit_target 0x44e864), skipped in the hold mode 0x3575f9c |
| SamplesOff / SamplesOn | 0x200d524 | no new 3D sound starts (every snd_3d_start_named_sound caller: footsteps, ambience, combat, scripts); playing voices go on. `PlaySession.SamplesOff`, `LevelAudio.SamplesOff` |
| AttachLoopSFXArea wav vol area | ui_queue_named_message 0x61ef3c | an entry of the 64-entry attached table (`PlaySession.AttachedSounds`): each frame the live voice moves to the area point nearest the camera eye goal, else it starts again; a failed start drops the entry (snd_queued_sound_update 0x590ee4). Level loads clear the table (ui_msg_queue_clear 0x67c0f0) |
| PlayLoopSFXPerson / Posid / Area wav where | 0x5beb90 | a looped voice at the person / point / area; an already playing voice of that wav is only moved |
| StopSFX wav | 0x679430 | stops every voice of the wav and removes its attached entries |
| HideMouse / ShowMouse | 0x6b83b8 (any word count) | the in-game pointer is not drawn |
| SetInside/OutsideLightRadius r t | 0x5beb90 | remembers the current radius, eases to r over t (DistanceFade) |
| RestoreInside/OutsideLightRadius t | 0x5beb90 | eases back to the remembered radius (truncated) |
| SetWaterAnimSpeed n | 0x6b86e0 = n * 0.01 | water tile animation speed (`WaterSurface.TileSpeed`); 0.5 again at every level / game load |
| PhotoOn / PhotoOff | 0x2080888 | recorded: arms the original's screenshot key |
| PalFade RPG / BLACK | 0x5eb490 | an empty stub (0x54b094); common.s' PalFade* vignettes use `Fade` |

## E. Original quirks kept

1. The portrait loaders cut the last four characters unconditionally (a name without an extension loses its end; a
   name shorter than four writes the terminator before the buffer and stays whole). Every shipped `epiload*` name
   resolves to a person with a `.bin` portrait or has the extension, so nothing shows.
2. emoors' `fire1`..`fire4` and southsq's `fire` areas have no rectangles: the attached fire loop is placed at the map
   origin, in another terrain region, its start fails and the entry is dropped: those fires are silent. nforest's
   `afire` / `bfire` are not in its areas.dat: nothing is attached.
3. `AttachLoopSFXArea` appears three times in the handler; the first 4-word match is the attached entry, the later
   `snd_3d_start_named_sound_in_region` branch is unreachable.
4. Each `SetInside/OutsideLightRadius` overwrites the remembered radius, so a second one before the restore loses the
   level's radius.
5. The degree scale 0.0174514433 is 0.01 % below pi/180.
6. The EpiNextPort index is global and never reset.
