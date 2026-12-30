# Diamond Iron Mines carts

The Madrigal/Western Moors mine is `diamond` (`diamond.map`), not the separate `mine`
level. Source inventory: `build/dossier/diamond.json` and `mine.json` in the main
rebuild workspace, shipped `levels/diamond/{diamond.dat,rtr.dat,areas.dat,doors.dat,
nscart.col,ewcart.col}`, and `data/script/diamond.s`. These were read only.
All addresses below are game addresses unless prefixed `ai`. No original game was run.

## Activation and puzzle

`level_diamond_init_carts` **0x689230** binds `cart1`..`cart7` from rtr IDs only on
`diamond`. The seven rtr records have empty click messages (`;`): there is no cart
lever `MSG` handler. `diamond.s:833` (`cart-logic`) polls HALFSEC and tests twelve
floor areas with an ELSE chain. Standing in an area issues `MoveCart N direction`.
Multiple rectangles in an area are a union; the first matching branch wins.

| Cart / MoveCart number | Model | Initial X,Y | Trigger areas |
|---|---|---|---|
| 1 | nscart | 16381,1020 | cart1n, cart1s |
| 2 | nscart | 4608,7168 | cart2n, cart2s (two rectangles each) |
| 3 | ewcart | 2816,7168 | cart3e, cart3w (two rectangles each) |
| 4 | ewcart | 30720,16640 | cart4e, cart4w |
| 5 | ewcart | 16384,16640 | none: pushed by another body |
| 6 | ewcart | 30720,28416 | cart6e, cart6w (two rectangles each) |
| 7 | nscart | 30720,11776 | cart7n, cart7s |

`MoveCart` is bound at **0x5eb490**, calling **0x482d18**. Its argument is **one
based**, while `CARTINAREA` is **zero based** (**0x5f1f30**, **0x482cc8**).
Directions n/e/s/w store bits 1/2/4/8; reissuing the same direction does nothing.
There is no automatic script stop command at the track end: the direction remains
active while collision blocks further travel. `SwitchMineCart` is an uncalled
FALSE vignette choosing IG_218 variants; the real command plays indexed lever sounds.
`demo.s:DemoDoTheCarts` also uses MoveCart, without supplying track data.

`r_` and `x_` are object reach/use commands (**0x5468d0**, **0x6804d0** ->
**0x537518**, **0x536bf8**); they are not cart directions. No diamond cart rtr entry
or tele record uses either prefix. The unrelated slaver stone has
`c_i_SLAVER_STONE;`, consumed by `ClickSlaverStone`/`MSG-iSLAVER_STONE` at line 1576;
that commands the hero's pointing/shrugging sequence, not cart motion.

`WatchTheStone` (line 997) watches cart index 0 in `stone_smash`; it sets
`gd_SHOWING_STONE`. `SmashTheStone` (1017) watches the same cart in `slaver_stone`,
sets `gg_SMASHED_STONE`, stops ig_77.wav and releases the miners, eventually setting
`mj_FREED_FARMERS`. Cart4 moving west pushes the unpowered cart5 off cart1's route;
cart1 moving south can then reach the stone. This interaction requires cart bodies
and cannot be reproduced by independent interpolation between endpoints.

`dcart` is a separate gate at (30226,14398), not cart5. The mines_key (key action
40) unlocks it through **0x4894b4** and the existing KeyUse path; script SETUP sets
its speed to 100. Cart7 must pass this gate and the crossings occupied by carts4/6.
`WatchTheOpening` (1271) watches cart index 6 in `idol_camera`, waits until
`idol_door`, sets `gd_OPENED_SECRET`, then closes/opens `didol` and awards XP.
These behaviors remain in the shipped scripts; no puzzle flags are hardcoded.
The existing separate miner/stone/bomb FX commands are still covered by their
existing deferred entries; this change supplies the cart effects.

## Motion and contact

There are no cart waypoint records. **0x482ec4** adds/subtracts `g_frame_dt` to a
single signed scalar, clamped to +/-256 (constants **0x367da40/50/60/70**).
Reversal keeps the old scalar and decelerates through zero. The renderer's +0x60
slot (**ai 0x10002d10**) supplies X/Y motion to the AI update, whose step scale is
set at **ai 0x1001a4b0** and applied at **ai 0x100186e0**.

The shipped .col files both specify CAN_MOVE/CAN_COLLIDE, mass/power 1. nscart's
rectangle is (-276,-438)..(4,2); ewcart's is (-440,-283)..(0,-1), transformed with
the placement's scales/yaw. **0x67d5c0** sets nscart bit 2 (lock X) and ewcart bit
4 (lock Y); **ai 0x1001ba60** enforces these locks. **ai 0x10018f10** resolves
body overlap and notifies the game. Carts can push other carts along an unlocked
axis; a perpendicular cart blocks them. Terrain, placed collision and closed
`dcart` supply track ends. There is no platform/rider attachment or cart-top height
in this plane collision code.

Cart contact callback **0x5344b0** applies nominal 30 normal damage through
**0x45ac40**/**0x45ce20**, armour kind 1 (0x45ac40 passes the constant 1 for every caller: the chest's level,
resistances and wear), armour fractions 0.1 (float 0x3689f5c) / 0.1 / 0.8. The rebuild uses the same
combat calculation and pushes contacted actors out. Hero contact does not move carts
by default (original behavior confirmed by the user, 2026-10-25). NF-011: `cartpush [on|off]`
enables pushing along the unlocked axis as a transient debug option; switch motion
and cart-to-cart pushing remain active with it off. The rebuild's swept rectangle collision replaces
the original iterative AI overlap solver; sub-unit positions are accumulated at
60Hz and integer xforms are rendered/saved. Exact original solver trajectories,
contact timing and equal-mass impulse distribution need a dynamic comparison.

## Electricity and sounds

A direction **change** calls **0x48d894 twice**. Each arc runs from the hero's
map position at ground+10 to the cart xform origin at H+10. Its eleven points have
nine independently jittered interior XYZ points, integer -128..127. Ten segments
receive sprites every 60 units, with random variants 0..7. Their segment direction
is used for sprite orientation, not particle translation (the +0x50 update is a
no-op). The sprite size field is 40 and lifetime is **5 real 30ms ticks** (150ms),
not 40 ticks. No screen-wide lightning flash is requested.

`DoCartEffects` (**0x5beb90**) visits every nonzero direction, including blocked
carts. `CARTEFFECTS` runs every FIVESEC and explicitly during the puzzle vignettes.
It creates a typed emitter (**0x466bbc**, behavior 11 **0x4ef740**) with rate 0.5
per 30ms tick, lifetime 165 ticks (4.95s). **0x4dfc10** accumulates a fractional
emission phase, selects two random transformed model vertices and invokes the
same jagged-spark shatter callback **0x51e7d0**. Preserve the original start-height
typo: start Z receives the first transformed X and is clamped down to ground+50.
The end uses all three coordinates correctly. Emitters can overlap when scripts
explicitly invoke CARTEFFECTS again; stopping movement does not delete an emitter.

Art comes from texture page **87**, descriptor base **0x20941bc**, eight variants
with U=26*i..26*i+25, V=234..259, initialized by **0x683ed0**. The rebuild uses that
original art with additive, depth-tested oriented sprites. FX_Obelisk (0x525134) and the
weather bolts (0x566410) create the same sparks (doves.md E).

**0x482d18** requests sound **763/0x2fb = lever.wav** for n/e, and
**764/0x2fc = lever2.wav** for s/w, at the hero, once per direction change.
**0x482ec4** updates `crak1.wav`..`crak7.wav` at the respective cart's XY and ground
height on each active update. **0x47c4f8** finds the existing named voice or starts
it looped with gain 0.8, then moves the voice. The audio host keeps one loop per
name and updates distance/pan; leaving/loading a level stops its world voices.

## Persistence and verification

`MINESTART` in s_main is always seven 24-byte records, followed by two dwords per
**current-level** transform and the first-entry flag **0x6b8384**. Record offsets:
short xform index +0, direction byte +2, signed scalar float +4, xform integer X/Y
+8/+12, renderer position integers +16/+20. Writers **0x59a0a0** and **0x58eec0**
refresh these fields; **0x598190** and **0x58f810** restore/relink at the saved
positions. The first-entry flag initializes shipped positions at **0x689230**.
The transform tail remains the current level's, even while the cart records keep
diamond's off-level state. Raw assets are never mutated.

Active cart emitters are EMSTART 0x34-byte records: kind 8, owner byte at +0x1d,
remaining time +0x18, rate +0x20, fractional phase +0x24. The three serialized
handler IDs are **2,15,79** at +0x28/+0x2c/+0x30 (table **0x67b780**). Unknown
records/bytes remain opaque. Five-tick sparks and sound handles are transient.
Puzzle flags use the existing s_script flag table; there is no new custom cart
save section or MonoGame dependency in Game/Formats. Original s_ai is preserved;
cart positions are restored from MINESTART as the original does.

`MineCartTests` checks all twelve shipped trigger areas and geometry-derived track
ends, axis locks, silent same-direction commands, arcs, emitter timing/phase,
original-file SaveService restoration, cross-level persistence, first-entry state,
cart5 pushing, both shipped puzzle vignettes, contact damage and non-carrying,
loop voice placement and unchanged shipped placements. Every disjoint trigger rectangle
is exercised, reversal retains its signed scalar through zero, and a normal session
update checks the sparks' real-clock lifetime and pause behavior. Architecture and
scripting coverage checks also apply.

Unverified: live MonoGame appearance/audio and a dynamic comparison with the original's
iterative collision solver. No original game, Wine process or Steam executable was run;
original assets and sample saves were only read. The local `assets` symlink is a test
fixture pointing at the existing imported asset cache, not a distributable asset change.
