# Magic combat: spells, books and casting

Part A describes the original from its code and shipped data. Part B records the rebuild
boundary, as in combat-melee.md. Related: hud-actions.md (action column), stats.md (attributes),
animation.md (playback), combat-ranged.md (shared missile geometry). Addresses use `game:0x...` and
`ai:0x...`. This is static research; no game was run. **UNVERIFIED** means the evidence is incomplete.

## A. The original

### A1. Spell data and catalogue

`data/actions.dat` defines actions, including spells; it is not a table of damage values. The loader opens
`objact.uni` for localized text and reads up to 1,000 `START ... END` records into 0x2c-byte entries.
`#` string fields become null. Names come from the +0x24 key; English strings are in
`data/lang/english/e_objact.uni` (`game:0x40d8d0`, `game:0x41a3d4`).

Fields below are **loaded-record** offsets, not file byte offsets. File tokens follow this table from top
to bottom, except +0x10's first eight flags precede weapon class and its final four follow book name
(`game:0x40d8d0`).

| offset | type | meaning |
|---|---|---|
| +0 | int | action id |
| +4, +0x24, +8 | string pointers | associated item name, localized name key, description key |
| +0xc | ushort | mana cost |
| +0x10 | uint flags | first inputs set bits 1, 0, then 2..7; last four set bits 8..11 |
| +0x14 | ushort | weapon class: dagger/M1H/F1H=1, M2H=2, MSL=3, other=0 |
| +0x16 | ushort | move index for weapon actions; do not interpret as spell damage |
| +0x18 | string pointer | Special animation name |
| +0x1c | ushort | middle animation event position |
| +0x1e | ushort | target mode |
| +0x20 | ushort | attribute requirement |
| +0x28 | string pointer | spellbook family |

Initialization copies spell fields into a **different**, 0x20-byte runtime record at 0x3669638 + id*0x20:
kind +0=0x10; requirement +0xa; target mode +0xc; cost +0xe; elemental mask byte +0x10;
event position +0x12; animation string +0x14; handler +0x18. Kind-0x10 spells clear the required-item
fields. Initialization checks the Special resource and substitutes a fallback when absent. Code then
installs each handler explicitly; the data file alone cannot implement the spells
(`game:0x416664`, `game:0x41a27c`, `game:0x68f430`).

The catalogue below is the shipped `actions.dat` subset 0x100..0x14c with a non-placeholder localized
name. Cost/gate/mode/clip/event are literal data, interpreted by the loaders above; handler addresses
come from `game:0x68f430`. **Gate is effective Magic for a nonzero-cost action, effective Combat for
zero cost**, including the zero-gate entries (`game:0x419678`). Elements are the cost/affinity mask,
not proof of the handler's damage type: bits 0..4 = Air, Earth, Spirit, Water, Fire, respectively
(`game:0x418848`, `game:0x418908`, `game:0x689790`; damage wrappers in A5).

| book | id | spell | mana | gate | elements | mode | clip | event | handler |
|---|---|---|---|---|---|---|---|---|---|
| Arrows | 0x104 | Secubolt | 40 | 17 | Earth/Air/Spirit/Water/Fire | 8 | MSP_2LB1 | 397 | game:0x404f90 |
| Arrows | 0x110 | Shards | 40 | 22 | Earth | 8 | MSP_OFF2 | 573 | game:0x404fe0 |
| Arrows | 0x121 | Fireball | 35 | 24 | Fire | 8 | MSP_1MB1 | 484 | game:0x405000 |
| Arrows | 0x12f | Holy Presence | 25 | 0 | Spirit | 2 | MSP_VOC3 | 240 | game:0x404f30 |
| Arrows | 0x13e | Poison Bolt | 30 | 20 | Water | 8 | MSP_1LB1 | 364 | game:0x404fc0 |
| Breaths | 0x102 | Gas | 60 | 20 | Air | 8 | MSP_VOC3 | 240 | game:0x405190 |
| Breaths | 0x105 | Rage | 200 | 30 | Fire | 0 | MSP_PER2 | 715 | game:0x406b00 |
| Breaths | 0x10a | Haste | 90 | 30 | Air | 0 | MSP_PER2 | 715 | game:0x406c70 |
| Breaths | 0x11f | Strength | 45 | 0 | Air | 0 | MSP_PER2 | 715 | game:0x405020 |
| Breaths | 0x13b | Pax | 100 | 25 | Water | 2 | MSP_VOC3 | 240 | game:0x406a40 |
| Cloaks | 0x10e | Stone Skin | 200 | 30 | Earth | 1 | MSP_SUN2 | 332 | game:0x406fc0 |
| Cloaks | 0x115 | Elemental Shield | 70 | 40 | Earth/Air/Spirit/Water/Fire | 0 | MSP_SUN2 | 332 | game:0x407160 |
| Cloaks | 0x11c | Shield | 80 | 0 | Earth | 0 | MSP_PER2 | 715 | game:0x406de0 |
| Cloaks | 0x124 | Fear Cloak | 50 | 20 | Spirit | 0 | MSP_PER2 | 715 | game:0x406f60 |
| Corpses | 0x10c | Rest in Peace | 10 | 20 | Water | 2 | MSP_SCR2 | 306 | game:0x407340 |
| Corpses | 0x12b | Holy Radiance | 100 | 35 | Spirit | 7 | MSP_VOC3 | 240 | game:0x4073c0 |
| Corpses | 0x130 | Sense Evil | 15 | 0 | Air | 0 | MSP_DET1 | 695 | game:0x407300 |
| Corpses | 0x144 | Purify | 100 | 50 | Spirit | 2 | MSP_2HB1 | 400 | game:0x4073f0 |
| Dreams | 0x10b | Flare | 8 | 0 | Air | 9 | MSP_LGT2 | 234 | game:0x4074c0 |
| Dreams | 0x112 | Minor Shield | 25 | 13 | Earth | 0 | MSP_PER2 | 715 | game:0x407550 |
| Dreams | 0x122 | Fire Bolt | 15 | 12 | Fire | 8 | MSP_1LB1 | 364 | game:0x407530 |
| Dreams | 0x12d | Death's Recollection | 5 | 0 | Spirit | 3 | MSP_SUN2 | 332 | game:0x407450 |
| Dreams | 0x140 | Minor Heal | 20 | 11 | Water | 0 | MSP_PER2 | 715 | game:0x4074e0 |
| Fears | 0x107 | Lightning | 150 | 60 | Air | 2 | MSP_HND2 | 215 | game:0x407a20 |
| Fears | 0x11a | Fools Gold | 40 | 0 | Fire | 9 | MSP_GLC2 | 281 | game:0x4076c0 |
| Fears | 0x131 | Fear Bolt | 70 | 35 | Spirit | 8 | MSP_1MB1 | 484 | game:0x407a00 |
| Fears | 0x134 | Secumind | 40 | 20 | Earth/Air/Spirit/Water/Fire | 8 | MSP_2MB1 | 703 | game:0x4076f0 |
| Fears | 0x147 | Tidal Wave | 80 | 30 | Water | 8 | MSP_WAL1 | 131 | game:0x4079e0 |
| Glyphs | 0x103 | Elemental Glyph | 250 | 0 | Earth/Air/Spirit/Water/Fire | 9 | MSP_GLC2 | 281 | game:0x407a40 |
| Glyphs | 0x108 | Gas Glyph | 250 | 30 | Air | 9 | MSP_GLC2 | 281 | game:0x407a60 |
| Glyphs | 0x111 | Stone Glyph | 250 | 80 | Earth | 9 | MSP_GLC2 | 281 | game:0x407ac0 |
| Glyphs | 0x126 | Magma Glyph | 250 | 45 | Fire | 9 | MSP_GLC2 | 281 | game:0x407a80 |
| Glyphs | 0x132 | Haunting Glyph | 250 | 60 | Spirit | 9 | MSP_GLC2 | 281 | game:0x407aa0 |
| Knives | 0x113 | Spirit Knives | 30 | 0 | Spirit | 8 | MSP_OFF2 | 573 | game:0x407ae0 |
| Knives | 0x117 | Pneumatic Bolt | 15 | 20 | Air | 8 | MSP_1MB1 | 484 | game:0x407be0 |
| Knives | 0x11e | Boulder | 100 | 26 | Earth | 8 | MSP_SCR2 | 306 | game:0x407d30 |
| Knives | 0x129 | Flaming Sword | 80 | 24 | Fire | 0 | MSP_LGT2 | 234 | game:0x407c00 |
| Knives | 0x13c | Poison Blade | 90 | 26 | Water | 0 | MSP_LGT2 | 234 | game:0x407d50 |
| Manipulations | 0x106 | Weaken | 70 | 0 | Air | 2 | MSP_VOC3 | 240 | game:0x407eb0 |
| Manipulations | 0x109 | Recover | 110 | 45 | Water | 0 | MSP_PER2 | 715 | game:0x408170 |
| Manipulations | 0x136 | Slow | 70 | 30 | Spirit | 2 | MSP_VOC3 | 240 | game:0x408010 |
| Manipulations | 0x139 | Fatal Flaw | 160 | 90 | Spirit | 2 | MSP_SUN2 | 332 | game:0x6916a0 |
| Manipulations | 0x143 | Greater Heal | 150 | 60 | Water | 1 | MSP_PER2 | 715 | game:0x4082e0 |
| Medicines | 0x119 | Regenerate | 70 | 24 | Earth | 1 | MSP_PER2 | 715 | game:0x408760 |
| Medicines | 0x120 | Cauterise | 50 | 16 | Fire | 1 | MSP_DVS2 | 815 | game:0x4084f0 |
| Medicines | 0x142 | Heal | 80 | 20 | Water | 1 | MSP_PER2 | 715 | game:0x4086f0 |
| Medicines | 0x145 | Leech | 40 | 18 | Spirit | 2 | MSP_2MB1 | 703 | game:0x408600 |
| Medicines | 0x146 | Cure | 50 | 0 | Water | 1 | MSP_PER2 | 715 | game:0x4083b0 |
| Stones | 0x10f | Wall of Screams | 100 | 25 | Spirit | 7 | MSP_WAL1 | 131 | game:0x408800 |
| Stones | 0x116 | Earthquake | 350 | 60 | Earth | 8 | MSP_WAL1 | 131 | game:0x408b40 |
| Stones | 0x118 | Wall of Sand | 100 | 0 | Earth | 8 | MSP_WAL1 | 131 | game:0x4087d0 |
| Stones | 0x123 | Magma | 150 | 35 | Fire | 8 | MSP_WAL1 | 131 | game:0x408830 |
| Stones | 0x141 | Wall of Elements | 160 | 50 | Earth/Air/Spirit/Water/Fire | 0 | MSP_WAL1 | 131 | game:0x408b10 |
| Storms | 0x114 | Stone Rain | 400 | 70 | Earth | 8 | MSP_SCR2 | 306 | game:0x4090f0 |
| Storms | 0x125 | Scorch | 150 | 0 | Fire | 8 | MSP_SCR2 | 306 | game:0x408e20 |
| Storms | 0x127 | Firestorm | 600 | 95 | Fire | 8 | MSP_2HB1 | 400 | game:0x4093d0 |
| Storms | 0x12e | Insects | 200 | 50 | Air | 8 | MSP_2HB1 | 400 | game:0x4090b0 |
| Storms | 0x13f | Frost | 100 | 30 | Water | 8 | MSP_SCR2 | 306 | game:0x408e40 |
| Trinkets | 0x101 | Path Find | 15 | 20 | Air | 0 | MSP_DET1 | 695 | game:0x409710 |
| Trinkets | 0x10d | Storm Cease | 15 | 14 | Air | 0 | MSP_LGT2 | 234 | game:0x409650 |
| Trinkets | 0x11b | Spot Item | 10 | 0 | Earth | 0 | MSP_DET1 | 695 | game:0x409640 |
| Trinkets | 0x128 | Firefly | 15 | 18 | Fire | 0 | MSP_PER2 | 715 | game:0x4096f0 |
| Trinkets | 0x133 | Soul Seeker | 15 | 16 | Air | 0 | MSP_DET1 | 695 | game:0x4096a0 |

The remaining ids in this interval have `#` names and/or no real book (`Poos` or `#`); do not expose
all 77 numeric slots as learned player spells. Notable shipped assignments include Greater Heal in
**Manipulations**, although Heal is in Medicines. These are data facts, not corrections to make to the
original (`game:0x40d8d0`, `game:0x41a484`, `game:0x68f430`).

### A2. Learning, books, runes and the HUD

There are **13 book families**, distinct from the five elements: Arrows, Breaths, Cloaks, Corpses,
Dreams, Fears, Glyphs, Knives, Manipulations, Medicines, Stones, Storms, Trinkets. Initialization
registers each spell under its case-insensitive family string. The HUD book list returns synthetic book
references for the flags `f_ATTUNED_<FAMILY>`; physical possession is not the HUD's learning test
(`game:0x68f1c0`, `game:0x41a484`, `game:0x4201f4`, `game:0x4220e8`).

Learning is script-driven. Example: `data/script/newhex.s`, the Trinkets easel branch, consumes the book,
sets `gt_PLACED_TRINKETS_BOOK`, changes the easel object, then consumes the matching rune and sets
`f_ATTUNED_TRINKETS`, awarding `xp_TRINKETS`. A book can be placed before its rune is found. Script flag
commands and the HUD flag reader are `game:0x5e9540` and `game:0x4201f4`. **UNVERIFIED:** this example
is not an audit of every easel; the script also uses the historical `SHADOWS` name in places where the
C HUD expects `FEARS`.

Selecting the magic-book inventory mode lists attuned books; choosing a book builds its action entries
with localized spell names. The menu has 16 records of 0x208 bytes; disabled status includes attribute,
mana and item requirements. UI selection is not the final permission to execute: casting checks again
(`game:0x4220e8`, `game:0x41ea30`, `game:0x418f18`, `game:0x417fc0`). See hud-actions.md for buttons
and key bindings; the book path uses the same `spell_use_by_index` entry as other actions
(`game:0x4168cc`).

### A3. Mana and elemental affinity

Overview of the five elements, for players and modders: [seculorum.md](seculorum.md).

Mana/current maximum are signed shorts at GameObj +0x30/+0x32. For the player, casting requires
`mana >= unsigned_cost`; it also requires nonzero hp, the attribute gate, and any applicable item gates.
NPCs bypass the player-only mana and attribute tests. Successful execution subtracts cost **only for
the player**. These routines contain no passive regeneration or per-cast cooldown timer
(`game:0x418f18`, `game:0x419678`, `game:0x4194b8`, `game:0x418848`).

Restoration helper: `delta = max(-mana, min(amount, mana_max - mana))`, then `mana += delta`, with a
floating marker at terrain+250 and HUD refresh (`game:0x458038`). Mana potion handlers restore 75,
150, 250 and 2500 before their item consumption paths (`game:0x401370`, `game:0x4013c0`,
`game:0x401440`, `game:0x4014f0`). Script `GainMP person amount` instead uses a short addition and
upper clamp, not the helper's two-sided clamp (`game:0x5beb90`, `game:0x457fa8`). **UNVERIFIED:**
no automatic regeneration rate was found; this is not proof that no other raw-field writer exists.
The exact Hex-stone recharge trigger/amount remains untraced.

Spending mana changes the player's five affinity shares. For cost c > 0, each set element bit independently
awards `0.001*tier(c)`; multi-element spells therefore run several updates, in bit order. Tier is 1 for
c<10, 2 for c<50, 3 for c<100, 4 for c<200, otherwise integer `c/50`. Runtime mask indices 0..4 (**Air, Earth, Spirit, Water, Fire**) write share
slots `{2,3,1,4,0}`, i.e. base offsets `{+0x84,+0x88,+0x80,+0x8c,+0x7c}`
(`game:0x418848`, `game:0x418908`; 0.001 verified at executable data address 0x36774a0).

The runtime mask order differs from the catalogue presentation (Earth/Air): actions.dat first
boolean becomes bit 1 (Earth), second becomes bit 0 (Air). The gained amount drains the opposing element, with direct drains: Air drains Spirit; Spirit drains Fire; Fire drains Water; Water drains Earth; Earth drains
Air. Each exhausted share becomes zero. Normalization sets shares below 0.0001 to zero and above 0.9999 to one. It computes
`diff = 1 - sum(shares)` and adds diff to the first share **>0.2** in offset order
+0x7c,+0x88,+0x84,+0x8c,+0x80, then returns; if none exceeds 0.2 it makes no correction.
Thresholds were read at executable data addresses 0x36774d0..0x3677590
(`game:0x418a98`, `game:0x418cc0`). Each frame base shares become effective resistances +0x90..+0xa0,
then equipment and temporary modifiers contribute (`game:0x689790`, `game:0x46b1e0`, `game:0x46ab60`).

### A4. Casting, timing and the ripple-circle cursor

1. `spell_use_by_index` checks eligibility and obtains the player's selected target, or the NPC renderer's
   combat opponent. Ordinary spell target mode 0 queues without a target. If a target exists, modes 1/7
   pass the caster itself; modes 2/8 pass that target. Otherwise a pending action is stored at 0x359f4fc,
   with parameters, and targeting flag 0x2a98750 is set (`game:0x4168cc`). In particular, do not replace
   this branch with a generic "self spells always cast immediately" rule.
2. The hover routine chooses cursor **mode 10** while that flag is set: the ripple-circle cursor represents
   a pending spell/action, not ordinary enemy selection. Clicking an actor calls the pending-action
   helper. Modes 1..3 pass its object id; modes 7..9 snapshot its map coordinates. Map-entity and
   transform targets have separate helpers (`game:0x555140`, `game:0x58a820`, `game:0x417354`,
   `game:0x4172b4`, `game:0x4171d4`). **UNVERIFIED:** full empty-ground/cancel routing and the
   cursor's ripple artwork/animation cadence have not been traced here.
3. Facing uses `atan2(target_x-caster_x, target_y-caster_y)`, then dispatches the Special animation.
   Ground mode passes coordinates; object mode preserves an id (`game:0x4175cc`, `game:0x4174bc`).
4. Ordinary spells install `Special\\<clip>` with three named events: `BS_<id>` at 0,
   `S_<id>` at the data's event position, and `ES_<id>` at 4000. All receive caster, target argument
   and value. Targeted weapon paths use another renderer method, but the same three-event scheme
   (`game:0x417810`, `game:0x4179d0`, `game:0x417e8c`). **4000 is the event-position sentinel used
   here, not evidence of a universal four-second cast time.** Real wall-clock timing depends on clip
   playback. **UNVERIFIED:** Special event positions' exact conversion to clip time is not traced.
5. At the `S_` execution, `spell_cast_from_str` parses the id, checks eligibility again, sets current spell,
   pays mana/awards affinity, requests the event sound and calls the runtime handler. Player inventory
   and HUD refresh afterward. There is no refund branch here if a handler produces no hit
   (`game:0x417fc0`, `game:0x418848`).

Thus clip/event data determine release, not a shared fixed spell wind-up. For example Fire Bolt uses
MSP_1LB1 / 364, Fireball MSP_1MB1 / 484, and Minor Heal MSP_PER2 / 715. These are literal catalogue
values consumed by `game:0x416664` and `game:0x417810`; do not substitute melee Info.txt hit frames.

### A5. Damage, resistance, self and area effects

The effective elemental fields are Fire +0x90, Spirit +0x94, Air +0x98, Earth +0x9c, Water +0xa0.
They are copied from base shares and modified by equipment/status, so resistance need not equal the
unmodified wheel share (`game:0x418908`, `game:0x689790`, `game:0x46b1e0`). The common elemental
wrappers choose these fields as follows:

| element | at explicit impact position | at target ground position |
|---|---|---|
| Fire | game:0x41b2cc | game:0x480ce8 |
| Spirit | UNVERIFIED in this pass | game:0x5b38f8 |
| Air | game:0x45923c | game:0x45a438 |
| Earth | game:0x45902c | game:0x459c48 |
| Water | game:0x458e1c | game:0x459448 |

For nominal positive amount A and target effective affinity t, the shared helper computes the following
**signed HP delta**, with truncation toward zero and one CRT random integer r in 0..32767. Constants
were read from the original executable at 0x367b6f0..0x367b73c (`game:0x45df48`):

```
B = 3*A                    if t <= 0
    (1 - 3*t)*3*A          if 0 < t < 1/3
    0                      if 1/3 <= t <= 1/2
    (2*t - 1)*(-3*A)       if 1/2 < t < 1
    -3*A                   if t >= 1
s = B * 0.25
j = trunc(r * trunc(s) / 32768)
delta_hp = trunc(-(3*s + j))
```

The helper stores B and s through binary64 before truncation; arithmetic before stores uses x87 extended
precision. Negative delta damages, positive delta heals. At t=0 and A=20 the range is -45..-59; in the
middle band it is 0; at t=1 it becomes +45..+59. This is not a simple `(1-resistance)*damage` formula.
Global bypass 0x3557ba4 makes the wrappers use `-A` instead. They skip dead targets, optionally spawn
numbers, produce 32 radial particles, and apply the delta through the shared HP path
(`game:0x45df48`, `game:0x41b2cc`, `game:0x458e1c`, `game:0x45902c`, `game:0x45923c`).

Nominal A and delivery are handler-specific. Verified examples, not an exhaustive damage table:

- Frost (0x13f) missile impact checks the spell's archetype mask, applies nominal **50 Water**, then
  hit feedback (`game:0x4e4734`).
- Insects (0x12e) impact checks its archetype mask, applies nominal **25 Air**, then makes a randomized
  status-effect attempt (`game:0x4e42c0`). **UNVERIFIED:** attempt probability/duration constants.
- A scaled fire-impact callback computes `A = trunc(2 * projectile[+0x44] * 0.01 * caster_effective_magic)`
  before the Fire wrapper. This is a callback-specific formula, not a universal spell formula
  (`game:0x5bacb0`, constants 0x3693028/0x3693020).
- Recover's handler spawns two attached particle effects, clears queued object effects, and restores
  `trunc(hp_max/4)` on the target through the HP restoration helper (`game:0x408170`; assignment
  for 0x109 in `game:0x68f430`).
- One area routine for id 0x11a gathers living actors at strict distance **<1500**, then applies
  archetype/friendliness exclusions before a renderer effect. It contains an apparent original bug:
  eligibility lookup uses `g_obj_table[hit_count]`, rather than the current target. It is **not evidence
  that all area spells share this radius or filter** (`game:0x5b0f74`, constant 0x3692568).

Eligibility masks are separate from resistance. The generic archetype helper selects flags 0x200, 0x400,
0x800 according to profile +0x3c, +0x44, +0x48, in that priority; otherwise it uses 0x100. Missing
NPC info/profile returns false. **UNVERIFIED:** semantic names for all three profile classifications
(`game:0x4ece98`). Do not infer them from spell prose alone.

Projectiles can hit a body other than the selected target. The shared scan, owner exclusion, half-step
retry, terrain test and coordinate conventions are in combat-ranged.md A4; spell callbacks choose whether
to use these helpers and which additional eligibility tests apply (`game:0x47cb44`, `game:0x47cc98`,
`game:0x4e4734`). Self effects, modifiers and glyphs each have their own handler; the elemental cost
mask alone cannot identify their magnitude, radius or duration (`game:0x68f430`).

### A6. AI casters

The ability chooser tries **Healing, Offensive, Defensive** in that order, taking the first eligible
entry in each pass. All passes check the ability handle, host eligibility callback, cooldown
`last_use + entry[+0x14] <= now`, and, when a target exists, inclusive distance bounds
`entry[+0x18] <= distance <= entry[+0x1c]`. Healing additionally requires `hp < 0.6*hp_max`.
Offensive and defensive require a target; healing and defensive install a plain animation, offensive
faces its target. Use timestamps the entry and notifies the controller
(`ai:0x1002bfb0`, `ai:0x10001240`).

An ability may have an explicit resource: when +4 != 0 and resource +8 != -1, host callbacks +0x118
and +0x114 test and spend amount +0xc. This is separate from the player-only spell mana debit;
**UNVERIFIED:** the resource id's concrete meaning for each shipped caster. Do not impose player
mana costs on every NPC (`ai:0x1002bfb0`, `game:0x418f18`, `game:0x418848`).

### A7. Sound and visual references

Execution sound for spell id s uses indexed sound `0xfb + 2*(s-0x100)` from wavs.dat; the configured
delay can enqueue it rather than play immediately. Specials 400..409 remap to particular spell ids.
The queue holds at most 256 requests (`game:0x41a878`). Impact callbacks may request their own sound,
e.g. the scaled fire burst asks for 0x308 at the ground position (`game:0x5bacb0`).

Animation assets are `mcap/SPECIAL/<clip>.cc0` / `.rft`; runtime path construction is `Special\\<clip>`.
The catalogue gives the clip and event location. Attached effects and missiles are code-defined:
handlers install particle update/draw/collision callbacks rather than loading one declarative spell VFX
record. Examples: Recover's two type-8 particles (`game:0x408170`), Water's radial burst
(`game:0x458e1c`), and the scaled Fire burst's secondary particles (`game:0x5bacb0`).
**UNVERIFIED:** complete texture-page, palette and wav filename mapping for each spell.

## B. The rebuild

This document specifies original behavior; it does not certify an implemented magic system. Keep spell
metadata separate from effect handlers, five elemental shares separate from 13 books, and selection
separate from execution. Preserve the two eligibility checks and release events when implementing
(`game:0x40d8d0`, `game:0x4168cc`, `game:0x417fc0`). No C# or gameplay code was changed for this research.
Any decision to fix original area-filter bugs should be explicit rather than silently treated as parity.

## Open questions / gaps

- **UNVERIFIED:** all per-spell damage amounts, glyph trigger radii, effect lifetimes and stacking rules;
  catalogue handler addresses provide the next tracing points (`game:0x68f430`).
- **UNVERIFIED:** full Special playback clock, beginning/end callbacks and interruption/refund behavior
  outside the execution routine (`game:0x417810`, `game:0x417fc0`).
- **UNVERIFIED:** mode-10 empty-ground acceptance, cancel inputs, ripple texture and animation cadence
  (`game:0x555140`, `game:0x58a820`).
- **UNVERIFIED:** Hex-stone recharge script/amount and exhaustive exclusion of passive regeneration
  (`game:0x5beb90`, `game:0x457fa8`).
- **UNVERIFIED:** Spirit impact-position wrapper, every caster's resource/cooldown
  profile, and exact per-effect sound/texture mappings (`game:0x418cc0`, `ai:0x1002bfb0`).
- **UNVERIFIED:** Fears/SHADOWS flag aliases across all script paths and every learning easel
  (`game:0x5e9540`, `game:0x4201f4`).

## C. Implementation tracing (2026-10-23)

Healing is the first delivery family. Minor Heal's actual entry is **0x4074ec** (the catalogue's
0x4074e0 is not a function boundary): restore 25 HP. Heal (0x4086f0) restores 120, Greater Heal
(0x4082e0) restores 250. Recover (0x408170) clears object effects and restores hp_max/4.
The 4000 end marker is not milliseconds: the rebuild uses the catalogue release position as a
Special capture frame, matching the existing capture playback clock. This remains a timing
approximation until ai.dll's Special event-position conversion is verified. Missing clips must
refuse the action without charging mana. Eligibility is checked on selection and again at release;
movement or damage before release interrupts without payment. No passive mana regeneration is
invented: only explicit restoration changes mana.

The magic overview (screen 4, 0x437ed0, layout 0x64b0f0) and the book panel are separate original screens.
The overview loads char-screen art and sec0..4/charsec/charsecb/charsebg/charfla1/charfla2 for an
animated affinity wheel. SpellPanel must not be mistaken for the overview merely because both
concern magic. Exact art/layout parity needs both routines traced.

Screen 3 actually uses **qst_u/qst_d** plus spellex/charex, loaded by 0x63b470;
spel_u/spel_d are not the background of this routine. Layout 0x648dc0 uses phil.fnt:
list rows x125..640, y93+30n..108+30n in 768x512 art space, converted to 640x480.
Title anchor (384,73); details label/value x150/280 at y100 (magic requirement), 120
(mana), 140 (elements), 160 (target), description heading y190, body x140..625 at y235.
Original screen is a reference book: clicking a spell shows details, it does not learn or cast it.
Learning stays in the shipped easel scripts; opening SpellPanel never grants attunement.

Fire Bolt (0x122) delegates 0x407530 -> 0x5bbb3c -> collision callback 0x57cc60.
Its body hit applies nominal **25 Fire**, not the magic-scaled formula of 0x5bacb0.
The latter is a different projectile. Launch speed is the float at 0x36930c0; impact sound
0x308. The rebuild reuses the physical missile body scan/terrain collision and renders a
procedural luminous bolt until the original particle callbacks and textures are ported.
This preserves interception but approximates launch attachment and 2D wall collision.

NPC ability records are nine consecutive six-token tuples in cinfo.dat immediately before
five skill ints, two strings, five elemental resistances, and four armour records. Tuple:
spell id, Healing/Offensive/Defensive, near range, far range, reuse delay, script condition.
The host chooser (ai:0x1002bfb0) uses Healing, Offensive, Defensive priority and inclusive
ranges. Correction (Mortan investigation): the final string is checked by host +0x170
(`game:0x533d20`, script predicate), not the optional item resource. `game:0x534280`
resolves that separate resource from the runtime action's item flags. Ordinary kind-0x10
magic has no item resource. The chooser now evaluates the condition and enumerates abilities
in reverse file order, matching the prepended list in `game:0x644650`.
The reuse delay counts on the ai clock (`[ai 0x10085524]+0x10`, advanced by the world tick's dt in ai 0x10002da0),
which runs at game time: `sys_update_frame_timing` (0x589de0) passes 1.5 x the frame seconds. Lilith's Storms (35)
recurs every 23.3 s of real time, Mortan's Spirit Knives (15) every 10 s.

Verified timed modifiers: Strength 0x11f/0x40502c +20 strength; Rage 0x105/0x406b0c
+25 combat; Haste 0x10a/0x406c7c +25 speed; Shield 0x11c/0x406dec +25 all armour;
Stone Skin 0x10e/0x406fc0 +150 all armour; Minor Shield 0x112/0x407550 +40 all armour
(the surprising stronger value is in the original); Weaken 0x106/0x407eb0 -20 strength;
Slow 0x136/0x408010 -20 speed; Fatal Flaw 0x139/0x6916a0 -30 all armour.
Timers: 1980 FX units for the first five, 1485 for Minor Shield, 1000 for debuffs.
0x46aa80 decrements by g_frame_dt; **0 is permanent** (float at 0x367c2dc). The original refresh lookup only
compares the modifier tag globally; the rebuild deliberately scopes refresh to the target,
so casting the same buff on another person does not refresh the first person's duration.
Hero modifier records retain the original MISCSTART layout so they survive original saves.

Correction from 0x418a98: spill recursion follows next-school indices **{4,2,3,0,1}**,
not repeated lookup of the drained element's opposite. E.g. Air first drains Spirit, but
an exhausted Spirit spills into Water (recursive school 4), then Air, Fire, Earth.
The implementation preserves this compare-chain behavior rather than a conventional wheel.

### Current implementation boundary

Executable handlers currently cover the complete Dreams family (Flare, Minor Shield, Fire Bolt,
Death's Recollection, Minor Heal), Heal, Greater Heal, Recover (healing only),
Strength, Rage, Haste, Shield, Stone Skin, Minor Shield, Weaken, Slow and Fatal Flaw.
Other spells remain visible in the reference book but are disabled in the HUD rather than charging
mana for a missing effect. Consumable over-time effects are in potions.md. Remaining work includes the other
projectile/area/glyph/utility handlers, the affinity overview, spell lighting, Flare's fountain/light, exact cast timers,
and reference-game capture validation of the spellbook's animated trim and Special release clock.
Release FX of every castable self/target spell (heals, Recover, Strength/Rage/Haste, Stone Skin,
Weaken/Slow/Fatal Flaw, Shield/Minor Shield) are ported, see spell-fx.md; a test enumerates every castable
spell in shipped actions.dat and requires release-specific FX or a missile. There is no claim of complete magic parity yet. The book's frame layout and phil text are traced;
animated ornaments, bars and pressed overlays are still missing. NPC modifier/cooldown persistence
has not yet been added to s_ai; hero modifiers and base affinity do persist in s_main.

Dreams extension: Death's Recollection 0x12d/0x407450 queues a dead actor's cinfo +0xb8
reaction via 0x5be9d4: `i_` + that string, else i_DR_UNDEAD_FAIL if profile +0x3c,
otherwise i_DR_GENERIC_FAIL. It does not resurrect. Flare 0x10b/0x4074c0 -> 0x5b647c
is a lobbed light projectile, with ground collision only. Its termination callback 0x5b6640
leaves a stationary 1000-FX-unit marker, whose shade callback 0x5b6850 adds intensity 64.
The rebuild lights the terrain from the flying flare and the marker (lighting.md A9).


### Mortan encounter correction (2026-10-24)

See [Mortan combat investigation](../research/mortan-combat.md) for the profile, controller,
spell handlers, staff attachment tests and remaining parity limits. Spirit Knives (0x113)
and Secubolt (0x104) now use the shared magic pipeline for NPCs and the hero. The same
chooser handles all NPC profiles; no Bishop person-id branch was added. The final cinfo
condition is no longer misclassified as an unsupported resource. Cast playback uses the
NPC profile's Speed, and the rebuild's synthetic give-up radius respects supported
Offensive ability ranges after engagement (explicit DontGoFar filters retain priority).

## Utility/self spell port (2026-10-26)

`CombatSpellsUtility.cs`, `CombatSpellsLeech.cs`, `SpellUtilityParticles.cs` and the shared release
emitters now admit twelve additional spells through `SpellRules.Supported`. They use the ordinary
`StartSpell`/S_ release path, including attunement, Magic requirement, mana payment, school XP and delayed
BS_/S_ sounds. NPC cinfo abilities use the same release code without charging the player's mana.
All durations below are original 30 ms FX units unless explicitly labelled AI seconds.

| Spell | Release handler | Mechanics and duration |
|---|---|---|
| Storm Cease 0x10d | 0x409650 | Set current region's weather byte to **2**, disabling weather; hand emitter .2/165, Air sparks plus overhead lightning. No damage, no timed restoration of the weather byte. |
| Spot Item 0x11b | 0x409640 -> 0x5b4c30 | 64 attempts to select a populated visible map cell; sparkle at the cell's last ground item. Does **not** identify, pick up or grant an item. An empty view legitimately produces no release FX. **Rebuild (NF-045):** instead, every ground item in view carries the ground-item star for 10 s; the original's sparks only with `PlaySession.OriginalSpotItem`. |
| Soul Seeker 0x133 | 0x4096a0 -> 0x4096ac | Hand emitter .2/165; select a living non-undead actor in the player's current region. Seek its current position +100; no target seeks 4000 above the player. Each spark lasts 330. |
| Sense Evil 0x130 | 0x407300 | Same seeker duration and rate, but selection uses spell 0x130's archetype flags, rather than an invented alignment check. |
| Rest in Peace 0x10c | 0x407340 -> 0x40734c | Archetype-gated hostile undead only; install an AI wait for **45 AI seconds** (30 * 1.5), sound 0x2fd; .2/990 caster-box pulse emitter whose particles name the target. Friendly/player targets do nothing. |
| Elemental Shield 0x115 | 0x407160 | `auto4` modifier for 1980: snapshot 25% of each **caster** effective affinity and add it to the target. Existing `auto4` anywhere in the global modifier list refreshes its duration without replacing the snapshot or recipient. Five affinity-sized orbiting sprites live 1000. |
| Flaming Sword 0x129 | 0x407c00 -> 0x407c0c | Caster registration flag 0 and weapon-segment emitter .4/1980. Each melee strike adds nominal 15 Fire through the ordinary affinity calculation. Recast refreshes, rather than stacks. |
| Poison Blade 0x13c | 0x407d50 | Independent caster registration flag 1, emitter .4/1980. Each archetype-allowed melee strike appends amount 2, kind 0, timer 330 to the object-effect queue. Can coexist with Flaming Sword. |
| Regenerate 0x119 | 0x408760 | Append amount **-5**, kind 0, timer **1980**. Negative queue amounts now restore HP at the shared >1000 ms gate, capped at maximum HP. |
| Cauterise 0x120 | 0x4084f0 | Archetype gate, nominal **50 Fire**, then if HP < half maximum append `-(deficit/15)` (integer division), kind 0, timer **990**. It does not restore to full HP. |
| Leech 0x145 | 0x408600 | Hand emitter .1/99. Sparks start with per-axis rand41-20, size 15..39, timer 330 and steer toward a snapshot of the target x/y, spawn terrain +150. Outbound body hit: nominal **25 Spirit**. Return seeks the **player**, including NPC casts; first return body hit restores **25 HP** and emits healing sparks. |
| Cure 0x146 | 0x4083b0 | Emit recovery sparks, then archetype gate and execute the original queue removal loop, including its unconditional decrement (see below). |

The per-person weapon registrations, Leech missiles and utility emitters are transient; loading a world
clears them. Elemental Shield uses the existing save-compatible modifier bytes. Active utility/weapon
emitter save persistence is not implemented. No new HUD buff icons are invented: the existing HP numbers,
poison message, affinity-dependent damage, weapon particles and detection seekers present these effects.

**Suspected original bugs, retained:** Elemental Shield searches by `auto4` alone, so casting it on a second actor refreshes the first actor’s modifier. Cure decrements the total effect-queue count even if the current
entry belongs to somebody else or is a healing entry. Rechecking the same index as the queue shrinks
empties the queue; fixed as OB-008 (docs/original-bug-fixes.md: only the target's poison is removed; `OriginalCureEmptiesQueue` restores it). Cauterise's half-HP target and negative
healing amount after Fire damage are preserved. Leech's return-to-player behaviour applies even when an
NPC cast it, and a return spark may heal an intervening actor.

Secumind, Pax, Fools Gold, Scorch and Insects: see "Control and swarm spells" below.

## Ground spells and glyph payloads (2026-10-27)

`CombatSpellsGround.cs`, `SpellGroundParticles.cs` and the glyph trigger switch in `CombatSpellsGlyph.cs` admit
Magma 0x123, Gas 0x102 and the Haunting 0x132, Stone 0x111, Magma 0x126 and Gas 0x108 glyphs. They use the
ordinary `StartSpell`/S_ release path (hero and NPC casters). Durations are 30 ms FX units.

| Spell | Handler chain | Mechanics |
|---|---|---|
| Magma 0x123 | 0x408830 -> 0x40883c; init 0x4e6e30 | g_fx_particles emitter over (dst -/+ 256) at dst z = terrain + 100 (0x405d6c), rate **0.1**, timer **660** (about 66 emissions). Each emission makes a **lava pool** (box -/+ 1, drift trunc(rand*32/32768)-16 per axis, page 91 (32k, 96) 32x32 terrain decal, k = trunc(rand*4/32768)) and a **falling fireball** (velocity (10-r20, 10-r20, 10+r30), accel z -2, size 10+r10; the Fireball's art, trail 0x4f6890 and hit 0x4f8580 -> explosion_b, which includes the caster). Pool steps: 0x4e7290 slide downhill (v = v*0.95 + dh*0.25*0.05 per frame, then v*dt), 0x4f6ff0 hit, 0x4e90b0 grow by dt per side while timer > 230, hold to 0, then close by 0.1*dt per side. Pool hit: first living body by descending id (owner excluded) within 256 of the box midpoint and the body cylinder; Fire wrapper 0x41b2cc (no archetype gate) of trunc(+0x44) at (x0, y0, z); timer -= 200; once. |
| Gas 0x102 | 0x405190 -> 0x40519c; init 0x4e66e0; hit 0x4f82e0 | Five emitters: the ground target, then four points offset by trunc(rand*1024/32768)-512 on x then y, clamped to [256, (map-2)*256]; box -/+ 16 at the terrain, rate **0.4**, timer **330**. Sparks: page 66 (0, 96) 8 frames at 0.5 (life 16), velocity (r21-10, r21-10, 10+r10), size 15+r25, no acceleration. Hit: first living body by descending id within 0x95 per axis accepted by fx_missile_hits_obj (owner excluded); no body or a refused body keeps the spark. Gate npc_archetype_allows_spell(**0x124**). Then 1 in 3: daze 0x47e998 for 5 (7.5 AI seconds); 1 in 20: object-effect entry 0x41ac00(a = edx **0**, b = 0, 165.0, stack c = 10, flag 0): the damage channel is a (+0x10), so the entry does **nothing** (the 10 lands in +0x16, never read; corrected 2026-10-27, it had been ported as 10 poison). No damage. The spark dies. The hit runs before the age kill (0x4c63a4: +0x54 before +0x58), so a spark still collides on its last step (`ParticleDefinition.DeferExpiry`). |
| Haunting Glyph 0x132 | 0x5cc7d0 | Gate npc_archetype_allows_spell(0x132, toucher); a refusal leaves the glyph. Three Wall of Screams rings 0x5ac95c (owner = caster) at the glyph corner (x0, y0), adding trunc(rand*17/32768)-9 to x0 then y0 before the second and third. |
| Stone Glyph 0x111 | 0x5cd210 -> 0x5be6ec | No gate. One Earthquake emitter at (x0, y0): Earthquake's box and rock init 0x4e91c0, rate **0.2** (0x36932a0) instead of 0.4, timer 660. |
| Magma Glyph 0x126 | 0x5cd3c0 | No gate. Two Magma emitters 0x40883c at (x0, y0) and after one jitter. |
| Gas Glyph 0x108 | 0x5ccc40 | Gate npc_archetype_allows_spell(**0x109**, toucher). Four Gas bursts 0x40519c (20 emitters) at (x0, y0) and after each of three jitters. |

The glyph scan is the existing one (first object in g_obj_table order with nonzero hp within 100 of the box
centre on both axes); the hero is object 0, so a caster standing on its own glyph triggers it.

Magma's falling fireballs explode through fx_explosion_area_damage_b (0x56ed94) with their **own** +0x44 (size
10..19) in the falloff `512 - max(0, d - size - 256)`; `MagicProjectile.ExplosionSize` carries it (0 keeps the
Fireball scroll/spell's 40).

**OB-012 (docs/original-bug-fixes.md):** Magma's lava-pool hit damage reads +0x44, which
neither 0x4e6e30 nor 0x4f2490 writes (confirmed by review): a fresh slot gives **0**, a recycled one whatever the
previous entry left (swap-with-last removal 0x4c6424; during a Magma storm often a Fireball-trail spark's size,
35..45). The rebuild fixes it at **40** (`LavaPoolAmount`); `CombatSystem.OriginalLavaDamage = true` gives the fresh-slot 0.

**Suspected original bugs, retained:**
- Gas sparks are gated by Fear Cloak's 0x124 mask, not Gas's; the Gas Glyph is gated by Recover's 0x109 mask.
- The Haunting/Stone/Magma/Gas glyph payloads are centred on the glyph's corner (x0, y0), not its centre (part
  of the known glyph-offset item), and the jitter is written back into the glyph entry.
- Magma's falling fireballs use the Fireball explosion, which also damages the caster.

**Not ported / unverified:** the lava pool's and gas spark's exact blend mode (keyed vs additive; the decal uses
gfx_emit_textured_quad 0x4555a0, drawn keyed here), and save persistence: Magma/Gas emitters, lava
pools and gas sparks are transient (the original keeps them in EMSTART/pool memory); loading clears them like
the other area emitters. Tests: `SpellGroundTests` (PE constants, emitter counts/timers, pool growth/hold/close,
single lava hit, gas spark gate, glyph payloads, cast pipeline). Screenshots: `build/spells5/` (`sbtool shot
stemple 10173 9029 1412 --spell-fx <id> --fx-stage release|trigger --fx-ticks N`; `trigger` is a new glyph stage
that casts on a hostile dummy and walks it onto the glyph).

## Control and swarm spells (2026-10-27)

`CombatSpellsControl.cs` (Pax, Fools Gold, Secumind), `CombatSpellsSwarm.cs` (Scorch, Insects),
`Scripting/MhrbSequence.cs`, `Scripting/FoolsGoldSequence.cs`. Ordinary `StartSpell`/S_ release path. Durations
are 30 ms FX units unless labelled seconds (AI seconds of the priority slot).

The ai.dll sequences go into the person's **priority slot** (ai +0x134, `ScriptWorld.StartOverride`), ticked
before the controller slot. While it runs, an NPC's combat brain is now suspended (`CombatSystem.Think`: the
person's script drive moves it); this also applies to the existing daze (Gas, mshrm_trippy).

| Spell | Handler chain | Mechanics |
|---|---|---|
| Pax 0x13b | 0x406a40 -> 0x5b4b04 -> 0x4f42d8 | Point (dst x, dst y, terrain + 100 + **50**). First living person by descending id with \|dx\|, \|dy\| < **150** and obj_point_in_body_cylinder 0x57ee58 (within 50, z below its terrain + 250); the caster is not excluded. Not the player, archetype 0x13b, not friendly -> fx_actor_hit_flash_start(id, **20**): ai +0x334 (ai 0x1000c730) `MhrbSequence` for 1.5 * 20 = **30 s**, sound **0x2fd**, behaviour-1 status emitter rate 0.05, timer 20 * 33 = **660** (an existing one raised), spark 0x4e6380 = page 91 (212,145) 44x47 (0x6857bb), jitter +-64, +50, grows 1 -> 50 -> dies (0x4e6690). |
| MHRB sequence | ai 0x1000c730 | Timeout(t, random[Capture special\mhrb2, Capture special\mhrb3, Delay 2 + rand 4]). The two records (vtable 0x1007d724) carry the pose pair (mhrb1, mhrb6) at +0x14/+0x18 (+0x10 = -1): ai_task_step 0x1001e2a0 copies it into the agent's requested pose (+0xc8/+0xcc) and starts the clip only when ai_obj_eval_condition 0x10056540 finds the current pose (+0x160) equal. **Not ported:** the rebuild has no pose graph and plays the clip at once. |
| Fools Gold 0x11a | 0x4076c0 -> 0x5b068c -> 0x5b0f74 | A g_fx_pool10k entry at the ground target drawing iobjs.dat model 7 **GoldLg** (0x214274c = model table + 0x134, draw 0x56c3a0) for **660** (`PlaySession.SpellMeshes`). Lure: living persons with hypot < **1500** (descending id); archetype gate 0x11a read from `g_obj_table[count]` (bug below); not the player, not friendly -> ai +0x2b4 (ai 0x1000c1f0) `FoolsGoldSequence`: Timeout(**90 s**, once[Move (x, y), Capture special\rs1mi1, Move (x, y) with +0x48 250 / +0x4c 1 / +0x50 0 / +0x70 150 (undecoded; walks to the same point)]). Ring: 32 strips, angle i * 0.1963287375, velocity (sin, cos) * **30**, height 256, art 0x209475c = page 91 (241,65) 14x31; step 0x5b3530: half-width += tan(0.09816436875) * dt * 30, height -= **5** dt, dies below 1. No damage. |
| Secumind 0x134 | 0x4076f0 -> 0x4e49c0 | Box emitter (dst +-1000), rate **0.1**, timer **165**: about 16 bursts at random box points. Per burst k = trunc(rand*5/32768); living persons within hypot **256**; gate 0x134 from `g_obj_table[count]`; not the player. k 0 Air: not friendly, ai +0x2b0 confusion **45 s** (`ConfusionSequence`), sound 0x2ff, daze sparks (timer >= **990**). k 1 Earth: not friendly, ai +0x2b8 (ai 0x1000c3d0: Delay 45 in the priority slot; rebuild `UtilityWaitSeconds` as Rest in Peace) 45 s, sound 0x2fd, fx_pool10k_spawn_actor_flash (0x5afaa8) **990** ticks: the model brightness flash below. k 2 Spirit: not friendly, sound 0x2fe, ai +0x2bc flee **45 s** (`ScrollFearSeconds`), then the Spirit status sparks below (timer >= **990**). k 3 Fire: **no friendly check**, 100 Fire at the person (0x480ce8). k 4 Water: not friendly, ai +0x334 `MhrbSequence` **45 s**, sound 0x2fd, Pax sparks (timer >= 990). Then if the caster's affinity of that school >= **1/6**: the Fools Gold ring in that school's wall art (0x2b9084c Air, 0x2b90798 Earth, 0x2b90a68 Spirit, 0x2b90900 Fire, 0x2b909b4 Water: page 70, 50x50 frame 0). |
| Scorch 0x125 | 0x408e20 -> 0x5afcac | Cell (dst / 256 - 4), clamped [0, map - 10]. Two rows of 8 upright strips (Fire wall art 0x2b90900, frame rate 0.4, half-width 128, angle 0) one cell apart from x = cell*256 + 128: row 1 at y = cell*256, vy **+10**, heights 0; row 2 at y + **2048**, vy **-20**, heights 32. Motion 0x56ec50 (z = terrain + 32). Extents 0x5b18d0: timer += dt; below **50** both heights grow by 10 + trunc(rand*10/32768) **per step** (not dt-scaled), then shrink by the same; dies below 0. Hit 0x5757b0: the walls' body scan (owner excluded, 256 per axis, cylinder _b); gate 0x125 (refusal: keep going); no friendly check: object-effect entry (a 0, b **5**, value **990**, flag 1: no damage over time, b > 0 starts the burn emitter fx_spawn_particle_custom 0x584038 on the target: behaviour 8, rate 0.4, timer 990, spark 0x597ff0 = page 65 record 0, 16 frames at 0.5, size 40..59, z acceleration +0.4), Fire burst **15** (0x41b2cc), sound 0x304 + rand 4; the strip dies. |
| Insects 0x12e | 0x4090b0 -> 0x4e1790 / 0x4e42c0 / 0x4e1e20 / 0x4e4540 | The handler's first argument (the **caster**) owns a behaviour-0 hand emitter (0x4f18e0), rate **2.0**, timer **33** (~66 insects). Insect: art 0x3540488 = page 71 (0,160) 16x16, size 10, timer **1980**, velocity 0, target = caster's position at terrain + 100. Step: hit 0x4e42c0 (first living body by descending id within 0x95 per axis accepted by fx_missile_hits_obj, owner excluded; gate 0x12e, a refusal dies only below the terrain): Air burst **25** (0x45923c), 1 in 10 fx_apply_hostile_actor_effect(**10**); dies. Steering 0x4e1e20: v = clamp((target + rand257 - 128 - pos) * 0.1, -50, 50) per axis; if trunc(rand*50/32768) <= dt: a random object (rand * object count) within sqrt(0xffc00) becomes the target (terrain + 100); else 10 in 2048 the point (5 * camera eye + look-at) / 6 (z >= terrain + 50), otherwise the target wanders (+-1024 x/y, +-128 z, x/y clamped [1024, (map - 4) * 256], z clamped to [g + 50, g + 512], g = max(terrain at target, at insect)). Every removal leaves 0x4e4540's copy falling with gravity -2 for 256, landing at terrain + 10 (0x471980). |

**Suspected original bugs, retained:**
- Fools Gold (0x5b0f74) and Secumind (0x4e49c0) look up the npc info of `g_obj_table[count]` (the number of
  persons found) instead of each person's id, so every person is gated by that one object's archetype (and the
  hero / an out-of-range index refuses all). `CombatSystem.ObjectAt` maps ids (0 hero, then Npcs).
- Secumind's Fire branch has no friendly check (good persons take 100 Fire); Scorch has none either.
- Scorch's strip heights grow and shrink per step, not per unit of time (frame-rate dependent in the original).
- Scorch's burn sparks (0x597ff0) are never killed: they keep rising (z acceleration 0.4) until the pool reset or
  pool exhaustion; each hit adds ~396.
- Insects belong to the caster and first circle the caster; their retarget may pick any object, including the
  caster or a dead person; only the owner check keeps them off the caster.
- Gas's poison entry is a no-op (see Gas above).

Secumind's Earth flash and Spirit sparks (2026-10-27):

- **Earth flash** (0x4e49c0 k 1 -> fx_pool10k_spawn_actor_flash 0x5afaa8, step 0x5afb30): a g_fx_pool10k entry
  (duration +0 = 990 from float 0x3686c3c, elapsed +0x48, object id +0x40) that writes GameObj **+0xa9**, the signed
  brightness offset gfx_calc_actor_shade (0x543acc) adds to the actor's distance-faded cell shade (clamped to
  [-128, 127]; the skirt mesh 0x54ed44 adds it too). It brightens the whole model, no colour: elapsed += dt; done once
  elapsed >= duration (the byte is left at its last value, about 0..2); below **64** ticks the byte is
  trunc(elapsed * **2**), within 64 of the end trunc((duration - elapsed) * 2), else **127** (floats
  0x36923b4..c0). So about 32 ticks up, 862 at full brightness, 32 down (~30 s). A second flash on the same person
  adds a second entry (both write the byte). Rebuild: `CombatSystem.ActorFlash` / `StepActorFlash`, `Fighter.ShadeOffset`
  fed to the per-model `CharacterRenderer.ShadeOffset` by `CombatRenderer`.
- **Spirit sparks** (0x4e49c0 k 2): the person's status emitter like the daze's: an existing g_fx_particles entry of
  the person with init 0x4e6220 has its timer raised to 990 (floats 0x3686c4c / 0x3686c50), otherwise
  fx_spawn_particle_typed(id, 1, rate **0.05** = float 0x3686c54) with timer 990 (0x4f3d40 countdown), spawn 0x4f14f0
  (the render point). Each spark (0x4e6220): art record 0x2b90b64 = **page 91 (213,192) 43x43** (a red skull;
  gfx_init_sprite_uv_tables 0x683ed0, tag 0x2b90b84 = 0x5b), x/y jitter trunc(rand*128/32768) - 64 (floats
  0x3686d18..24), z + **50** (0x3686d28), lit billboard 0x47c6f4, size 1 grown by 0x4e6690 (+2 dt to 50, then -4 dt,
  dead below 1). It marks the frightened (fleeing) person for the 990 ticks. Saved in EMSTART as handler id **0x22**
  (`FxEmitterSave.SpiritId`); the sparks themselves (pool10k) are not saved.
- Save: the flash is a g_fx_pool10k entry, which the original does not save (EMSTART holds only g_fx_particles), and
  GameObj +0xa9 is not part of the rebuild's person records, so a flash in progress is lost on save / load (as the
  pool entry is in the original; whether the original's object save keeps +0xa9 is unverified).

**Not ported / unverified:** the MHRB pose precondition (above); FoolsGoldSequence's third walk fields; ai vtable +0xb4 (inactive actor) gate; the
indexed field28 test (assumed set, as for the daze); the blend modes of the new sprites; save persistence (Fools
Gold piles, Scorch strips, insects, Pax status emitters and the priority-slot sequences are transient; Pax
emitters are not written to EMSTART). Tests: `SpellControlTests`. Screenshots: `build/spells5/{pax,foolsgold,
secumind,scorch,insects}.png` (`sbtool shot stemple 10173 9029 1412 --spell-fx <decimal id> --fx-stage area
--fx-ticks N`; `area` casts on a hostile dummy 900 units east of the hero with scripts running; Insects use
`--fx-stage release`). Secumind's Earth / Spirit: `build/secumind/secumind-{earth,spirit}{,-crop}.png` (`SB_FX_SCHOOL=1|2
SB_FX_MODEL=Brigand1 sbtool shot stemple 10173 9029 1412 --spell-fx 308 --fx-stage area --fx-ticks 610`;
`SB_FX_SCHOOL` forces the school roll, `SB_FX_MODEL` gives the dummy character art).
