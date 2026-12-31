# Ranged combat: launchers, ammunition and missiles

Part A describes the original; Part B marks the rebuild boundary. Related: combat-melee.md (physical
damage and armour), combat-magic.md (casting and elemental damage), hud-actions.md (action list).
Original behavior is based on static read-only research; no original game was run. **UNVERIFIED** marks unresolved behavior.

## A. The original

### A1. Weapons and ammunition

HUD dispatch uses the object-template subtype at +0x56: 1 selects bow ammunition, 2 crossbow ammunition,
5 elemental-arrow ammunition. These take separate list builders rather than the ordinary item's
registered action list (`game:0x41ea30`, `game:0x422b68`, `game:0x4226e8`, `game:0x422928`).

| launcher path | action ids | ammunition template order | runtime kind |
|---|---|---|---|
| bow | 0xdc..0xe0 | arrow, p_arrow, ap_arrow, sl_arrow, ex_arrow | 4 |
| crossbow | 0xe1..0xe5 | bolt, p_bolt, ap_bolt, sl_bolt, ex_bolt | 8 |
| subtype 5 | 0xe6..0xea | f_arrow, e_arrow, a_arrow, s_arrow, w_arrow | 0x20 |

Template lookup and runtime record initialization are `game:0x419c94`, `game:0x4199b4`,
`game:0x4196d4`; explicit handler assignment is `game:0x68f430`. Each list builder adds only ammunition
found recursively in the player's inventory, storing the launcher group/record alongside the action id
(`game:0x422b68`, `game:0x4226e8`, `game:0x422928`, `game:0x4245f8`). Shipped obj.dat identifies
`ebow` as subtype 5; ordinary bows are subtype 1 and do not offer elemental arrows.

The standard arrow execution handler plays a launch sound, creates the missile, then consumes **one**
`arrow`. Poison and armour-piercing handlers use their own spawners and consume their corresponding
ammo. Consumption traverses stacks; equal-sized stacks are detached and marked free, smaller ones are
removed and the remaining count continues into the next stack (`game:0x404b70`, `game:0x404bb0`,
`game:0x404bf0`, `game:0x48164c`). Allocation failure can therefore still consume ammunition: the
handler does not test whether the spawner succeeded (`game:0x404b70`, `game:0x48051c`).

### A2. Input, aiming and release

The action entry runs `spell_use_by_index`. Kinds 4/8/0x20 with an existing target take the renderer's
special targeted-action path. The later dispatch installs a targeted animation. Bow and subtype-5
paths choose the clip by squared horizontal distance:

| distance d | clip |
|---|---|
| d < 800 | Special\\MBW_SLN1 |
| 800 <= d < 1300 | Special\\MBW_SMN3 |
| d >= 1300 | Special\\MBW_SHN1 |

The helper returns event position **360** (0x168). Crossbow instead uses `Special\\MCB_SLN1`, event
position **200**. These are event positions passed with the begin/middle/end sequence, not verified
milliseconds. Bounds were read from executable floats 0x3677400=640000 and 0x3677404=1690000
(`game:0x4168cc`, `game:0x41778c`, `game:0x4179d0`, `game:0x417d7c`).

The common source/target helper accepts either target object id with y=-1, or explicit ground x/y.
It snapshots the target actor's current horizontal coordinates and aims at terrain height **+100**.
Source position comes from renderer vtable +0x230, unless a source override is active. Actor 0xfe means
the player. There is no target-velocity lead in this helper (`game:0x405d6c`). Renderer +0x230 is
`ai:0x1000a410 -> 0x10058e90`, which for humanoids returns cached **point 33** (spell-fx.md); every arrow,
bolt and bomb spawner calls this same helper with zeros, so all ranged missiles start at point 33 and aim
at terrain +100 for person and ground targets alike. **UNVERIFIED:** the complete no-selected-target click
path in the original HUD (the rebuild arms a targeting cursor, see B).

A pending ranged action shares the mode-10 targeting mechanism with spells; mode 8 on an actor
snapshots map coordinates. Facing uses `atan2(dx,dy)` before installing the clip
(`game:0x4168cc`, `game:0x417354`, `game:0x4174bc`). The ordinary execution routine rechecks
eligibility at the animation event before calling the ammo handler (`game:0x417fc0`).

### A3. Flight: exact standard-arrow launch calculation

A standard arrow occupies a 0x64-byte entry in the 10,000-entry FX pool. Its state uses **x, map-y,
height**, whereas renderer impact vectors use **x, height, map-y**. It stores source position at
+0..+8, velocity at +0xc..+0x14, acceleration `(0,0,-2)` at +0x18..+0x20, and owner id as a short
at +0x40. Its hit callback is `game:0x57dd60`, integrator `game:0x4681c0`; this is not proof that all
bolts and magical arrows have the same trajectory (`game:0x48051c`).

With source S, destination D, CRT rand r in 0..32767, truncation toward zero:

```
dx = D.x - S.x; dy = D.y - S.y
h = hypot(dx, dy)
n = 40 + trunc(r * 20 / 32768)       // 40..59
t = h / n
vx = dx / t
vy = dy / t
vz = (t*t + trunc(D.height - S.height)) / t
```

The velocity components are stored as float32. This chooses a random horizontal speed n, not an
angular accuracy cone. Constants 20, 1/32768, 1 were read at 0x3693270/274/280. The horizontal
arrival parameter t and vertical acceleration -2 make the continuous ballistic endpoint match the
truncated height difference; discrete stepping differs (`game:0x5be3a8`, `game:0x48051c`).
At zero horizontal distance `0x5be3a8` divides by `t = 0`, giving non-finite velocity (no guard); the
rebuild refuses such a shot without consuming ammo. Time: `g_frame_dt` is in 30 ms FX units (movement.md A5);
the object-effect gates below use real `timeGetTime` milliseconds.

The integrator performs the following in-place, ascending i order, storing float32 each time:
`state[i] += dt*state[i+3]`, i=0..5. Thus position advances using old velocity, then velocity advances
using acceleration (explicit Euler). Do not substitute an analytic arc and call it exact original
stepping (`game:0x4681c0`).

### A4. Body/terrain collision and hit zone

The common scan walks object ids **descending**, skips hp=0, and requires both absolute horizontal
coordinate differences <150 before the narrow test. It returns the first passing object, not the
closest along a swept ray (`game:0x47cb44`). The standard-arrow callback repeats this scan directly
(`game:0x57dd60`).

The narrow test first excludes the stored owner id. Let actor centre C and current missile position P:

```
d2 = (P.x-C.x)^2 + (P.y-C.y)^2
if d2 > 2500:
    Ptest = P - 0.5*dt*velocity
    if horizontal_distance_squared(Ptest,C) > 2500: miss
else:
    Ptest = P
hit if Ptest.height < terrain(C) + (hp_signed > 0 ? 250 : 50)
```

Radius **50**, half-step **0.5**, squared radius **2500** are executable constants at
0x367d280/288/290 (`game:0x47cc98`). Equality at the radius is accepted; equality at the top is rejected.
There is no lower-height bound here. The outer live-object scan ordinarily makes the corpse-height
branch irrelevant. A sibling cylinder helper has the same shape but **does not exclude the owner**;
callers matter (`game:0x57f478`). This is two sampled positions, not continuous segment collision.

Ground collision truncates horizontal position for terrain lookup. If
`trunc(missile.height - terrain_height) < 0`, it backs position up by one **full** `dt*velocity`
and returns a hit; otherwise it returns no hit (`game:0x47d8c4`). This *is* the complete world test:
every ranged +0x54 callback is either a body scan falling back to `0x47d8c4`, or the bombs' terrain-only
`0x4f8610` (no rollback, no bodies). The terrain height includes raised map features (walls); model/prop
collision is never consulted, so missiles pass through props and doors (`game:0x405d6c` height code).
Pool order is integrate (+0x50), hit (+0x54), +0x58 (`0x468f40`: never expires), +0x5c, death (+0x60).

Hit zone uses height above terrain, truncated to int: >120 gives zone 0; <60 gives zone 3; 60..120
gives zone 2 when `trunc(rand()*2/32768)==0`, else zone 1 (equal probability). These numbers are body-part indices, not final armour-region indices; in particular all generated nonzero
zones 1..3 map to arm armour kind 2. They feed the shared armour-region dispatch
(`game:0x47d258`, `game:0x41b4e0`). Constants 2 and 1/32768 were read at 0x367d2bc/0x367d2c0.

### A5. Damage and launch sound

The ordinary arrow impact callback passes nominal damage **20**, fractions **0.4, 0.6, 0**, its owner,
the collided actor and height-derived zone to the physical damage path. It also requests the victim's
random impact sound (`game:0x57dd60`; 0.4 verified at executable 0x368e630). Zone 0 uses armour kind 0,
zones 1..4 use kind 2, zones 5..10 kind 3, otherwise kind 1; an invalid game slot also uses kind 1
(`game:0x41b4e0`). There is no strength bonus or launcher condition multiplier on this direct callback path.

For physical damage, `D = A - trunc(rand()*extrapolated_stat/32768)`. Split D into fractions a,b,c.
For the selected armour region, let level L and its three float shares f0,f1,f2. Protection bases
are `p0=0.5*f0*L`, `p1=0.5*f1*L`, `p2=0.5*f2*L`. In order 0,1,2 consume a new random value and
subtract `p + trunc(rand()*trunc(p)/32768)` from components **a*D, c*D, b*D**, respectively. Clamp
each component at zero; final signed delta is the negative truncation of their sum. Intermediate
components/bases spill through binary64; see combat-melee.md A5 for the fuller physical-combat context
(`game:0x45ce20`). This is the standard arrow's formula, not a verified table for all ammunition.

Launch sound chooses an indexed entry 0x286..0x28e after a camera-distance gate; random constants
control the choice. Ordinary, poison and armour-piercing arrows call this shared routine
(`game:0x47df14`, `game:0x404b70`, `game:0x404bb0`, `game:0x404bf0`); all fifteen ammo handlers do.

### A5a. Every ammunition and bomb, traced

Spawner fields: +0x30 UV record, +0x44 half-size, +0x4c draw, +0x54 hit, +0x5c aux, +0x60 death.
Lob = `0x5be3a8` + gravity -2; straight = `0x560e18` length 100, no gravity. UV records from `0x683ed0`
(page tag 88 for 0x2093970..0x2093b44, 91 for 0x2094814). "clears" = the hit callback installs
`0x468f50` at +0x60 on a body hit (no resting copy/explosion).

| id | ammo | handler -> spawner | flight | size | sprite (page 88 u,v 48x48) | +0x54 on body | +0x60 |
|---|---|---|---|---|---|---|---|
| 220 | arrow | 0x404b70 -> 0x48051c | lob | 50 | 0,0xd0 | 0x57dd60: 20, 0.4/0.6 | 0x570ab0 rest |
| 221 | p_arrow | 0x404bb0 -> 0x48035c | lob | 50 | 0xc0,0xd0 | 0x57d6b0: poison a=2 330, then 20, 0.4/0.6; clears | rest |
| 222 | ap_arrow | 0x404bf0 -> 0x48019c | lob | 50 | 0x30,0xd0 | 0x57d8f0: kind 0 ? 50 : 30, 0/1; clears | rest |
| 223 | sl_arrow | 0x404c30 -> 0x47fe1c | lob | 50 | 0x60,0xd0 | 0x57db50: 40, 1/0; clears | rest |
| 224 | ex_arrow | 0x404c70 -> 0x47ffdc | lob | 50 | 0x90,0xd0 | 0x57dd60 (does not clear) | 0x56f3a0 explosion |
| 225 | bolt | 0x404cb0 -> 0x47fc5c | straight | 50 | 0,0xa0 | 0x57c090: 30, 0.4/0.6 | rest |
| 226 | p_bolt | 0x404cf0 -> 0x47fa9c | straight | 50 | 0xc0,0xa0 | 0x57b9e0: sound 0x300+r4 at missile, poison a=2 330, 30, 0.4/0.6; clears | rest |
| 227 | ap_bolt | 0x404d30 -> 0x47f8dc | straight | 50 | 0x2093ad8: **no quad written** | 0x57bc20: kind 0 ? 70 : 50, 0/1; clears | rest |
| 228 | sl_bolt | 0x404d70 -> 0x47f55c | straight | 50 | 0x60,0xa0 | 0x57be80: 40, 1/0; clears | rest |
| 229 | ex_bolt | 0x404db0 -> 0x47f71c | straight | 50 | 0x90,0xa0 | 0x57c090 (does not clear) | 0x4806d0 explosion |
| 230 | f_arrow | 0x404df0 -> 0x47f38c | lob | 75 | 0,0xd0 | 0x57b600 -> 0x41b2cc Fire 50; clears | rest; aux 0x5747b0 trail |
| 231 | e_arrow | 0x404e30 -> 0x47f1bc | lob | 75 | 0,0xd0 | 0x57b400 -> 0x45902c Earth 50; clears | rest; aux 0x574230 |
| 232 | a_arrow | 0x404e70 -> 0x47efec | lob | 75 | 0,0xd0 | 0x57b200 -> 0x45923c Air 50; clears | rest; aux 0x573cb0 |
| 233 | s_arrow | 0x404eb0 -> 0x47ee1c | lob | 75 | 0,0xd0 | 0x57b000 -> 0x458c0c Spirit 50; clears | rest; aux 0x5731b0 |
| 234 | w_arrow | 0x404ef0 -> 0x47ec4c | lob | 75 | 0,0xd0 | 0x57ae00 -> 0x458e1c Water 50; clears | rest; aux 0x573730 |

Fractions are a/b of `0x41b4e0` (c = 0); float constants read from the executable (0x368e5fc = 330,
0x368e600/54c/630 = 0.4, 0x368e624/570 = 1.0, 0x368e60c/618/564/558 = 0). Elemental wrappers read obj
+0x90 Fire, +0x94 Spirit, +0x98 Air, +0x9c Earth, +0xa0 Water through the affinity ramp (combat-magic.md A5),
show the number at the impact point and spawn 32 radial page-91 strips there (0x683ed0 u 219/213/231/237/225).
The elemental trails (rate `(fraction + dt) * 2`, step `dt*i/count`, size 40/Fire 30, moving size-25 copy,
`trunc(rand*33/32768) + v*0.5 - 16`, gravity -2) use the same descriptors as the Secubolt trails
(0x2b8d87c, 0x2093da8, 0x2093fe8, 0x2093b68, 0x2093ec8); each of the five also adds a 0x20 point light while flying (lighting.md A9; ported).

**Explosions** (`0x56f3a4` ex_arrow, `0x4806d4` ex_bolt): every live object (owner included) with
`hypot < 512` from the missile, collected first in descending id order; `d = max(hypot - size(50) - 256, 0)`;
damage `trunc((512 - d) * (1/512) * 25)` (bolt: 50) through the Fire at-object wrapper `0x480ce8` (number
at ground +200); 16 debris sparks (descriptor 0x2b8cc1c, v = r31-15, r31-15, r31, gravity -2, frame rate
0.25 / 0.15, size r30 + 10 / + 15); sound **0x308** / **0x309** at the ground, skipped if the pool is full.

**Object-effect queue** (`0x41ac00` / `0x5839d0`): 32 entries of (object name, +0x10 amount, timer,
gate kind). Each frame the timer drops by `g_frame_dt`; while `timer > 0` the entry acts only on its gate
frame: kind 0 every **1000 ms**, kind 1 every **5000 ms**, kind 2 every **10000 ms** of real time
(`0x58ac70`, flags 0x6b8518/20/24). A positive amount is `combat_apply_damage_at_obj` (no resistance,
number at ground +200, player credited for non-player victims). Expired or dead entries are swapped out.
Queuing a positive entry on the player ("P") posts message pan202 (`ui_post_message_by_id_long(0xca)`).
The pan203 "worn off" branch counts the expiring entry itself and therefore never posts.
Poison ammo: amount 2, kind 0, timer 330 = 9.9 s, i.e. 9..10 ticks of 2 hp.

### A6. Throwing

Thrown item actions use the shared action/spell machinery: the four small handlers at
`game:0x401c00`, `game:0x401c30`, `game:0x401c60`, `game:0x401c90` launch different lobbed
projectile spawners and consume the current action item. Shipped actions.dat maps ids 22/23/24/25 to hurt/poison/explode/skeleton bombs, all using
`RNMEDK1`, event 150. The respective spawners are `0x47e7dc`, `0x47e61c`, `0x47e45c`, `0x47e29c`:
all use the lob calculator, acceleration -2, size 15, sprite 0x2094814 (page 91, 0xc1,0x51 15x15, draw
0x47c6f0). +0x54 is terrain only (`0x4f8610`, no bodies, no rollback); +0x60 then runs at the position
below ground. Every blast collects live objects first (thrower included), `d = max(hypot - 256, 0)`:

| bomb | +0x60 | radius | per victim | element wrapper | other |
|---|---|---|---|---|---|
| hurt_bomb (22) | 0x5ac570 | 500 | `trunc((500-d)*0.002*80+20)` (100..61) | Water 0x459448 | sound 0x308 per victim; green ground fire 0x52a9c8 (box +-50, sound 0x2d4) |
| poison_bomb (23) | 0x5ac150 | 500 | queue amount **10**, kind 1 (5000 ms), timer `trunc(rand*50/32768)*33+363` | none | two spark particles per victim, flash 0x4f3150; no sound |
| explode_bomb (24) | 0x5ab000 | 1000 | `trunc((1000-d)*0.001*150+25)` (175..) | Fire 0x480ce8 | sound 0x308 per victim; 32 debris (+-32 x/y, ground+16 +-16, size r30+20); flash 0x4f2e30 |
| skeleton_bomb (25) | 0x5aab30 | 750 | only archetypes with **+0x3c** set (the undead class of `0x4ece98`), `trunc((750-d)*(1/750)*200+50)` (249..) | Spirit 0x5b38f8 | particle 0x4f2ca0 per victim, sound 0x308, flash |

Constants read at 0x3691af8..0x3691c28. **The skeleton bomb summons nothing**: it is an anti-undead blast
(cinfo +0x3c = `CharacterProfile.Ints[7]`; the hero has no archetype and is never hit by it).

## B. The rebuild (implementation, 2026-10-23; complete ammo/bomb pass 2026-10-26)

The runtime separates `RangedActions` (launcher/ammo catalog), `RangedAttack` (pending release),
`RangedMissiles` (the A5a/A6 spawner table: flight, size, sprite, hit and death callbacks), `Projectile`
(flight math), `ObjectEffects` (the 0x2092f68 queue) and `CombatSystem` (events, collision, damage).
HUD mode 2 lists ammo actually carried, including nested bags and equipped quivers. Each shot rechecks and
consumes exactly one unit at release, not selection. Empty/cancelled shots consume nothing.

Implemented as traced (A5a/A6): all fifteen ammo kinds and all four bombs, including poison arrows/bolts
(queue amount 2 / 1000 ms / 330 units, pan202 for the hero), explosive arrows/bolts (r512 Fire blast,
debris, 0x308 / 0x309), elemental arrows (affinity-ramped 50 per element, radial strips, element trails),
hurt/explode/skeleton bomb blasts with their elements and falloffs, and the poison bomb's 10 hp / 5000 ms
queue entries. Source is point 33 for humanoids (others: centre +150); destinations are terrain +100.
Launch sound precedes the spawn (the original order); bombs have no launch sound. Victim impact sounds
map target material to the 0x1f8..0x214 sets (rebuild: original `0x580294` switches on object id 0..4),
p_bolt uses 0x300..0x303 at the missile. Collision follows A4 exactly: bodies then terrain with rollback,
bombs terrain only; the earlier 2D wall/prop sweep was removed because no original callback has it.
NPCs need the launcher and the ammo exactly like the hero (`spell_can_cast` 0x418f18 has no non-player
exemption except mana); they use their carried ammo, first kind in launcher order.

Visuals: arrows, bolts and bombs are the original page-88/91 billboards (A5a), velocity-oriented for
arrows/bolts, drawn keyed (alpha-tested, not additive) by `SpellRenderer`; resting copies keep their last
orientation. ap_bolt is invisible, as in the original (its UV record is never written; texel (0,0) of
tpage88 is transparent); not fixed.
Elemental trails, explosion/bomb debris and radial strips use the shared `ParticleSystem`/`SpiderEffect`.
`sbtool shot <level> x y z --ranged-fx <id> --fx-stage flight|impact` renders a scenario (the shot path
now also draws the session's characters and FX, which `--spell-fx` previously lacked).

Rebuild choices and remaining fidelity limits:

- With no selected target the HUD arms a targeting cursor; selecting a person fires it, a ground click
  aims at map coordinates. Movement cancels an unreleased shot. Full `MBW_*`/`MCB_SLN1`/`RNMEDK1` clips
  play; event numbers 360/200/150 are treated as clip frames (renderer event conversion unverified).
- FX time uses real seconds / 0.03 (movement.md A5). Missiles that never meet terrain (a rising bolt) are
  dropped after 4096 units; the original's +0x58 is a no-op and keeps them until the level unloads.
- RNG: gameplay draws use the shared CRT stream in original order; particle visuals draw from the particle
  system's own stream, so debris/trail randomness is not interleaved with damage draws as in the original.
- Not ported: the original list-2 blend state of the oriented heads. The camera-distance gates of
  `0x47df14`/`0x580294` are omitted.
- Bomb effects (since 2026-12-30, `BombParticles.cs`, pictures with `--ranged-ticks <n> --ranged-back 1000 --victim <archetype>`):
  - **Flash** (`fx_pool100_spawn_type2` 0x4eebf0): for 33 units, half a spark a unit on a sphere of 256 around the burst
    (0x4f1a60); explode 0x4f2e30 (only if all 32 debris found room), poison 0x4f3150, skeleton 0x4f2ca0. The sparks' code is
    written for a box and aims at its middle; for a sphere two of the box's numbers are never set, so all sparks drift one way,
    toward the map's origin. The rebuild takes those two as 0; what a used record holds there is **UNVERIFIED**.
  - **Victims** (`fx_spawn_particle_typed` 0x466bbc, kind 8, timer 100): poison two emitters each (0x4f2fc0, 0x4f32e0), skeleton
    one for each undead (0x4f2ca0), started before the damage.
  - **Hurt bomb:** green fire (0x52a9c8, rate 2, 40 units) where the bomb lands; the rings are the victims' (Water).
  - The flash and the victims' sparks are not written to saves (EMSTART).
- The object-effect queue is not yet written to / read from saves (MISCSTART, savegame.md).
- Archers (Bundead_zombie_bow, sbloodkin_bowman, Esoldier_crossbow, Tsoldier_crossbowman) follow the original: their
  cinfo row (`220 Offensive 500 3000 0`, 225: 1000..3500, 227: 1250..4000 every 3 s) is an entry of the same ability
  list as spells (`ai:0x1002bfb0`, `CombatSystem.NpcSpell`). An eligible row (range, delay, launcher and ammunition
  carried) puts the launcher in hand (`npc_get_archetype_spell_entry` `game:0x534280`, host +0x114) and shoots;
  otherwise the melee macro goes on and takes its own weapon back (`TakeMacroWeapon`). `Fighter.Stowed` is the held
  weapon meanwhile: dropped on death, and saved as the held item (+0x174), so a loaded archer starts with it in hand.
  Only a person whose sole weapon is a launcher (no shipped archetype) still uses the rebuild's own range and cooldown.

Tests (`RangedCombatTests`): spawner table against shipped obj.dat/actions.dat, original flight
calculations, boundary collision samples, blast falloff constants, nominal damage and channel order,
poison arrow queue/ticks, elemental arrow burst and trail, explosive arrow debris/radius, hurt bomb radius,
skeleton bomb (undead only, no summon), poison bomb queue for everyone in radius, props not blocking
missiles, nested/equipped ammo, HUD filtering, release/cancellation, NPC fire and expiry.

### Earlier research boundary

The original research did not implement or certify a ranged runtime; the implementation boundary is now specified above. Preserve separation
between launcher, ammo selection, release event, missile state and impact callback; the original uses
separate data and code paths for each (`game:0x41ea30`, `game:0x4179d0`, `game:0x48051c`,
`game:0x57dd60`). A future continuous collision test or deterministic projectile speed would be an
explicit rebuild choice, since the original standard-arrow path samples two points and randomizes
launch speed (`game:0x47cc98`, `game:0x5be3a8`).

## Open questions / gaps

- **UNVERIFIED:** the original no-selected-target click path and source behaviour for non-humanoid
  (spider) archers; ranged event positions vs. clip frames (`game:0x4179d0`).
- **UNVERIFIED:** the blend/render state of list-2 oriented heads (`0x47c7e0`) and plain `0x47c6f0`.
- Unported presentation listed in B (trail light).
- Saving/loading the object-effect queue.
