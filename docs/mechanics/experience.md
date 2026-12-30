# Experience and levels

Reviewed against the original's program and the shipped data, 2026-10-25.
Addresses below are game executable VAs.

## Kill awards and credit

`obj_spawn_npc_from_info` **0x613ff0** copies cinfo archetype **+0x4c** to GameObj **+0x34**.
This is an explicit signed 32-bit XP amount (`CharacterProfile.Numbers[0]`), not a formula based on enemy
level, HP, strength, equipment, damage dealt, or the hero's level. Archetype +0x50 supplies the separate
level byte. Retain the spawned value even if the archetype subsequently changes.

`combat_apply_hp_delta_to_obj` **0x45e1ac** rewards the transition from nonzero HP to zero only when
all of these hold: target is not the hero, death/cinematic mode **0x357dbd0 == 0**, and transient XP-credit
flag **0x3557b1c != 0**. Already dead targets return before awarding. Archetype death kind 3 ignores damage.
`npc_apply_amount_by_info_flag` **0x4660e4** checks NPC-info **+0x18** (copied from cinfo +0x24 by
**0x675460**): nonzero means friendly and **loses** the victim's XP value; zero means **gains** it.
Neither kill path scales the amount. Zero-valued victims still go through the amount-message routine.

The credit flag belongs to the damage operation, not accumulated participation:

- Hero melee / physical projectile damage: `combat_apply_damage_to_obj` **0x41b4e0**, move-hit wrappers
  **0x40b410..0x40b9c0**. Hero source sets credit; the damage wrapper clears it after use.
  Wounding a target and letting another NPC finish it does not earn credit.
- Hero spell projectile hits: e.g. **0x5797d0**, **0x578ee0**, **0x577d20**, and lightning **0x5bbcfc**
  test the caster/source ID. Rebuild arrows, bolts and spell missiles retain their owner until impact and
  share the lethal-HP path. Casting alone does not award character XP.
- Some original effects deliberately set credit independently of attacker identity: tracked minecart
  contact **0x5344b0**, periodic damage entries **0x5839d0**, spell-299 area effect **0x5b35c4**.
  Minecart contact therefore credits NPC kills even though it has no attacking fighter.
- Original explosion **0x4806d4** has an unusual extra comparison of the hit-list index with the player ID.
  This is original behaviour, not authorization to fix it. Full effect-by-effect explosion/status parity is
  outside the implemented effect catalogue; do not infer universal hero credit for every original effect.
- `KillC` (**0x5eb490**, command branch) sends a person to limbo and removes it; it does not damage it or
  grant kill XP. `RemoveC` likewise has no reward. Scripted deaths using actual damage depend on that
  damage wrapper's credit flag; killing by script is not universally an XP source.

The rebuild previously never called either XP routine from combat death: this caused the Ravenscar report.
`Fighter.ExperienceValue` now snapshots the profile at spawn, or GameObj +0x34 from a loaded current-level
or limbo record. Hero-attributed lethal damage, friendly penalties, and cart contact use the original rules.

## Ravenscar and the supplied save

The shipped `maps.dat` / hex-stone scripts identify exterior **ravcar** as Ravenscar. Interior/sewers are
**ravint1**. `build/saves/latest/entry.json` names ravint1; `s_main.sav` confirms it. The hero has
**428 XP, level 5**. The level-5 threshold is 600 total XP, so a kill need not cause a level change.

`data/script/chars.s` maps the level's people to these shipped `data/cinfo.dat` profiles;
`ravcar.s` and `ravint1.s` place them:

| Location / persons | Archetype | HP | XP per kill |
|---|---|---:|---:|
| ravint1 RAV_SPIDER_1..4 | Mmonster_Spider | 30 | **2** |
| ravint1 RKI_SKEL_1..5; ravcar RC_SKEL_* | Rundead_skel1/2/3 | 75 | **6** |
| ravint1 RKI_BODY_1..5 | Rundead_zombieKnight | 400 | **11** |
| ravcar RC_ZOMBIE_* | Rundead_zombiePeon | 350 | **10** |
| ravint1 ELSBETH / ELSBETH_BODY | Rcitizen_ElsbethGhost / Rcitizen_ElsbethBody | 10 / 5000 | 0 |

All four spiders and all ten skeletons/knights are alive in the supplied save. Its rebuild sidecar carries
these newly placed people; their rewards therefore come from the shipped profiles. Original PSTART/LSTART
people instead retain their stored XP values.
The regression loads the original files plus sidecar, completes the pending level entry, kills a spider through `CombatSystem.Damage`, checks **428 -> 430**,
checks no duplicate corpse award, and serializes/reloads XP. These enemies do **not** give zero XP in the original.

## Quest rewards and skill use

`quest_award_xp_for_flag` **0x5f69d4** (`AwardEP flag`, dispatched by **0x5e9d30**) awards the flag's
**signed 16-bit** value, only if it exists. The same general award/level-up routine handles quests and kills.
`ChangeXP archetype flag` (**0x5f8d58**) replaces archetype +0x4c with the signed flag value; it affects future
spawns, not existing victims. Shipped `dhex2.s` uses this for Tamaran (`xp_D2_TAMARAN`).
`RememberEP` copies hero XP to **0x1e786a0**; `EPCHANGED` compares that snapshot with current XP.

The direct callers of `player_award_xp_and_level_up` are the kill and quest routines above. There is no
additional character-XP award for swinging, hitting, blocking, ranged use, picking up items or merely casting.
Spell-school “XP” is a different system: **0x418848** pays nonzero mana cost once for a hero cast and calls
**0x418908** for each elemental mask bit. It changes affinity shares, not GameObj +0x34 or level.
Tier is 1 below cost 10, 2 below 50, 3 below 100, 4 below 200, otherwise integer cost/50;
amount is tier * **0.001** (double at **0x36774a0**, checked in the original executable).
Drain **0x418a98** and normalization redistribute the other shares. `SpellRules.Award` implements this;
`MagicSave` preserves the floats at GameObj +0x7c..+0x8c. See the magic tests for affinity rules.

## Thresholds and level-up effects

`player_award_xp_and_level_up` **0x5177e4** adds signed XP to the 32-bit total with wrapping arithmetic,
then compares the total as unsigned with the threshold for the **current** signed-byte level. Thresholds
are absolute totals, not XP remaining or XP consumed. Each crossed threshold increments the level byte
and adds **6** to the unsigned 16-bit advancement-point pool, repeating for a large award.

The **41 uints at 0x6b8410** were checked directly against the original PE bytes:

```
level  0..10: 0, 75, 150, 250, 400, 600, 1000, 1500, 2000, 2500, 3000
level 11..20: 4000, 5000, 6000, 7500, 9000, 11000, 13000, 15000, 17000, 20000
level 21..30: 25000, 30000, 35000, 40000, 45000, 50000, 55000, 60000, 65000, 75000
level 31..40: 85000, 95000, 110000, 130000, 150000, 170000, 190000, 210000, 230000, 250000
```

Above level 40, threshold = 250000 + (level - 40) * 1000000. Initial hero level is 1; initial points are 6.
The original assumes valid nonnegative levels when indexing; signed-byte overflow/corrupt levels are not
meaningful supported progression. `Experience.Threshold` retains the rebuild's existing negative-level guard.

Level-up does **not** automatically heal, refill mana, increase HP/mana maxima, add base stats, or spend
advancement points. Those only change through their own systems (including spending the six points on the
character screen). `player_consume_amount_notify` **0x5177a4** uses a signed comparison, clamps XP loss to
zero when loss exceeds current XP, and never demotes the hero or removes earned points.

## Feedback and screens

`ui_post_amount_message` **0x41fcfc** formats `pan206 + pan211 + signed amount + pan212` for an award,
green, with **1500/3000 ms** message-line durations; loss uses **pan207**, red. Each level-up posts **pan201**,
green, **5000/10000 ms**. `MessagesOff` suppresses text, not awards or advancement.
There is no separate XP floating-number burst: combat floating numbers show HP damage/healing.

For every level gained, **0x5177e4** checks whether `hex-stone-activation.wav` is already playing and, if not,
runs the `CompleteQuest` VIG. Shipped `data/script/common.s` defines that VIG as one `PlaySFX` of that wav.
There is no invented level-up sound or auto-opened stats screen. The rebuild checks both playing audio and
requests awaiting the audio tick, and executes the VIG independently of a suspended script wait
(`script_run_node_frame` **0x618fe0** starts with its wait flag cleared).

Character screen builder **0x66b750**, controller **0x42cb10**, shows at art y=402: HP/current max,
mana/current max, level, **total XP**, and **absolute next threshold**, with labels at y=421.
XP is formatted as signed decimal (`crt_itoa_signed`); the underlying bits remain unsigned for thresholds.
`CharacterScreen.Build` already matches this. HUD feedback is the green/red message line; there is no
new XP meter. Tests decode the actual bitmap glyph commands for the stats row.

## Save compatibility and verification

No new original save fields or format revisions. `PersonRecord` preserves raw bytes:

| State | Original location | Rebuild |
|---|---|---|
| Hero total XP / NPC kill value | GameObj +0x34, 4 bytes, PSTART and LSTART | WorldState.Experience / Fighter.ExperienceValue |
| Level | GameObj +0x38, signed byte | WorldState.PlayerLevel |
| Unspent points | global 0x6b84b4, ushort; MACSTART at 16*0x208 + 10*0x2b0 | WorldState.StatPoints |
| RememberEP snapshot | s_script head +21, 4 bytes (0x1e786a0) | WorldState.RememberedExperience / HeroSave |
| Slot-list displayed level | save.dat entry +0x82, short | SaveSlotIndex / SaveService |

`OriginalSave` / `HeroSave` already write hero XP, level, points and RememberEP; the previous document's
claim that RememberEP was not saved was stale. Loaded NPC rewards now come from their saved bytes, including
zero, rather than re-reading a possibly changed archetype. Rebuild-only people also preserve the spawn-time
reward in an optional XP column of the existing sidecar body record; older bodies without that column still
use the shipped profile.

Tests: `ExperienceTests`, `ExperienceCombatTests`, the new arrow and firebolt kill cases in
`RangedCombatTests` / `MagicTests`, and existing `HeroSaveTests` / `SaveFormatTests`.
The supplied-save test needs `build/saves/latest`; game-data tests use `SB_GAME_DIR` and read shipped data.
Verification uses managed tests and source/PE inspection, not an original-game runtime comparison.
