# Kraken (Deep Desert)

`PlaceKraken NAME RECT`, which dune.s uses for K1..K8. It's in script_handler_person_control_commands (0x5c4130).

- **Centre:** `(ushort)(x + (w >> 1))`, `(ushort)(y + (h >> 1))`. The angle is the rect's +8 float.
- **Tentacles:** for i = 0..7, NAME+i (chars.s: K10..K17, Tmonster_KrakenT, model SKTent, cinfo type 5) is placed at the centre. Its angle is the rect angle + i * 0.78531495 (the double at 0x36953b8). Renderer +0xb0 (ai 0x10004620) clears its tasks, then hp = hp_max = 0. The damage wrappers skip persons with hp 0, so the tentacles can't be damaged.
- **Body:** NAME (Tmonster_Kraken, model Skraken, cinfo type 4) is placed at the rect angle. Renderer +0x290 (ai 0x1000b7f0) installs the controller (class ai:0x1007e01c), then +0xe8 (ai 0x1000ace0) runs.
- **Early exit:** any placement that fails ends the command.
- **makecorpse NAME:** clears the tasks of NAME. It then zeroes hp on the person named in the PlaceKraken stack buffer. That's an original bug, and the rebuild keeps it.

## Bodies and motion

Neither creature is procedural. Both are posed from mocap clips on their own skeletons (`MotionLibrary` "kraken" and "tentacle", chosen by cinfo type in `CombatSystem.CreateAnimator`).

- **Kraken (type 4, mcap/KRAKEN):** 27 points, 9 limbs (the body and 8 "claw" mandibles). NORM `Info.txt` has one entry, `claw1` (241 frames). `Derive.txt` maps `fall1` and `step` to `claw1`. The body loops `claw1`.
- **Tentacle (type 5, mcap/TENTACLE):** 8 points, 4 segments. NORM `INFO.TXT` lists tmot3..tmot12, which is clip table 0..9 (frames 241 241 241 241 241 141 141 241 121 241). Point 7 is the tip: the selected joint cached at +0x54 (ai 0x10058e90 for type 5).
- **Flags:** both `ctype.txt` files have haswalks = hasstances = ishumanoid = 0. There are no stances, walks, foot tables or hit reactions. The tentacles are posed only by the controller.

## Controller (`Combat/KrakenController.cs`, class ai:0x1007e01c, 0x40 bytes)

Fields: +4 state, +8 sector, +0xc choice, +0x10 timer (frames), +0x14 hits. +0x18, +0x20, +0x28 and +0x30 are the clocks of state 4, state 6, the slot-6 cast and state 9. The AI clock runs at 1.5x real time, and a frame is 1/120 s of it.

- **Slot 4 (ai 0x1002dcf0), every AI tick:**
  - If d < 130, the body hits the target (host +0xc8), every tick and also when the kraken is dead. The rebuild limits
    this: OB-029 in [original-bug-fixes.md](../original-bug-fixes.md).
  - **Request:**
    - From Coiled (0): 800 < d < 1800 gives Spread (1). d < 700 gives Strike (8). The sector comes from the target angle plus a random value scaled by the hit count (ai.dll's own rand). The choice comes from {2,3,0,4,1}.
    - From any other state: d > 2200 or d < 730 gives Coiled. Otherwise the request is Ripple (5). It becomes Sweep (4) once 15, 6 or 3 s have passed below 1600, 1200 or 1000. It becomes Ring (6) when the slot-6 cooldown has run out. It becomes Spit (9) on a 1-in-10 roll after 10 s when there are more than 3 hits.
    - A dead kraken requests Dying (7).
  - **Transition (`ai_state_request_transition` 0x1002dba0):** each request is used once. In state 1 a Spread request becomes 3; states 0 and 1 take the other requests directly.
  - **Timer (`ai_state_timer_advance` 0x1002d940):** the timer runs at dt * 120.
    - Durations: the clip's frames for states 2, 3, 6, 7, 8 and 9; frames + 0x8c for 4; frames + 0x15e for 5.
    - When a state ends, states 0, 1, 2, 7 and 8 go to 0, and the others go to 1.
    - Dying clamps at frame 60.
  - **Events (0x1002cfc0):**
    - Strike, frame 110: sound 0x2eb at the tip (host +0x1b8). The target takes two hits if it is within 100 of the tip, and one more if it is inside the ±0.3927 cone and nearer than the tip.
    - Ring, frames 70, 85 and 100: spell 0x149 rings at 1000, 1100 and 1200.
    - Spit, frame 50: spell 0x148 from each tip at the target ±35.
  - **Tentacles (0x1002ca00, 0x1002cb10, 0x1002cca0, set by 0x1005a870):** each tentacle gets a clip and a frame.
    - Clips: Sweep tmot12, Ripple tmot11, Ring tmot10, Dying and Spit tmot9. Strike gives the struck tentacle table entry `choice` (tmot3..tmot7) and the others tmot3. Every other state gives tmot8 (laid out or coiling).
    - Frames: Sweep is staggered by 20 frames. Ripple goes in the order 0 4 1 5 2 6 3 7, 50 frames apart. Coil plays backwards. In a Strike the neighbours follow at 1/2.1, 1/3, 1/4 and 1/5 of the frame and come back after the halfway point.
- **Slot 6 (ai 0x1002e190):**
  - Casts S_328 on a cooldown of 14 s, minus 3 s each after more than 5, 10 and 15 hits, minus 3 s more when d < 700.
  - It doesn't cast in states 0, 2 or 8, or when d >= 1600 and there are no hits.
  - The body plays `claw1` (table entry 0) with the S_328 marker at frame 60. The close form (d < 500 and more than 3 hits) has two markers, at 60 and 70, and its records carry object 0 instead of the target's handle.
- **Slot 13 (ai 0x1002dce0):** hits++. Renderer +0xa4 (ai 0x10006e50) calls it from combat_apply_hp_delta_to_obj (0x45e1ac) on every damage call to a living person. The rebuild does this in `CombatSystem.Damage`.
- **The blow (host +0xc8 = 0x530dc0):** for a type-4 source this is 0x45ac40, which deals 50 damage with armour kind 1 and fractions 0/1/0. Sound 0x2ea (WAV_FX_KrakHit) then plays at the kraken. The rebuild does this in `CombatSystem.KrakenHit`.

## Spells (`Combat/CombatKrakenSpells.cs`)

- **Casting.** The tentacle events call host +0x178 = `spell_cast_with_source_stack_args` (0x533d60) ->
  `spell_cast_with_source_override` (0x418790) with the tip as the source ((int) x, map y, height); spit targets are
  `(int)(rand70 + target x - 35)`, `f32(rand70 + target y - 35)` (two ai.dll rands per tip), ring targets
  `ftol(sin(a) * dist + tip x)`, `f32(cos(a) * dist + tip y)` with a = i * 0.78531498 (float ai 0x1007d370) + base. The
  body's S_328 marker goes through `script_cb_run_action_tag` (0x530b10) -> `spell_cast_from_str` (0x417fc0), which
  plays the 0x148 event sound at the body and casts at the target object (selector -1) with no override: the
  non-humanoid source is the body's map position at ground + 300 (ai 0x10058e90). Both paths need only a living caster
  (`spell_can_cast` 0x418f18). The AI tick runs before the fx update, so a tentacle's missile skips its first update
  (+0x35); the body's marker fires after the rebuild's fx update and needs no skip.
- **0x148, spit** (`fx_pool10k_spawn_lobbed_projectile_n_cdecl` 0x4097f0): sound 0x2e9 at the source,
  `fx_calc_lob_velocity` (0x5be3a8) to the target's ground + 100 (`fx_get_source_and_ground_target` 0x405d6c), gravity
  -2, motion 0x4681c0, art 0x20939b8 (page 88 (96, 64), the spider goo's) drawn oriented (0x47c7e0) at size 50. Its
  death (0x4f5c60) leaves the goo splat at 1.5 x size.
- **0x149, ring** (`fx_pool10k_spawn_straight_projectile_ground_hug_burst_damage_cdecl` 0x409a90): sound 0x2e8 unless
  `gfx_pos_far_from_camera(8)` (0x5a7aec); velocity (target - source) set to length 32 (float 0x3676a70); motion
  0x56ec50 keeps it on `map_get_height_at_b` + 32, so raised features (walls) stop it through the ground test; art
  0x2b8d2dc = page 65 (0, 224), 8 frames at rate 0.5 (0x4f6ef0), size 30, plain billboard 0x47c5f0. Each update its
  +0x5c (0x575410) lights 0x20 at the missile and leaves a still copy that lives 8 frames (16 units, 0x4f6f60).
- **Hit** (both, `fx_pool10k_cb54_missile_hit_check_burst_damage` 0x57d4c0): the first body by descending object id with
  hp != 0 within 150 that `fx_missile_hits_obj` (0x47cc98) accepts (the caster excluded; the tentacles have hp 0) takes
  the Earth burst of 50 (`combat_apply_damage_with_burst_effect_b` 0x45902c), after the zone pick (0x47d258: a game
  rand only 60..120 above the ground). Otherwise `fx_missile_hit_check_ground` (0x47d8c4) ends it below the ground,
  stepped back by one update. Out of map bounds (0x57dfa4) they vanish without a death callback.
- **Approximation:** the far-from-camera test takes the detail gate (level 8 against 0x200d520) as passed.

## Not ported

- **Death scream:** the cinfo scream set "KK" (screams/KK) is not played. NPC death screams are not ported in general.
- **Persistence:** the controller (save class 0x3f) isn't saved. When dune is loaded from a save, each kraken gets a fresh controller (`ScriptWorld.AdoptKrakens`).
- **Ground fit:** non-humanoids are posed at the ground height under their origin, with no foot fitting.
