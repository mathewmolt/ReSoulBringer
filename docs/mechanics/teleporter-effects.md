# Teleporter particle fountains

Source audit 2026-10-24, from the original's program and the shipped scripts and data. `sbtool dossier` generated all 58 levels in
`build/dossier`; `Points`, `Teleports`, `Triggers` and the original scripts were cross-checked.

## Trigger and state

The fountain is **not an object/model type or a tele.dat flag**. `FX_BlueFireGlow`,
`FX_RedFireGlow`, `FX_WhiteFireGlow` in `script_handler_world_fx_sound_commands`
(**0x5beb90**) call `fx_spawn_ground_effect_pair_at_named_target` (**0x5289a8**).
They resolve a named rectangle first (tele/spos/hexstone combined table), then a person;
rectangles use their centre, people use their position. The effect is stationary after spawning.
Unresolved names produce neither particles nor sound. Level decorations alone do not emit it.

Mortan's upper temple (`stemptop.s:223`, `TeleportGlows FIVESEC`) always emits white at
`pTELE_EFFECT` (23556,5630) and `pTELE_EFFECT2` (22531,10237). At `pTEL_CENTRE`
(10528,10272), it emits white while **the flag exists** `gt_MORTAN_TEL_ENABLED`;
otherwise it emits blue only when the hero is in `NEAR_NORTAN_TEL` and carries `mortan_scroll`.
The typo NORTAN is shipped data. `EnableMortanTeleport` (`stemptop.s:240`) handles
`MSG-MORTAN_TEL_SCROLL`, adds the flag, plays white/red/blue at the centre during the
cutscene, then enables `ST_BOTTOM_OUT`. Lower temple `stemple.s:269` emits white at
`pTELE_EFFECT` every five seconds unconditionally.

`DisableTeleport` / `EnableTeleport` (**0x5eb490**, **0x546394**, **0x546304**) change
`t_`/`m_` to `tx`/`mx` and back. They do **not** start or cancel fountains. The script's
condition controls renewal; on deactivation, existing particles and emitters finish naturally.
`barrowin.s:364` even has the activation IF commented out: both endpoints always glow.
Hex travel-network `ActivateHexStone` (map availability), compass `HexCompass`, arrival/departure
dust, `FX_HexStone` (terrain pulse), and `FX_HexStake` (burst on a named person) are separate systems.
Ordinary doorway/travel rectangles and hex-stone models must not gain fountains by name matching.

## Emitter and art

`0x5289a8` creates two box emitters: centre +/-100 and centre +/-30 in each horizontal
axis; height ground..ground+256. Each emits one spark per original 30 ms tick (two total,
66.67/s), for a timer of 165 ticks. `0x4dfc10` emits before decrementing/testing the timer;
zero remains live until the next update, giving 166 emissions at integral ticks. Fractional
emission carry is stored at +0x24. Original renderer FX time is unscaled real time
(`sys_update_frame_timing` **0x589de0**), unlike the 1.5x AI/script game clock.

Spark initializers **0x5297c0** (blue), **0x529680** (red), **0x529540** (white):

| Parameter | Original |
| --- | --- |
| Position | Uniform integer position in each box; upper bound excluded (`0x4f2490`) |
| Velocity | Horizontal zero; upward integer 0..31 units/tick |
| Gravity | -1 unit/tick²; position integrates before velocity (`0x4681c0`) |
| Lifetime | Until below terrain; no fixed age timeout (`0x4f8610`) |
| Half-size | Integer 15..39 world units (`0x47c5f0`, `0x5d84cc`) |
| Art | tpage91, eight 16x16 frames, u=0..128; v=0 blue, v=16 red, v=48 white |
| Frame | Start 0; +1/tick up to 7, then -1/tick to 0; bounce (`0x47cad4`) |
| Colour/alpha | Colour baked into art; unlit white modulation, alpha 255; no alpha fade |
| Blend | Additive (source one + destination one); black invisible; depth test, no depth write |

UV tables: **0x683ed0**, blue `0x2b8fc7c`, red `0x2b8f91c`, white `0x2b8f7fc`.
The rebuild uses fixed 30 ms integration to keep density/motion stable across frame rates;
it does not emulate the original frame-rate smoothing or global CRT random stream.

## Audio

Each command requests a positional sample once with mode 0, **not an infinite device loop**:
`0x5289a8` -> ground source **0x52bd3c** -> **0x5a5c9c**, **0x5a6f40**.
FIVESEC script repetition produces the looping ambience.

| Glow | wavs.dat index | File | Shipped duration | Gain |
| --- | --- | --- | --- | --- |
| Blue | 717 / 0x2cd | s-sp-t2.wav | 4.2144 s | 1 |
| Red | 734 / 0x2de | flare2.wav | 5.3348 s | 1 |
| White | 741 / 0x2e5 | flare2.wav | 5.3348 s | 1 |

Source height is the ground (no ambient emitter's +200 lift). `0x5a6f40` rejects sources
outside the current terrain region. DS3D position uses world units /256, min distance 10,
max distance 50, default rolloff 1: gain 1 through 2560 world units, then 2560/distance,
clamped at 0.2 beyond 12800. Listener is the camera eye/target midpoint (**0x593a80**).
The rebuild updates gain/pan while the sample plays, uses the effects slider, and stops these
voices on level teardown. Stereo pan approximates DirectSound3D; no EAX/HRTF emulation.

## Save/load

`save_write_world_state` **0x59a0a0** saves the 0x34-byte emitter records in `EMSTART`;
`save_load_world_sections` **0x5998a0** restores them. Handler table **0x67b780**:
+0x28 timer = id 2, +0x2c random box = id 5, +0x30 initializer = blue 0x39,
red 0x3a, white 0x3b (0x3c also maps to white). The rebuild saves/restores live box bounds,
remaining timer, rate and fractional emission. Unknown effect records remain opaque.
The spawned 10k-pool sparks and sound playback position are not in this section and restart
through the normal script calls. Story flags and travel-network active state already use the
original `s_script.sav` sections. The transient t_/tx rectangle edits are not written by the
original world/misc save writers; scripts reapply them on level entry.

## All shipped fire-glow uses

54 executable call sites in 11 level scripts; every named rectangle resolves through the
level data. This includes non-teleporter uses of the same effect, so implementing the commands
also restores those. Conditions are script data, never duplicated as engine heuristics.

| Script:line | Colour | Target (centre x,y) | Block / trigger | Additional guard |
| --- | --- | --- | --- | --- |
| altomb4.s:82 | White | pALVARIS_BY_TOMB (16896,20498) | AwardBloodMaster / ONESEC && !mj_FOUND_BLOODMASTER && INAREA-P-NEAR_TOMB && ISDEAD-RR_GARD_G_1 && ISDEAD-RR_GARD_G_2 | — |
| altomb4.s:96 | White | pALVARIS_BY_TOMB (16896,20498) | AwardBloodMaster / ONESEC && !mj_FOUND_BLOODMASTER && INAREA-P-NEAR_TOMB && ISDEAD-RR_GARD_G_1 && ISDEAD-RR_GARD_G_2 | — |
| barrowin.s:366 | White | pTEL_TO (36346,20065) | ActiveTeleportEffects / FIVESEC | — |
| barrowin.s:369 | White | pTELE_FROM (36390,15851) | ActiveTeleportEffects / FIVESEC | — |
| dhex2.s:38 | Red | D2_RW (15872,13056) | TeleportLighting / FIVESEC && gt_DHEX2_DONE | — |
| faith.s:1146 | White | peffect01 (12929,24774) | StartBartsAssault / mj_RECOVER_CROWN && !mj_BARTS_ASSAULT | — |
| faith.s:1148 | White | peffect02 (13574,23880) | StartBartsAssault / mj_RECOVER_CROWN && !mj_BARTS_ASSAULT | — |
| faith.s:1150 | White | peffect03 (14182,24907) | StartBartsAssault / mj_RECOVER_CROWN && !mj_BARTS_ASSAULT | — |
| faith.s:1379 | White | peffect01 (12929,24774) | FightBart / gt_CUE_BART_FIGHT && !gg_BART_IS_FIGHTING | — |
| faith.s:1381 | White | peffect02 (13574,23880) | FightBart / gt_CUE_BART_FIGHT && !gg_BART_IS_FIGHTING | — |
| faith.s:1383 | White | peffect03 (14182,24907) | FightBart / gt_CUE_BART_FIGHT && !gg_BART_IS_FIGHTING | — |
| hadesrim.s:470 | White | pS_1 (8664,36108) | NecronomDead / ONESEC && ISDEAD-NECRONOM && gt_NECRONOM_OK | !(!gt_STAT_1_OK && !gt_STAT_2_OK && !gt_STAT_3_OK && !gt_STAT_4_OK && !gt_STAT_5_OK && !gt_STAT_6_OK && !gt_STAT_7_OK && !gt_STAT_8_OK) && gt_NECRO_TIMER>4 && gt_STAT_1_OK |
| hadesrim.s:477 | White | pS_2 (8972,35311) | NecronomDead / ONESEC && ISDEAD-NECRONOM && gt_NECRONOM_OK | !(!gt_STAT_1_OK && !gt_STAT_2_OK && !gt_STAT_3_OK && !gt_STAT_4_OK && !gt_STAT_5_OK && !gt_STAT_6_OK && !gt_STAT_7_OK && !gt_STAT_8_OK) && gt_NECRO_TIMER>4 && !(gt_STAT_1_OK) && gt_STAT_2_OK |
| hadesrim.s:484 | White | pS_3 (9713,34980) | NecronomDead / ONESEC && ISDEAD-NECRONOM && gt_NECRONOM_OK | !(!gt_STAT_1_OK && !gt_STAT_2_OK && !gt_STAT_3_OK && !gt_STAT_4_OK && !gt_STAT_5_OK && !gt_STAT_6_OK && !gt_STAT_7_OK && !gt_STAT_8_OK) && gt_NECRO_TIMER>4 && !(gt_STAT_1_OK) && !(gt_STAT_2_OK) && gt_STAT_3_OK |
| hadesrim.s:491 | White | pS_4 (10475,35306) | NecronomDead / ONESEC && ISDEAD-NECRONOM && gt_NECRONOM_OK | !(!gt_STAT_1_OK && !gt_STAT_2_OK && !gt_STAT_3_OK && !gt_STAT_4_OK && !gt_STAT_5_OK && !gt_STAT_6_OK && !gt_STAT_7_OK && !gt_STAT_8_OK) && gt_NECRO_TIMER>4 && !(gt_STAT_1_OK) && !(gt_STAT_2_OK) && !(gt_STAT_3_OK) && gt_STAT_4_OK |
| hadesrim.s:498 | White | pS_5 (10837,36095) | NecronomDead / ONESEC && ISDEAD-NECRONOM && gt_NECRONOM_OK | !(!gt_STAT_1_OK && !gt_STAT_2_OK && !gt_STAT_3_OK && !gt_STAT_4_OK && !gt_STAT_5_OK && !gt_STAT_6_OK && !gt_STAT_7_OK && !gt_STAT_8_OK) && gt_NECRO_TIMER>4 && !(gt_STAT_1_OK) && !(gt_STAT_2_OK) && !(gt_STAT_3_OK) && !(gt_STAT_4_OK) && gt_STAT_5_OK |
| hadesrim.s:505 | White | pS_6 (10509,36883) | NecronomDead / ONESEC && ISDEAD-NECRONOM && gt_NECRONOM_OK | !(!gt_STAT_1_OK && !gt_STAT_2_OK && !gt_STAT_3_OK && !gt_STAT_4_OK && !gt_STAT_5_OK && !gt_STAT_6_OK && !gt_STAT_7_OK && !gt_STAT_8_OK) && gt_NECRO_TIMER>4 && !(gt_STAT_1_OK) && !(gt_STAT_2_OK) && !(gt_STAT_3_OK) && !(gt_STAT_4_OK) && !(gt_STAT_5_OK) && gt_STAT_6_OK |
| hadesrim.s:512 | White | pS_7 (9711,37192) | NecronomDead / ONESEC && ISDEAD-NECRONOM && gt_NECRONOM_OK | !(!gt_STAT_1_OK && !gt_STAT_2_OK && !gt_STAT_3_OK && !gt_STAT_4_OK && !gt_STAT_5_OK && !gt_STAT_6_OK && !gt_STAT_7_OK && !gt_STAT_8_OK) && gt_NECRO_TIMER>4 && !(gt_STAT_1_OK) && !(gt_STAT_2_OK) && !(gt_STAT_3_OK) && !(gt_STAT_4_OK) && !(gt_STAT_5_OK) && !(gt_STAT_6_OK) && gt_STAT_7_OK |
| hadesrim.s:518 | White | pS_8 (8949,36881) | NecronomDead / ONESEC && ISDEAD-NECRONOM && gt_NECRONOM_OK | !(!gt_STAT_1_OK && !gt_STAT_2_OK && !gt_STAT_3_OK && !gt_STAT_4_OK && !gt_STAT_5_OK && !gt_STAT_6_OK && !gt_STAT_7_OK && !gt_STAT_8_OK) && gt_NECRO_TIMER>4 && !(gt_STAT_1_OK) && !(gt_STAT_2_OK) && !(gt_STAT_3_OK) && !(gt_STAT_4_OK) && !(gt_STAT_5_OK) && !(gt_STAT_6_OK) && !(gt_STAT_7_OK) |
| lilith.s:96 | Red | pRED (10755,8689) | UpdateLights / FIVESEC | — |
| lilith.s:97 | Blue | pBLUE (11778,9718) | UpdateLights / FIVESEC | — |
| lilith.s:98 | White | pBONUS_ARCH (12960,15392) | UpdateLights / FIVESEC | — |
| lilith.s:101 | White | pSWITCH (5126,3092) | UpdateLights / FIVESEC | gt_ICE_SWITCH=1 |
| lilith.s:105 | Blue | pFIRE1 (17410,9215) | UpdateLights / FIVESEC | gt_ICE_COLOUR=1 |
| lilith.s:106 | Blue | pFIRE2 (11271,15357) | UpdateLights / FIVESEC | gt_ICE_COLOUR=1 |
| lilith.s:107 | Blue | pFIRE3 (5120,9206) | UpdateLights / FIVESEC | gt_ICE_COLOUR=1 |
| lilith.s:108 | Blue | pFIRE4 (11263,3077) | UpdateLights / FIVESEC | gt_ICE_COLOUR=1 |
| lilith.s:110 | Red | pFIRE1 (17410,9215) | UpdateLights / FIVESEC | !(gt_ICE_COLOUR=1) |
| lilith.s:111 | Red | pFIRE2 (11271,15357) | UpdateLights / FIVESEC | !(gt_ICE_COLOUR=1) |
| lilith.s:112 | Red | pFIRE3 (5120,9206) | UpdateLights / FIVESEC | !(gt_ICE_COLOUR=1) |
| lilith.s:113 | Red | pFIRE4 (11263,3077) | UpdateLights / FIVESEC | !(gt_ICE_COLOUR=1) |
| lilith.s:522 | Red | pRED (10755,8689) | FlyBy / FALSE | — |
| lilith.s:523 | Blue | pBLUE (11778,9718) | FlyBy / FALSE | — |
| newhex.s:447 | Red | pANVIL (7171,23557) | CrucibusAnvilReady / FIVESEC && gt_PLACED_CRUCIBUS_IN_HEX && f_CRUCIBUS_POWER>0 | — |
| stemple.s:270 | White | pTELE_EFFECT (31494,9215) | TeleportEffect / FIVESEC | — |
| stemptop.s:225 | White | pTELE_EFFECT (23556,5630) | TeleportGlows / FIVESEC | — |
| stemptop.s:226 | White | pTELE_EFFECT2 (22531,10237) | TeleportGlows / FIVESEC | — |
| stemptop.s:229 | White | pTEL_CENTRE (10528,10272) | TeleportGlows / FIVESEC | gt_MORTAN_TEL_ENABLED |
| stemptop.s:232 | Blue | pTEL_CENTRE (10528,10272) | TeleportGlows / FIVESEC | !(gt_MORTAN_TEL_ENABLED) && INAREA-P-NEAR_NORTAN_TEL && POS-P-mortan_scroll |
| stemptop.s:242 | Blue | P (person) | EnableMortanTeleport / MSG-MORTAN_TEL_SCROLL | — |
| stemptop.s:280 | White | pTEL_CENTRE (10528,10272) | EnableMortanTeleport / MSG-MORTAN_TEL_SCROLL | !gt_MORTAN_TEL_ENABLED && INAREA-P-NEAR_NORTAN_TEL |
| stemptop.s:282 | Red | pTEL_CENTRE (10528,10272) | EnableMortanTeleport / MSG-MORTAN_TEL_SCROLL | !gt_MORTAN_TEL_ENABLED && INAREA-P-NEAR_NORTAN_TEL |
| stemptop.s:284 | Blue | pTEL_CENTRE (10528,10272) | EnableMortanTeleport / MSG-MORTAN_TEL_SCROLL | !gt_MORTAN_TEL_ENABLED && INAREA-P-NEAR_NORTAN_TEL |
| tpalace.s:93 | Blue | pCEREBELLA (15364,14097) | EngageIncubah / HALFSEC && !gt_MET_INCUBAH && (DISTFROM-P-CEREBELLA-12 \|\| MSG-iCEREBELLA \|\| DAMAGED-CEREBELLA) | — |
| tpalace.s:94 | Red | pCEREBELLA (15364,14097) | EngageIncubah / HALFSEC && !gt_MET_INCUBAH && (DISTFROM-P-CEREBELLA-12 \|\| MSG-iCEREBELLA \|\| DAMAGED-CEREBELLA) | — |
| tpalace.s:98 | White | pCEREBELLA (15364,14097) | EngageIncubah / HALFSEC && !gt_MET_INCUBAH && (DISTFROM-P-CEREBELLA-12 \|\| MSG-iCEREBELLA \|\| DAMAGED-CEREBELLA) | — |
| wsoul1.s:224 | White | pSYMBOL_A (8192,9486) | UpdateLights / FIVESEC | gt_WELL_TELEPORT_ENABLED |
| wsoul1.s:225 | White | pSYMBOL_B (9473,8195) | UpdateLights / FIVESEC | gt_WELL_TELEPORT_ENABLED |
| wsoul1.s:226 | White | pSYMBOL_C (8183,6917) | UpdateLights / FIVESEC | gt_WELL_TELEPORT_ENABLED |
| wsoul1.s:227 | White | pSYMBOL_D (6913,8193) | UpdateLights / FIVESEC | gt_WELL_TELEPORT_ENABLED |
| wsoul1.s:230 | Blue | pSYMBOL_A (8192,9486) | UpdateLights / FIVESEC | !(gt_WELL_TELEPORT_ENABLED) && gt_ELEMENT_A_LIT |
| wsoul1.s:233 | Blue | pSYMBOL_B (9473,8195) | UpdateLights / FIVESEC | !(gt_WELL_TELEPORT_ENABLED) && gt_ELEMENT_B_LIT |
| wsoul1.s:236 | Blue | pSYMBOL_C (8183,6917) | UpdateLights / FIVESEC | !(gt_WELL_TELEPORT_ENABLED) && gt_ELEMENT_C_LIT |
| wsoul1.s:239 | Blue | pSYMBOL_D (6913,8193) | UpdateLights / FIVESEC | !(gt_WELL_TELEPORT_ENABLED) && gt_ELEMENT_D_LIT |

## Verification

- Twelve new cases cover emitter bounds/rate/physics, frame-rate independence, sprite rows,
  all 54 shipped targets across 11 levels, Mortan's flag gates/deactivation, level teardown,
  original-format save/load (including opaque record order/padding), sound file/repetition,
  moving-listener attenuation and voice cleanup. Existing save compatibility tests pass.
- All 58 level dossiers generated; Formats/Game project files still have no MonoGame dependency.
- Unverified: rendered/audible parity in a live graphical playtest; exact original CRT random
  sequence, renderer timing smoothing, DirectSound3D spatialisation/EAX.
