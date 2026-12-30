# Hero stats and the character screen

Spec from inspecting the original. Code: `Soulbringer.Progress.HeroStats` (the model), `CharacterSheet` (spending),
`Soulbringer.Items.Armour` (equipment), `Soulbringer.Ui.CharacterScreen`, `OriginalSave.LoadStats/ApplyStats`.
Tests: `StatsTests` (formulas, Giant Gauntlets case, spending, all sample saves recomputed), `ArmourTests`.
Related: experience.md (levels, points), inventory.md 4a (armour number), world-items.md (carry limit).

## 1. Storage (GameObj, saved as the 0x1d0-byte PSTART person record)

| offset | field | notes |
|---|---|---|
| +0x18..+0x20 | base attr 0..4: **strength, speed, health, combat, magic** | what the character screen raises; 9 each for a new hero |
| +0x22..+0x2a | effective attr 5..9 (same order) | rebuilt every frame (2) |
| +0x2c/+0x2e | hp / hp max | max changes only by spending health (5) in all sample saves |
| +0x30/+0x32 | mana / mana max | idem, magic |
| +0x34 / +0x38 | experience u32 / level byte | experience.md |
| +0x3a +0x4c +0x5c +0x6c | armour shorts from equipment (head-ish 0x3a, torso 0x4c, 0x5c, 0x6c) | float[3] resist maxima after each |
| +0x3c +0x4e +0x5e +0x6e | the same + timed modifiers, clamped at 0 | what combat and the rating read |
| +0x7c..+0x8c -> +0x90..+0xa0 | float stats copied each frame, + cloak/body bonuses | not used by the screen |
| +0xa4 | gold | |
| u16 0x6b84b4 | unspent advancement points (MACSTART + 16x0x208 + 10x0x2b0) | +6 per level; initial 6 |
| u16 0x202f528 | the screen's working pool (saved right after it) | |
| MISCSTART | u32 n at +10, n x 0x4c **stat modifiers** (list 0x35559a4) from +14 | name[0x10], shorts +0x10..+0x18 attrs 5..9, +0x1a..+0x20 armour copies, floats +0x24..+0x34 |

Labels (UI text): pan004 Strength, pan015 Speed, pan156 Combat, pan005 Health, pan006 Magic.

## 2. Effective values: every frame, in this order

`obj_recompute_stats_with_modifiers` (0x46ab60), for all objects:
1. `obj_snapshot_prev_frame` (0x689790): attr 5..9 = attr 0..4; +0x90..+0xa0 = +0x7c..+0x8c; for the player
   `inv_player_recalc_equipment_armour` (0x46b1e0, 3); then +0x3c.. = +0x3a.. (armour copies).
2. Each modifier record whose name matches (stricmp) adds its shorts to attr 5..9 and the armour copies, its floats
   to +0x90..+0xa0 (16-bit stores after each add).
3. hp = min(hp, hp max), mana likewise; attr 5..9 and the armour copies < 0 -> 0; floats < 0 -> 0.

Rebuild: `HeroStats.Effective(i, equipment)` = clamp0(short(base + equipment bonus + each modifier)), the armour
copies `ArmourPart`. Only the player's records are kept (`OriginalSave.LoadStats`).

## 3. Equipment (inv_player_recalc_equipment_armour 0x46b1e0)

Zero the four armour shorts and resist maxima, then for each of the 19 equipped items (template group/record):
`r = cond / maxCond` (u16 / u32 in x87, run at 53-bit precision on Windows, so double), then `!(1 >= r) -> 1`
(so NaN 0/0 and > 1 give 1), `0 > r -> 0`; `add = double(r * (A*0.5) + A*0.5)` (A = template +0x5c);
the part short = trunc(part + add) per item; resists keep `(r >= cur) ? r : cur`. Body type (+0x53) -> parts:
4 +0x5c, 5 +0x6c, 6 +0x3a, 7 all four, 8 +0x4c, 9 +0x5c, 10 +0x6c; 0, 2, 3, > 10 nothing; 1 = rings (no armour).

Attribute bonuses (only these, by template name; jump table 0x367c3fc verified):

| template | name (e_obj) | type | bonus |
|---|---|---|---|
| ring_spd | Ring of the Athlete | 1 | speed +5 |
| ring_spdb | Ring of Fleetness | 1 | speed +10 |
| ring_str | Ring of the Strongman | 1 | strength +5 |
| ring_strb | Ring of Ten Men's Strength | 1 | strength +10 |
| ring_hlth | Ring of Health | 1 | health +5 |
| ring_hlthb | Ring of Enduring | 1 | health +10 |
| ring_mindb | Ring of Clear Thought | 1 | magic +5 |
| ring_mind | Ring of the Mind | 1 | magic +10 (the "b" ring is the weaker one: the original's strings) |
| ar_ltr_ft_run | Boots of Dashing | 5 | speed +5 |
| ar_plt_hd_str | Giant Gauntlets of Strength | **4** | original **none**; rebuild strength +10, combat -5 (OB-025, see below) |
| ar_ltr_cl_wind / _ghst / _oil | cloaks | 7 | +0.1 to float +0x98 / +0x94 / +0xa0 (`float(0.1 + f)`) |
| ar_ltr_bd_sala | body | 8 | +0.1 to float +0x90 |

**Giant Gauntlets of Strength:** the code adds strength +10 and combat -5 for `ar_plt_hd_str`, but tests the
name only in the type-5 (feet) branch, and the gauntlets are type 4 (hands) in obj.dat. So in the original they give
**no** bonus; the description (e_de0005: "increase your strength, your combat rating will decrease") is never true.
Real data agrees: 116 sample saves wear them and all have strength = base (e.g. 22/22, combat 21/21). The rebuild
applies the bonus to the worn gauntlets (**OB-025**), at run time only: saves keep the effective
attributes the original computes. In the original the carry limit only grows from the strength rings (and spent points).

## 4. Derived numbers

| number | formula | was |
|---|---|---|
| carry limit | `(s*s + s + 110) / 2 + 100`, s = effective strength (+0x22), int math | misc_stat_triangular_bonus 0x46a760 |
| rating(x) | `g_stat_progression_table` 0x6b8260 (70 floats: 0, .5 .. 9.5, 10..19, 21..39 step 2, 42..69 step 3, 73..109 step 4, 114..159 step 5), past 69 + 5 per point; truncated | stat_points_to_rating 0x46a794 |
| armour number | rating(effective speed) * 5 + copies +0x5e + +0x6e + +0x3c + 2 * +0x4e | game_obj_calc_derived_stat 0x46a6d4 |
| hit damage bonus | + trunc(rand() * rating(effective strength) / 32768) | combat_apply_move_table_damage 0x415a0c / 0x41ad94 |
| damage taken off | - trunc(rand() * rating(effective speed) / 32768) | combat_calc_damage_after_armor 0x45ce20 / 0x466154 |
| next level | experience.md threshold(level) | |

Rebuild: `HeroStats.CarryLimit / ArmourRating / StrengthRating / SpeedRating`. `WorldState.EffectiveStrength()` and
`Inventory.Speed` (base + modifiers) are thin views of it.

## 5. The character screen

Opens: HUD right round button (screen 2), key **C** (DIK_C, config byte 0x202f55a, as the original), sound 0x1cb.
`ui_run_character_screen` (0x42cb10) / `ui_build_character_screen` (0x66b750). 768x512 art space:

- Background `ncof` six pages (slots 0x66..0x6b). With points at open (0x1e4ae30 = 6b84b4 != 0) ten -/+ buttons
  at y 37..52, x pairs (31-48, 106-124) (184-201, 259-277) (337-354, 412-430) (490-507, 565-583) (643-660, 718-736),
  all drawn with the first column's glyphs of `ncon` (minus 31,37 / plus 107,37, 18x15).
- Text objects centred on their anchor (widget mode 1). HUD default font (5pxy): labels at y 26, rows "work/base"
  at y 45 (x 77, 230, 383, 536, 689); bottom row values at y 402 (hp/max, mana/max, level, experience, next) and
  labels pan010 pan011 pan194 pan149 pan150 at y 421; pan195 "Advancement Points" (98, 325); pan182 "Journal"
  (645, 340). magc font: armour number (110, 110), gold (660, 110), points left (98, 356).
- NF-038 (rebuild): hovering a top label (art y 17..35, its column +-55) shows that stat's two-line tooltip
  (`CharacterScreen.StatTips`) at the pointer + (8, 36) art px, kept on screen; off with Tool Tips.
- Work values at open: effective strength, speed, combat, health and the **base** magic (+0x20; the original never
  shows the magic rings here). Minima = those values.
- A button (`char_player_adjust_attribute` 0x62ef78): + refused when work+1 > 255 or the pool is 0; - refused when
  below the value at open or the pool would exceed the points at open. Else work and the base attr change, the pool
  moves, and for health/magic hp/hp max (mana/max) change together: new work >= 69: 70 per point; else + table
  0x6b8148[work] (0 below 9, v + 1 for 9..69) when raising, - table[work + 1] when lowering. Then the recompute
  (hp <= max). Refusal flashes the button (cmd flag 0x400), success 0x100.
- Leaving: Esc / Space (sound 0x1cd) or the middle / portrait bottom buttons -> game; bottom-left button -> the
  inventory screen (result 1); the journal pill (620..730 x 310..370) -> the quest log (result 5). On exit 0x6b84b4 =
  the pool.
- The turning wheel of the five elements in the centre (only with flag f_SECULORUM): [seculorum.md](seculorum.md).
- Not drawn by the rebuild yet: the hp/mana bars and compass of the HUD layer, the hover
  tooltips, the animated cursor and the button press art (a short flash stands in).

## 6. Validation and uncertainties

- `StatsTests.SampleSavesRecompute`: all 396 saves (sample saves + install data/save) recompute effective
  attrs, armour shorts and copies exactly (including saves with 2 modifiers, e.g. mortans-level save1 combat 21/46),
  and hp/mana maxima = 100 + gains from 9 except where a health ring was worn (then hp max depends on the spending
  history: 48 saves; mana always matches).
- Uncertain: the x87 precision (53-bit assumed, the Windows default; 64-bit could differ only on exact-integer
  boundaries); the text font for gold/armour/points (widget +0x208 = 0x213f3d8, loaded as magc.fnt) and vertical
  centring rely on the widget code read, not a screenshot comparison; the journal (quest log screen) is not built, so
  the rebuild returns to the game there.
- Saves: base attrs are always written; effective attrs only when they differ from the values computed at load, so
  an unchanged state stays byte-identical (`SaveGameTests.LoadThenApplyIsByteIdentical`). The armour shorts are not
  rewritten (the original recomputes them every frame).
