# Puzzle effects, elemental script damage, OBJINAREA

Used by the Barrow of Horath pillar puzzle (barrowin.s) and the Temple of Shadows traps (stemptop.s TrapTests).
Code: `Scripting/ScriptWorldPuzzleFx.cs`, `Fx/PuzzleParticles.cs`, `Fx/LockDoorParticles.cs`,
`Combat/CombatScriptDamage.cs`. Tests: `tests/Soulbringer.Tests/PuzzleFxTests.cs`.

## FX_PuzzleManifest / FX_PuzzleFreeze / FX_PuzzleBurn RECT

Dispatcher `script_handler_message_fx_misc_commands` (0x5e9790), exact argc 2. Handlers 0x5f5284 / 0x5f5374 /
0x5f5464 -> 0x4c5484 / 0x4c55c4 / 0x4c5704.

- RECT is looked up in the rect table only (no person). Absent: nothing.
- Centre `x + (w >> 1)`, `y + (h >> 1)`; height = ground at the rect **corner** (x, y) + 250.
- Sound 0x2dc / 0x2db / 0x2da at the centre.
- One g_fx_particles point emitter (`fx_spawn_particle_at` 0x4eee40: kind 0, no owner, spawn 0x4f2760): rate 3,
  timer 66 FX ticks (0x4f3d40), +0xc = the rect's angle, init 0x51d220 / 0x51d490 / 0x51d700.
- Spark: page 69 (64, 160 / 128 / 96), 6 frames at 0.5, aged out after 12 ticks, plain billboard, no gravity, no
  ground kill. Velocity `Roll(7) + 15 sin(angle) - 3`, `Roll(7) + 15 cos(angle) - 3`, `Roll(7) - 3`; size
  `Roll(15) + 10` (rolled after the velocity). So each jet sprays along its rect's angle.
- Saved in EMSTART (init ids 0x6b / 0x6a / 0x69, spawn id 0x10), round-trips byte-identically.

## FX_LockDoor RECT

`script_handler_world_fx_sound_commands` (0x5beb90) -> 0x527fb4. Centre `trunc(pos + size * 0.5)`, ground + 200,
sound 0x2d7. Type-2 emitter (0x4eebf0): rate 5, timer 33, radius 100; each spark starts on a random point of the
sphere (0x4f1a60, angles `Roll(6282) * 0.001`), sits still for 33 ticks (0x5288c0), then is steered into the centre
(0x5288f0, `v = (v + 0.01 d) * 0.85` per update) and dies within sqrt(10). Art page 91 (0, 32) 16x16, 8 frames
ping-ponged at rate 1 (0x47cad4), size 15..39, ground kill. Saved in EMSTART as kind 2, spawn id 0x12 (0x4f1a60),
init id 0x33 (0x5287d0), radius in +0xc.

## FireDamage / EarthDamage / WaterDamage / AirDamage / SpiritDamage PERSON N (and the NA forms)

0x5beb90, exact argc 3, `strtol(n, 0, 0)`. Lookups 0x457e58 / 0x457de8 / 0x457d78 / 0x457d08 / 0x457c98; NA forms
0x457b88 / 0x457af8 / 0x457a68 / 0x4579d8 / 0x457948 set the bypass flag 0x3557ba4 around the call. Wrappers
0x480ce8 (Fire, obj +0x90), 0x459c48 (Earth, +0x9c), 0x459448 (Water, +0xa0), 0x45a438 (Air, +0x98), 0x5b38f8
(Spirit, +0x94): nothing at hp 0; delta = affinity ramp 0x45df48 (bypass: -N); number at ground + 200; 32 radial
ring strips; hp delta mode 11. Earth's wrapper has no GameObj flags & 2 test, so its number always shows.
NPC affinities come from cinfo.dat in the order earth, air, fire, water, spirit (the five `Gdemon_Warlock_*` rows; saved
persons in the original's saves, e.g. BISHOP and PIT_BEAST_1, hold them at +0x9c, +0x98, +0x90, +0xa0, +0x94). Gargos has
water 0 and fire 1: the freeze floor takes about 112..150 of his 1000 hp every half second, the burn floor nothing.
Implemented through the existing `CombatSystem.AreaBurst` (ElementalBurst).

## OBJINAREA-template-area

`script_cb_cond_objinarea_object_in_area` (0x5f1ca0): unknown template or area: false; otherwise any map item of
that template whose level tag is the current level, at its ushort map x / y, inside the area group. This makes the
Temple traps solvable: drop the mace / gem / mscroll_shield / big_stone in TRAP_A..F_CTRL to stop the jets.

## Puzzle walk-through

- Temple of Shadows: TrapTests ticks every 0.1 s; while the control item is missing the jets fire at random and
  standing in TRAP_*_TRIG/FIRE runs SpiritDamage / WaterDamage / EarthDamage / FireDamage. All are bound now.
- Barrow of Horath: pillars cycle gg_P1..4 (MSG-iP1.. touches); state 1 jets manifest -> PUZZLE_DUDEs placed,
  2 burn floor (FireDamage 50 in `burn`), 3 freeze floor (WaterDamage 50). All commands on the path are bound;
  FX_CircEffect and FX_RevSpiritToPosid remain cosmetic gaps.

## Suspected original quirks (kept)

- The puzzle jets sample the ground height at the rect corner, not at the centre they spawn from.
- Earth damage ignores the "no damage numbers" flag that the other four wrappers honour.
