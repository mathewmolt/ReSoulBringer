# Script story effects and small creatures

The effects the level scripts start through `script_handler_world_fx_sound_commands` (0x5beb90) that were still
listed as missing until 2026-12-07: Skorn's death and the revenant spirits, the Well of Souls, FX_UpgradeSword,
FX_Teleport, FX_HexStone, FX_RainBeetles, FX_BombExplodes, FX_CircEffect, FX_DustSnow, the two orbs,
FX_WaterFountain, the miner sparks, and the fauna (PlaceBeehive, PlaceFFlys, PlaceBFlys, PlaceFrog).

Code: `Scripting/ScriptWorldFx.cs` (commands), `Fx/ScriptFxParticles.cs` (emitters and their sparks),
`Fx/ScriptFxCreatures.cs` (beetles, bees, flies, frogs), `Fx/HexStonePulses.cs`, `Combat/CombatScriptFx.cs`
(touches of persons, the bomb blast, the trail light and the hex shade). Tests: `tests/Soulbringer.Tests/ScriptFxTests.cs`.

Time is in FX ticks (30 ms). Emitters belong to the 100-slot pool (`g_fx_particles`, `ParticleSystem.EmitterLimit`,
the new `ScriptEmitters` list counts in `PoolCount`). They emit **before** the timer test 0x4f3d40, so a timer of
N gives N + 1 emissions. A timer callback 0x4f4e90 never expires (`ScriptEmitter.Permanent`). Every new 10k-pool
entry skips its first update (+0x35). `Roll(n)` is `trunc(rand * n / 32768)`.

Persons are looked up by name in `g_obj_table` (the dead included; "P" is the hero). A missing person or rect does
nothing. Grid record k of 0x2b8cafc is page 65 + k / 64, u 32 (k % 8), v 32 ((k / 8) % 8), 32x32.

## Spirits: FX_SkornDies..., FX_RevSpiritToPerson, FX_RevSpiritToPosid

| command | handler | where |
|---|---|---|
| `FX_SkornDiesInAShowerOfGoreAndMulitcolouredSpiritsAndHisSoulIsSuckedInToTheHeartForever PERSON` | five calls of 0x519e4c (PERSON, "P", kind 0..4) | wsoul.s:93 (SKORN) |
| `FX_RevSpiritToPerson FROM TO KIND` | `fx_spawn_ground_particle_between_named_objs` 0x519e4c | well.s:663, tpalace.s, hadesrim.s:633, lilith.s:543, talen.s:903 |
| `FX_RevSpiritToPosid FROM RECT KIND` | 0x519c4c: target = rect centre `trunc(pos + size * 0.5)`, sound at the rect | barrowin.s:1055 |

Each call: sound 0x280 at the source, then `fx_spawn_ground_particle_toward` (0x519f6c): a point emitter at the
source's ground, rate 1, timer 10 (11 spirits), target x / y / kind in +0xc / +0x10 / +0x14. Init 0x51a520: grid
record 247 = page 68 (224, 192), one frame, size 50, plain billboard, still but rising at `Roll(32) + 32`, target
(+0x24) = (target x, y, ground + 50), +0x48 = 132. +0x5c by kind: 0 fire (0x52e570, trail 0x572c24), 1 air
(0x52e4d0, 0x572124), 2 earth (0x52e520, 0x5726a4), 3 spirit (0x52e430, 0x5711f4), 4 water (0x52e480, 0x571ba4):
each steers (0x4f65f4, `v = (v + (target - pos) 0.01) 0.85` per update), runs the element trail (tail and falling
spark at rate 2, the light 0x20 at the spirit through `map_add_point_light_shade`), counts +0x48 down and dies below 0.
The rebuild reuses the Death's Recollection trail (`ParticleSystem.ElementTrail`, deaths-recollection.md); the
trail light is added in `CombatSystem.ScriptFxLights`.

## FX_WellOfSouls RECT (wsoul.s:22 pWELL, talen.s:125 pVAULT)

0x523984: centre `x + w * 0.5` (double), sound 0x2e4 at its ground (an existing voice is reused), then a box emitter
(0x4eed60, spawn 0x4f2490: an integer point, upper bounds excluded) x / y centre -/+ 128, z ground + 25 .. + 1025,
rate 1, timer callback 0x4f4e90: the fountain runs until the level unloads. Init 0x524130: velocity
(`Roll(5) - 2`, `Roll(5) - 2`, `Roll(64) + 32`), gravity -2, colour `Roll(5)` = page 91 16x16 row v 48 / 32 / 64 /
0 / 16, 8 frames bounced at 0.4 (0x47cad0, never aged out), size `Roll(30) + 40`. Hit 0x524400: the first living
person (ids descending) within 150 on each axis that `fx_missile_hits_obj` accepts ends the spark (no damage);
otherwise below the ground it dies.

## FX_UpgradeSword [PERSON] (wsoul.s:160, well.s:437 hero; lilith.s:387 LILITH)

Argc 1: 0x524650 (the hero); argc 2: 0x5245a4 (the person). Sound 0x2d2 at the person;
`fx_spawn_particle_typed(person, 2, 1.0)`, timer 165, init 0x5246a0. Behaviour 2 (0x4f1310) emits only while the
weapon is drawn (`render_slot_first`), at `b + (a - b) f` with `f = Roll(1000) * 0.001` along the weapon part
(rebuild: skeleton points 29 / 30, the drawn blade). 0x5246a0 frees that entry and builds a bolt: end
(`Roll(512) + x - 256`, `Roll(512) + y - 256`, z + 3000); 11 points `P_i = (E - S) 0.1 i + S`, the 9 inner ones
jittered `Roll(256) - 128` on each axis; one variant table for the whole bolt (`Roll(2) == 1`: 0x20942dc page 91
(26 n, 137) 25x25, else 0x20941bc page 87 (26 n, 234)); each segment gets an entry every 60 units (t = 0, 1, ...
while t <= length / 60), a random variant `Roll(8)` each, oriented (0x4f5a90) by the drift 0.01 * segment (never
integrated), size 40, +0x48 = 5 counted down (0x47c920).

## FX_Teleport PERSON (wsoul1.s:209 SKORN, gthor.s:278, talen.s:163 / 483, efens.s:591)

Sound 0x2e1; 0x52c804 -> `fx_spawn_teleport_effect_at` (0x560ec8): type-4 ring emitter (0x4eeb30) at (x, y,
ground + 300), radius 1024, rate 1, timer 80. Ring point 0x683350: angle `Roll(6282) * 0.001`, (x + sin a r,
y + cos a r), height `ground + trunc(rand * (centre z - ground) / 32768)`. Init 0x4f3600: size `Roll(10) + 25`,
grid record 16 (pick + 1) (`Roll(3)`: page 65 (0, 64 / 128 / 192)), 9 frames at 0.2 held on the last (0x4f6fa0),
ground kill, still, target the emitter's x / y at its own height, +0x48 = 300, +0x5c 0x4f6c40: countdown (dies below
0), acceleration `clamp((target - pos) 0.02, -2, 2)` on x / y, x / y velocity * 0.9, then a trail entry at the
truncated position (same art, size 10, 8 frames at 0.5 aged out after 16 ticks, ground kill).

## FX_HexStone RECT (faith.s:1378 pFAITH_STONE, diamond.s:736 pSLAVER_STONE)

Sound 0x2d5 at the rect. One invisible entry per 256 grid point, x from `x >> 8` to `(x >> 8) + (w >> 8)`, y
likewise (inclusive): level 0, rate 8, timer 330, +0x58 0x526ea0: level += dt rate; timer -= dt; above 127: held,
rate -8 (once the timer is below 0: rate -2 and the fade 0x527090); below -127: held, rate +8. The fade adds
dt rate and dies within (-2, 2). Each update adds the level to the shade of the terrain cell under the entry, clamped
to -127..127 (`HexStonePulses.cs`, applied after the light pass in `CombatSystem.ScriptFxLights`).

## FX_RainBeetles (well.s:222)

0x520530: sound 0x2dd at the hero, box emitter hero -/+ 1024 on x / y, ground + 2000 .. + 2500, rate 0.1, timer 330.
Init 0x520b00: still, z acceleration -1, record 0x21f81b0 = page 91 (137, 103) 24x24, keyed lit billboard 0x47c6f0,
size 12. Hit 0x520b70: once `trunc(z - ground) <= 0` it lands: z = ground, box (x - 20, y - 20) .. (+35, +35), heading
`Roll(1000) * 0.0062825196`, state `Roll(4)`, wander 0x5216a0, bite 0x521200, drawn 0x521c30 as the record laid on the
ground over the box, turned by the heading. Wander per update: `Roll(50) < dt` picks a new state `Roll(9)`; 1 / 2
turn -/+ 0.05 dt and step 3; 3 / 4 and 5 / 6 the same and switch to 8 when facing the hero within 0.1 rad
(`atan2` from the box's near corner); 7 / 8 run 5 dt / 10 dt. The box moves by (sin h, cos h) * step. Bite: the
first living person within 150 that `fx_missile_hits_obj` accepts takes `combat_apply_damage_to_obj` (no attacker,
zone by height 0x47d258, nominal 10, fractions 0.45 / 0.45 / 0.1); a blood mark record 0x3557a88 (page 91 (97, 193))
of half size `Roll(10) + 25` at the box centre `+ Roll(20) - 10`; the beetle grows 5 on each side, stays 330 ticks
and bites no more. FX_StopBeetles is an original no-op.

## FX_BombExplodes RECT (thard.s:681 pP_BY_WAGON, diamond.s:1288 pBLAST_DOOR)

0x527254: centre `x + w * 0.5`, every living person (hero included) within `hypot < 256` takes the Fire at-object
burst 0x480ce8 of 50, credited to the hero (0x3557b1c = 1); then 32 sparks at centre + (`Roll(64) - 32`,
`Roll(64) - 32`, ground + 16 + `Roll(32) - 16`), velocity (`Roll(31) - 15`, `Roll(31) - 15`, `Roll(31)`), grid
record 8 (page 65 (0, 32)), 8 frames at 0.25 aged out after 32 ticks, gravity -2, size `Roll(30) + 20`, ground kill.
No sound of its own.

## Smaller effects

- `FX_CircEffect X Y R` (barrowin.s:273-276, atoi): sound 0x2d1, a type-4 ring of radius R around the ground point,
  rate 1000, timer 1 (two emissions: 2000 sparks), init 0x4f3470 = the yellow script fire (ScriptFireParticles.cs).
- `FX_DustSnow PERSON` (market1.s:362 LAEN): sound 0x2d2; behaviour 0 hand emitter (points 9 / 10), rate 0.1,
  timer 100, init 0x4f3c20: snow flake page 68 (132, 4) 24x24, size `Roll(5)`, gravity -1, ground kill.
- `FX_SmellyOrb` / `FX_PrettyOrb` (tortoise.s:698 / 687; any word count): sound 0x2df / 0x2d9 at the hero; point
  emitter at the hero's ground + 1, rate 2 / 1, timer 180. Smelly 0x51cca0: x / y `+ Roll(256) - 128`, velocity
  (`Roll(7) - 3`, `Roll(7) - 3`, `Roll(10) + 10`), page 66 (0, 96), 8 frames at 0.5 aged out after 16, size
  `Roll(25) + 15`. Pretty 0x51cfa0: velocity (`Roll(31) - 15`, `Roll(31) - 15`, `Roll(20) + 30`), gravity -2, page 65
  (0, 64 `Roll(4)`), 8 frames at 0.5, size `Roll(15) + 10`, ground kill; +0x5c 0x52e5c0 leaves a still, aged-out copy
  every update.
- `FX_WaterFountain X Y Z` (tpalace.s:39, atoi): permanent point emitter, rate 1, init 0x51de80: velocity
  (`Roll(15) - 7`, `Roll(15) - 7`, `Roll(15) + 15`), gravity -2, the rain streak page 68 (0, 96) oriented, size 25,
  ground kill; death 0x52db70 leaves the rain splash (page 68 (32, 96), half size, ground + 1). No sound.
- `MinerEffect PERSON` (0x51e0c4) / `FreeMinerEffect PERSON` (0x51e034) (diamond.s:1052-1085, 1308-1315): behaviour
  1 (the person's render point 0x4f14f0; rebuild: skeleton point 0, as EmitStatus), rate 0.5, timer 165. Init
  0x51e5a0: jitter `Roll(32) - 16` on each axis, page 91 (0, 16) 16x16, 8 frames at 0.2 aged out, size `Roll(10) + 5`,
  z acceleration +0.5, ground kill. 0x51e210 (free miners): the same, still, acceleration `Roll(4000) / 1000 - 2`
  (-2 .. 1) on each axis.
- `SlaverStoneEffect` (diamond.s:1307): `fx_spawn_particle_typed(0x3532c24, 0xb, 2.0)`, timer 165, init 0x51e5a0.
  0x3532c24 is the placement with id "slaverstone" (`level_diamond_init_carts` 0x689230); behaviour 0xb (0x4ef740)
  emits at a random vertex of its model, storing the vertex x as the height (an original slip) and keeping it at most
  ground + 50, so the sparks start at ground + 50. **Rebuild:** the placement point, ground + 50 (the model vertices
  are not read).

## Fauna

- `PlaceBeehive RECT Z` (voc1.s:113; 0x46c658) / `PlaceBeehive X Y Z`: hive = (centre, ground + Z) (0x3555998). Leader
  (0x47167c): page 71 (16, 160) 16x16, size 15, keyed lit; +0x5c 0x471e70 starts / moves `IG_319.wav` at itself
  every update, chases its target with `v = clamp((Roll(257) - 128 + target - pos) 0.1, -50, 50)` and writes
  table[0]; when `Roll(50) <= dt` it retargets: d2 = hive-to-hero distance², r = `Roll(2048)`, target += (`Roll(2049)
  - 1024`, same, `Roll(257) - 128`); `d2 < r²` and r odd: the hero (ground + 100); d2 > 0x400000 or 100 <= r < 500: the
  hive; r < 100: `(5 eye + look-at) / 6` kept on the map, at least ground + 50; else clamped to the map and to
  ground + 50 .. + 512 over the higher of the two grounds. 255 bees (index 1..255, page 71 (0, 160), size 10) chase
  table[i / 2] with scale `1 / ((i & 7) + 3)` and write table[i]. A bee touching a living person (0x474700) gives
  the Air at-object burst of 25 (0x45923c) and dies: a falling copy (gravity -2, lands at ground + 10, 256 ticks) and
  a new bee of the same index at the hive (0x471780).
- `PlaceFFlys X Y` (nforest.s:98, faith.s:254; 0x46ed68): 8 fireflies at `+ Roll(2049) - 1024` on the ground, home
  there, half box 512; page 71 (0, 112) / (128, 128) 16x16, size 20, additive. Wander 0x4755a0: flag 0 -> velocity
  `Roll(31) - 15` on each axis, flag 1; else z += dt vz kept within ground + 32 .. + 2048, a candidate x / y = pos + dt
  v, the velocity * 1.5 (doubles 0x367cb20 / 28), and a candidate outside the box clears the flag. Frames 0x47c950:
  on frame 0 they light up when `Roll(100) <= ticks`, on frame 7 they dim when `Roll(50) <= ticks`, else the bounce.
- `PlaceBFlys X Y` (tortoise.s:56-60; 0x46ce18): 6 butterflies, page 71 (128 (i & 1), 64 + 16 (i >> 1)), 8 frames
  bounced at 2.0, size 10, keyed lit; wander 0x474c00 as the fireflies but the velocity gets `Roll(11) - 5` instead
  of the 1.5 factor.
- `PlaceFrog RECT` (tortoise.s:70-77, efens.s:10-214; 0x46c594 / 0x475eb4): a frog at the rect centre, ground + 20,
  sitting (page 71 (104, 216) 56x40, size 20, keyed lit). 0x476ab0: farther than 256 from the hero on x or y it hops
  only when `Roll(1000) <= dt`; near him on every update. A hop: velocity (`Roll(41) - 20`, `Roll(41) - 20`,
  `Roll(25)`), page 71 (0, 203) 53x53, size 40, oriented, gravity -2, 1 in 1000 `IG_316.wav`; 0x476500 sits it again
  at ground + 20 (1 in 1000 `IG_317.wav`).

## Rebuild gaps

- None of these emitters or creatures is written to EMSTART / the 10k pool in saves: a save made while one runs loads
  without it (the permanent Well of Souls and fountain come back when the level's SETUP runs the command again).
- The landed beetle's second sprite (0x21f81d4, page 91 (177, 81), a lit billboard of size 10 at the box centre) is
  not drawn; only the turned ground decal is.
- SlaverStoneEffect emits at the placement point, not at random model vertices.
- The miners' render point and the spark of FX_UpgradeSword use skeleton points (0, 29 / 30) for the renderer's
  points.
- Hex stone shade entries are not counted in the 10k pool limit of other effects.

## Verification

`ScriptFxTests` (12 unit facts, 3 game-data facts on wsoul, tortoise and eriv). Headless shots (2026-12-07, this
port; not compared with original-game shots yet): Skorn's spirits streaming from SKORN to the hero at pWELL, the
Well of Souls column, the sword bolts, the teleport ring, beetles on well, the bomb on thard, the hex stone pulse on
diamond (mean brightness of the view 19.7 .. 23.9 with a ~2 s period), frogs and butterflies on tortoise, the
voc1 swarm, the yellow fire ring, the orbs and the tpalace fountain.
