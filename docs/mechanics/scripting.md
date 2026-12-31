# Script engine (R-script)

The original's level script interpreter and its rebuild (`src/Soulbringer.Game/Scripting`). File format:
docs/formats/scripts.md. Dialogue commands bind to docs/mechanics/dialogue.md.

## A. How the original runs scripts

- **Loading.** `script_load_all_scripts` is dev-only. At game start nothing is loaded; each level load
  (`script_load_map_script_and_enter 0x596d04`) drops every block of the previous map script, appends `<level>.s`, then
  `script_run_map_entry_scripts (0x5f46e0)` runs **the first SETUP block** of the list, then the first VIG named
  **EnteringMap** (common.s) and the first VIG named **TempSetup**. Shared files are appended by `LoadScript` (eriv's
  SETUP runs `LoadScript setup.s` / `RunS InitialSetup`, which loads macros, chars, doors, shops, demo, common, hexstns,
  xp, hcompass). Note the quirk: on later levels `demo.s` is earlier in the list than the new map script, so its
  `TempSetup` would be found first (`demo.s` has one). **A loaded save runs EnteringMap and TempSetup only**
  (`save_read_game_file` 0x598190); the rebuild does the same (formats/savegame.md 6.2, `LoadRunsNoSetupTests`).
- **Trigger pass, once per frame** (`script_update_timers_and_run_triggers 0x58ac70`): the six timer counters add the
  `timeGetTime` delta; each over its period (100/500/1000/5000/10000/60000 ms) sets its pulse and restarts at 0. Then
  every VIG with a condition is tested in list order; a true one runs **to its END** (`script_run_node_frame
  0x618fe0`) before the next is tested; then `game_run_frame(0)`, then the pulses clear. The interpreter `pause` flag
  stops the pass.
- **Blocking commands pump frames.** `Wait n`, `Say`, `UUSay`, `UUComplete`, `UUFade`, `UUCameraComplete`,
  `UUDoorStill`, `getchoice`, `UUEpi` loop `game_run_frame(2)` until done: the world moves, but no other vignette is
  tested meanwhile (so one cutscene runs at a time). Timer time spent meanwhile counts toward the next pass.
- **Time units.** `Wait n`: game time + n * 0.0015 (game time runs 1.5x real, so n = real milliseconds).
  `UUComplete who` times out after 45 game units (30 s); `UUComplete who t` after t * 1.5 (t seconds).
  `Fade a t`: target a %, over t * 33 frames of 30 ms (~t seconds), linear (`gfx_screen_fade_step 0x517c80`).
- **Skip.** Three keys, all read in `input_poll_global_hotkeys 0x58d900` through the key map (0x202f52c + DIK):
  - **Space** (0x202f565) ends the current speech line (`ui_portrait_speech_advance 0x454e34`), nothing else: a walk, a
    clip, `Wait n` or a fade cannot be hurried with it (`UUComplete` gives up after 30 s).
  - **. (period)**, the manual's "Skip entire cut scene" (0x202f560): read every frame while held, only while a
    vignette pumps frames (`0x35767e4 != 0`, i.e. inside a blocking command; not only letterboxed scenes) and no talk
    menu is open (`0x213f444 == 0`). It ends the current speech line (`0x213f46c = 0`) and sets **0x2b92004**, which
    does *not* end waits: the game runs the vignette out as fast as it can. `sys_update_frame_timing 0x589de0` makes
    every frame 4 ticks (`0x355912c = 4`, `g_frame_dt = 4.0`) and adds 0.5 to the game clock (normally 1.5 x the frame
    time); `game_run_frame 0x5edbd4` draws nothing (no scene, HUD, cursor, messages, present); no speech line starts
    (`ui_portrait_speech_start 0x5444ac`, `ui_show_voiced_text_and_wait 0x54ab20`); no new 3D sound starts
    (`snd_3d_start_named_sound 0x5a6f40`) and the listener is not moved (0x593a80); `UUEpi` stops waiting. Sounds
    already playing and the music go on. Every command still executes in order, so flags, awards, items, teleports,
    the fade and the closing `Widescreen FALSE` / camera release all happen exactly as when watched. The flag clears
    as soon as no vignette runs (the next poll with `0x35767e4 == 0`), and at a talk menu: `getchoice`
    (`ui_modal_choice_for_npc 0x54a8c0`) and `UUChosen` (0x5eb490) clear it on entry, so the player still picks and
    the rest of the scene plays normally (another '.' skips it).
  - **, (comma)** (0x202f55f), *dev only*: needs the `keys` console toggle (0x35767e0, which also turns the HUD
    hotkeys off and the debug hotkeys on). It sets `0x355910c` and interpreter flag 0x10: every wait returns at once
    until the vignette ends. `UUComplete`/`EngageAndFace` (`misc_obj_order_toward_named_obj_and_wait 0x5f6dec`,
    `misc_objs_goto_each_other_and_wait 0x5f7028`) return at once and do not even start waiting; `Capture`
    (`vig_mcap_apply_to_named_person 0x5f6328`) does nothing; `Wait`, `Say`/`UUSay`, `UUFade`, `UUCameraComplete`,
    `UUDoorStill`, `UUEpi` end; speech does not start; `getchoice` returns 0 (a talk menu is left). Cleared with the
    vignette (`0x35767e4 == 0`).
  - **Esc** does nothing in a vignette in the original (the HUD hotkeys, Esc's game menu among them, are not polled
    while `0x35767e4` is set).

  The rebuild: Space as the original plus NF-004 (no line up: the current wait jumps to its end); **.** as the
  original (`ScriptWorld.FastSkip`, `StartFastSkip` / `EndFastSkip`; `PlaySession.Update` runs up to 1200 ticks per
  frame, drops sound requests, the engine clock runs `0.5 / 0.18 = 2.78`x against the world, the host suppresses
  drawing so the last frame stays up); **Esc** while letterboxed is the comma skip (`ScriptEngine.Skipping`,
  `ScriptWorld.Skip`; NF-027), with the rebuild's addition that walks, fades and camera moves started before the
  press jump to their ends.
- **Engage toward a person.** `Engage`/`EngageAndFace` with a living person as the target follow that person: the
  goal is re-aimed every tick to the distance short of where the target is now, and the walk ends within it, facing
  it (`ScriptActor.ChaseMover`). The original hands the AI the target's name for a living one (renderer vfn 0x13c in
  `misc_obj_order_toward_named_obj` 0x5f749c) and its map position only for a dead one (vfn 0x140). A fixed goal made
  the hero and Bane cross in blands `EnterTowerOfBlood` (playtest 2026-11-03).
- **Messages.** A 16 x 256-byte queue (`g_misc_strtab`): `PostMsg`, using a character (`i<NAME>`), doors (`od_<door>`),
  level-exit triggers. `MSG-x` in a condition removes the message when it matches.
  A message nothing reads is dropped: the original empties the table every frame no vignette runs
  (`misc_strtab_process_pending_commands` 0x5468d0, re-posting only `i_` names). The rebuild drops what a full
  trigger pass saw and left (`ScriptMessages.EndPass`); posted commands (`t_`, `i_`, `f_` ...) wait for
  `RunPendingCommands`. Keeping them filled the 16 slots with clicks on people with no talk vignette (moon's
  guards and Bloodkin) and every later talk click was lost until a load (playtest 2026-11-03).
- **Commands** go through a chain of handlers; a keyword matches only with its exact word count, else the chain
  falls through; unmatched lines are silently ignored (the error text is built and never printed).
- **Players' input.** `PlayerControl off/on` (0x6b84e8); `Widescreen TRUE/FALSE` (0x357dba4) letterboxes: the HUD
  goes, projection is centred and scaled by 0.9375 (camera.md A10).

## B. Rebuild

| Piece | Class |
|---|---|
| words, blocks | `ScriptWords`, `ScriptFile`, `ScriptBlock`, `ScriptLine` |
| conditions | `ScriptExpr` (precedence parser, same results as the original's depth walk) |
| flags / messages / pulses | `ScriptFlags` (in `WorldState.Flags`, saved with the world), `ScriptMessages`, `ScriptPulses` |
| interpreter + scheduler | `ScriptEngine`: frames (RunS nests), IF/WHILE/SWITCH, suspend on `ScriptWait`, one pass per 60 Hz tick |
| bindings | `ScriptWorld` (IScriptHost) on `PlaySession`; `ScriptActor` (MoveC/MoveCDir/MoveC_1tel/LookAtTurn/Capture), `ScriptCamera` (cam.dat cut/pan) |
| keyword table | `ScriptKeywords.All` (every original keyword, handler, accepted word counts) |

Design differences (all deliberate, behaviour-preserving):
- Waits suspend the vignette instead of nesting frames; the world ticks normally; the trigger pass is skipped while a
  vignette is running and resumes from the next block after it, with that pass's pulses, as in the original.
- Movement keys and mouse turning are locked while any vignette runs or `PlayerControl off`.
- Unbound keywords log once (`script: not implemented: X`), unknown words log once (`unknown command`).
- Character controllers: routed walks (see "Scripted walks" below; noclip while following the route), turns at 4 rad/s, captures
  (`vigmcap.dat` -> `mcap/SPECIAL/<clip>.cc0`) played once in place without root motion.
- Letterbox bars are an eighth of the screen each (original bar size not yet measured).
- **Space fast-forward (rebuild addition, NF-004).** In the original only Esc gets past a non-speech wait, so the eriv ferry
  (`ErivFerryVig`) sat for seconds at a time with nothing Space could do: `UUComplete` on walks and captures (the
  last walk to `pP_END` ~11 s, a blocked walk up to the 30 s timeout), `Wait 3750` / `Wait 5000` after a `QuickSay`
  whose line was already advanced. Now Space while a letterboxed vignette waits and no speech line or menu is up
  calls `ScriptEngine.FastForward`: the current wait jumps to its end state and the vignette goes on that tick
  (`ScriptWait.FastForward`): `UUComplete`/`EngageAndFace` play the person's task and controller out
  (`ScriptWorld.FinishActor`: a walk arrives at its point, `MoveC_1tel` appears at its destination, a turn faces
  its heading, a capture ends with its whole root motion applied, e.g. the ferry jump lands on the jetty), `Wait n`
  ends, fades and camera moves reach their goals, a door finishes moving. Menus (getchoice, shop, hex map) are
  `Interactive` and never fast-forwarded. Walks still running elsewhere carry on as in normal play.
- **Esc skip finishes started tasks.** Besides ending every wait, `ScriptWorld.Skip` finishes the walks, turns and
  clips the running vignette had already started (the persons it directed), the fade and the camera move, so the
  hero is not still walking when control returns; walks issued after the skip jump at once, as before.
- **Watchdog.** A non-interactive wait still open after `ScriptEngine.WatchdogUnits` (180 game units, 2 min real;
  the longest scripted timeout is `UUComplete x 100`, 150 units) is fast-forwarded, ended and logged
  (`script: watchdog: <vig> <wait> ended after N s`), so a vignette can never hang on a walker that never arrives.
- Tests: `VignetteSkipTests` taps Space or Esc (seeded key timings, seeded `rand`) from a new game through the ferry
  and Allis's first talk, the nforest Andrus meeting and Sleep night, and the market1 pub intro, and checks that
  player control returns within a tick budget with the same flags, items, quests, gold, experience, fade target and
  positions (within 3 arrival distances) as a run with no keys; and that a hanging wait is ended by the watchdog.
  Measured: ferry 7644 ticks played, 124-226 with Space (no single wait over 27 ticks), 3-7 with Esc.

### Command coverage

Current, measured coverage (every keyword form and condition the shipped scripts use, implemented / partial /
missing, engine -> script hooks, the quest harness): **docs/mechanics/scripting-coverage.md**, kept honest by
`ScriptCoverageTests`. The per-handler lists below are the original's keyword inventory (bold = bound when this list
was written; the coverage doc is authoritative).

351 distinct keywords in the original; **82 bound** in the rebuild (bold below). Of the 268 keywords the shipped
scripts use, 71 are bound, covering 12064 of 20738 command lines (58 %). The biggest unbound groups: character AI
controllers (`AddControl` 1470 lines, `SwitchOnSightOfPlayer`, `AddFilter`, `Wander` ...), `SwapModel`, `KillC`,
`PlaySFXPerson`, `Stock`, `SetCharSet`, `AwardOb`, `FreezeC`, quest log (`QLAdd`), profiles (`ChangeProfile*`).

### Interpreter (`script_interp_exec_builtin_command 0x5c9b24`): 12 of 13 bound

**LoadScript** `2`, **UnloadScript** `2`, **RunS** `2`, **TryToRunS** `2`, **RunSetup** `1`, **LogOff** `1`, **LogOn** `1`, **pause** `1`, **unpause** `1`, **abort** `1`, **cancelabort** `1`, **stepmode** `2`, rem `*`

### Flags (`script_handler_flag_commands 0x5e9540`): 6 of 6 bound

**Set** `3`, **ClearFlags** `1`, **AddTo** `3`, **Add** `2|3`, **Remove** `2`, **RemoveMany** `2`

### Characters, dialogue, doors, screen (`script_handler_character_dialog_door_commands 0x5eb490`): 32 of 82 bound

ClearPCModel `1`, SetPCModel `2`, ClearCharList `1`, SwapModel `3`, AddHexStone `7`, ActivateHexStone `2`, DoHexStone `2`, **Say** `2|3`, **QuickSay** `2|3`, **UnimportantSay** `2|3`, **UUSay** `1`, **playmusic** `2`, DisableTeleport `2`, EnableTeleport `2`, **EnableMover** `2`, **removec** `2`, **PlaceC** `3|4`, KillC `2`, FreezeC `2`, UnFreezeC `2`, **CanBeHit** `2`, **CannotBeHit** `2`, **Lock** `2`, **UnLock** `2`, AddFilterCompleteOnSightOfPlayer `2`, EngagePoint `4`, Wander `2|4`, WanderNotFar `2|4`, SetWalkType `2|3`, EngageAndFace `3|4`, Engage `3|4`, **Face** `3`, **LookAt** `3`, LookAtFollow `3`, LookAtTurnFollow `3`, **LookAtTurn** `3`, **StopC** `2`, **Capture** `3`, **UUComplete** `2|3`, **Follow** `2|3`, DrawSword `2`, UnDrawSword `2`, MoveCart `3`, spideron `2`, spiderattack `2`, PlaceDove `3`, CircleDove `4`, MoveDove `3`, RemoveDove `2`, makeheld `3`, GetOutHeldOb `2`, AwardOb `4`, LooseOb `3`, Reveal `3`, SetLevelSet `3`, SetCharSet `3`, **IDoorOpen** `2`, **IDoorClosed** `2`, **IDoorLocked** `2`, **RDoorOpen** `2`, **RDoorClosed** `2`, **RDoorLocked** `2`, **UUDoorStill** `2`, SetDoorSpeed `3`, SetDoorSpeedAll `2`, AddDoorKey `3`, NotADoor `2`, **Gold+** `3`, **Gold-** `3`, **getchoice** `2|3`, **addchoice** `3`, **ClearChoices** `1`, **resetChoice** `1`, **SetChoiceToExit** `1`, **Wait** `2`, **PostMsg** `2`, **ClearMessageQueue** `1`, **Widescreen** `2`, hideworld `2`, palset `2`, palfade `2`, **PlayerControl** `2`

### Camera (`script_handler_camera_commands 0x5f0990`): 5 of 8 bound

**CamCut** `1|2|3`, **CamPan** `1|2|3`, CamNLock `2`, FreeCam `1`, NormalCam `1`, **SetCamMoveNormal** `2|1`, **SetCamMoveConstant** `2|1`, **CamCentre** `2`

### World, weather, light, FX, sound, inventory (`script_handler_world_fx_sound_commands 0x5beb90`): 17 of 143 bound

**UpdateWeather** `1`, **CueSnow** `3`, **CueRain** `3`, **CueHail** `3`, **CueWind** `4`, **CueMist** `3`, **CueSand** `3`, **SetWeather** `9`, SetRadius `2`, RestoreRadius `1`, ChangeRadiusNotLighting `2`, SetInsideLightRadius `3`, SetOutsideLightRadius `3`, RestoreInsideLightRadius `2`, RestoreOutsideLightRadius `2`, PleaseSteveDontMessWithTheLightingAfterThisVignette `1`, AwardOb `5`, PostPlayerSetup `*`, IdentifyObject `2`, **SetLiquid** `5`, DeleteObjectsInWorldWithID `2`, DeleteObjectsInBackpackWithID `3|4`, DeleteObjectInWorldWithIDAndDebstr `3`, DeleteObjectInBackpackWithIDAndDebstr `4`, AwardObjToContainerInWorld `6|5|7`, AwardObjToContainerInBackpack `7|6`, SetObjInLeftHand `3`, SetNoObjInLeftHand `2`, PlaySFX `2`, PlaySFXPerson `3`, PlaySFXPosid `3`, PlaySFXArea `3`, PlaySFXObject `3`, PlayLoopSFX `2`, PlayLoopSFXPerson `3`, PlayLoopSFXPosid `3`, PlayLoopSFXArea `3`, PlayLoopSFXObject `3`, AttachSFX `3|2`, AttachSFXPerson `4|3`, AttachSFXPosid `4|3`, AttachSFXArea `4|3`, AttachSFXObject `4|3`, AttachLoopSFX `3|2`, AttachLoopSFXPerson `4|3`, AttachLoopSFXPosid `4|3`, AttachLoopSFXArea `4|3`, AttachLoopSFXObject `4|3`, StopSFX `2`, FadeSFX `2`, NextAreaSFXRandom `1`, GainMP `3`, SubtractHP `3`, NormalDamage `3`, FireDamage `3`, EarthDamage `3`, WaterDamage `3`, AirDamage `3`, SpiritDamage `3`, NormalDamageNA `3`, FireDamageNA `3`, EarthDamageNA `3`, WaterDamageNA `3`, AirDamageNA `3`, SpiritDamageNA `3`, **MakeInvisible** `2`, **MakeVisible** `2`, **AddBigFire** `3`, ClearDamaged `2`, **PlayLoopedMusic** `2`, DrawSword `2`, UnDrawSword `2`, DrawSwordRemember `1`, UnDrawSwordRemember `1`, SpellPanel `2`, ShopPanel `6`, Stock `4`, Restock `4`, DelStock `3`, PlaceBeehive `4|3`, PlaceBFlys `3`, PlaceFFlys `3`, **SwapObj** `3`, **StealAllPlayersEquipmentAndPlaceAt** `2`, **Identify** `2`, **UUCameraComplete** `1`, PhotoOn `1`, PhotoOff `1`, FX_Sprinkle `2`, FX_Teleport `2`, FX_DustSnow `2`, FX_BurnPerson `2`, FX_GreenFire `3|2`, FX_BlueFire `3|2`, FX_YellowFire `2`, FX_CircEffect `4`, FX_BlueFireGlow `2`, FX_RedFireGlow `2`, FX_WhiteFireGlow `2`, FX_LockDoor `2`, FX_BombExplodes `2`, FX_HexStone `2`, FX_Invisible `2`, FX_Visible `2`, FX_Barrow `2`, FX_Obelisk `2`, FX_RainBeetles `1`, FX_StopBeetles `1`, FX_UpgradeSword `1|2`, FX_CARRAN_head_appears `2`, FX_CARRAN_head_explodes `2`, FX_WellOfSouls `2`, DoCartEffects `1`, SlaverStoneEffect `1`, MinerEffect `2`, FreeMinerEffect `2`, FX_WaterFountain `4`, SetWaterType `2`, SetWaterAnimSpeed `2`, DoAction `4`, MessagesOn `1`, MessagesOff `1`, DamageItemInBackpackWithID `4`, FX_SmellyOrb `*`, FX_PrettyOrb `*`, FX_BlueBurn `2`, FX_GreenBurn `2`, FX_YellowBurn `2`, **SetFade** `2`, **Fade** `3`, **UUFade** `1`, PlaceFrog `2`, FX_RevSpiritToPerson `4`, FX_RevSpiritToPosid `4`, FX_SkornDiesInAShowerOfGoreAndMulitcolouredSpiritsAndHisSoulIsSuckedInToTheHeartForever `2`, **FX_Torch** `4`, FX_Lava `3`, FX_Hexstake `2`, SamplesOff `1`, SamplesOn `1`, **CachePortrait** `2`, HideMouse `*`, ShowMouse `*`

### Messages / puzzle FX (`script_handler_message_fx_misc_commands 0x5e9790`): 0 of 17 bound

Message `2|3`, MessageID `2|3`, ClearMessage `1`, Memory `1`, UpdateGame `1`, MessagePumpLongRed `2`, MessagePumpShortRed `2`, MessagePumpLongGreen `2`, MessagePumpShorGreen `2`, FX_YellowFire `3`, FX_PuzzleBurn `2`, FX_PuzzleFreeze `2`, FX_PuzzleManifest `2`, SpiderBite `2`, AggressiveSpider `2`, HexCompass `2`, DestroyHexCompass `2`

### Profiles, quest log, epilogue, credits (`script_handler_profile_quest_epilogue_commands 0x5e9d30`): 7 of 45 bound

**AddCharacter** `3`, ChangeProfile `3`, SetMCap `5`, AddMacroEntry `4|3`, AddMacroEntryLoop `4|3`, **ResetStats** `2`, AwardEP `2`, SetHP `3`, HealCharacter `2`, RememberEP `1`, HideTeleportNames `1`, ShowTeleportNames `1`, QLAdd `4`, QLAddScroll `3`, QLRemove `2`, QLDelete `2`, ChangeProfilePortrait `3`, **ChangeProfileToDestiny** `2`, **ChangeProfileToNotDestiny** `2`, ChangeProfileToIdentified `2`, ChangeProfileToNotIdentified `2`, SetGoodBad `3`, ChangeXP `3`, EpiLoadLeft `2`, EpiLoadRight `2`, EpiShowLeft `1`, EpiHideLeft `1`, EpiShowRight `1`, EpiHideRight `1`, **EpiAlignLeft** `1`, **EpiAlignRight** `1`, **EpiAlignCentre** `1`, **EpiText** `2`, **EpiTextHide** `1`, **UUEpi** `1`, EpiNextPortLeft `1`, EpiNextPortRight `1`, EpiResetMouseClick `1`, GameOver `1`, CreditsPause `1`, CreditsUnpause `1`, CreditsReset `1`, CreditsSpeed `2`, SglCreditClear `1`, SglCredit `4|5|6`

### Character controllers / AI (`script_handler_person_control_commands 0x5c4130`): 4 of 42 bound

**MoveC_1tel** `4|5`, **MoveC** `3|4`, **MoveCDir** `3|4`, GiveSightOfPlayerTo `2`, WanderButAttackOnSight `2`, RestrictedWanderButAttackOnSight `2`, WanderButAttackIfProvoked `2`, RestrictedWanderButAttackIfProvoked `2`, AttackDemoIfProvoked `2`, BrigandControl6 `2`, AttackDemo `3|2`, AttackDemo2 `2`, StaticAttack `2`, MeleeAttack `2`, StaticMeleeAttack `2`, MeleeAttackBlands `2`, StaticMeleeAttackBlands `2`, playchopcapture `2`, delaycontrol `4`, setscriptflagcontrol `3`, placekraken `3`, makecorpse `2`, waituntildamaged `2`, synchronizewith `3`, notificationcontrol `3`, runawayfrom `3`, wanderinrectangle `*`, tostancecontrol `*`, toscriptstancecontrol `*`, captureinscriptstance `*`, **capture** `*`, tcapture `*`, tdcapture `*`, addfilter `>=3|*`, addcontrol `>=3`, pushcontrol `*`, popcontrol `*`, switchonsightofplayer `>=3`, switchonscriptflag `*`, filter `>=4`, sequenceloops `*`, sequencerandomlyselects `*`

### Scripted walks (MoveC, MoveCDir, MoveC_1tel)

`MoveC_1tel person RECORD point` (`ai_assign_named_scene_record_to_person 0x5ca430` -> ai.dll interface slot +0xfc
`ai_replace_object_ref_with_named_resource_owner ai 0x10004840`) builds a staged go-to (`ai 0x10023e30`): while the
stage index is below the record count the person walks to the teleport record; the last stage walks to the named
point and takes its heading (`ai_goal_create_point_obj ai 0x10023d40`, done only at the last stage, `ai 0x10023ee0`).
So for an `m_` tele record the person comes out at the record's destination (`TelePoints.ArrivalPoint`) and walks on
from there to the point; MeetJake (jake.s) waits on `INAREA-p-justinside` for exactly that walk. A record without an
`m_` destination still appears at the point. The cutscene skip puts the person at the point.

Through a `t_` level exit (the point is on the other level) the person leaves the level in the exit rectangle:
`misc_rect_records_run_triggers_for_objs_inside` (0x6804d0) -> `obj_destroy_if_in_rect` (0x54912c, if ai vfn +0x344
agrees and the person is alive) -> `obj_send_to_limbo_at_rect` (0x5491d8: the GameObj copy goes to the exit level's
slot) and `obj_destroy`. Rebuild: `PlaySession.SendPersonToLevel` (the files' record moves too,
`OriginalSave.SendToLevel`). `AddControl person MoveC_1tel record point` is the same walk as a controller of the
sequence (`TeleMoveControl`; the sub-command is built on the empty slot by `script_execute_sub_command` 0x5cb610).
Both take an optional last word `run` (blood.s, diamond.s: the freed farmers run home); without it the person walks.
faith.s StartBartsAssault ends Allis's two EngagePoints with it; until 2026-12-06 the rebuild dropped the line and
Allis stood outside Elric's house after the siege (`PersonLeavesByExitTests`).

The script names only the destination (e.g. `MoveC_1tel ALLIS ER_ALLIS_HUT_OUT pALLIS_IN_HUT`, no waypoint
lists exist in the `.s` scripts). The original hands it to an ai.dll go-to task (kind 41) which plans a route on its
first step and follows it, revalidating it on later steps (movement.md A3; `ai_task_plan_path_to_goal_cell
0x10020a40` -> `ai_nav_plan_path_to_goal 0x1001f670`, `ai_task_step_revalidate_path 0x10020470`). The planner
searches a visibility graph over the level's obstacle vertices (`pathfind.tyy/.tyz`, loaded or, if missing, built
from the map on level load: `ai_pathfind_load_or_build_for_map 0x10003d30`, `ai_pathfind_build_vertex_edges
0x10033680`, edges tested with `ai_path_segment_blocked 0x10032e60`). A blocked start or goal is moved to a nearby
free point; two-point paths shorter than sqrt(8) are dropped.

Rebuild (`Soulbringer.Physics.PathPlanner`, `ScriptActor.Route`): when the straight line is blocked, an A* over a
48-unit grid of free circle positions (the actor's radius against `CollisionWorld`: terrain cells, `.col` shapes)
within 1536 units around start and goal, then string pulling; the walker heads for each waypoint in turn
(passed within 24 units). No route found: straight line, as before. `pathfind.tyy` itself is not read yet (format
unspecified; research task 18). Characters also block each other: movement.md A7b.
A circle centred exactly on a shape's outline counts as overlapping (`CollisionWorld.PushOutPolygon`): blocked terrain
cells are separate 256-unit squares sharing edges, and the planner's 48-unit grid lands on those seams every 768 units;
treating on-edge as free let the route thread a seam straight through Allis's house (cells 60..64 x 11..14, door gap at
ER_ALLIS_HUT_OUT on its west wall). Now the route runs along the south wall and up the west side to the door
(`PathPlannerTests`; shots `build/shots/allis_route/overhead_sheet.png`, `game_walk_sheet.png`).

## C. The ferry arrival (eriv, new game)

1. Level load: eriv.s SETUP — `Add gd_RUN_STARTUP`, `LoadScript setup.s` / `RunS InitialSetup` (characters, doors,
   shops, hex stones, XP: mostly unbound), `Add gg_PLAY_INTRO`, `PlaceC P pP_START` (on the ferry), `PlaceC ALLIS
   pALLIS_START`, brigand/spider placement (not in the rebuild yet). common.s EnteringMap. eriv TempSetup:
   `AddBigFire 1416 2712` (Allis's hearth), `SetLiquid`, `RunS AndrusWeather`, `Set gd_WIND_TYPE 1`, `RunS CueWeather`
   (all channels 0, `RunS WeatherControl`, `UpdateWeather`); WeatherControl then fires every TENSEC (`RAND-8` snow).
2. First tick: `ErivFerryVig` (`!gd_PLAYED_INTRO && gg_PLAY_INTRO`): letterbox, black, `camcut pos100`, Allis
   "Wake up, sir!" (ah0001), fade up over 3 s, music Rpg11.wav, the hero turns to Allis: "...strangest dream..."
   (Hx0001), walks to pP_POINT, snow (`CueSnow 4 50`), points (cM_POINT) "Is this it, ferryman?", Allis nods "Aye, sir:
   Madrigal.", Allis jumps to the jetty, the hero follows (cM_V1_STRIDE_JETTY3_JUMP), both walk to pP_TALK/pALLIS_TALK,
   slow pan to `chat` (constant 5 units/tick), the jetty conversation (Hx0004 .. ah004d: Andrus, Kalaran, two coins
   (Gold- 1 twice, cM_TOSS_GENTLE / cM_TIP_HAT), the map, `camcut jetty04`, the key to his shack), `QLAdd` x2,
   `camcut p 90`, PlayerControl off, the hero walks to pP_END while Allis walks to his hut and vanishes inside
   (`MoveC_1tel`), Allis's door closes and locks, letterbox off, control back; `gd_WEATHER_TYPE 0`, `gd_WIND_TYPE 1`.

Shots: `SB_GAME_DIR=... SB_NO_AUDIO=1 dotnet run --project src/Soulbringer.Host -- eriv --menu game --script "_:110"
--shots build/shots/script`.

## D. Open

- Unbound commands and queries: scripting-coverage.md C5 (AI controllers, models, most FX, epilogue / credits).
- Only one NPC slot (the level's first scripted character, Allis); other characters' `PlaceC` are logged.
- Root motion of captures (the jetty jump) and path finding.
- Letterbox bar size; key-map indices of the speech / skip keys.
- Flags are in `WorldState.Flags` but `WorldState.Write` does not serialise them yet (save work).
