# Spell particles

Researched 2026-10-25 from the original's programs and the shipped scripts.
This is an initial shared particle port, **not complete original FX parity**. Coverage below distinguishes
casting presentation from spell release behaviour. The complete spell/handler catalogue is in
[combat-magic.md](combat-magic.md#a1-spell-data-and-catalogue).

## Original system and time

`game:0x4dfc10` updates two pools: 100 owner/box/point emitters (0x34 bytes each), and 10,000
particle descriptors (100 bytes each). New particles skip their first pool update. An emitter accumulates
`fraction + dt * rate`, calls its position callback once per whole emission, then its descriptor initializer.
Its death callback runs after emission. Pool update order is integration (+0x50), collision (+0x54),
age (+0x58), auxiliary callback (+0x5c), then death (+0x60). Removing a particle swaps the last record.
Particle coordinates are X, map Y, height; animation/render coordinates are X, height, map Y.
`dt` is in 30 ms FX units, as in the existing magic delivery simulation.

Important descriptor offsets: +0x00 position, +0x0c velocity, +0x18 acceleration, +0x30 UV table,
+0x34 signed animation period, +0x38 frame accumulator, +0x3c frame rate, +0x40 owner,
+0x44 billboard half-size, +0x48 auxiliary countdown. **+0x44 is size, not lifetime.**
`0x4681c0` uses explicit Euler: position first, then velocity. `0x4f6f60` increments the frame accumulator
by `dt * frameRate` and kills at the animation period. For example eight frames at 0.25 live 32 FX units.
`0x4f8610` kills below the original integer ground-height test. The new Game `ParticleSystem` expresses
these behaviours as shared descriptors rather than native pointers. Original frames supply colour and
intensity ramps; no invented RGB interpolation or procedural line spheres are used.

`game:0x683ed0` builds UV records: eight 16.16 UV dwords plus the page byte at +0x20, stride 0x24.
All assets are read as shipped. Platform renders camera-facing quads, rotates oriented descriptors by
projected velocity, uses depth reads without depth writes, and restores render state. Additive ONE/ONE
preserves the black backgrounds of particle pages; alpha testing discards keyed pixels before blending.
Original plain/oriented quads route through list 1 (`0x5d84cc`, `0x4deb5c`, `0x42c730`); list-2 and
lit/ground-glow paths are distinct (`0x4ded7c`, `0x4de56c`, `0x4f4ea0`). Their complete lighting and
render-list equivalence remains unverified; the current renderer does not implement terrain glow.

## Casting at the hands

`game:0x4180c0` (`BS_`) checks the spell's school mask and cycles its five bits until at least five emitter
allocations have been attempted. Each uses behaviour 9 (`0x466bbc`), rate 2.0 and an elemental initializer:

| mask bit / element | initializer | UV descriptor | page | U | V | pixels | size | gravity | frames / rate |
|---|---|---|---|---|---|---|---|---|---|
| 1 Air | 0x4ed5e0 (body labelled 0x4ed5e8 in C) | 0x2b8fb5c | 91 | 0 | 32 | 16×16 | 5..14 | -2 | 8 / 1 |
| 2 Earth | 0x4ed420 | 0x2b8fa3c | 91 | 0 | 64 | 16×16 | 5..14 | -2 | 8 / 1 |
| 4 Spirit | 0x4ed340 | 0x2b8f7fc | 91 | 0 | 48 | 16×16 | 5..14 | -2 | 8 / 1 |
| 8 Water | 0x4ed500 | 0x2b8fc7c | 91 | 0 | 0 | 16×16 | 5..14 | -2 | 8 / 1 |
| 16 Fire | 0x4ed260 | 0x2b8f91c | 91 | 0 | 16 | 16×16 | 5..14 | -2 | 8 / 1 |

Each frame advances U by 16. Fire's red dusty particles match the remembered hand effect; the other
schools intentionally have different colours. `0x4f15b0` chooses either hand with `trunc(rand*2/32768)`;
velocity on each axis is current hand minus previous hand plus `trunc(rand*11/32768)-5`.
The positions are emitter attachments, not permanent particle attachments: emitted dust stays in world
space and falls away as the hands move.

The actual ai.dll interface table is **0x1007c108**, installed at `ai:0x100019a0` into `0x10085ab0`.
Slots +0x254/+0x258 are `0x1000a430`/`0x1000a450`, reading current cached points 10/9;
+0x328/+0x32c are `0x1000a490`/`0x1000a4b0`, reading their preceding snapshot.
`ai:0x10058570` swaps the two pose buffers at state advance. The port retains previous hand positions
per emitter; both hero and NPC use the same animation sampling path.

Original emitter duration is `trunc(trunc(v * 0.18333333333333332) * 0.8)` from interface +0x2f0,
with constants at 0x3677428..0x3677498. Current rebuild lifetime follows the active cast animation,
stopping on interruption, death or animation completion. Resolving the original +0x2f0 timer and its exact
relationship to capture speed remains open; the duration is not claimed bit-exact. Sounds retain the
existing `BS_` / `S_` wavs.dat delay path (`0x41aa38`, `0x41a878`).

## Projectiles and impacts

**Projectile source correction:** `0x405d6c` uses ai interface +0x230, which is
`ai:0x1000a410 -> 0x10058e90`. For ordinary humanoids this reads cached **point 33** (+0x18c),
not point 9 and not an actor-centre height. Fire Bolt, Flare and Secubolt now use this source.
Both ground and person destinations use terrain +100. Spirit Knives' attached missile emitter retains
its random hand selection. No spell damage, mana, affinity or hit sound rules were changed.

| effect | source | descriptor / page / rectangle | size | animation | implementation |
|---|---|---|---|---|---|
| Fire Bolt head | 0x5bbb3c | 0x2093970 / 88 / (64,64,32,32) | 30 | fixed | original art, velocity-oriented |
| Fire Bolt tail | 0x574d40 | 0x2b8d87c / 66 / (0,128,32,32) | 30 | 8 at 0.4 | stationary samples along travelled segment, 20 units |
| Fire Bolt hit | 0x57cc60 | 0x2b8cc1c / 65 / (0,32,32,32) | 10..39 | 8 at 0.25 | 16 moving sparks, gravity -2, ground kill |
| Secubolt head | 0x404f90 -> 0x5b6b2c | 0x2b8edb8 / 68 / (224,192,32,32) | affinity ×100 clamped 0..100 | fixed | all five affinity streams |
| Spirit Knives | 0x407ae0 | 0x2b8febc / 91 / (128,0,16,16) | 30 | 8 at 0.5 | existing 99-unit hand missile emitter, hit strips retained |
| Flare | 0x4074c0 -> 0x5b647c | 0x2094108 / 87 / (0,160,32,32) | 20 | fixed | lobbed head and resting marker visible |

Fire Bolt hits use x/y `trunc(rand*31/32768)-15`, z `trunc(rand*-2/32768)` (0 or -1),
and size `trunc(rand*30/32768)+10`. The apparently odd negative vertical random scale is present in
original initialized data (0x368e5ac, 0x368e5e4), and is preserved. Secubolt's five impact callbacks
(`0x5bacb0`, `0x5b9830`, `0x5b83b0`, `0x5b8df0`, `0x5ba270`) use the same 16-spark art/setup;
the existing elemental radial terrain strips on person hits are retained. Collision sounds remain 0x308;
Knives retain 0x304..0x307. Expiration does not trigger hit sparks or sounds.

Secubolt trail definitions, indexed in the runtime order Air, Earth, Spirit, Water, Fire:

| element | trail callback | descriptor / page / V | size | rate / frame rate |
|---|---|---|---|---|
| Air | 0x572124 | 0x2093fe8 / 87 / 128 | 40 | 2 / 0.5 |
| Earth | 0x5726a4 | 0x2093da8 / 87 / 64 | 40 | 2 / 0.5 |
| Spirit | 0x5711f4 | 0x2093b68 / 87 / 0 | 40 | 2 / 0.5 |
| Water | 0x571ba4 | 0x2093ec8 / 87 / 96 | 40 | 2 / 0.5 |
| Fire | 0x572c24 | 0x2b8d87c / 66 / 128 | 30 | 2 / 0.5 |

Each emission creates a stationary trail sample **and a moving secondary copy**, size 25, velocity
`parentVelocity*0.5 + trunc(rand*33/32768)-16`, gravity -2. The old rebuild only created stationary
sprites, swapped Air and Water rows and sourced the projectile at hand 9. Those omissions/source errors
are corrected; original head art has 739 non-black texels (tested from shipped tpage68.b16).
These are demonstrated defects, not proof that one alone caused the reported complete invisibility.
No live Mortan/GPU comparison was possible in this session, so resolution of that symptom remains unverified.

Both trail callbacks use the original unusual accumulator `(fraction + dt) * 2`, not `fraction + dt*2`.
Fire Bolt backtracks by `i/count` velocity units; Secubolt by `dt*i/count`. No colour/size ramps are invented.
The existing Secubolt gameplay lifetime of 100 units remains a bounded substitute for the uninitialized
+0x48 field in `0x5b6b2c`. Its auxiliary countdown on secondary copies is likewise not recovered.

## Lectern placement

Shipped `data/script/newhex.s`, `Use_<school>_Pedestal`, runs `Capture P cM_HEX_PLACE_TOME1`,
then **FX_Sprinkle P**, then `UUComplete P`, removes the carried book and swaps the easel model.
The rune placement uses the same FX command. No new lectern-name or book-id special case is needed.
The command also serves Mortan's skeleton summoning sequence in shipped `stemple.s`.

`game:0x5beb90` requests sound **0x2e0**, then `0x52c750` creates an owner emitter: behaviour 0,
rate 1.0 (0x36940b8), timer 100. `0x4f18e0` chooses an animated hand;
`0x4f3ce0 -> 0x4f4d40` initializes a fixed spark, descriptor **0x2b8d078**, page **65**,
rectangle **(224,128,32,32)**, size **25**, zero velocity, gravity **-2**, killed at ground.
The timer runs after emission, as in the original. The rebuild previously requested the sound only.
The command now starts the shared emitter for either hero or NPC; absent persons produce no emitter.

## Coverage and remaining work

- Every spell currently admitted by `SpellRules.Supported` obtains its elemental casting definition from
  shipped actions.dat school bits. Coverage tests enumerate that actual data, not a synthetic list of ids.
- Fire Bolt, Secubolt and Spirit Knives have the head/trail/impact paths described above. Hero and NPC
  casters share them. Flare has original head/marker art and its point light `0x5b6850` (lighting.md A9), but its
  300-unit fountain `0x5b6640 -> 0x4f39a0` is ported; its ground spark death `0x4f5bd0` is a pulse light (lighting.md A9).
- Lectern/rune placement and Mortan's `FX_Sprinkle` command now have particles and original sound.
- Self/target modifier and heal spells now have their **release** emitters (see "Release FX of the
  castable self/target spells" below). Death's Recollection release sparks and trails are covered further down.
- The other original projectiles (Fireball, Shards, Poison Bolt, Pneumatic Bolt, Boulder, Fear Bolt),
  area/wall/weather/glyph/utility spells in the catalogue remain outside the existing runtime's castable
  handler set. This work does not enable their gameplay or pretend a generic glow reproduces them.
  Their common hand FX is representable from school masks, but their unique release FX still needs porting.
- HexDust, GlowFountains, spider goo and terrain strips retain their existing APIs/renderers; they have not
  all been migrated to the new pool. Pool budgets are currently separate from gameplay missile budgets.
- Remaining fidelity differences: original new-particle skip/order and pool-swap ordering, exact cast timer,
  original lit/list-2 variants and terrain lighting, persistence of active emitters, and original-game comparison.

## Release FX of the castable self/target spells

`SpellReleaseParticles.cs`, called from `CombatMagic.ReleaseSpell` for hero
and NPC casters. Emitters are `fx_spawn_particle_typed` (0x466bbc) entries; the behaviour index picks the
emission point: 1 = object point (`0x4f14f0`, renderer +0x22c), 3 = random mesh point (`0x4eeed0`),
8 = ground box around the owner (`0x4f07a0`, x/y +-50, z = ground + rand*256), 9 = random animated hand
(`0x4f15b0`). The +0x18 timer is ticked by `0x4f3d40` (expires when it would go negative). All rates and
constants were read from the shipped `SoulbringeVCnoeax.exe` as data.

| Spell | Release | Emitters | Rate / timer | Spark (+0x30) | Art |
|---|---|---|---|---|---|
| Strength 0x11f | 0x405020 | 1 x beh 9, owner = **caster** | 0.4 / 1980 | 0x4e6a60 rising vz 10..19, size 15..39, 0.5 fps | p65 (0,96) row, 8 frames |
| Rage 0x105 | 0x406b00 | 1 x beh 1, owner = caster | 0.4 / 1980 | 0x4e6bc0 same | p65 (0,96) |
| Haste 0x10a | 0x406c70 | 1 x beh 3, owner = caster | 0.4 / 1980 | 0x4e6900 same | p65 record (192,96), continues into row 128 |
| Stone Skin 0x10e | 0x406fc0 | 1 x beh 8 on target | 0.4 / 1980 | 0x4e5f00 type-1 pulse | p91 (0,192) 64x64 |
| Weaken 0x106 | 0x407eb0 | 1 x beh 8 | 0.4 / 1000 | 0x4e16d0 pulse | p91 (160,80) 16x16 |
| Slow 0x136 | 0x408010 | 1 x beh 8 | 0.4 / 1000 | 0x4e1730 pulse | p91 (128,80) 16x16 |
| Fatal Flaw 0x139 | 0x6916a0 | 1 x beh 8 | 0.4 / 1000 | 0x683b50 pulse | p91 (144,80) 16x16 |
| Minor Heal 0x140 | 0x4074e0 | 1 x beh 8 | 0.5 / 100 | 0x4f3150 seek box centre, length 3, vz 1, size 50 | p91 row 64 (0x2b8fa3c) |
| Heal 0x142 | 0x4086f0 | 2 x beh 8 | 0.5 / 100 | 0x4f3150 | p91 row 64 |
| Greater Heal 0x143 | 0x4082e0 | 4 x beh 8 | 0.5 / 100 | 0x4f3150 | p91 row 64 |
| Recover 0x109 | 0x408170 | beh 8 x 2 | 0.5 / 100 | 0x4f2e30 + 0x4f3150 | p91 rows 80 (0x2b8fd9c) and 64 |
| Shield 0x11c | 0x406de0 -> 0x5b444c | one orbiter, size 35 | life 1000 | 0x56e520 radius-50 spiral, 300 - 3t; trail 0x571070 -> 0x541f4c | p88 (64,96) 32x32; trail p89 rows 64/80/96, 7 frames at 0.2, size 30 |
| Minor Shield 0x112 | 0x407550 -> 0x5bb9dc | one orbiter, size 20 | life 1000 | as Shield | as Shield |

Pulse sparks (`0x4e6640`): size starts at 1, `size += 2*dt*rate` with rate 1; above 20 the size becomes 20
and rate -2; below 1 the sprite dies. The box sparks reuse the scroll-read (`0x4f2ca0`) initializer.
Page tags come from `0x683ed0` (records 0x2b8f7fc.. = page 91, 0x2b90360.. = page 89, 0x2093990.. = page 88,
0x2b8cafc.. = page 65). The renderer now wraps an animation whose start record is mid-row onto the next row.

Not verified / approximations:
- Behaviour 1's renderer point (+0x22c) is approximated by animation point 0 and behaviour 3's random mesh
  vertex by a random animation point. Velocity of type-1 pulse sprites is assumed zero (`0x4f07a0` and the
  +0x30 callbacks leave it uninitialized in the original pool entry).
- The rising sparks' lifetime (16 units = 8 frames at 0.5) follows the type-8 frame-end kill; the shared
  `0x47c5f0` callback is not separately re-checked.
- Shield trail uses one spawn per non-zero step, as `0x571070` does.
- No live GPU comparison with the original game was made.

Likely original quirk (report only): Strength/Rage/Haste spawn the emitter for the target (param 2) but then
overwrite its owner with param 1 (the caster), so casting them on another person shows the sparks on the caster.

Screenshots (offscreen GPU, `sbtool shot stemple 10173 9029 1412 --spell-fx <id> --fx-stage flight|impact|release
--dist 900 --pitch 25`): `build/spellvis/<decimal id>-<stage>.png`. The new `release` stage casts on the hero
and captures 40 ticks after release; `impact` captures 3 ticks after the last missile disappears.

## Verification

`SpellFxTests` checks original image constants (read-only PE section lookup), casting parameters,
all currently castable spell masks, both animated hands on hero/NPC, detached motion and expiration,
Fire Bolt head/tail/16 impact sparks, Secubolt art plus stationary/moving trail copies, and the shipped
lectern command with 0x2e0. Existing magic/Mortan tests protect gameplay and sound behaviour.

The `sbtool shot` scenario options are `--spell-fx <decimal id, also a weapon's special 400..411> --fx-stage cast|flight` (blows: `--melee-fx`, combat-melee.md A9); they simulate the
actual animation/release path, then provide the session to the Platform renderer. The isolated scenario disables static wall collision so a nearby obstacle does not swallow the shot.
Offline snapshots use the existing `anim` software rasterizer plus the same live Game particle
state and shipped textures. They are diagnostic animation/FX snapshots, **not live GPU screenshots**;
software overlays do not reproduce oriented quads, depth occlusion or terrain lighting:

```
dotnet tools/sbtool/bin/Debug/net10.0/sbtool.dll spellfx 290 cast build/cast.png
dotnet tools/sbtool/bin/Debug/net10.0/sbtool.dll spellfx 290 flight build/firebolt.png
dotnet tools/sbtool/bin/Debug/net10.0/sbtool.dll spellfx 260 flight build/secubolt.png
```

Live GPU, audible playback,
original-game comparison and complete release-FX parity remain unverified.

## Death's Recollection (301 / 0x12d)

Shipped actions.dat names this Dreams spell **Death's Recollection**;
its Spirit school bit supplies the existing hand casting dust. Release is `game:0x407450`, not a
resurrection or a damage spell. Target selection admits dead persons for this spell; living persons
also accept the cast and get FX, but no recollection message. Mana is paid at release as usual.

Release allocates behaviour-0 owner/hand emitter (`0x466bbc`, `0x4f18e0`), rate **0.2**, timer
**66** FX units (0x42840000). Each emission snapshots a random caster hand as its destination, then
`0x4ee160` places the spark at the target's map position, ground +50. All three velocity components
are `trunc(rand*41/32768)-20`, size `trunc(rand*25/32768)+15`. It chooses either fixed 32x32
frame at page **69**, (0,32) or (32,32), UV addresses 0x2b8f01c / 0x2b8f040.
The particle lives 200 units and dies below ground. After explicit Euler integration,
`0x4f6670 -> 0x4f65f4` steers each velocity component as `(v + (hand-position)*0.01)*0.85`
per update; the destination remains the sampled hand position. `0x571774` emits Spirit trails
(page 87, row 0, eight frames at 0.5, size 40), with the same moving secondary copies as Secubolt.
The shared particle pool now implements this release path for hero and NPC casters. No new art,
procedural colour ramp, terrain light or MonoGame dependency is introduced.

For dead targets, `0x407450 -> 0x5be9d4` reads the original cinfo +0xb8 reaction string and posts
`i_` + that string. ScriptWorld's existing pending-command pass strips `i_`; the script engine then
consumes `MSG-DR_*`. The existing shipped vignette executes dialogue, camera/capture commands,
flags and rewards. These are data-driven scripts, not new hardcoded corpse/cutscene dispatch tables.
A missing profile produces no message in the original. A profile without a reaction posts
`i_DR_UNDEAD_FAIL` when cinfo +0x3c (`Ints[7]`) is nonzero, otherwise `i_DR_GENERIC_FAIL`.
`common.s` plays one random hero line: generic Hxdr01/Hxdr03/Hxdr12, undead
Hxdr19/Hxdr23/Hxdr26/Hxdr28 (Dutch omits Hxdr19). HP stays unchanged.

The shipped cinfo-to-script catalogue is:

| Profile | Reaction | Script / vignette |
|---|---|---|
| Erev_Gargos1, Erev_Gargos2 | DR_GARGOS | barrowin.s / DRGargos (QuickSay Hx225a) |
| Rcitizen_Horath | DR_HORATH | barrowin.s / DRHorath |
| Mcitizen_Andrus | DR_ANDRUS | nforest.s / DRAndrus |
| Mdemon_Tamaran | DR_NF_HEX_SEEKER | nforest.s / DRHexSeeker |
| Mcitizen_Bart | DR_BART | faith.s / DRBart |
| Hwell_Mahoraz | DR_HS_MAHORAZ | wsoul1.s / DR_Mahoraz |
| Sassassin_Crux | DR_LORDCRUX | manorint.s / LordCruxDR |
| Tdemon_Jalastor | DR_JALASTOR | msewer.s / DR_HexSeeker |
| Tdemon_Kaldarath | DR_KALDARATH | extras.s / DRKaldarath |
| Tsoldier_Alkadath | DR_ALKADATH | jake.s / DRAlkadath |
| Rundead_Mortan | DR_BISHOP | stemple.s / DR_BishopMortan |
| Rcitizen_ElsbethBody | DR_ELSBTH_BODY | **no matching handler**; ravint1.s / DR_Elsbeth listens for DR_ELSBETH_BODY |

Several vignettes guard their full scene with a played flag and speak a failure line on repeat; the
interpreter retains those shipped conditions. The Elsbeth spelling mismatch is preserved, as required
by the original-behaviour rule. The helper `0x5be9d4` has an ELSBETH_BODY living-actor exception,
but this spell's caller returns for HP >0 before reaching it; this does not authorize resurrecting or
special-casing her here. No original data or saves were changed.

Regression tests in `RecollectionTests` cast the real spell at a shipped Horath profile, dispatch through
the actual pending-message pass, start his letterboxed speech and complete the scene. They also execute
common.s's generic/undead responses, verify unchanged corpse HP, and check target sparks plus Spirit
trail particles for dead and living targets. GPU appearance and comparison to a running original remain
unverified; no original game process was run. Shared-pool ordering/timing limitations above still apply.

## Scroll release effects

The act100 item path and its shared-pool particles are documented in [scrolls.md](scrolls.md).
Scrolls retain their own zero-cost item actions, sounds and release handlers; they do not become
book casts. The scroll port adds the common ground-box read sparks, Fireball head/trail/explosion,
lightning/jagged bolts, Firefly seekers and lights, Passage seekers and Repel spirals using the
shared ParticleSystem. Modifier body auras and Repel's secondary trail/fear-marker art remain
unported; exact pool persistence and live rendering/audio parity remain unverified.

Full 2026-10-26 source audit, body lifecycle, repeat quirks, Mortan latest-save regression and
staking implementation: [Death's Recollection catalogue](deaths-recollection.md). The older
Horath-only validation above is historical; the new catalogue states the wider coverage and visual limits.

## Projectile spells and scroll-shared book spells (2026-10-26)

Handlers from `game:0x68f430`; constants read from the shipped `SoulbringeVCnoeax.exe`
as data (`SpellProjectileTests.MissileConstantsMatchShippedOriginalImage`). Code:
`Combat/CombatSpells.cs`, `Fx/SpellBoltParticles.cs`. All pool10k missiles use
`fx_get_source_and_ground_target` (0x405d6c: point 33 source, terrain +100 destination), the body scan
`fx_missile_hits_obj` (0x47cc98) and die on the ground (`0x47d8c4`); none has an age kill (+0x58 =
`misc_return_zero`). Body hits go through the elemental wrappers (number, 32 terrain strips, affinity ramp).

| Spell | Spawner / +0x54 hit | Speed | Head (0x683ed0 record) | Hit | Trail (+0x5c) |
|---|---|---|---|---|---|
| Shards 0x110 | 0x5bb5bc / 0x57ca60 | 8 bolts, 32 + per-axis `trunc(rand*15/32768)-7` | 0x2b8e1a0 p67 (32,128), size 25, oriented | Earth wrapper 0x45902c, 20; sound 0x304..0x307 | none |
| Poison Bolt 0x13e | 0x5b62bc / 0x57abc0 | 64 | 0x20946f0 p91 (128,64) 16x16, size 40, oriented | gate 0x13e; object effect a=5 for 330 units (1000 ms gate), then **Air** wrapper 0x45923c, 100 | 0x4f66c0 child per update |
| Pneumatic Bolt 0x117 | 0x5b60ec / 0x57a9c0 | 32 | 0x2b8e4dc p67 (0,224), size 40, plain, frame fixed | Air wrapper, 35; sound 0x304..0x307 | 0x52e5c0 stationary copy per update, 8 frames at 0.25 (32 units) |
| Boulder 0x11e | 0x5b00bc / 0x4f7ed0 | drops from destination +2048, gravity -2 | 0x2b900fc p91 (0,192) 64x64, size 50+`trunc(rand*100/32768)`, lit | gate 0x11e; Earth wrapper, 150 | none; death 0x4e9ae0 splits |
| Fear Bolt 0x131 | 0x5b04cc / 0x57b800 | 64 | 0x2094714 p91 (165,160) 45x48, size 40, oriented | gate 0x131; `fx_apply_hostile_actor_effect` 20: non-friendly flee 30 AI s + sound 0x2fe; no damage | 0x4f66c0 child per update |

Gated callbacks (`npc_archetype_allows_spell`) that refuse a body fall back to the ground test, so the
missile flies on. 0x4f66c0 children copy position and art, velocity x0.25, accel z -1, size
`trunc(rand*max(40,5)/32768)`, no age kill, ground kill; each leaves a splat of 1.5 x its size where it lands (0x4f5c60; seen
in the original on 2026-12-30 as a line on the ground that stays for about three seconds). Boulder's death callback (also after a body hit)
creates two halves when `trunc(size*0.5) > 10`: ground height, vz*-0.5, vx/vy +`trunc(rand*21/32768)-10`,
size half-`trunc(rand*10/32768)`; the halves split again recursively on the ground.

**Scroll-shared handlers.** Fireball 0x121 (0x405000 -> 0x5b696c), Lightning 0x107 (0x407a20 -> 0x5bbcfc),
Firefly 0x128 (0x4096f0: sixteen 0x402540, placed around the *player* regardless of caster), Path Find 0x101
(0x409710 -> 0x40971c, the Passage seekers), Purify 0x144 (0x4073f0 -> 0x4073fc, the Banish emitter) and
Fear Cloak 0x124 (0x406f60 -> 0x406f6c, four 0x5b48dc spirals) call exactly the routines of the scrolls in
[scrolls.md](scrolls.md), so they reuse that port (no read sparks, no item consumption; mana as usual).
Correction: the Repel/Fear Cloak spiral record 0x2094714 is tagged **page 91**, not 87 (fixed in ScrollParticles).

**Flare.** Its death callback 0x5b6640 also calls `fx_spawn_particle_at` with rate 0.2 (0x3692bbc) and
timer 300 (0x4f3d40): a stationary fountain at the landing position. Each emission (0x4f39a0) has
vx/vy `trunc(rand*41/32768)-20`, vz `trunc(rand*32/32768)+32`, accel z -2, art 0x2b8f01c/0x2b8f040
(p69 (0,32)/(32,32)), size `trunc(rand*25/32768)+15`, no age kill, ground kill. The spark death 0x4f5bd0
and the marker's 0x5b6850 only add point light (lighting owned by a separate job; not ported here).

Boulder's camera bump (2026-10-27): after the split, a size above 25 (float 0x36870c8) adds `trunc(size)` to
`g_camera_b_cur[2]` (0x3575f6c, the look-at's current height; 0x4e9ae0, also for every half above 25, and not when
the pool was full). Rebuild: `ParticleSystem.CameraBump` (`BoulderSplit`), taken by `PlaySession` each tick into
`FollowCamera.Bump` (camera.md A9).

Not ported / unverified: the 0x4f66c0
children's ground decal on death (0x4f5c60: 1.5x size terrain sprite), Fear Bolt's persistent fear-marker
particle (0x4e6220), lit/list-2 render variants, one-emission-per-update trails being frame-rate dependent in
the original (the rebuild emits once per magic tick), no live GPU/original comparison. Hero targets of Fear
Bolt/Fear Cloak are not made to flee (no hero flee controller in the rebuild).

Suspected original quirks (kept): Poison Bolt (Water school) damages through the **Air** wrapper
(target +0x98) and its poison is a=5 per 1000 ms for 330 units; Firefly centres on the player even for an
NPC caster.

Screenshots (`sbtool shot stemple 10173 9029 1412 --spell-fx <decimal id> --fx-stage flight|release`;
impact shots use x 11573 so the hit is in view): `build/spells2/<id>-<stage>.png`. The shot scenario now
spawns an invisible body at the destination for impact stages (so person-hit FX such as Spirit Knives'
strips appear), captures multi-missile impacts after the first hit, treats Flare's resting marker as the
end of flight (fountain captured 120 ticks later), and aims Lightning at that body.

## Utility/self releases (2026-10-26)

Twelve additional releases are wired through the common hero/NPC spell pipeline; mechanics, original
addresses, gate quirks and durations are recorded in [combat-magic.md](combat-magic.md#utilityself-spell-port-2026-10-26).
The table below describes the new release art, not the shared elemental hand-casting effect.

| Spell(s) | Original initializer / art | Release |
|---|---|---|
| Regenerate | 0x4f3150, p91 (0,64), 16x16 | behaviour 8 box, .5/100, 8 frames at .5; same Earth healing sparks as Minor Heal |
| Cauterise | 0x4f3150 + 0x4f2fc0, p91 rows 64 and 16 | two behaviour 8 boxes, each .5/100; centre-seeking sparks, size 50, vz 1, gravity .4 |
| Cure | 0x4f2e30, p91 (0,80), 16x16 | one behaviour 8 box, .5/100, recovery sparks |
| Flaming Sword | 0x455410, p65 (0,32), 32x32 | random point along animated grip/tip segment, .4/1980, vz 10..19, size 15..39, 8 frames/.5; spark point light 2, player point light 64 |
| Poison Blade | 0x455250, p91 (128,32)/(128,48), 16x16 | .4/1980 weapon segment, vz 10..19, size 10..19, 8 frames/.5 |
| Elemental Shield | 0x5b45ac -> 0x5b4630, p87 row160 x=0/32/64/96/128 | Spirit/Fire/Earth/Water/Air orbits, size caster affinity*100, radius50, 100-unit downward cycle, lifetime1000; shared p89 shield trail |
| Rest in Peace | 0x4e5e30, p91 row16, x=128+rand8*16 | .2/990 caster ground box, target-owned pulse: 1 ->20 ->1; rejected targets have no release FX |
| Soul Seeker / Sense Evil | 0x4eb100 / 0x4ebb60, p89 rows64/80/96, 16x16 | .2/165 at animated hands; seven looping frames/.2, size30..59, lifetime330, velocity clamp32; live-target steering or above-player fallback |
| Spot Item | 0x5b4c30, same p89 rows | up to64 stationary sparks at item +(rand256-128,rand256-128,rand256); size30, seven frames/.05, lifetime140. The rebuild shows NF-045's stars instead ([new-features.md](../new-features.md)) |
| Storm Cease | 0x683310 -> 0x4ed5e8 + 0x4f4644 | .2/165, Air hand spark and 2000-high lightning with +-512 top offsets, terrain flash +10; bolt art/lifetime shared with Lightning |
| Leech | 0x4e0100 / 0x4e1530, p91 (176,64)/(192,64), 16x16 | size15..39, fixed frame, 330-unit homing spark; outbound switches art on Spirit hit; returning hit uses Minor Heal release box |

`SpellUtilityTests` covers the twelve spells, queue healing, weapon hit damage and poison, affinity modifier
bytes, original PE constants, detection timers, NPC Regenerate and the original Cure bug.
`EveryCastableSpellReleaseLeavesVisibleParticlesOrMissile` supplies an undead for Rest in Peace and a
ground item in the camera window for Spot Item, rather than requiring FX from an original no-effect target.
`sbtool shot ... --spell-fx <decimal> --fx-stage release` supplies equivalent fixtures.

Fidelity limits: original-game visual comparison and audible playback were not performed. Rest in Peace's
model flash (0x5afaa8; the flash itself is ported for Secumind's Earth branch as `CombatSystem.SpawnActorFlash`,
combat-magic.md, but Rest in Peace does not call it yet), exact weapon renderer attachment endpoints for every model, fire-light flicker,
shared-pool ordering/random-stream equivalence, map-entity linked-list order and utility-effect save persistence
remain unverified or unported. Magma, Gas and the Haunting/Stone/Magma/Gas glyph payloads are ported
(combat-magic.md "Ground spells and glyph payloads"). Secumind (with its Earth model flash and Spirit status sparks), Insects, Scorch, Pax and Fools Gold are ported too
(combat-magic.md "Control and swarm spells").

## Scripted Fire and Burn (2026-10-26)

`ScriptWorld.CmdFxFire` dispatches to the shared `ParticleSystem` and existing `SpellRenderer`.
Source: world FX handler `0x5beb90`; YellowFire x/y is in `0x5e9790`.
Word counts include the command. Three-word Fire takes integer map x/y. Two-word GreenFire
and every Burn require a person; two-word BlueFire/YellowFire try a person, then a rectangle centre.
The person's integer ground position is copied **once**. These effects have no bone attachment and
no owner reference; movement or `KillC` does not move or remove an existing fire.

| Command | Spawner | Initializer | Timer (30 ms FX ticks) | Sound |
|---|---|---|---|---|
| FX_YellowFire | 0x52a418 | 0x4f3470 | 40 | 0x2e6 |
| FX_BlueFire | 0x529e68 | 0x4f27d0 | 40 | 0x2d3 |
| FX_GreenFire | 0x52a9c8 | 0x4f2970 | 40 | 0x2d4 |
| FX_BurnPerson | 0x52af74 | 0x4f3470 | 500 | 0x2cf |
| FX_BlueBurn | 0x51ac94 | 0x4f27d0 | 33 | none |
| FX_GreenBurn | 0x51b874 | 0x4f2970 | 33 | none |
| FX_YellowBurn | 0x51b284 | 0x4f3470 | 33 | none |

Every box runs at rate **2**, bounds `(x-50,y-50,ground+5)` to `(x+50,y+50,ground+45)`.
`0x4f2490` samples integer offsets. The initializer normalizes the vector toward box centre
`(x,y,ground+25)` to length **3**, truncates horizontal velocities, sets vertical velocity **1**,
and acceleration **+0.4**. Half-size is **50**, flags **0x24** (oriented, ground collision and
frame-end death). Art from `0x683ed0`: page **65**, yellow record **0x2b8cafc** `(0,0)`, blue
**0x2b8cf7c** `(0,128)`, green **0x2b8d1bc** `(0,192)`. Each has **16** consecutive 32x32
frames (two rows), **0.5** frames/tick, hence **32** aging ticks. No invented tint is applied.
The original new-entry skip byte (+0x35) is retained for these particles. Existing particles update
before fire emitters; emission precedes timer expiry, including the tick that would make it negative.
A 40-unit emitter therefore emits on 41 unit steps; its final particles disappear 33 steps later.

Shade-grid audit (lighting.md A9): these initializers install `0x4f5a90` for drawing, `0x4f8610`
for ground collision, `0x4f6f60` for age, and no-op auxiliary/death callbacks. **None adds point
light**. Permanent terrain fires, Flare and Flaming Sword have other callbacks; their lights must
not be added to these script commands. Fire/BurnPerson sounds are positional one-shot requests,
issued before allocation; coloured Burn is silent.

`FX_BlueFireGlow`, `FX_RedFireGlow`, `FX_WhiteFireGlow` already use `GlowFountains` and its
renderer/persistence path; they remain there. `0x5289a8` resolves a rectangle before a person,
spawns radius-100 and radius-30 boxes from ground to ground+256, each rate 1, timer 165.
Initializers `0x5297c0`/`0x529680`/`0x529540` use page 91 rows 0/16/48, 16x16 art,
size 15..39, vz 0..31, gravity -1, eight bouncing frames and ground death. Sounds are
0x2cd/0x2de/0x2e5. They also have no shade-grid light callback. Further details:
[teleporter-effects.md](teleporter-effects.md).

Jake's shipped casket sequence fires GreenFire then immediately KillC for JAKE, waits 100,
does the same for JAKE_RAAL, waits 200, then JAKE_SHADOW1. Those waits are milliseconds
of real time (script game clock advances at 1.5x). `ScriptFireTests` runs that sequence through
the real interpreter with ordinary waits, FastForward and Skip, checking visible particles after
removal and finite expiry. It also checks all command timers/colours/sounds, box parameters,
art/motion/lifetime and rates/normalization constants read from the original executable as data.
Existing `GlowFountainTests` cover glow motion, sound, repeated dispatch and persistence.

Rebuild-only offscreen capture:

```
SDL_VIDEODRIVER=offscreen dotnet tools/sbtool/bin/Debug/net10.0/sbtool.dll shot stemple 10173 9029 1412 --script-fx FX_GreenFire --fx-ticks 20 --dist 600 --pitch 25 --out build/green-person.png
```

Unverified: live original/GPU/audio comparison, shared random-stream/pool-swap equivalence,
(persistence of these emitters: EMSTART since 2026-10-27, `Fx/FxEmitterSave.cs`, potions.md "Saving").
Missing Blue/YellowFire targets are safely ignored: the original's unchecked rectangle index can
read invalid memory (suspected original bug, reported here; no shipped-data fix was made).
