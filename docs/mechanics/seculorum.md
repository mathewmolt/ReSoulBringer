# The Seculorum: the five elements

Every living being has a Seculorum: five shares, fire, spirit, air, earth and water, that add up to 1. The shares decide
how much elemental magic hurts, heals or does nothing, for the hero and for every enemy. This is one of the game's
central systems: the spells the player uses change what the hero can stand, and knowing an enemy's strong element is
how the hard fights are won. This page is the overview; the code-level detail is in
[combat-magic.md](combat-magic.md) A3 (shares) and A5 (damage).

## In play

- The hero starts balanced: 0.2 of each.
- **Casting a spell strengthens its elements** and takes the same amount from one other:

  | cast | weakened |
  |---|---|
  | Fire | Water |
  | Water | Earth |
  | Earth | Air |
  | Air | Spirit |
  | Spirit | Fire |

  One cast moves 0.001 for a spell costing under 10 mana, 0.002 under 50, 0.003 under 100, 0.004 under 200, then
  0.001 per 50 mana. A spell of several elements does this for each. `SpellRules.Award`
- **The share of an element is the resistance to it** (`SpellRules.ElementalDelta`). A hit with nominal damage A does,
  before its random part (75-100% of this):

  | share of the hit's element | effect |
  |---|---|
  | 0 | 3 x A damage |
  | 0.1 | 2.1 x A |
  | 0.2 (balanced) | 1.2 x A |
  | 1/3 to 1/2 | nothing |
  | 0.75 | **heals** 1.5 x A |
  | 1 | **heals** 3 x A |

  Equipment and timed modifiers (Elemental Shield) add to the share for this.
- Enemies have fixed shares from `cinfo.dat`, in the file order **earth, air, fire, water, spirit**
  (`CombatSystem.Resistance`). Examples:

  | enemy | strong | weak |
  |---|---|---|
  | Lord Gargos | fire 1 (heals him 3 x A) | water 0 (3 x A: the ice of the barrow's rune circle); the others 0.32, next to nothing |
  | the five warlocks | their own element 0.8 | 0.05 in the element their own one weakens: fire - water, water - earth, earth - air, air - spirit, spirit - fire |

- Wall of Elements and Elemental Shield use the caster's own shares.

## The wheel on the character screen

The middle of the character screen shows the hero's Seculorum as a turning wheel, once Malkuth has explained the Hex symbol
("shows your mastery of each element ... look within", `newhex.s` sets `f_SECULORUM`). Enemies' wheels are never shown.

Rebuild: `Ui/SeculorumWheel.cs`, art `assets/ui/seculorum/` (from `sbtool import ui`).
Original: `ui_run_character_screen` 0x42cb10, `ui_draw_five_sector_wheel` 0x42f0a0, `ui_compass_draw_angle_wedge`
0x63895c, `ui_compass_draw_segment_poly` 0x6393bc.

- Clockwise from the top at opening: **fire, spirit, air, earth, water** (GameObj +0x7c..+0x8c; art `sec0`..`sec4`). A
  wedge is 360 degrees x share wide, in whole degrees; the shares are read when the screen opens.
- It turns one degree every fourth drawn frame in the original, which is tied to the frame rate. The rebuild turns
  15 degrees a second, the original's speed at 60 frames a second. The art has four animation frames, 6 a second.
- **Length of a wedge:** the part of the spells 0x100..0x149 with an element that need no more than the hero's base Magic, never
  below 0.5. So the wheel grows as Magic is raised; at Magic 14 all five are at or near the smallest size.
- Suspected original bug, kept: the lengths are counted in spell mask order (air, earth, spirit, water, fire) but used in
  wedge order. The fire wedge has the length of the air spells, spirit of earth, air of spirit, earth of water and
  water of fire. The widths, which show the shares, are right.
- Over each wedge its part of the ring `charsecb` (x 1.05), then five bars with pointers between the wedges and the hub
  from `charico2`. A bar is as long as the longer of its two wedges. Art-space centre (385, 224), the wedges' middle (385, 227).
- A share of exactly 1 gives a wedge with no width, so the original draws none. Kept.

Not compared with a picture of the original: geometry, order and speed are read from the original's code.

Not built: the original's magic overview (`ui_run_magic_screen` 0x437ed0) also has this wheel, with wedge lengths that
move in and out.
