# Bishop Mortan combat investigation

Researched 2026-10-24. Generated dossiers are under `build/dossier`.

## Encounter and profile

The dossier index places **BISHOP** in **stemple** (Temple of Shadows), with profile
`Rundead_Mortan`, model `Bishopmort`, held `lore_staff`, macro `M_STAFFOFLORE`.
`data/script/chars.s:432` registers him; `stemple.s:14` places him at `pBISH_UPPER`.
`stemple.s:72..155` provokes him after damage/proximity, plays the summoning capture,
gives sight of P, then issues **AttackDemo2 BISHOP**. This is the encounter controller.
The older dedicated `ai_bishop_mortan_think` (`ai:0x1001e570`, named HEAL/FIREBALL
sequences, ten-unit timer) is a different controller; substituting its hardcoded behavior
for the script's generic ability chooser would be incorrect.

The local library has save39 “Mortan next”, save40 “Mortans level”, and save46 “Post
Mortan”. The two living stemple encounters restore BISHOP and his four abilities through
the rebuild's actual original-save reader. Tests engage him at a controlled range after
loading, without modifying any source save.

`cinfo.dat`'s `Rundead_Mortan` record gives 1000/1000 HP, skills
Strength 10 / Combat 30 / Speed 15 / Health 50 / Magic 50, and affinities
Fire .25 / Spirit .25 / Air 0 / Earth .25 / Water .75.

| File order | Ability | Kind | Inclusive range | Reuse delay | Condition |
|---|---|---|---|---|---|
| 0 | 275 / 0x113 Spirit Knives | Offensive | 750..3500 | 15 | none |
| 1 | 260 / 0x104 Secubolt | Offensive | 1500..10000 | 25 | none |
| 2 | 320 / 0x140 Minor Heal | Healing | 0..10000 | 10 | !f_ELSBETH_FREED |
| 3 | 274 / 0x112 Minor Shield | Defensive | 0..10000 | 60 | !f_ELSBETH_FREED |

`char_profile_load_from_stream` (`game:0x644650`) **prepends** the nine records.
`npc_get_archetype_spell_entry` (`game:0x534280`) enumerates that linked list. Thus
Secubolt precedes Spirit Knives at overlapping distances. The chooser
(`ai:0x1002bfb0`) tries Healing (strictly below 60% HP), Offensive, then Defensive;
it checks per-entry last-use + delay <= current clock and inclusive near/far bounds.
Offensive entries face the opponent (`ai:0x10001240`); healing/defensive target self.
The existing engine Special capture clock supplies animation release and completion.

The last tuple string is a **script condition**: record +0x20 is tested by
`ai_obj_check_handle_or_ok` (`ai:0x1000df30`), which invokes host +0x170, implemented
by `script_check_conditional_stdcall` (`game:0x533d20`). It is separate from optional
item ownership/use callbacks +0x118/+0x114 (`game:0x532170`/`game:0x532150`).
`game:0x534280` derives those item fields from the runtime action flags; kind-0x10
ordinary magic has no such item requirement. NPC magic bypasses the player-only
mana/attribute gate and debit (`game:0x418f18`, `game:0x419678`, `game:0x418848`).
Freeing Elsbeth disables Mortan's healing/shield; a present flag whose value is zero
still counts as present in the original script flag table.

## Spell delivery and feedback

| Spell | Capture / release frame | Original implementation |
|---|---|---|
| Spirit Knives | MSP_OFF2 / 573 | 0x407ae0 owner emitter, lifetime 99 FX units, rate .1 per unit; 0x4ea6c0 hand missile at random speed 30..69; 0x4f80e0 hit nominal 15 Spirit via 0x458c0c |
| Secubolt | MSP_2LB1 / 397 | 0x404f90 calls 0x5b6b2c; elemental streams for shares > .15, subtract .15 per stream; initial velocity x/y rand(128)-64, z rand(65); 0x4f65f4 steering |
| Minor Heal | MSP_PER2 / 715 | 0x4074ec restores 25 HP |
| Minor Shield | MSP_PER2 / 715 | 0x407550 adds 40 armour, 1485 FX-unit modifier |

Secubolt loops in Fire/Air/Earth/Spirit/Water order. Each stream magnitude is `trunc(clamp(share * 100, 0, 100))`
from the compare chain in 0x5b6b2c, and the five collision callbacks
(0x5bacb0, 0x5b9830, 0x5b83b0, 0x5b8df0, 0x5ba270) compute nominal damage
`trunc(2 * magnitude * .01 * effective Magic)`, using the corresponding elemental
wrapper. Mortan emits seven streams (one Fire, one Earth, one Spirit, four Water).

The separate wind-up and execution requests are `0xfa + 2*(id-0x100)`
(`game:0x41aa38`) and `0xfb + 2*(id-0x100)` (`game:0x41a878`). Both
use their own wavs.dat delay. The original queue (`game:0x590c00`) subtracts
33 * g_frame_dt, storing the remaining delay as an integer every frame.
The rebuild now preserves both phases and that delay rule. Knives uses
288/m-sp-c4.wav (delay500) then 289/s-sp-t2.wav (delay0); Secubolt uses
258/elem-c4.wav (delay0), while release index259 names no sound.
Knives impacts use random 0x304..0x307 (`game:0x57fda4`), Secubolt 0x308.
Impact requests now use the projectile position. Spirit impact strips use tpage91
(213,65,2,15); other elements use their own strips from `game:0x683ed0`.
The new renderer reads original imported texture pages: Knives' eight frames at
(128+16*frame,0) on tpage91, Secubolt's head at (224,192) on tpage68, and the
original elemental trail rows (Fire tpage66 row128; Air/Earth/Spirit/Water tpage87
rows128/64/0/96). No MonoGame types or references were added to Game or Formats.

## Staff attachment (corrected 2026-10-24)

The previous origin-to-hand fix was wrong. `lore_staff` uses **data/Staff.ob**, not
its inventory image `StaffLor`. Its 22 vertices occupy x=8000..36000 in the file,
so the rendered shaft starts **80 units beyond the model origin** and ends at 360.
The hand cannot hold this mesh by snapping the origin to point9. There is no
per-item grip field in the held-item draw. The missing rule is the animation
wrapper chain:

1. `game:0x595410` installs the attachment part (vtable `0x6b8c20`).
   `game:0x4f9de4` gets the three posed points through renderer slot +0x248 and
   calls the attachment through +8/+0xc. `game:0x691ff0` / `0x692010` forward them
   unchanged to `game:0x41c91c`. Male SET.TY8 sword1 is **29,30,31**;
   sword2 is 32,33,34. Point9 is the right-hand marker, not a draw argument.
2. STAFF/Derive.txt applies `<stafffix>` to its attacks, draw/undraw and other
   authored staff clips. `ai:0x100395b0` installs vtable `0x1007e53c`, whose point
   query is `ai:0x10049770`. With raw B=point30 and D=point29-point30:
   point29 = B + 2.179999828338623*D;
   point30 = B + 1.1799999475479126*D. Point31 is unchanged.
   These are the actual float constants at ai:0x1007ead0/4.
3. `ai:0x100531d0` asks host +0x120 (`game:0x532250`) for the maximum linked
   action class (item kinds 1/2/5 return 1). Class 3 sets actor +0x20=-185 and
   +0x24=265; other classes use 0 and 160. `ai:0x10054f60` installs the weapon
   wrapper **before transition blending**. `ai:0x10049600` then returns
   point30=B-185*normalize(D) and point29=B+265*normalize(D) for a staff;
   other weapons use point30=B and point29=B+160*normalize(D).
   B/D here are the child's already staff-fixed points, when that tag applies.
   Special spell clips have no stafffix tag and receive the actor wrapper directly.
4. Transition blending keeps each weapon point's **own** upper-body offset.
   The rebuild's hand-pinned origin was removed. Staffs use the original linear
   point blending; the old rotation easing about the distant staff origin displaced
   their mesh grip. Existing non-staff rotation easing is retained to prevent the
   prior COMB2 undraw flip; its origin keeps its own offset rather than the hand's.
   This retained easing is a rebuild presentation choice, not exact original parity.
5. `game:0x5410d4` loads item .ob vertices with xyz swap and scale .01
   (doubles at game:0x368b048/50/58). `game:0x41c91c` draws at point30 in an
   orthonormal basis: axis=normalize(29-30), up=orthogonalized(31-30),
   side=axis cross up. Weapons use P=point30+x*axis+y*side-z*up; kind2 and
   non-weapons use the documented alternate axes/pullback. Its factor
   game:0x6b84d0 is 1.0. No additional mesh centering is performed.

This explains the differing grip locations: staff attacks put the hand around
x=250..260 on the shaft; casts around x=160..165. The capture deliberately changes
the grip along the staff. The item origin is never the grip. Knife and Sword01
have actual handles at negative model x (knife -22.28..-2.12; sword
-56.85..-7.46). The former hand snap also misplaced these handles.

The obj.dat trailing +0xf0/+0xf4 floats are **effect parameters**, read by
`game:0x56250c`, not handle lengths. cinfo (`game:0x644650`) and
M_STAFFOFLORE select equipment/abilities/moves; they supply no extra grip offset.
No .mob model is selected for these items. The common wrapper/frame path applies
to spawned NPCs, restored persons, hero equipment, and sbtool animation sheets.
Formats and Game continue to have no MonoGame reference.

### Mesh verification and renders

`HeldItemAttachmentTests` independently loads raw cc0 data and transcribes the
original wrappers and draw equations. Every rendered vertex of Staff.ob,
knife.ob and Sword01.ob is compared within .001 units, over staff attack and
spell captures. A mirror test prevents applying stafffix twice.

`MortanTests.RenderedGripMeshStaysAtHandForMortanAndHeroWeapons` transforms actual
longitudinal **mesh edges** between the staff's central shaft rings (vertices
6..10 and 11..15), and between knife/sword handle rings. It measures the distance
from point9 to those rendered grip edges for every frame plus .25 fractional
sampling, with the original transition offsets active. It covers every Mortan
macro move, all four ability entries, all hero knife/broadsword moves, and the
final draw pose. Draw before hand contact intentionally stays on the back.
Maximum edge distances with the final blend policy: staff 40.240, knife 27.581,
sword 17.850 units. The bounds are 42/30/30; they preserve capture/mesh thickness and transition gaps rather than
asserting that a surface vertex equals a hand marker. With the old snap, the
staff's tested grip edges start at least 140 units from the hand.

## Verification and limits

`MortanTests` covers selection within one tick and release within four seconds at
750,1000,1499,1500,2000,3500,10000 units; per-entry cooldown, NPC mana immunity,
strict healing threshold, Elsbeth's condition, shared chooser for another person,
Spirit damage/sounds/ring, delayed wind-up versus release sounds, Secubolt stream counts/damage, and both living local
Mortan saves. The original origin-to-hand attachment assertion has been replaced by the mesh
and source-equation checks described above; origin-to-hand distance was not a valid grip test.

**Not certified as exact original visual/timing parity:**

- The existing `CombatMagic` Special release clock treats data event positions as
  capture frames. Its conversion from the original event clock remains unverified.
- Secubolt 0x5b6b2c does not initialize its separate +0x48 life field, although the
  0x52e430..0x52e570 callbacks decrement it. The original executable disassembly
  confirms the missing store. The rebuild uses a deterministic bounded 100-FX-unit
  lifetime instead of reproducing stale pool memory. This needs capture validation.
- Trails use original sprites but simplify emission positions and omit secondary
  debris, dynamic ground lighting, and the original begin/heal/shield particle
  callbacks. Those existing magic presentation gaps remain; this work does not
  claim complete VFX parity.
- Shared collision uses the rebuild's existing body/terrain approximation. Spell
  effects and cooldowns are not yet persisted in opaque s_ai state. Other NPCs share
  the corrected chooser and these handlers; profiles using other unimplemented
  spells still retain the documented unsupported-handler boundary.
- No graphical rebuild playtest or original-game comparison was performed.
