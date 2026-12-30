# Consumables: potions, food, herbs, mushrooms

Every drinkable/edible item action (actions.dat ids 0..21, 26..31, 68..81; 22..25 are thrown bombs, see
the ranged docs). The handler of action id *n* is the dword at `0x3669650 + n*0x20` (record +0x18), written by
`spell_init_all_defs` 0x68f430. It runs via `spell_use_by_index` 0x4168cc -> Special animation ->
`spell_cast_from_str` 0x417fc0 (event sound `WAV_DA<id>` = wavs.dat 0x33 + 2*id, see hud-actions.md).
Units: FX units are 30 ms ticks (the rebuild's `dt`). Rebuild: `Items/ItemUse.cs` (table + dispatch),
`Combat/CombatItemUse.cs` (modifiers, queue, damage, explosion, sparks), `Combat/ObjectEffects.cs` (queue).

Sparks: one kind-8 particle on the user per letter (scale 0.5 = emit rate, +0x18 = 100): H `0x4f3150`
(p91 row 64), M `0x4f32e0` (p91 row 32, record 0x2b8fb5c), C `0x4f2fc0`, R `0x4f2e30`, S `0x4f2b10`
(record 0x2b8fb5c). Immediate HP uses `obj_restore_stat_and_spawn_slotted_effect` 0x4585a8 (capped, green
number at ground +250); mana uses `npc_add_mana_with_marker` 0x458038. NPC use: not found (the handlers
are reached only through the action table; no NPC item-use path was traced - unverified).

| id | item | handler | immediate | over time | duration | sparks | status |
|---|---|---|---|---|---|---|---|
| 0 | apple | 0x401050 | +20 HP | - | - | - | done |
| 1 | bread | 0x401070 | +35 HP | - | - | - | done |
| 2 | fish | 0x401090 | +50 HP | - | - | - | done |
| 3 | chicken | 0x4010b0 | +75 HP | - | - | - | done |
| 4 | ham | 0x4010d0 | +100 HP | - | - | - | done |
| 5 | ale | 0x4010f0 | camera shake +1, +2 HP | - | - | - | done (shake: see Camera roll) |
| 6 | ptn_heal_l | 0x401120 | +65 HP | - | - | H | done |
| 7 | ptn_heal_m | 0x401170 | +125 HP | - | - | HH | done |
| 8 | ptn_heal_g | 0x4011f0 | +225 HP | - | - | HHH | done |
| 9 | ptn_heal_f | 0x4012a0 | +2250 HP | - | - | HHHH | done |
| 10..13 | ptn_mana_l/m/g/f | 0x401370 / 0x4013c0 / 0x401440 / 0x4014f0 | +75 / 150 / 250 / 2500 mana | - | - | M x1..4 | done |
| 14 | ptn_haste | 0x4015c0 | modifier `auto7` speed +20 | timed modifier | 1000 FX | S | done |
| 15 | ptn_strength | 0x401720 | modifier `auto8` strength +20 | timed modifier | 1000 FX | C | done |
| 16 | ptn_curing | 0x401880 | removes the drinker's poison entries (original: empties the whole queue, OB-008) | - | - | R | done |
| 17 | ptn_nomana | 0x4019b0 | consume, -15 mana, consume (2 units) | - | - | M | done |
| 18 | ptn_poison | 0x401a10 | queue +10, kind 1 | 10 HP per 5000 ms gate | trunc(rand*50/32768)*33+363 FX | C M | done |
| 19 | ptn_water | 0x401b20 | +1 HP | - | - | - | done |
| 20 | ptn_trippy | 0x401b40 | sparks only | - | - | H M C | done |
| 21 | ptn_booze | 0x401be0 | camera shake +5 (SICKMAN on a coin toss when the total is above 5) | - | - | - | done |
| 26 | mshrm_sick | 0x401cc0 | SICKMAN special (0x4158c4, below) | - | - | - | done |
| 27 | mshrm_mana | 0x401ce0 | +20 mana | - | - | M | done |
| 28 | mshrm_poison | 0x401d30 | queue +2, kind 2 | 2 HP per 10000 ms gate | 3960 FX | C M | done |
| 29 / 71 / 72 / 81 | herb_nothing / 3 / 2, mshrm_nothing | 0x401dd0 / 0x403f40 / 0x403f50 / 0x404b60 | consume only | - | - | - | done |
| 30 | herb_heal | 0x401de0 | +20 HP | - | - | H | done |
| 31 | herb_cure | 0x401e30 | as ptn_curing | - | - | R | done |
| 68 | herb_bheal | 0x403d60 | +200 HP, consumes 2 | - | - | HHH | done |
| 69 | herb_hex | 0x403e10 | +15 mana, +15 HP | - | - | H M | done |
| 70 | herb_poison | 0x403ea0 | queue +1, kind 2 | 1 HP per 10 s | 3960 FX | C M | done |
| 73 | herb_str | 0x403f60 | modifier `musha` strength +3 | timed modifier | 1980 FX | - | done |
| 74 | herb_magic | 0x404090 | modifier `mushb` magic +2, +40 mana | timed modifier | 1980 FX | M | done |
| 75 | mshrm_mad | 0x4041f0 | modifier `mushc` strength/speed/combat +5 | timed modifier | 1485 FX | - | done |
| 76 | mshrm_acid | 0x404320 | 50 Water-affinity damage, ring burst (0x459448) | - | - | - | done |
| 77 | mshrm_bigmana | 0x404360 | +40 mana, SICKMAN special | - | - | M | done |
| 78 | mshrm_dpoison | 0x4043c0 | queue +1, kind 2 | 1 HP per 10 s | 65535 FX | C M | done |
| 79 | mshrm_trippy | 0x404460 | 5 Water damage; 0x47e998 daze (below) | ai +0x2b0 confusion sequence for 15 s, sound 0x2ff | 10 | - | done; gates unverified |
| 80 | mshrm_boom | 0x4044a0 | `fx_explosion_area_damage` 0x4806d4 at user (ground +250): r512, trunc((512-d)/512*50) Fire, d = h - size - 256 | - | - | 16 bolt debris, sound 0x308 | done (size field uninitialised in original: 0 used) |

## Camera roll (ale, booze)

`gfx_camera_shake_add_and_maybe_apply_sickman` (0x47e084) adds the amount to the shake intensity 0x3575f40 (float).
When the new total is above 5.0 (float 0x367d318), `trunc(rand() * 2.0 * (1/32768))` (floats 0x367d31c / 0x367d320)
!= 0 - half the time - applies the SICKMAN special to the **player** (`g_player_obj_id`). Ale +1 alone never rolls
the view (the roll starts above 2) and decays in 250 ticks; one booze (5) rolls up to 0.3 rad and stays above 2 for
750 ticks (22.5 s); a second booze (or ale after booze) can make the hero sick. The roll itself is camera.md A9
(`Camera/CameraShake.cs`). The only callers of 0x47e084 are ale and booze.

## SICKMAN special (mshrm_sick, mshrm_bigmana, booze)

`gfx_obj_apply_special_sickman_model` (0x4158c4): renderer +0x1cc takes the person's controller slot (ai +0x130),
+0x154 (`ai_actor_install_string_pair_record_array_child_130` ai 0x10007910) installs the Special clip
`Special\SICKMAN` (strings 0x367707c + 0x3677074, mcap/SPECIAL/sickman.cc0) with one named
event `"V"` (0x3677088) at position 180 (0xb4), owner = the item user, and +0x1d8 (`ai_obj_add_child_to_slot_130`
ai 0x1000a9e0) puts the old controller back behind it (a run-once sequence [SICKMAN, old]). The event goes through
`script_cb_run_action_tag` (0x530b10), whose `'V'` case is `fx_spawn_owned_particle_b12` (0x51d974): sound 0x2bd at
"P", **10 damage** to the owner with no resistance (`combat_apply_damage_at_obj` 0x45b3f8, floating number), and a
kind-12 vomit particle emitter (rate 0.2 float 0x3688c74, timer 40, init 0x51d9d0: 20 below the owner, vz -10,
5..14 sized, ground-kill callbacks).
Rebuild (`CombatSystem.ItemSickman` / `TickSickman`, CombatItemPresentation.cs): the original runs the item at the
drink clip's `S_` event, the rebuild at once, so the SICKMAN clip starts on the next tick and replaces the drink
clip; at frame 180 sound 0x2bd, 10 damage and the vomit emitter. Not checked: whether the interrupted drink clip
resumes afterwards (the [SICKMAN, old] order).

### Vomit particles (2026-10-27)

The emitter is `fx_spawn_particle_typed` (0x466bbc) behaviour 12 (0x4f11a0), rate 0.2 per FX tick (float 0x3688c74),
timer 40 (+0x18, `misc_float_timer18_tick_expired` 0x4f3d40), so eight drops over 40 ticks. Each emission point is
`0.7 * limb 11's point a (renderer +0x248 index 0xb) + 0.3 * the render point (+0x22c)` (doubles 0x3687548..70);
the drop (init 0x51d9d0) starts 20 lower (float 0x3688c7c) with velocity (0, 0, -10) and **no** acceleration, art
record 0x21f81f8 = page 91 (168,96) 16x16, oriented billboard 0x47c7e0, size `5 + trunc(rand*10/32768)`, ground
kill 0x4f8610, no age kill. Its +0x5c (0x4f66c0) leaves a child per update: same art, velocity x0.25 (doubles
0x3687b90..a0), acceleration z -1, size `trunc(trunc(max(size, 5)) * rand/32768)`, plain billboard 0x47c6f0, ground
kill, and on death (+0x60 0x4f5c60) a terrain splat of 1.5 x its size that grows for 50 units (the HexStake blood
decal). The drops fall straight down: a short stream under the bent-over head with a puddle of splats.
Rebuild: `Fx/StatusParticles.cs` (`ParticleSystem.Vomit`, called from `TickSickman`). Approximations: the render
point +0x22c is animation point 0 (as for the release sparks, spell-fx.md), limb 11's point a uses the shared
`SET.TY8` skeleton (`PlaySession.Skeleton`).
Screenshot: `build/consum6/vomit/play_021.png` .. `play_023.png` (`--console "@use mshrm_sick" --script "_:4,C_:0.2,_:9"`).

## mshrm_trippy daze (0x47e998)

`fx_pool100_add_or_extend_actor_status_effect(obj, 10.0)` (float 0x36765f0): nothing for a friendly NPC
(`actor_is_friendly` 0x455b64; never the player); renderer +0x2b0 (ai `confusionspell`,
`ai_vtbl_1007c108_slot_172_start_special_ms2hl_sequence` ai 0x1000ba40) with 1.5 * 10 = 15 s (double 0x367d3a8);
sound 0x2ff at the person; then a status particle (kind 1, rate 0.05 float 0x367d3b4, init 0x4e64e0 =
jitter-xy spark raised 50, sprite variant 0x2b90750) whose timer (+0x18, 0x4f3d40) is `10 * 33` = 330 FX ticks,
or an existing one's timer is raised to that. Also used by the spell-124 missile hit (0x4f82e0).

The ai sequence goes into the person's **priority slot** ai +0x134 (ticked instead of +0x130 / +0x12c by
`ai_obj_update_active_child` ai 0x10055300); the old one is deleted:

```
Timeout(15,                                   ai_timed_obj_ctor ai 0x1006f390 (done at the deadline or when the inner is)
  Sequence random(                            ai_value_ref_ctor(list, 2)
    Timeout(5, Wander),                       0x98-byte component ai 0x100210d0 = the Wander component
    [Timeout(10, attack object "p" -> "P")]   only if ai_is_special_entry (the actor's 'P' record, 0x100845a0)
    Timeout(1, Sequence random(Capture special\ms2hl1, special\ms2hl2, special\rnmebc2))))
```

The attack step and the staggers are only added when `ai_obj_get_indexed_field28` (ai 0x10059f90, a per-map-index
table, not decoded) is non-zero. Gate: renderer slot +0xb4 (`ai_obj_query_linked_or_first_dword` ai 0x100046e0)
non-zero skips everything.
Rebuild (`Scripting/ConfusionSequence.cs`, `ScriptActor.Override`, `CombatSystem.ItemDaze`): the hero gets
Timeout(15, random[Timeout(5, Wander), Timeout(1, random staggers)]) in the new priority slot; while it runs the keys
and clicks do not take the hero back (no ReleaseToPlayer), then control returns. Unverified: the field28 gate (taken
as true), that the player is not given the 10 s attack step (the hero attacking "P" = itself is skipped), the +0xb4
gate's meaning for the hero (taken as "proceed"), and that player input is really ignored under +0x134 in the
original (inferred from the slot priority). The timeouts use game time (the AI clock).

### Daze sparks (2026-10-27)

The particle part of 0x47e998: an existing entry of the person whose init (+0x30) is 0x4e64e0 gets its timer
raised to `max(old, duration * 33)` (float 0x367d3b0) and nothing else happens; otherwise a new behaviour-1 entry
(0x4f14f0: the person's render point, renderer +0x22c) with rate 0.05 (float 0x367d3b4), timer `duration * 33`
(330 FX ticks for the mushroom), so a spark every 20 ticks. The spark (0x4e64e0) is jittered x/y by
`trunc(rand*128/32768) - 64`, raised 50 (float 0x3686d98), art record 0x2b90750 = page 91 (210,98) 46x43 (a
question-mark sprite), type 1, lit billboard 0x47c6f4, **no movement**; 0x4e6690 grows its size from 1 by
`2 * dt * rate` (rate 1), clamps it at 50 and turns the rate to -2, and kills it below 1 (about 37 ticks).
Rebuild: `ParticleSystem.Daze` (`Fx/StatusParticles.cs`), called by `CombatSystem.ItemDaze`. The render point is
approximated by animation point 0 (unverified against the original renderer: the spark may sit higher there).
Screenshot: `build/consum6/daze/play_011.png` (`--console "@use mshrm_trippy" --script "_:4,C_:0.2,_:3"`).

### Saving (2026-10-27)

What the original saves, and what the rebuild does (docs/formats/savegame.md 6):

- **Camera roll**: MISCSTART intensity + phase (0x59bc70 / 0x59bad0), CAMSTART roll + roll goal (0x59c140 /
  0x59bff0). Restored and written by the rebuild (`HeroSave`, `PlaySession.LoadWorld` / `SyncWorld`). So a
  load mid-booze keeps rolling, as in the original.
- **Daze sparks, vomit, scripted fire / burn boxes**: all are entries of the 100-slot emitter pool `g_fx_particles`,
  which the original saves whole in EMSTART (0x59a0a0, handler ids via `g_fx_handler_table` 0x67b780). The rebuild
  reads and writes these three kinds (`Fx/FxEmitterSave.cs`); the emitted particles (g_fx_pool10k) are not saved by
  the original either, so a load restarts the stream from the emitter.
- **Daze (confusion sequence)**: the original keeps it in s_ai.sav (the actor record's optional reference +0x134);
  the rebuild cannot decode that, so it writes `daze <seconds left>` to its `s_rebuild.sav` sidecar and puts a new
  sequence with that time in the hero's priority slot on load (the random step restarts). Loading an original save
  infers the time from the hero's daze-spark record: `1.5 * timer / 33` s.
- There is no separate "burning" person state in the original: FX_BurnPerson and the coloured Burn / Fire
  commands are ground-box emitters copied once from the person's position (spell-fx.md "Scripted Fire and Burn");
  they persist through EMSTART like the other emitters above.

## Timed modifiers

Records of 0x4c bytes in the global list 0x35559a4 (max 32 for all objects; MISCSTART). The item handlers scan
the GLOBAL list by tag only: a record with the same tag on any object is just re-timed (no stacking; the
values are not re-added) - also when it belongs to another object (original; the rebuild searches only the
drinker's records, OB-010). Full list: nothing happens (the item is still
consumed). `obj_stat_modifiers_tick_and_apply` 0x46aa80 counts the timer down per FX unit and drops it at <= 0
(and at once when no object on the level has the record's name);
`obj_recompute_stats_with_modifiers` 0x46ab60 adds them into the effective attributes. These already persist in
the save (rebuild `MagicSave`). There is no HUD buff icon in the original; the character sheet shows the
effective values.

## Object-effect queue (poison / regeneration)

0x2092f68, 32 x 0x24 (name, +0x10 amount, +0x1c gate kind, +0x20 timer). `fx_queue_object_effect_entry` 0x41ac00
posts pan202 ("Poisoned") for the hero with a positive amount. Ticked by 0x5839d0 (gates 1000/5000/10000 ms of
real time; the timer in FX units). **Saved in the original:** `save_write_misc` 0x59bc70 writes count + entries
after the dove table and serial counter; `save_read_misc_section` 0x59bad0 reads them back. The rebuild now
writes it there (byte-compatible; rewritten only when changed). A load keeps every entry's saved owner name: the
load's strcpy-"P" loops (`level_load_cam_invis_models` 0x598bf0) run before 0x59bad0 reads the queue, and
`level_finish_load_and_init` 0x58f810 (with the same loops) runs only on a new game and a level change, where
0x58eec0 / 0x465bc0 have already dropped every non-"P" entry. At an open gate the tick looks the owner up by name;
an entry whose owner is not on the level (or is dead) is removed then, so after a load such an entry waits under its
saved name, applied to no one, until its kind's first gate (rebuild: `ObjectEffect.OwnerName`; savegame.md 6.2).
The gate accumulators are not saved (they restart).

## Original bugs

Fixed at runtime (docs/original-bug-fixes.md; each switchable back to the original, save bytes unchanged):

- **OB-008** Curing (16, 31, and the Cure spell 0x4083b0): the removal loop decrements the queue count on every
  pass and re-examines the same index, so the whole queue is emptied - every object's poison and healing. The
  loop's test (name == target and amount > 0) shows the intent: remove the target's poison only.
- **OB-010** Item modifiers look up the existing record by tag in the global list, so re-drinking refreshes another
  object's record with that tag instead of the hero's (e.g. an NPC carrying `auto7`).

Withdrawn: OB-009 (loaded NPC queue entries moving onto the hero) is not an original bug: a load keeps every
entry's owner (above), and the rebuild does the same (docs/original-bug-fixes.md OB-009).

Kept:

- Elemental Shield (0x407160) has the same global `auto4` lookup (combat-magic.md); not fixed.
- mshrm_boom passes a stack record whose +0x44 size and +0x40 owner are uninitialised.

Rebuild fix in passing: the Slow spell's modifier tag is `slow` (0x3676914), not `auto7`; with `auto7` the
haste potion would have only refreshed a Slow debuff.
