# HUD compasses

## Original trace (read-only)

`ui_update_compass_flags` **0x542280** selects the best owned normal compass: `cpassexcel` bit 4,
`cpassgood` bit 2, `cpass` bit 1. Owning `hcpass` independently sets bit 0x80. These are inventory items,
not map-unlock flags. The hex compass is useful before the hex-stone travel network is unlocked.

`ui_compass_update` **0x62a410** takes camera eye A minus look-at B, not the hero's facing:
`desired = -atan2(A.x-B.x, A.y-B.y) - north * 1.5706299`, where north is the hero cell's
`(region_flags >> 1) & 3`. This is separate from the ROM region byte. Wrap negative desired once by
6.2825196; wrap angular error to +/-3.1412598. These are the executable's slightly inaccurate pi constants.
Add error to velocity for excellent; add `0.01 * dt * error` for good/basic. Clamp velocity to
+/-0.392657475, stop if jammed, add velocity to angle, then damp by 0.1/0.97/0.99 respectively.
Angles are not otherwise normalized. `dt` is real time in 30 ms units (`sys_update_frame_timing` 0x589de0).
The good/basic compass jams if `trunc(rand15 * trunc(10000/2000 * dt) * (float)(1/32768)) == 72`.
`ui_compass_roll_jam` **0x422380**, the left HUD disc, plays sound **0x1cd** (`UI_POSITIVE_CLICK`, `posclk.wav`, wavs.dat 461) and toggles jam on a
`trunc(rand15 * 2 * (float)0.0000305) == 1` roll. An excellent compass can therefore also be jammed by clicking.

`script_handler_message_fx_commands` **0x5e9790** binds `HexCompass rect` to insertion in a persistent,
case-insensitive unique string list (**0x5f8664**, **0x5fbf40**, head insertion). It does not choose a next
unvisited travel stone. `hcompass.s` InitHexCompass registers 131 uses including hex stones, exits, huts,
cave passages and quest points. `DestroyHexCompass rect` **0x5f88f4** removes a name and rebuilds generated
markers. At map entry **0x596d04**, each registered name found in the level's rectangle table creates a
`HEX_STONE<letter>` rectangle: corner at the source rectangle's centre, size 32x32, message NULL.
Thus its own centre is **source centre + (16,16)**. Existing `hexstone.dat` HEX_STONE-prefixed records also
qualify. Additions take effect at map entry; destruction rebuilds immediately. Travel activation is irrelevant.

`ui_hex_compass_update` **0x629cc0** retargets when `trunc(rand15 * 100 / 32768) == 72` (roughly 1/100
per update). Among rectangle names beginning `HEX_STONE` (case insensitive, first nine characters), take
those whose **centre's ROM region equals the hero's current region** (0x2a988b8). Choose minimum truncated
Euclidean distance from **camera B to rectangle corner**, strictly less than initial 0x16a09 (92681);
ties retain the first record. The pointer aims at the chosen rectangle's **centre**. Target region is
sign-extended; -1 means none. When hero region matches: desired is
`atan2(target.x-B.x,target.y-B.y) - atan2(A.x-B.x,A.y-B.y) + 3.1412598`, subtract 6.2825196 once
if above it. Use shortest error, velocity += 0.01*dt*error, clamp +/-0.392657475, angle += velocity,
velocity *= 0.97. Outside the retained target's region or without a target it spins by **0.01*dt**,
wrapped to [0,6.2825196]. Without hcpass its angle resets to zero (velocity is retained).
There is **no tracking, proximity, activation or spin sound** in either update function.

`hud_draw_compass_sprites` **0x4247f0**, UV setup **0x679710**, rotated quad **0x6296d8**:

| pointer | art | UV x,y,w,h | centre in 640x480 | radius |
|---|---|---|---|---|
| normal | tpage89 (slot 0x59) | 12,12,40,40 | 53.333333,442.5 | 16.666667 |
| hex | tpage89 | 77,13,39,39 | 585.833333,442.5 | 16.666667 |

The sprite helper and quad emitter each flip y, giving top-origin H*472/512. Positive needle angle rotates
counterclockwise on screen (the UI renderer therefore receives its negative).
The negative-radius edges have the original +1 pixel correction. The frame supplies the fixed disc surrounds;
there is no animated atlas: all motion is rotation. The same needles appear on inventory, character,
journal, shop, sequence and travel-map frames at the same positions (constant blocks 0x36782c8, 0x36787d8, 0x36790e0, 0x3679468,
0x36796d8 and 0x3679c98).

Saves: MISC (`save_write_misc` **0x59bc70**) contains four floats (hex angle/velocity, normal angle/velocity)
and a jam byte following game time. The persistent list uses HEXCOMP_START/END per name (**0x5fba34**,
**0x5fbda0**) inside its list section (**0x5fbb10**).

## Rebuild

`Compass` owns the two needles and the registered marker list in `WorldState`. It uses the original math,
items, random rolls, rectangle rules and art. Visual integration runs at a stable 30 ms cadence, independent
of render rate, since the original spring/damping and retarget probability are per-frame operations. Camera
and hero positions are sampled from the play session; the simulation and formats remain engine independent.
The terrain reader preserves the original +0x34 bits 1..2 for compass north (gthor is 2, diamond 3,
manorext 1; barrowin has all four). Other runtime cell flags are still reset.
The HUD disc uses the existing UI sound callback. Markers are generated separately from gameplay teleports
so they never become travel triggers. Script bindings update the list; level entry prepares its markers.

The list and four needle floats/jam byte round-trip through original saves; unrelated Tail bytes remain opaque.
As elsewhere in the rebuild, saving/loading preserves list order instead of reproducing the original loader's
head-insertion reversal. The random source is local to this system rather than the original shared CRT stream.

## Not verified

- Rendered appearance and audible `posclk.wav` playback remain unverified in a running Host/original comparison.
  Quad placement, rotation sign and atlas regions are checked against the original's emitters and unit tests.
