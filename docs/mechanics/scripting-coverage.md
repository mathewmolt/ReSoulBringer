# Script coverage (original data vs. the rebuild)

What the shipped level scripts (`data/script/*.s`, 69 files) use, and what of it the rebuild implements. The
measurement is code, not a hand list: `Soulbringer.Scripting.ScriptCoverage` scans every command line and every
condition atom; `tests/Soulbringer.Tests/ScriptCoverageTests` compares them with the bound command table
(`ScriptEngine.Commands`, filled by `ScriptEngine` and `ScriptWorld.Bind`) and the answered queries
(`ScriptEngine.EngineAtoms`, `ScriptWorld.Queries`). Interpreter and scheduling: scripting.md. Format: formats/scripts.md.

## A. Rules that keep gaps visible

- **Every used command form (keyword + word count) is bound or listed.** `EveryUsedCommandIsBoundOrDeferred` fails
  on any command line of any shipped script whose keyword / word count has no bound handler and is not in
  `ScriptCoverage.Deferred` (missing, with what is missing) or `ScriptCoverage.NotKeywords` (words ignored by the rebuild; original-ignore attribution unverified).
- **Every used condition kind is answered or listed.** `EveryUsedConditionIsImplementedOrDeferred` does the same
  for the atoms of VIG triggers and IF / WHILE lines (`ISDEAD-`, `INAREA-`, `MENUEXIT`, `flag=` ...).
- **The lists stay honest.** `DeferredListHasNoImplementedEntries` fails when a listed keyword has since been bound
  for every word count it is used with, or a `ScriptCoverage.Partial` entry is not bound.
- `WriteCoverageTable` writes `build/script_coverage.tsv` (kind, name, words, uses, status, group, files); the
  tables below are generated from it.
- At run time unbound keywords still log once (`script: not implemented: X`), unknown queries too
  (`script: query not implemented: X-`).

## B. Summary

Command lines inside SETUP / VIG blocks of all shipped scripts:

| status | keyword forms (name/words) | command lines | share |
|---|---|---|---|
| implemented | 195 | 11894 | 57 % |
| partial | 81 | 8646 | 42 % |
| missing | 29 | 174 | 1 % |
| ignored by rebuild (original attribution unverified) | 5 | 24 | 0 % |
| **total** | 310 | 20738 | |

(2026-10-27, build/script_coverage.tsv; before the person / object and puzzle / kraken batches: 144 / 72 / 89 / 5 forms, 11393 /
8447 / 874 / 24 lines.)
(2026-12-06: DoAction 4, 4 lines, moved from missing to implemented; the table above is not regenerated.)
(2026-12-07: CueRain / CueHail / CueMist / CueSand, 4 forms, 37 lines, moved from partial to implemented (weather channels 2..5, atmosphere.md); the table above is not regenerated.)
(2026-12-07: AwardObjToContainerInBackpack 7, 12 lines, moved from missing to implemented, inv_person_add_new_item_to_container 0x539d0c; the table above is not regenerated.)
(2026-12-07: the script story effects and fauna, 22 forms, 76 lines (FX_SkornDies..., FX_RevSpiritToPerson / ToPosid, FX_WellOfSouls,
FX_UpgradeSword 1 / 2, FX_Teleport, FX_HexStone, FX_RainBeetles, FX_BombExplodes, FX_CircEffect, FX_DustSnow, FX_SmellyOrb,
FX_PrettyOrb, FX_WaterFountain, MinerEffect, FreeMinerEffect, SlaverStoneEffect, PlaceBeehive, PlaceFFlys, PlaceBFlys,
PlaceFrog), moved from missing to implemented (section C9, script-fx.md); the table above is not regenerated.)
(2026-12-29: MakeHeld 3, 3 lines, moved from missing to implemented, inv_make_held_item 0x542088; the table above is not regenerated.)

FX_Puzzle*, FX_LockDoor, the elemental *Damage commands and OBJINAREA- are in docs/mechanics/puzzle-fx.md; PlaceKraken (partial) in docs/mechanics/kraken.md.

Conditions: 36 atom kinds used; 32 implemented, 4 partial, 0 missing ().
People and their ai.dll controllers (PlaceC for every person, AddControl, sequences, switches, filters, Wander): person-control.md.

The eriv chain (eriv.s and what its SETUP loads: setup, chars, doors, shops, macros, hexstns, xp, hcompass, common)
has no unbound line left on the ferry / Allis / brigand / spider / bell paths. Its remaining missing commands belong
to people the rebuild does not place yet (Hammer's forge actions, Laen's guards, the mad farmer:
chapters after the Andrus night), SetMCap (skeletons' rise captures), common.s's model-test
`swapmodel` vignette. The recognized lighting no-op is implemented.

## C. Engine -> script hooks

Many original events post names into the 16-slot message table (`g_misc_strtab`, read by `MSG-x`)
or set flags for polled queries. Others directly run VIGs: level-up, successful QLRemove and capture/action
`g_` tags. Binding coverage below does not establish exact semantic parity.

Timers (0x58ac70) use strict `>100/500/1000/5000/10000/60000` ms boundaries, reset elapsed counters
to zero (discarding excess), run the trigger pass, then clear pulse flags. `ScriptPulses` matches these rules.

| hook | original | what scripts see | rebuild |
|---|---|---|---|
| level load | `script_load_map_script_and_enter` 0x596d04, `script_run_map_entry_scripts` 0x5f46e0 | first SETUP, VIG EnteringMap, VIG TempSetup | implemented (`ScriptEngine.EnterMap`) |
| trigger pass, timers | `script_update_timers_and_run_triggers` 0x58ac70 | ONESEC .. ONEMIN pulses; every triggered VIG tested | implemented (`ScriptEngine.Tick`, `ScriptPulses`) |
| click a person | `ui_handle_world_mouse_click` 0x58a820 (cursor mode 5) | its name ("ALLIS"; matching consumes the message; query may skip any first character, not only i) | implemented (`Interactor.Use` posts "iALLIS") |
| use a door that is not open | `door_activate_by_name` 0x48b784 -> `misc_strtab_add_unique` 0x48e6a4 | except state-0/unflagged early return: "od_<door>" (prefix 0x367dec4; wsoul `JumpIntoTheWell`: MSG-od_dWELL, manorint `ConfrontCrux`: MSG-od_dMEETING) | **added** (`DoorSet.Activate(PlaySession, ...)`, also after a key unlocks it) |
| object / zone commands | `script_zone_cmd_dispatch` 0x544d28, `misc_strtab_process_pending_commands` 0x5468d0 | `i_X` posts X; `t_`/`m_` travel; `f_`/`r_`/`x_` object use; `p_` door activation / `u_` unlock then activation; `o_`, `b_` | i, t, m, f, r, x implemented (`ScriptWorld.RunPendingCommands`); u by `KeyUse`; p, o, b logged |
| tele / rect triggers | `misc_rect_records_run_triggers_for_objs_inside` 0x6804d0 | the same prefixes for objects inside tele.dat rects | the hero only (`TelePoints`) |
| player in an `i_` area | `misc_strtab_add_player_regions_kind_i` 0x6890d0 | the area name after `i_`, every frame | not needed: no shipped areas.dat has an `i_` area |
| person death | `combat_apply_hp_delta_to_obj` 0x45e1ac (hp <= 0); nothing posted | `ISDEAD-name` (polled) | implemented (C2) |
| person hit | object flag 1 | `DAMAGED-name`; `ClearDamaged` | **added** |
| controller done | ai.dll SetScriptFlagControl, `FILTER ... setscriptflagcontrol` | a flag (gg_BrigSeesPlayer, gg_RUNG_ALLIS_BELL) | implemented: every person's controller slot (person-control.md) |
| capture notify | `TDCapture ... notifies n VIG`: game 0x5c4130/0x5c95f0, ai 0x10053b90/0x1004f1e0, game 0x530b10/0x535af0 | runs that VIG (AllisBellRing) | implemented (`ScriptWorld.TickNotifies`) |
| item gained / carried | nothing posted | `POS-P-item`, `ISEQUIPED-P-item` (polled) | implemented |
| level up | `player_award_xp_and_level_up` 0x5177e4 | directly runs kind-3 VIG CompleteQuest only if activation sound is not already playing and the node exists | implemented (`RunCompleteQuest`, sound gate included) |
| successful QLRemove | 0x5e9d30 | directly runs CompleteQuest with the same activation-sound gate | **added** (`CmdQLRemove` -> `RunCompleteQuest`) |
| hero in an area | nothing posted | `INAREA-P-area` (polled, areas.dat) | **added** |
| item info screen opens | `ui_show_item_read_screen` 0x62fe14 -> `script_run_named_script` 0x5f483c (kind 3, forced) | template `contract` runs VIG ReadAboutContract, `flutescroll` runs ReadAboutFlute (common.s), every opening, not while trading | **added** (`ReadScreen.Open` via `InventoryScreen.InfoOpened`) |
| flute played | flute handlers 0x403b70..0x403c00 (actions 61..64) at the Special clip's release | "FLUTE1".."FLUTE4" (well.s FluteTune_1..4; MSG-iFLUTEn matches by the first-letter skip) | **added** (`CombatSystem.ReleaseFlute`, hud-actions.md A3) |
| scroll read | quest-scroll handlers 0x403c30 / 0x403ca0 / 0x403d00 | flag gg_TELEPORT_TALEN; "MORTAN_TEL_SCROLL"; "BART_SCROLL_ON_FAITHSTONE" | implemented (`CombatSystem.ReleaseScroll`, scrolls.md) |
| messages off / on | 0x6b80e8, read by `ui_post_message_by_key` and its siblings | MessagesOff / MessagesOn | **added** (`MessageQueue.Muted`) |

### C2. Conditions

| condition | uses | status | original | note |
|---|---|---|---|---|
| `flag` | 2008 | implemented | 0x675690 |  |
| `ISDEAD-` | 474 | implemented | 0x5f1370 |  |
| `MSG-` | 311 | implemented | 0x5f0e90 |  |
| `flag=` | 266 | implemented | 0x5f1590 |  |
| `INAREA-` | 209 | implemented | 0x5f1140 |  |
| `ONESEC` | 137 | implemented | 0x5f1440 |  |
| `POS-` | 124 | implemented | 0x5f0d20 |  |
| `DAMAGED-` | 102 | implemented | 0x5f2940 |  |
| `FIVESEC` | 100 | implemented | 0x5f14c0 |  |
| `ISINSHOP-` | 85 | implemented | 0x5f2dc0 |  |
| `ONMAP-` | 83 | implemented | 0x5f1af0 |  |
| `INCOMBAT-` | 71 | partial | 0x5f2a00 | the rebuild's attack AI state |
| `MENUEXIT` | 61 | implemented | 0x6756c0 |  |
| `THISLEVEL-` | 54 | implemented | 0x5f2350 |  |
| `CC-` | 39 | partial | 0x5f1060 | true while the person's controller has not completed (person-control.md B) |
| `DISTFROM-` | 38 | partial | 0x5f2680 | verified scale 32; original shifts each ushort coordinate >>5; rebuild still uses raw float distance |
| `HALFSEC` | 32 | implemented | 0x5f1460 |  |
| `LANG-` | 32 | partial | 0x5f2430 | English only |
| `TENSEC` | 31 | implemented | 0x5f14a0 |  |
| `flag>` | 21 | implemented | 0x5f16d0 |  |
| `HSACTIVE-` | 16 | implemented | 0x5f2cb0 |  |
| `flag<` | 13 | implemented | 0x5f1810 |  |
| `OBJINAREA-` | 11 | done | 0x5f1ca0 | an item of the template lying on the current level inside the area (docs/mechanics/puzzle-fx.md) |
| `SPEAKING` | 10 | implemented | 0x5f1520 |  |
| `ISEQUIPED-` | 6 | implemented | 0x5c34d0 | equipment slots or the drawn weapon (+0x178, 0x581ec8): well.s upgrades the Messenger held in hand |
| `ONEMIN` | 6 | implemented | 0x5f14e0 |  |
| `HPLESSTHAN-` | 5 | implemented | 0x5f2af0 |  |
| `CARTINAREA-` | 4 | implemented | 0x5f1f30 | zero-based live cart position in the named area (minecarts.md) |
| `TENTHSEC` | 4 | implemented | 0x5f1480 |  |
| `DOORSTILL-` | 3 | implemented | 0x5f1950 |  |
| `FLYING-` | 3 | implemented | 0x5f12b0 | the dove is in its fly-to-target state (doves.md B) |
| `AFFORD-` | 2 | implemented | 0x5f1a10 |  |
| `EPCHANGED` | 2 | implemented | 0x5f2ac0 |  |
| `CREDITSPAUSED` | 1 | implemented | 0x5f1500 | the credits roll is paused or over (epilogue.md) |
| `CREDITSSKIP` | 1 | implemented | 0x5f1540 | skip key, abort flag or the '.' run-out (epilogue.md) |
| `GOTORE-` | 1 | implemented | 0x5f1bc0 | the hero carries at least n `diingot` |

Engine-side atoms (`MSG-`, timers, `THISLEVEL-`, flags) are answered in `ScriptEngine.Atom`, the rest in
`ScriptWorld.Query`. `ISDEAD-` follows `objmgr_person_name_not_alive` (0x5f6d64): true when **no living person of
that name** is in the level, so also for one never placed or removed. `ONMAP-` = a person of that name is in the
level; `CC-` = controller slot +0x130 empty, or not alive (not all three slots) (0x5f1060); `MENUEXIT` = CHOICE is 0 (0x6756c0 reads 0x213f3d4).

### C3. Commands: implemented

Handlers (`ScriptKeywords`): Interpreter 0x5c9b24, Flags 0x5e9540, MessageFx 0x5e9790, ProfileQuest 0x5e9d30,
CharacterDialogDoor 0x5eb490, Camera 0x5f0990, WorldFxSound 0x5beb90, PersonControl 0x5c4130. The last column marks
forms used by the eriv chain.

| keyword | words | lines | handler | used in | eriv chain |
|---|---|---|---|---|---|
| ActivateHexStone | 2 | 35 | 0x5eb490 | hexstns, lilith, talen | yes |
| Add | 2 | 1202 | 0x5e9540 | altomb4, ash, barrowex, barrowin, blands, blood +58 | yes |
| Add | 3 | 1 | 0x5e9540 | eriv | yes |
| AddBigFire | 3 | 63 | 0x5beb90 | ash, dhex1, emoors, eriv, extras, gthor +12 | yes |
| AddChoice | 3 | 395 | 0x5eb490 | ash, constep, efens, eriv, faith, faith1 +17 | yes |
| AddDoorKey | 3 | 11 | 0x5eb490 | doors | yes |
| AddHexStone | 7 | 15 | 0x5eb490 | hexstns | yes |
| AddTo | 3 | 141 | 0x5e9540 | barrowin, blands, common, diamond, emoors, faith +14 | yes |
| AwardEP | 2 | 154 | 0x5e9d30 | altomb4, ash, barrowin, blands, blood, constep +34 | yes |
| AwardOb | 4 | 179 | 0x5eb490 | altomb4, ash, common, demo, diamond, efens +22 | yes |
| AwardOb | 5 | 9 | 0x5eb490 | demo, ravcar |  |
| AwardObjToContainerInBackpack | 7 | 12 | 0x5beb90 | demo, emoors |  |
| MakeHeld | 3 | 3 | 0x5eb490 | faith, faith1, well |  |
| CachePortrait | 2 | 144 | 0x5beb90 | altomb4, ash, barrowin, blands, blood, constep +39 | yes |
| CamCentre | 2 | 1 | 0x5f0990 | eriv | yes |
| camcut | 2 | 210 | 0x5f0990 | altomb4, ash, barrowin, blands, blood, dhex2 +37 | yes |
| camcut | 3 | 8 | 0x5f0990 | blands, eriv, jake, manorext, monex, ravint1 +1 | yes |
| CamNLock | 2 | 19 | 0x5f0990 | altomb4, blands, blood, emoors, faith, guild +4 |  |
| campan | 2 | 134 | 0x5f0990 | altomb4, ash, barrowin, blands, blood, diamond +33 | yes |
| CanBeHit | 2 | 2 | 0x5eb490 | efens, talen | ai body +0x30 bit 2 cleared (ai slot +0xc8) |
| CannotBeHit | 2 | 3 | 0x5eb490 | efens, gthor, talen | ai body +0x30 bit 2 set (ai slot +0xc4): melee hit query skips the body |
| Capture | 3 | 497 | 0x5eb490 | altomb4, ash, barrowin, blands, blood, common +40 | yes |
| ChangeProfilePortrait | 3 | 5 | 0x5e9d30 | eriv, lilith, shadpass, thard, tpalace | yes |
| ChangeProfileToIdentified | 2 | 75 | 0x5e9d30 | altomb4, ash, barrowin, constep, demo, dhex2 +27 | yes |
| CircleDove | 4 | 1 | 0x5eb490 | obelisk |  |
| ClearChoices | 1 | 65 | 0x5eb490 | ash, constep, efens, eriv, faith, faith1 +17 | yes |
| ClearDamaged | 2 | 20 | 0x5beb90 | dhex2, emoors, eriv, lilith, nforest, rainbow +2 | yes |
| ClearFlags | 1 | 106 | 0x5e9540 | demo |  |
| creditsreset | 1 | 1 | 0x5e9d30 | wsoul |  |
| creditsunpause | 1 | 1 | 0x5e9d30 | wsoul |  |
| CueHail | 3 | 1 | 0x5beb90 | common | yes |
| CueMist | 3 | 17 | 0x5beb90 | common | yes |
| CueRain | 3 | 17 | 0x5beb90 | common | yes |
| CueSand | 3 | 2 | 0x5beb90 | common | yes |
| CueSnow | 3 | 19 | 0x5beb90 | common, eriv, nforest | yes |
| CueWind | 4 | 160 | 0x5beb90 | common | yes |
| DeleteObjectsInBackPackWithID | 3 | 58 | 0x5beb90 | altomb4, common, demo, emoors, eriv, faith +10 | yes |
| DeleteObjectsInWorldWithID | 2 | 8 | 0x5beb90 | blood, common, diamond, guild, jake, nforest +1 | yes |
| DelStock | 3 | 105 | 0x5beb90 | demo, eriv, faith, newhex, shadow1, tortoise | yes |
| DestroyHexCompass | 2 | 5 | 0x5e9790 | barrowin, diamond, guild, stemple, stemptop | |
| DisableTeleport | 2 | 36 | 0x5eb490 | barrowin, dhex2, efens, emerald, faith, gthor +16 |  |
| DoAction | 4 | 4 | 0x5beb90 | faith, gthor | spells 330..332 cast by one person at another (section C8) |
| DoHexStone | 2 | 15 | 0x5eb490 | hexstns | yes |
| DrawSwordRemember | 1 | 10 | 0x5beb90 | altomb4, ash, diamond, efens, jake, moon +4 |  |
| EnableMover | 2 | 1 | 0x5eb490 | barrowin | same misc_rect_record_mark_tx_by_name as EnableTeleport |
| EnableTeleport | 2 | 6 | 0x5eb490 | dhex2, stemptop, wsoul1 |  |
| EpiAlignLeft | 1 | 1 | 0x5e9d30 | wsoul |  |
| EpiAlignRight | 1 | 1 | 0x5e9d30 | wsoul |  |
| epihideleft | 1 | 6 | 0x5e9d30 | wsoul |  |
| epihideright | 1 | 6 | 0x5e9d30 | wsoul |  |
| epiloadleft | 2 | 5 | 0x5e9d30 | wsoul |  |
| epiloadright | 2 | 5 | 0x5e9d30 | wsoul |  |
| EpiNextPortLeft | 1 | 1 | 0x5e9d30 | wsoul |  |
| EpiNextPortRight | 1 | 1 | 0x5e9d30 | wsoul |  |
| EpiResetMouseClick | 1 | 1 | 0x5e9d30 | wsoul |  |
| epishowleft | 1 | 5 | 0x5e9d30 | wsoul |  |
| epishowright | 1 | 5 | 0x5e9d30 | wsoul |  |
| epitext | 2 | 8 | 0x5e9d30 | wsoul |  |
| EpiTextHide | 1 | 1 | 0x5e9d30 | wsoul |  |
| Face | 3 | 7 | 0x5eb490 | manorext, manorint, market, market1, nforest, ravint1 +1 |  |
| Fade | 3 | 7 | 0x5beb90 | common, eriv, lilith, wsoul | yes |
| freecam | 1 | 54 | 0x5f0990 | altomb4, ash, barrowin, blood, diamond, dune +23 |  |
| FX_Invisible | 2 | 27 | 0x5beb90 | altomb4, barrowin, common, hexstns, manorint, ravint1 +2 | yes |
| FX_Torch | 4 | 176 | 0x5beb90 | dhex1, dhex2, gthor, hadesrim, manorint, moon +4 |  |
| FX_Visible | 2 | 10 | 0x5beb90 | barrowin, hexstns, manorint, rainbow, ravint1, stemple +2 | yes |
| GainMP | 3 | 15 | 0x5beb90 | hexstns | yes |
| gameover | 1 | 2 | 0x5e9d30 | newhex, wsoul |  |
| GetChoice | 2 | 57 | 0x5eb490 | ash, constep, efens, eriv, faith, faith1 +16 | yes |
| GetChoice | 3 | 8 | 0x5eb490 | faith, market1, moon, shadow, tortoise, well |  |
| Gold+ | 3 | 13 | 0x5eb490 | demo, faith, faith1, southsq, thard |  |
| Gold- | 3 | 3 | 0x5eb490 | eriv, nforest | yes |
| HealCharacter | 2 | 2 | 0x5e9d30 | moon, nforest |  |
| HexCompass | 2 | 131 | 0x5e9790 | hcompass | yes (compass.md) |
| HideMouse | 1 | 1 | 0x5beb90 | wsoul |  |
| Identify | 2 | 1 | 0x5beb90 | tortoise | no effect (inv_player_touch_item_by_name 0x5812e4 ORs 0 into the flags) |
| IdentifyObject | 2 | 1 | 0x5beb90 | nforest |  |
| IDoorClosed | 2 | 86 | 0x5eb490 | blands, blood, dhex1, diamond, doors, eriv +6 | yes |
| IDoorLocked | 2 | 85 | 0x5eb490 | blood, diamond, doors, eriv, faith, jake +8 | yes |
| IDoorOpen | 2 | 70 | 0x5eb490 | ash, barrowin, blood, demo, diamond, doors +8 | yes |
| LoadScript | 2 | 10 | 0x5c9b24 | eriv, setup | yes |
| logoff | 1 | 10 | 0x5c9b24 | barrowin, common, diamond, emoors, wsoul | yes |
| logon | 1 | 10 | 0x5c9b24 | barrowin, common, diamond, emoors, wsoul | yes |
| LookAt | 3 | 19 | 0x5eb490 | market1, newshad, southsq |  |
| LookAtTurn | 3 | 158 | 0x5eb490 | altomb4, ash, barrowin, blands, blood, efens +24 | yes |
| MakeVisible | 2 | 1 | 0x5beb90 | talen | clears GameObj +0xa8 bit 1 |
| MessagePumpLongGreen | 2 | 3 | 0x5e9790 | moon, nforest, talen |  |
| MessagesOff | 1 | 58 | 0x5beb90 | common, demo, eriv, faith, faith1, market +8 | yes |
| MessagesOn | 1 | 58 | 0x5beb90 | common, demo, eriv, faith, faith1, market +8 | yes |
| MoveC_1tel | 4 | 27 | 0x5c4130 | barrowin, blood, eriv, faith, jake, market +2 | yes |
| MoveC_1Tel | 5 | 10 | 0x5c4130 | blood, diamond |  |
| MoveCDir | 3 | 292 | 0x5c4130 | altomb4, barrowin, blands, blood, constep, diamond +31 | yes |
| MoveCDir | 4 | 6 | 0x5c4130 | dhex2, diamond, gthor, nforest |  |
| MoveDove | 3 | 12 | 0x5eb490 | emoors, obelisk |  |
| normalcam | 1 | 32 | 0x5f0990 | altomb4, ash, barrowin, blood, efens, emoors +15 |  |
| PalFade | 2 | 1 | 0x5eb490 | demo |  |
| PlayerControl | 2 | 12 | 0x5eb490 | common, constep, diamond, eriv, faith, hexstns | yes |
| playloopedmusic | 2 | 12 | 0x5beb90 | blands, blood, dhex2, gthor, hadesrim, newhex +1 |  |
| PlayLoopSFXArea | 3 | 1 | 0x5beb90 | diamond |  |
| PlayLoopSFXPerson | 3 | 1 | 0x5beb90 | guild |  |
| PlayLoopSFXPosid | 3 | 1 | 0x5beb90 | faith |  |
| PlayMusic | 2 | 42 | 0x5eb490 | altomb4, barrowex, barrowin, blood, emerald, eriv +21 | yes |
| PleaseSteveDontMessWithTheLightingAfterThisVignette | 1 | 4 | 0x5beb90 | common, faith, hexstns | original recognized no-op |
| PostMsg | 2 | 144 | 0x5eb490 | altomb4, barrowin, blands, blood, common, constep +14 | yes |
| QLAdd | 4 | 101 | 0x5e9d30 | ash, blood, common, eriv, extras, faith +18 | yes |
| QLDelete | 2 | 5 | 0x5e9d30 | faith, faith1, market1, nforest |  |
| QLRemove | 2 | 60 | 0x5e9d30 | ash, blood, efens, eriv, faith, faith1 +20 | yes |
| QuickSay | 2 | 130 | 0x5eb490 | ash, barrowin, blands, blood, common, efens +22 | yes |
| QuickSay | 3 | 68 | 0x5eb490 | barrowin, blands, blood, diamond, efens, emoors +12 | yes |
| RDoorClosed | 2 | 4 | 0x5eb490 | blood, eriv, mine, nforest | yes |
| RDoorLocked | 2 | 4 | 0x5eb490 | barrowin, blood |  |
| RDoorOpen | 2 | 18 | 0x5eb490 | barrowin, blands, blood, dhex1, diamond, emoors +4 |  |
| RememberEP | 1 | 1 | 0x5e9d30 | newhex |  |
| Remove | 2 | 454 | 0x5e9540 | altomb4, ash, barrowin, blands, blood, chars +48 | yes |
| RemoveC | 2 | 358 | 0x5eb490 | barrowex, barrowin, blands, blood, constep, demo +34 | yes |
| RemoveDove | 2 | 6 | 0x5eb490 | emoors, obelisk |  |
| ResetChoice | 1 | 63 | 0x5eb490 | ash, constep, efens, eriv, faith, faith1 +17 | yes |
| ReStock | 4 | 4 | 0x5beb90 | eriv | yes |
| RestoreInsideLightRadius | 2 | 3 | 0x5beb90 | faith, newhex, wsoul |  |
| RestoreOutsideLightRadius | 2 | 3 | 0x5beb90 | faith, newhex, wsoul |  |
| Reveal | 3 | 16 | 0x5eb490 | jake, newhex, nforest, tortoise |  |
| RunS | 2 | 372 | 0x5c9b24 | ash, barrowex, barrowin, blands, blood, chars +48 | yes |
| SamplesOff | 1 | 11 | 0x5beb90 | barrowin, blood, constep, manorint, ravcar, ravint1 +1 |  |
| SamplesOn | 1 | 11 | 0x5beb90 | barrowin, blood, constep, manorint, ravcar, ravint1 +1 |  |
| Set | 3 | 354 | 0x5e9540 | altomb4, barrowex, barrowin, blands, blood, common +40 | yes |
| setcammoveconstant | 1 | 1 | 0x5f0990 | wsoul |  |
| setcammoveconstant | 2 | 78 | 0x5f0990 | altomb4, ash, barrowin, blood, diamond, dune +28 | yes |
| setcammovenormal | 1 | 39 | 0x5f0990 | altomb4, ash, barrowin, blands, blood, efens +19 | yes |
| SetCamMoveNormal | 2 | 7 | 0x5f0990 | jake, monex, talen |  |
| SetChoiceToExit | 1 | 17 | 0x5eb490 | ash, constep, eriv, jake, moon, nforest +7 | yes |
| SetDoorSpeed | 3 | 9 | 0x5eb490 | barrowin, blood, dhex1, diamond, doors, guild +1 | yes |
| SetDoorSpeedAll | 2 | 1 | 0x5eb490 | doors | yes |
| SetInsideLightRadius | 3 | 4 | 0x5beb90 | demo, faith, wsoul |  |
| SetLiquid | 5 | 19 | 0x5beb90 | altomb4, barrowin, constep, efens, emoors, eriv +7 | yes |
| SetOutsideLightRadius | 3 | 4 | 0x5beb90 | demo, faith, wsoul |  |
| SetPCModel | 2 | 5 | 0x5eb490 | eriv, lilith, shadpass, thard, tpalace | yes |
| SetWaterAnimSpeed | 2 | 5 | 0x5beb90 | altomb4, barrowin, efens, emoors, tortoise |  |
| SetWeather | 9 | 29 | 0x5beb90 | altomb4, ash, barrowin, dhex1, dhex2, diamond +23 |  |
| sglcredit | 4 | 3 | 0x5e9d30 | newhex, wsoul |  |
| SglCreditClear | 1 | 1 | 0x5e9d30 | wsoul |  |
| ShowMouse | 1 | 1 | 0x5beb90 | wsoul |  |
| Stock | 4 | 265 | 0x5beb90 | demo, eriv, faith, market1, shadow1, shops | yes |
| StopC | 2 | 67 | 0x5eb490 | barrowin, common, dhex2, diamond, efens, emoors +19 | yes |
| StopSFX | 2 | 5 | 0x5beb90 | diamond, guild, nforest |  |
| StealAllPlayersEquipmentAndPlaceAt | 2 | 1 | 0x5beb90 | lilith | backpack + equipment scattered over the rect as world items (C7); saved like any dropped item |
| SwapObj | 3 | 34 | 0x5beb90 | newhex, stemple | rtr.dat id -> placement, level model swapped, meshes rebuilt; not saved (as the original) |
| TDCapture | 7 | 8 | 0x5c4130 | faith |  |
| TDCapture | 14 | 4 | 0x5c4130 | eriv | yes |
| TryToRunS | 2 | 6 | 0x5c9b24 | newhex, tpalace, wsoul1 |  |
| UnDrawSwordRemember | 1 | 55 | 0x5beb90 | altomb4, ash, diamond, efens, eriv, faith +18 | yes |
| UnimportantSay | 3 | 5 | 0x5eb490 | common, eriv | yes |
| Unlock | 2 | 23 | 0x5eb490 | diamond, emoors, rockpass, well | clears Fighter.Locked |
| UpdateWeather | 1 | 1 | 0x5beb90 | common | yes |
| UUCameraComplete | 1 | 58 | 0x5beb90 | barrowin, blood, diamond, dune, efens, gthor +13 |  |
| UUComplete | 2 | 501 | 0x5eb490 | altomb4, ash, barrowin, blands, blood, common +42 | yes |
| UUComplete | 3 | 3 | 0x5eb490 | blands |  |
| UUDoorStill | 2 | 8 | 0x5eb490 | blood, eriv, manorint, mine | yes |
| UUepi | 1 | 6 | 0x5e9d30 | wsoul |  |
| UUFade | 1 | 7 | 0x5beb90 | common, faith, lilith, nforest, talen, wsoul | yes |
| UUSay | 1 | 119 | 0x5eb490 | ash, barrowin, blands, blood, diamond, efens +20 | yes |
| Wait | 2 | 546 | 0x5eb490 | altomb4, ash, barrowin, blands, blood, common +41 | yes |
| Widescreen | 2 | 532 | 0x5eb490 | altomb4, ash, barrowin, blands, blood, constep +47 | yes |

Cart commands are also implemented: `MoveCart` (3 words, 16 shipped uses, handler
0x5eb490) and `DoCartEffects` (1 word, 1 use, handler 0x5beb90). The cart-position
queries `CARTXPASTPOSID-` and `CARTYPASTPOSID-` are bound too (no shipped uses);
the latter retains the original height comparison. See [minecarts.md](minecarts.md)
for original addresses, triggers, collision, electrical effects, sounds and save layout.

### C4. Commands: partial (bound, simplified)

| keyword | words | lines | handler | used in | note |
|---|---|---|---|---|---|
| AddCharacter | 3 | 897 | 0x5e9d30 | chars | **eriv chain** — also read at load by CombatSystem.Create |
| AddControl | 3 | 189 | 0x5c4130 | altomb4, ash, blands, blood, dhex2, diamond +19 | **eriv chain** — SetScriptFlagControl, DelayControl, TDCapture, FILTER setscriptflagcontrol, *AttackOnSight; other controllers ignored |
| AddControl | 4 | 995 | 0x5c4130 | ash, barrowex, barrowin, blands, blood, constep +39 | **eriv chain** — SetScriptFlagControl, DelayControl, TDCapture, FILTER setscriptflagcontrol, *AttackOnSight; other controllers ignored |
| AddControl | 5 | 158 | 0x5c4130 | ash, dhex2, diamond, efens, emoors, faith +14 | **eriv chain** — SetScriptFlagControl, DelayControl, TDCapture, FILTER setscriptflagcontrol, *AttackOnSight; other controllers ignored |
| AddControl | 6 | 14 | 0x5c4130 | efens, newhex, shadow1, wsoul1 | SetScriptFlagControl, DelayControl, TDCapture, FILTER setscriptflagcontrol, *AttackOnSight; other controllers ignored |
| AddControl | 7 | 91 | 0x5c4130 | diamond, emoors, eriv, market1, mine, newshad +2 | **eriv chain** — SetScriptFlagControl, DelayControl, TDCapture, FILTER setscriptflagcontrol, *AttackOnSight; other controllers ignored |
| AddControl | 8 | 16 | 0x5c4130 | faith | SetScriptFlagControl, DelayControl, TDCapture, FILTER setscriptflagcontrol, *AttackOnSight; other controllers ignored |
| AddControl | 9 | 6 | 0x5c4130 | market1, thard | SetScriptFlagControl, DelayControl, TDCapture, FILTER setscriptflagcontrol, *AttackOnSight; other controllers ignored |
| AddControl | 10 | 1 | 0x5c4130 | eriv | **eriv chain** — SetScriptFlagControl, DelayControl, TDCapture, FILTER setscriptflagcontrol, *AttackOnSight; other controllers ignored |
| AddFilter | 3 | 57 | 0x5c4130 | diamond, eriv, faith, hexstns, market, mine +3 | **eriv chain** — CompletesOnSightOfPlayer only |
| AddFilter | 4 | 40 | 0x5c4130 | blands, diamond, emoors, moon, newshad, shdock | CompletesOnSightOfPlayer only |
| AddFilter | 6 | 44 | 0x5c4130 | diamond, talen | CompletesOnSightOfPlayer only |
| AddMacroEntry | 3 | 92 | 0x5e9d30 | macros | **eriv chain** — load-time: macros.s is read by CombatSystem.Create |
| AddMacroEntryLoop | 3 | 48 | 0x5e9d30 | macros | **eriv chain** — load-time: macros.s is read by CombatSystem.Create |
| AttachLoopSFXArea | 4 | 9 | 0x5beb90 | emoors, manorint, nforest, revcamp, southsq | the attached loop on the area (64-entry table, dropped when a start fails); the rebuild 3D gain/pan, no EAX |
| ChangeProfileToNotDestiny | 2 | 10 | 0x5e9d30 | blood, faith, gthor, jake, market1, msewer +3 | profile +0x28 = 0, saved (CHAR_PROFMAN); read by the destiny death (combat-melee.md A6); hover colour not modelled |
| ChangeProfileToNotDestiny | 2 | 10 | 0x5e9d30 | blood, faith, gthor, jake, market1, msewer +3 | the archetype destiny flag (+0x28) is cleared; the destiny death reads it (combat-melee.md A6) |
| ClearCharList | 1 | 1 | 0x5eb490 | chars | **eriv chain** — load-time: chars.s is read by CombatSystem.Create |
| DrawSword | 2 | 1 | 0x5eb490 | lilith | the hero only |
| Engage | 3 | 2 | 0x5eb490 | newhex, nforest | as EngageAndFace without waiting |
| Engage | 4 | 80 | 0x5eb490 | ash, blands, blood, efens, faith, gthor +17 | as EngageAndFace without waiting |
| EngageAndFace | 3 | 123 | 0x5eb490 | constep, efens, emoors, eriv, extras, faith +24 | **eriv chain** — walk to within the distance and face the target; the target does not turn |
| EngageAndFace | 4 | 2 | 0x5eb490 | faith, tortoise | walk to within the distance and face the target; the target does not turn |
| Follow | 3 | 9 | 0x5eb490 | manorext, shdock, talen | FollowControl: paths after the target beyond 1000, stops within 750, never completes; rebuild planner route |
| FX_Obelisk | 2 | 1 | 0x5beb90 | obelisk | thunder, flash and the bolt as glow cards; the spark emitters and the sprite art are approximated (doves.md E) |
| HideTeleportNames | 1 | 1 | 0x5e9d30 | faith | recorded and saved (LASTTELE_START); the teleport banner it hides is not drawn |
| KillC | 2 | 325 | 0x5eb490 | altomb4, ash, blood, diamond, efens, emoors +20 | **eriv chain** — removes the person (as the original); no corpse |
| Lock | 2 | 34 | 0x5eb490 | diamond, emoors, hadesrim, newshad, rockpass, shdock +1 | Fighter.Locked: position and heading stay put; ai body itself not modelled |
| MakeInvisible | 2 | 11 | 0x5beb90 | hadesrim, ravint1, talen, wsoul | GameObj +0xa8 bit 1: not drawn (persons, 0x4f9790; hadesrim statues), no damage numbers, hero takes no hits, ISINVISIBLE-; hero flag not saved |
| Message | 2 | 2 | 0x5e9790 | common | **eriv chain** — into the bottom message queue instead of the centre message panel |
| Message | 3 | 118 | 0x5e9790 | blands, blood, demo, dhex2, faith, gthor | into the bottom message queue instead of the centre message panel |
| MoveC | 3 | 181 | 0x5c4130 | altomb4, ash, blands, blood, emoors, eriv +22 | **eriv chain** — hero / NPC slot: routed walk; fighters: their post moves and the combat AI walks there |
| MoveC | 4 | 23 | 0x5c4130 | ash, barrowin, blands, blood, dhex2, emoors +3 | hero / NPC slot: routed walk; fighters: their post moves and the combat AI walks there |
| PhotoOff | 1 | 19 | 0x5beb90 | barrowin, diamond, dune, efens, gthor, hadesrim +7 | as PhotoOn |
| PhotoOn | 1 | 19 | 0x5beb90 | barrowin, diamond, dune, efens, gthor, hadesrim +7 | recorded; the original's screenshot key it arms is not modelled |
| PlaceC | 3 | 1540 | 0x5eb490 | altomb4, ash, barrowex, barrowin, blands, blood +53 | **eriv chain** — the hero, the one NPC slot (Allis) and combat fighters; other peaceful persons are not placed |
| PlaceC | 4 | 14 | 0x5eb490 | barrowin, efens, stemple, tert1 | the hero, the one NPC slot (Allis) and combat fighters; other peaceful persons are not placed |
| PlaceDove | 3 | 3 | 0x5eb490 | emoors, obelisk | doves are not written to saves yet (the original saves the dove table) |
| PlaySFX | 2 | 23 | 0x5beb90 | common, efens, hexstns, thard, wsoul1 | **eriv chain** — one-shot at the hero |
| PlaySFXPerson | 3 | 287 | 0x5beb90 | altomb4, barrowin, blands, blood, constep, dhex2 +16 | **eriv chain** — one-shot at the person (hero / NPC slot) |
| PlaySFXPosid | 3 | 53 | 0x5beb90 | ash, blood, common, diamond, dune, emoors +2 | **eriv chain** — one-shot at the point |
| ResetStats | 2 | 88 | 0x5e9d30 | barrowin, blands, blood, dhex2, diamond, faith +5 | removes the person (first live, else first parked); no kit-given flag in the rebuild |
| Say | 2 | 677 | 0x5eb490 | altomb4, ash, barrowin, blands, blood, constep +37 | **eriv chain** — speech, portrait and subtitles; lip sync not modelled |
| Say | 3 | 395 | 0x5eb490 | barrowin, blands, common, dhex2, emoors, eriv +27 | **eriv chain** — speech, portrait and subtitles; lip sync not modelled |
| SetCharSet | 3 | 234 | 0x5eb490 | chars, common, demo, faith, newhex, stemple +2 | **eriv chain** — load-time: character models load by name |
| SetGoodBad | 2 | 6 | 0x5e9d30 | thard, tpalace | 2-word form: original recognized no-op; 3-word form: combat fighters only; peaceful persons incomplete |
| SetGoodBad | 3 | 69 | 0x5e9d30 | faith, guild, jake, thard, tortoise, tpalace +1 | 2-word form: original recognized no-op; 3-word form: combat fighters only; peaceful persons incomplete |
| SetWaterType | 2 | 12 | 0x5beb90 | altomb4, constep, efens, emoors, eriv, mine +6 | **eriv chain** — recorded; only type 0 (all shipped scripts) is drawn |
| ShopPanel | 6 | 47 | 0x5beb90 | eriv, faith1, market, market1, newhex, shadow1 +3 | **eriv chain** — needs a host with the trade screen |
| ShowTeleportNames | 1 | 1 | 0x5e9d30 | newhex | as HideTeleportNames |
| UnDrawSword | 2 | 2 | 0x5eb490 | faith, jake | the hero only |
| WaitUntilDamaged | 2 | 1 | 0x5c4130 | eriv | **eriv chain** — no-op: fighters already stand at their post until struck or they see the hero |

### C5. Commands: missing

| keyword | words | lines | handler | used in | note |
|---|---|---|---|---|---|
| AggressiveSpider | 2 | 9 | 0x5e9790 | hadesrim, msewer | UI feature: not modelled |
| AttackDemo | 2 | 8 | 0x5c4130 | emoors, well | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| AttackDemo | 3 | 2 | 0x5c4130 | emoors | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| AttackDemo2 | 2 | 153 | 0x5c4130 | ash, barrowin, blood, dhex2, diamond, efens +26 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| Capture | 6 | 1 | 0x5eb490 | jake | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| Capture | 11 | 4 | 0x5eb490 | blands, blood | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| ChangeXP | 3 | 1 | 0x5e9d30 | dhex2 | person stats / damage from scripts: not modelled |
| DelayControl | 4 | 23 | 0x5c4130 | blands, emoors, lilith, manorext, manorint, mires2 +2 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| DeleteObjectsInBackpackWithID | 4 | 10 | 0x5beb90 | extras, faith, mine, msewer, nforest, southsq +2 | partial: any person on the level (`Fighter.Remove`) |
| EngagePoint | 4 | 148 | 0x5eb490 | altomb4, blands, blood, diamond, efens, eriv +10 | **eriv chain** — person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| Filter | 4 | 12 | 0x5c4130 | monex, tortoise | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| Filter | 5 | 8 | 0x5c4130 | blands, emoors, faith1, nforest, shadow | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| Filter | 6 | 19 | 0x5c4130 | efens, nforest, wsoul1 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| Filter | 7 | 19 | 0x5c4130 | blands, faith | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| FreezeC | 2 | 186 | 0x5eb490 | barrowin, diamond, emoors, guild, hadesrim, lilith +7 | person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| FX_BlueFire | 2 | 4 | 0x5beb90 | barrowin | drawn: original ground-box emitter + sound; spell-fx.md |
| FX_BlueFire | 3 | 1 | 0x5beb90 | barrowin | drawn: original ground-box emitter + sound; spell-fx.md |
| FX_BlueFireGlow | 2 | 14 | 0x5beb90 | lilith, stemptop, tpalace, wsoul1 | drawn: box fountains + positional sound; teleporter-effects.md |
| FX_BurnPerson | 2 | 57 | 0x5beb90 | altomb4, barrowin, dhex2, guild, hadesrim, lilith +5 | drawn: original ground-box emitter + sound; spell-fx.md |
| FX_BlueBurn / FX_GreenBurn / FX_YellowBurn | 2 | 0 | 0x5beb90 | registered, not used in shipped scripts | drawn: original silent 33-tick ground-box emitters; spell-fx.md |
| FX_Carran_head_appears | 2 | 1 | 0x5beb90 | jake | visual effect: not drawn |
| FX_carran_head_explodes | 2 | 1 | 0x5beb90 | jake | visual effect: not drawn |
| FX_GreenFire | 2 | 87 | 0x5beb90 | altomb4, ash, blands, blood, dhex2, efens +10 | drawn: original ground-box emitter + sound; spell-fx.md |
| FX_GreenFire | 3 | 22 | 0x5beb90 | misc1, well | drawn: original ground-box emitter + sound; spell-fx.md |
| FX_HexStake | 2 | 5 | 0x5beb90 | extras, faith, msewer, nforest, wsoul1 | bound: sound, rising Spirit, blood bursts and terrain decals (deaths-recollection.md) |
| FX_Lava | 3 | 26 | 0x5beb90 | barrowin | visual effect: not drawn |
| FX_RedFireGlow | 2 | 10 | 0x5beb90 | dhex2, lilith, newhex, stemptop, tpalace | drawn: box fountains + positional sound; teleporter-effects.md |
| FX_Sprinkle | 2 | 44 | 0x5beb90 | blood, efens, faith, guild, jake, mine +4 | visual effect: not drawn |
| FX_WhiteFireGlow | 2 | 30 | 0x5beb90 | altomb4, barrowin, faith, hadesrim, lilith, stemple +3 | drawn: box fountains + positional sound; teleporter-effects.md |
| FX_YellowFire | 2 | 5 | 0x5beb90 | efens, hadesrim, stemptop, tortoise, wsoul1 | drawn: original ground-box emitter + sound; spell-fx.md |
| FX_YellowFire | 3 | 24 | 0x5e9790 | barrowin, eriv, talen, well | drawn: original ground-box emitter + sound; spell-fx.md |
| GiveSightOfPlayerTo | 2 | 141 | 0x5c4130 | barrowin, blands, blood, dhex1, dhex2, diamond +22 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| LookAtFollow | 3 | 5 | 0x5eb490 | market1, newshad | person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| LookAtTurnFollow | 3 | 79 | 0x5eb490 | ash, blood, efens, eriv, faith, gthor +18 | **eriv chain** — person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| MeleeAttack | 2 | 40 | 0x5c4130 | blood, efens, faith, gthor, manorint, market1 +3 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| MeleeAttackBLands | 2 | 59 | 0x5c4130 | blands, blood, efens | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| NormalDamageNA | 3 | 26 | 0x5beb90 | blood, constep, faith, gthor, msewer, ravcar +2 | person stats / damage from scripts: not modelled |
| PlayChopCapture | 2 | 1 | 0x5c4130 | lilith | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| PushControl | 2 | 9 | 0x5c4130 | emoors, nforest, ravcar | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| RestrictedWanderButAttackOnSight | 2 | 129 | 0x5c4130 | barrowex, barrowin, constep, diamond, efens, ravcar +3 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| SequenceLoops | 2 | 84 | 0x5c4130 | barrowex, barrowin, blood, diamond, efens, emoors +16 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| SequenceRandomlySelects | 2 | 225 | 0x5c4130 | barrowin, constep, diamond, efens, emoors, eriv +26 | **eriv chain** — ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| SetHP | 3 | 88 | 0x5e9d30 | altomb4, blood, constep, dhex2, efens, faith +13 | person stats / damage from scripts: not modelled |
| SetMCap | 5 | 21 | 0x5e9d30 | chars | **eriv chain** — person stats / damage from scripts: not modelled |
| SetNoObjInLeftHand | 2 | 2 | 0x5beb90 | faith, jake | person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| SetObjInLeftHand | 3 | 5 | 0x5beb90 | demo, eriv, faith1, jake, mine | **eriv chain** — person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| SetWalkType | 3 | 55 | 0x5eb490 | blands, dhex2, diamond, faith, gthor, manorext +5 | person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| SpellPanel | 2 | 14 | 0x5beb90 | newhex, nforest | inventory operation: not modelled |
| StaticMeleeAttackBLands | 2 | 14 | 0x5c4130 | blands, dhex1 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| SwapModel | 3 | 374 | 0x5eb490 | common, faith, gthor, guild, msewer, wsoul | bound for live persons: model override and original CSWAPMODELLIST persistence; identity/profile retained |
| SwitchOnSightOfPlayer | 3 | 259 | 0x5c4130 | barrowex, barrowin, dhex1, diamond, dune, efens +24 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| SwitchOnSightOfPlayer | 4 | 69 | 0x5c4130 | barrowin, diamond, emoors, faith, manorint, market +10 | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| UnFreezeC | 2 | 185 | 0x5eb490 | barrowin, diamond, emoors, guild, hadesrim, lilith +7 | person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| Wander | 2 | 162 | 0x5eb490 | dhex1, diamond, efens, emerald, emoors, eriv +15 | **eriv chain** — person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| WanderInRectangle | 4 | 5 | 0x5c4130 | revcamp | ai.dll character controller: not modelled (only AddControl SetScriptFlagControl / DelayControl / TDCapture and the fighters' RestrictedWanderButAttackOnSight brain exist) |
| WanderNotFar | 2 | 20 | 0x5eb490 | market, thard | person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |
| WanderNotFar | 4 | 84 | 0x5eb490 | dune, efens, emoors, faith, hadesrim, market +8 | person movement / stance controller: not modelled (one scripted NPC slot plus combat fighters) |

### C6. Ignored by the rebuild (original attribution unverified)

| keyword | words | lines | handler | used in | note |
|---|---|---|---|---|---|
| `<<` | 5 | 2 | - | guild | a stray C++ stream line (guild.s, thard.s, wsoul.s) |
| `<<` | 7 | 1 | - | thard | a stray C++ stream line (guild.s, thard.s, wsoul.s) |
| `<<` | 9 | 1 | - | wsoul | a stray C++ stream line (guild.s, thard.s, wsoul.s) |
| StartRecord | 1 | 10 | - | blands, faith, market1, monex, nforest, ravint1 +4 | development recording switch; original-ignore attribution UNVERIFIED |
| StopRecord | 1 | 10 | - | blands, faith, market1, monex, nforest, ravint1 +4 | development recording switch; original-ignore attribution UNVERIFIED |

### C7. Person, object and profile commands (2026-10-27)

Ported from the original handlers (`ScriptWorldPersons.cs`, tests `ScriptPersonCommandTests`). Saved state: Lock,
CannotBeHit and MakeInvisible of NPCs ride in the s_rebuild.sav `pose` line (optional sixth column, flags 1/2/4;
the original keeps the first two in s_ai.sav's ai body and the third in s_main GameObj +0xa8); the profiles'
identified (+0x10) and destiny (+0x28) flags are written into s_script.sav `CHAR_PROFMAN` in place, as the original.

- **Lock / UnLock person** (0x5eb490 -> `gfx_person_set_render_flag1_by_name` 0x5f7938 -> ai slots +0xe8 / +0xec,
  ai 0x1000ace0 / 0x1000ad10): bit 0 of the ai body flags (+0x98 -> +0x58). ai 0x10019550 drops the body's pending
  motion every tick and `ai_actor_submit_host_draw` (ai 0x10009f90) stops writing the position back, so the person
  stays put while its captures play (diamond / emoors miners, hadesrim statues, the well's guards, shdock / newshad
  townsfolk). Not a door command. A turn order (LookAtTurn, the end of EngageAndFace) on a locked person ends after
  the time the turn takes and leaves its heading alone; until 2026-12-29 it never ended, and each wait on it ran to
  its 30 s limit (well TalkToCerebellaGuards). From the code, not timed in the original: the turn task (ai 0x1001d980)
  tests the ai object's heading (+0x16c plus the clip's), done within 0.314 rad, while the lock drops only the body's.
- **CanBeHit / CannotBeHit person** (0x5f7a08 -> ai slots +0xc8 / +0xc4): ai body +0x30 bit 2; the segment hit query
  (ai 0x100357b0) skips such a body. Rebuild: melee strikes skip it (`CombatSystem.Strike`).
- **Follow person [target]** (ai slot +0x144, ai 0x10008090; the 2-word form follows `P`, string 0x36971d0): deletes
  the controller and installs a follow task that paths after the target while it is farther than 1000 units and
  stops within 750 (ai 0x10023b00, 0x10023590). It completes only when no path can be built, so `CC-` stays false.
  Uses: talen Barth, manorext Laen, shdock `Follow P SKIFF`. Saved with the controller journal like every controller.
- **EnableMover rect** = `misc_rect_record_mark_tx_by_name`, the EnableTeleport body (barrowin).
- **MakeInvisible / MakeVisible name** (0x5beb90 -> `objmgr_set/clear_named_object_flag_2` 0x582164 / 0x5820f4):
  GameObj +0xa8 bit 1. Despite the name nothing hides: the damage wrappers show no floating number, a flagged hero
  takes no damage (`combat_apply_hp_delta_to_obj` 0x45e1ac) and `ISINVISIBLE-` (0x5c3410) answers true (talen,
  wsoul: `MakeInvisible P` during vignettes; hadesrim statues; ravint1 Elsbeth).
- **LooseOb person item** (`obj_loose_item_attach_by_name` 0x546d68 -> `inv_drop_item_by_name` 0x546de8): the person on
  the level drops its first carried item of that template at its feet (`CombatSystem.DropAt`): the drunk assassin's
  contract in the Flock of Seagulls (shadow1), the Necronom's ghost cloak (hadesrim). Bound 2026-11-05.
- **SwapObj id model** (`xform_set_model_by_names` 0x557258): the transform given rtr.dat id `id` at load takes the
  level model `model`; its click message stays (it was given by id). The original does not save transform models,
  so newhex / stemple re-apply them in TempSetup / SETUP.
- **Identify item** (`inv_player_touch_item_by_name` 0x5812e4): ORs 0 into the item flags; no effect.
- **StealAllPlayersEquipmentAndPlaceAt rect** (`inv_scatter_player_items_in_rect_by_name` 0x5815a4; lilith SETUP,
  rect `pEQUIP` = spos.dat (8533, 19715) 64 x 64): `obj_set_held_item(player, 0)` lets go of the held item (+0x174)
  and the first render slot is cleared; then, if the rect exists, every one of the 25 backpack slots (+0x100, count
  +0x164) and then every one of the 19 equipment slots (+0x180) draws a random point of the rect (x + trunc(rand * w *
  2^-15), y likewise; floats 0x368e9a0..ac) and `inv_drop_item_at_pos_jittered` (0x58195c) puts the slot's item there,
  moved by trunc(rand * 256 * 2^-15) - 128 per axis (16-bit wrap), at the ground height, linked into the level's cell
  (`map_cell_link_entity` 0x53bd1c sets the level name). Empty slots draw their point too. Last every slot's item gets
  +0x48 = 0 and the slot is emptied. Bags go down whole with their contents; quest items (lore_staff, bloodmaster) go
  like any other; the purse (+0xa4) stays; no message. The scripted render slot (+0x17c) is not touched. In SETUP it
  runs after `DeleteObjectsInBackpackWithID P mess2` / `mess3`, so the Messenger is gone, not on the floor (Lilith
  gets `mess4`; GotMessengerAgain gives it back). Rebuild: `ItemActions.ScatterHeroItemsInRect` (same draw order on
  `PlaySession.Rand`); the items are ordinary `MapItems` and save as map entities on their cells. The drawn weapon
  leaves the fighter's hand on the next tick (it is no longer owned). Tests `StealEquipmentTests`. Before 2026-12-06
  the command was unbound: the hero kept every item and its armour, only the PCstage5 model looked bare.
- **DeleteObjectsInBackpackWithID P item** (`inv_remove_all_items_by_name_from_named_actor` 0x53a208 /
  `inv_person_remove_item_count_by_name` 0x539b0c): searches only the backpack (+0x100) and the bags in it, never
  the equipment slots (+0x180); `inv_actor_detach_item` (0x48a9e8) clears the held item (+0x174) and the scripted
  render slot (+0x17c) when the removed item is or holds them, and posts message 0xcd per item for the hero (the
  rebuild posts none). Weapons (obj.dat body slot 0) cannot be equipped, so a carried or drawn Messenger is always
  in the backpack and is deleted. The rebuild's `Inventory.Remove` also clears an equipment slot holding the named item
  only when the item cannot occupy that slot (stale rebuild saves, the jake casket), which no original state has.
- **ResetStats person** (0x5e9d30 -> `npc_info_clear_field14_by_name` 0x5f6894): `person_remove_by_name` (live
  person, else the first parked record of any level), then clears npc info +0x14, the "kit given" flag of
  `obj_spawn_npc_from_info` 0x613ff0, so the next PlaceC creates a fresh person with full hp and a new kit (ravcar
  skeletons and zombies, hadesrim brothers, blands evil, dhex2 / lilith / wsoul1 bosses).
- **ChangeProfileToDestiny / ChangeProfileToNotDestiny archetype** (`misc_char_archetype_set_field_28` 0x5f3a94):
  cinfo profile +0x28, "character of destiny". Read by the hover label colour (0x555140) and the destiny death branch
  of 0x45e1ac (`ui_destiny_character_killed`, modelled: combat-melee.md A6); the colour is not modelled. The flag is saved.
- **QLRemove id**: after the 0xde message, runs the CompleteQuest VIG directly unless `hex-stone-activation.wav`
  plays (0x5e9d30, same gate as the level-up hook).
- **OBJINAREA-**: implemented with the puzzle FX (puzzle-fx.md).
- **GOTORE-n** (0x5f1bc0): the hero carries at least n `diingot` (`inv_person_has_item_count_at_least` 0x5397fc):
  mine.s Asmodeus.

Suspected original quirks kept as the original does: `MakeInvisible` never hides anything; `Identify` does nothing;
`ResetStats` on the hero would delete the player object (moon.s has it commented out).

### C8. DoAction (2026-12-06)

`DoAction SPELL CASTER TARGET` (exact argc 4, `ScriptWorldSpells.cs` -> `CombatSystem.ScriptCast`,
`CombatScriptSpells.cs`). 0x5beb90 does `atoi(spell)`, looks both persons up by name (first `g_obj_table` entry,
the dead included) and calls `gfx_obj_apply_spell_model_dispatch` (0x41778c) with (spell, caster, target, ...,
value -1). Every book-range record gets kind 0x10 from `spell_init_def_runtime` (0x416664 ->
`misc_init_record_0x1c` 0x41a27c), so the dispatch takes `gfx_obj_apply_spell_special_model` (0x417810): the caster
plays `Special\<anim>` with markers `BS_n` (frame 0), `S_n` (record +0x12 = the actions.dat entry's +0x1c, 400 here) and `ES_n`
(4000); every marker carries the target as its argument and -1.0 as its value. No turn to the target, no range,
no cost, no stun; the script does not wait. `BS_n` is `spell_play_cast_effects_from_str` (0x4180c0): the begin
sound only (school hand particles are for ids below 0x148). `S_n` is `spell_cast_from_str` (0x417fc0):
`spell_can_cast` (caster alive; kind 0x10 skips the item tests), cost 0, the release sound, then the record's
+0x18 handler (caster, target, -1.0).

The three spells only scripts cast (actions.dat 330..332: `# ad0000 ad0000 0 ... MSP_2HB1 400 2 4 #`; no book,
no name, cost 0; wavs.dat 398..403 are `none`, so silent):

| id | uses | S_ handler | effect |
|---|---|---|---|
| 330 | gthor: Ashatar at Laen, at the hero | `spell_effect_sparks_on_caster_and_target_glow` 0x409dd0 | visual only: a kind-8 box spark emitter (0x4f2fc0, rate 0.5, 100 units) on caster and target, and a pool100 sphere gather (0x4eebf0, rate 5, r100, 33 units, init 0x5286e0 = page 91 (0,16) 16x16 sparks, the FX_LockDoor behaviour) at the target's ground + 250. No damage: Laen topples by the script's own `Capture LAEN cM_CLUTCH_NECK_TOPPLE`. |
| 331 | gthor: Lilith kills Ashatar | `fx_pool10k_spawn_bolt_with_spark_particle_toward_target` 0x40a530 | caster sparks 0x4f32e0; a bolt from the caster's point 33 to the target's ground + 100 (`fx_get_source_and_ground_target` 0x405d6c, target_y -1 = person), speed 16, head page 71 (0,32) 8 frames bounced (0x47cad0), size 40, Water arrow trail + light 0x573730. Hit 0x56a3e0: five at-object bursts of 1000 (Fire 0x480ce8, Earth 0x459c48, Water 0x459448, Air 0x45a438, Spirit 0x5b38f8), then `fx_explosion_area_damage_c` 0x56f3a4 (r512 Fire, sound 0x308). Ground: the bolt just dies. |
| 332 | faith: Barth kills Renya | `fx_pool10k_spawn_bolt_toward_target_len16_with_particle_cdecl` 0x40a710 | as 331 with caster sparks 0x4f2ca0, head page 71 (0,0) frames wrapped (0x4f6ef0), Spirit trail 0x5731b0. |

Rebuild gaps: a missing person makes the command do nothing (the original indexes `g_obj_table[-1]`); other spell ids
take the same path but release only spells the rebuild supports; non-spell action ids (bow/item kinds 4/8/0x20/0x40,
`gfx_obj_apply_spell_targeted_model` 0x4179d0) are not cast. Tests: `DoActionTests`.

### C9. Script story effects and fauna (2026-12-07)

Bound in `ScriptWorldFx.cs` with the original word counts (0x5beb90): the spirits (`FX_SkornDies...` 2,
`FX_RevSpiritToPerson` 4, `FX_RevSpiritToPosid` 4), `FX_WellOfSouls` 2, `FX_UpgradeSword` 1 / 2, `FX_Teleport` 2,
`FX_HexStone` 2, `FX_RainBeetles` 1, `FX_BombExplodes` 2, `FX_CircEffect` 4, `FX_DustSnow` 2, `FX_SmellyOrb` /
`FX_PrettyOrb` (any), `FX_WaterFountain` 4, `MinerEffect` 2, `FreeMinerEffect` 2, `SlaverStoneEffect` 1,
`PlaceBeehive` 3 / 4, `PlaceFFlys` 3, `PlaceBFlys` 3, `PlaceFrog` 2. Handlers, art, timing and the remaining gaps
(no EMSTART save of these emitters, the landed beetle's second sprite, SlaverStoneEffect at the placement point
instead of model vertices): script-fx.md. Tests: `ScriptFxTests`.

## D. The Allis / brigand quest (eriv), traced from the scripts

1. **Ferry** (`ErivFerryVig`): `QLAdd ql001 qlt001 qlb001` (drive off the brigand), `AwardOb P allis_key`, Allis
   walks into his hut (`MoveC_1tel ... pALLIS_IN_HUT`), `IdoorLocked dallis`, `Add gd_ALLIS_LOCKED_DOOR`.
2. **Brigand** (eriv SETUP, once: `gd_PLACED_ER_BRIGAND_2`): `PlaceC ER_BRIG_2 pER_BRIG_2` (chars.s:
   Mbrigand_wuss, a fighter), `AwardOb ER_BRIG_2 brignote`, `WaitUntilDamaged`, `AddFilter ...
   CompletesOnSightOfPlayer`, `AddControl ... FILTER timeout 3 setscriptflagcontrol gg_BrigSeesPlayer`,
   `AddControl ... RestrictedWanderButAttackOnSight`. `ErivBrigand2Attack` (gg_BrigSeesPlayer &&
   !ISDEAD-ER_BRIG_2): "More scum for the mines".
3. **The kill** posts nothing; the scripts poll `ISDEAD-ER_BRIG_2`.
4. **Allis's door**: using it while locked posts od_dALLIS. `ErivAllisDoor` ("Go away, brigand...") waits for
   MSG-c_o_dALLIS, which the original never posts (the click's `c_o_dallis;` only dispatches `o_` -> `p_`), so it
   never plays there. The rebuild also posts `c_o_dallis` for this one door ([OB-020](../original-bug-fixes.md),
   approved), so the line plays once; `PlaySession.OriginalAllisDoorSilent` restores the silence. The key
   (`KeyUse`, action 41) unlocks the door.
5. **Talk** (the early-quest branch within the enclosing `mj_DEFEAT_BART` story test; click Allis -> "iALLIS" -> `TalkToAllis`): `UnDrawSwordRemember`, `Widescreen TRUE`, `EngageAndFace P
   ALLIS`; while `!ISDEAD-ER_BRIG_2`: "You haven't driven off the brigand yet!" (ah005a). Else, once
   (`gt_ALLIS_GIVEN_RUNE_OF_KNIVES`): `QLRemove ql001` ("A quest has been completed."), `AwardEP xp_ALLIS_BRIGAND`
   (xp.s: 25, "Experience gained: x 25"), ah005b, the toss captures, `AwardOb P knives_rune
   "an-flashy-magical-item"` ("Gained object: Arcane Rune" until identified: the Rune of Knives, Allis's "small
   trinket"), ah005c. Later talks: ah005d; after the Andrus night the `WHILE !MenuExit` choice loop.

What was wrong in the rebuild (fixed; `QuestTests`):

- `ISDEAD-` was true only for a fighter that was present and dead. Leaving eriv (to Madrigal and back) or loading
  a save cleared the level's fighters, and SETUP never places the brigand again (gd_PLACED_ER_BRIGAND_2), so
  `ISDEAD-ER_BRIG_2` stayed false for good and Allis kept refusing. `ISDEAD-` now follows the original (no living
  person = dead), and each level keeps its persons and Allis's slot for the session (`PlaySession.levelPersons`,
  `levelNpc`), so a living brigand is still there and a dead one stays dead.
- `MENUEXIT` was unanswered (false), so the post-Andrus `WHILE !MenuExit` conversation could never end.
- Door use posted no door message. (It first posted `c_o_<door>`, read off eriv's `ErivAllisDoor`; the binary posts
  `od_<door>`, which the well ending and ConfrontCrux need.)
- `ONMAP-`, `CC-`, `INAREA-`, `DISTFROM-`, `DAMAGED-`, `INCOMBAT-`, `HPLESSTHAN-`, `ISINSHOP-`, `AFFORD-`, `LANG-`,
  `ISINVISIBLE-` were unanswered (always false): Allis was placed again on the jetty after every re-entry
  (`!ONMAP-ALLIS`), and the bell, spider and shop vignettes could not run.
- Commands added for the chain: EngageAndFace / Engage, (Un)DrawSword(Remember), WaitUntilDamaged, ClearDamaged,
  ChangeProfileToIdentified / NotIdentified (Allis's target name turns from "Ferryman" to his name),
  ChangeProfilePortrait, SetPCModel, MessagesOff / On, Message / MessageID, PlaySFXPosid, SetDoorSpeed(All),
  AddDoorKey, ClearCharList, SetCharSet, AddMacroEntry(Loop), SetWaterType, DeleteObjectsInWorldWithID; MoveC on
  fighters (the spider's run to its cave).

## E. Quest harness

`tests/Soulbringer.Tests/QuestTests.cs` (needs `SB_GAME_DIR`) runs a headless new game in eriv (`PlaySession.Start`
+ `ScriptWorld`, the intro skipped), then the player's steps through the entry points the UI uses, and asserts
flags, journal, inventory, experience and messages:

- `AllisRewardsTheBrigandKill`: refusal before the kill; kill ER_BRIG_2 (`CombatSystem.Damage`); talk ->
  gt_ALLIS_GIVEN_RUNE_OF_KNIVES, knives_rune in the backpack, ql001 done, +25 experience, "Gained object" posted; a
  second talk gives nothing more.
- `BrigandKillSurvivesALevelChange` (the reported case: kill, Madrigal and back, talk), `LivingBrigandIsKeptAcrossALevelChange`,
  `IsDeadIsTrueForAPersonNotInTheLevel`, `MenuExitEndsTheChoiceLoop`, `LockedDoorClickReachesTheScript`.

`tests/Soulbringer.Tests/AndrusNightTests.cs`: the night at Andrus's (nforest.s). Trigger chain: SETUP places
ANDRUS at pANDRUS_A_BED once `f_PLAYED_INTRO_PUB_VIG` (sets gt_PLACED_ANDRUS, gt_MUST_REMOVE_SCROLL); the hero
entering area IN_ANDRUS_DOORWAY runs `MeetAndrus` (`!ce_ANDRUS && gt_PLACED_ANDRUS`), which ends with
`Add gt_JUST_MET_ANDRUS` / `Add ce_ANDRUS`, so `TalkToAndrus` (`MSG-iANDRUS || gt_JUST_MET_ANDRUS`) opens its menu at
once; later clicks on Andrus post `iANDRUS`. Menu choice 5 "Sleep" (txt906, offered while `!mj_SLEPT_AT_ANDRUS`) is
the bedtime scene: an0012, both walk to the beds, `RunS PalFadeBLACK`, Andrus moved to pAN_WORK1, `HealCharacter P`,
`RunS SetUpDoors-MetAndrus`, `MessagePumpLongGreen 223` ("The next day."), `RunS PalFadeRPG`, then
`Add mj_SLEPT_AT_ANDRUS`, `AwardEP xp_SLEPT_AT_ANDRUS`, `SetChoiceToExit`, ql004 dropped unless gt_KEEP_SSB1_QUEST,
the three NF brigands killed. The craft book (`craftbook`, revealed by HideAndrusNote) plays no part. Tests:
`SleepingAtAndrusEndsTheNight`, `SkippingTheMeetingStillOpensTheMenu` (two causes of the stuck story: GetChoice saw
only the NPC slot, so the placed fighter ANDRUS was "absent" and the menu closed with CHOICE 0; and a skipped
MeetAndrus left the dialogue's skip flag set into TalkToAndrus), `BookTextFitsQuickly`.

`tests/Soulbringer.Tests/DoveQuestTests.cs`: the eggshell quest ql006 (docs/research/dove-quest.md, doves.md).
`DoveQuestFromMelissaToTheStatueAndBack`: TalkToMel choice 1 (f_DOVE, ql006); emoors SETUP places the dove at
pDOVE_START; standing in each edove* area sends it on (DoveControlLogic waits for `!FLYING-DOVE`), it perches within
300 units of each pDOVE_LAND_*, opens dobelisk at stage 10 and flies off (f_REMOVED_DOVE); obelisk SETUP circles it
over pDOVE_HEX_SITE_ENTRANCE, DoveFlightLogic / DoveLandLogic land it on pDOVE_LAND (gt_KILL_THE_DAMN_DOVE);
`c_r_eggshell` gives the eggshell; ApproachObelisk strikes pEFFECT (FX_Obelisk) and awards xp_OBELISK; Melissa takes
the eggshell for 25 gold and xp_MEL_EGGSHELL and completes ql006. Corrections to the research note: after
edove1A/1B the stage is set to 3 and then re-rolled to 3 or 4 by RAND-2 (likewise 5 -> 5/6, 7 -> 8); Melissa repeats
my0014 while the hero has no eggshell (`!POS-P-eggshell || !gt_MEL_SAID_DOVE`), not only once.

The helpers `NewGameEriv`, `Run`, `RunUntilIdle`, `Kill`, `Talk`, `Travel` are there for further quests. In the
game: console `kill <person>` and `persons`, `script <line>` (e.g. `script PostMsg iALLIS`).

In-game check (shots in `build/shots/allis_click/`: `play_044.png` "Experience gained: x 25", `play_050.png`
"Gained object: Arcane Rune", `play_073.png` the rune in the backpack; `build/shots/allis_quest/play_036.png` Allis's
ah005c line and "A quest has been completed."):

    SB_GAME_DIR=... SB_NO_AUDIO=1 dotnet run --project src/Soulbringer.Host -- eriv \
      --console "@kill ER_BRIG_2;@teleport ER_ALLIS_HUT_IN" \
      --script "_:0.5,X:1.5,C:0.3,C:0.3,_:12,M320/110:0.5,M320/110L:0.5,_:3,X:0.5,_:3,X:0.5,_:4,_:4,_:4,I:1,_:1" \
      --shots build/shots/allis_click --size 1280x960

## F. Open

- Persons are kept per level for the session only; save games do not store them yet (the original's person table
  is in the save's per-level sections, which the rebuild keeps raw). After loading a save the brigand is absent, so
  `ISDEAD-` is true, as the original answers for an absent person.
- One scripted NPC slot (Allis): every other peaceful person's PlaceC, controllers and stances (C5) wait for a
  person system. That is most of the missing lines (AI controllers, Wander, SwapModel, models).
- `DISTFROM-`: original computes `sqrt(dx*dx+dy*dy)*32 <= (atoi(n)<<8)`, where each ushort coordinate is shifted >>5 **before subtraction** (0x5f2680; verified double 32.0 at 0x3697a08). The rebuild raw-float comparison differs near cell boundaries; its ScriptWorld fix is deferred because that file has concurrent edits.

Original-ignore attribution for StartRecord/StopRecord and stray stream lines remains **UNVERIFIED** without a full parser/handler-chain trace. The rebuild ignores them.
