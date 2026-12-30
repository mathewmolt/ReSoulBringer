# Floating damage and healing numbers

Researched 2026-10-24 from the study's `src/game/`. No original bug is fixed here.

## Spawn paths and values

`combat_apply_damage_at_obj` **0x45b3f8** rejects HP=0, forms the target's integer map X/Y
and **terrain height +200**, calls `fx_spawn_floating_number` **0x45beb8** with `-amount`, then
applies the HP delta through **0x45e1ac**. The number shows the calculated delta **before** HP
clamping: overkill is not limited to the HP remaining. Armour/move-based damage follows
**0x45ac40**, **0x41b4e0**, and **0x415a0c**, rather than always entering 0x45b3f8.

There is no player/enemy, attacker alignment or NPC-versus-NPC filter in these number calls.
Both hero-to-NPC and NPC-to-hero hits use the same sign rule. The attacker/player check in the
wrappers sets 0x3557b1c for HP/experience handling; it does not choose the number colour.

| Case | Number / position | Original source |
|---|---|---|
| Melee body contact | Signed post-armour delta at the supplied contact point | 0x45c8cc -> 0x45ca8c dispatch -> 0x415a0c -> 0x41b4e0 |
| Weapon/weapon clash | Sound/effect, no damage number | early return in 0x45c8cc |
| Swing with no contact | No call, no `miss` label | 0x45c8cc dispatch requires contact |
| Armour/speed absorbs a contact entirely | Green `0`, not `block` | 0x41b4e0 -> 0x45c468 |
| Arrow/bolt body hit | Post-armour signed delta at the missile impact point | e.g. 0x57dd60 -> 0x41b4e0 |
| Spell missile hit | Signed elemental delta at explicit impact point | e.g. 0x5bacb0 -> 0x41b2cc; Water 0x4e4734 -> 0x458e1c |
| Spider missile hit | Signed Water delta at victim map X/Y, terrain +200 | 0x5a90d0 / 0x5a8d30 / 0x5a8f00 -> 0x459448 |
| Area/explosion damage | Separate number per live victim at its terrain +200 | 0x4806d4 -> 0x480ce8 |
| Elemental absorption/heal | Positive calculated delta before HP cap | 0x41b2cc and elemental siblings |
| Healing spell, food, HP potion | Actual capped HP gain at terrain +250; full HP displays green `0` | 0x4585a8 -> 0x45bc68 |

There is no critical-hit colour, separate critical text, plus-sign prefix, or miss/block word in
`ui_number_label_set_signed_value` **0x45c468**: it calls integer-to-decimal conversion, including
the minus sign for damage. A larger/critical damage result therefore remains an ordinary red number.
Mana restoration has a different marker path (**0x458038**), not a signed HP number.
The elemental delta calculation is documented in [combat-magic.md](combat-magic.md#a5-damage-resistance-self-and-area-effects).

## Font and colour

**0x67f950** loads `data/numr.fnt` at 0x35590fc and `data/numg.fnt` at 0x3559100.
**0x45c468** selects **numr for delta <0**, **numg for delta >=0**. Red/green are baked into
the original font-page artwork; draw with white tint and full opacity. These are dedicated
number fonts, rather than inventory prose fonts (`5pxy.fnt` in the original UI; the rebuild's
inventory font is a separately chosen TrueType face). Use the number fonts for original fidelity.

The importer already includes both fonts and their page images. Number widgets use the existing
bitmap-font renderer; no font or game asset is added to source control. Unkerned glyph pairs
have one extra pixel between them (**0x4345a4**), including after the minus sign.

## Space, movement and expiry

**0x45beb8** / **0x45bc68** allocate one of sixteen shared widgets at **0x3557b24** and an FX
entry, copying the position. The original input order is `(map X, height, map Y)`; pool entries
and the rebuild use `(map X, map Y, height)`. This is a **fixed world point**, independent of
subsequent victim movement, projected each frame onto an unoccluded 2D text widget. Geometry
does not depth-test/occlude the text.

At birth: velocity `(0,0,0)`, acceleration `(0,0,1)`, life **33 FX ticks**. FX dt is real seconds
/ **0.03** from **0x589de0**, independently of the AI clock's 1.5 multiplier. **0x4dfc10** skips
each new entry's first pool update. Thereafter **0x4681c0** integrates with explicit Euler:

```
height += old_vertical_velocity * dt
vertical_velocity += dt
life -= dt
```

There is **no horizontal drift**, random jitter, fade, colour change or glyph size change during
flight. **0x468830** expires when life is **strictly below 0**, or projection goes behind the near
plane; **0x468260** releases the label slot. At one FX tick per step, the 33rd update reaches
height +528, velocity 33 and life 0; the following update expires it. Nominal lifetime is 0.99 s,
plus the first-update skip and the strict-boundary step. The accelerating rise is frame-step
dependent; replacing it with constant speed or analytic integration changes the original.

Font size stays constant with distance; only the projected anchor's movement is perspective
scaled. The rebuild follows its established uniform 640x480 UI scaling at modern resolutions.
**0x6898a0** sets widget anchor mode 1; **0x621774** centres the text box on the projected point.
**0x432094** pushes the box inside screen bounds, so a front-facing offscreen hit may appear
clamped at an edge. No extra horizontal/vertical view-frustum spawn rejection is added.

## Stacking and suppression

- First free slot in ascending order; **16 simultaneous numbers**. A full table drops further
  spawns without evicting a number. No merging, accumulated totals or displacement of overlaps.
  Widgets draw in slot order, including after a lower slot is reused.
- Birth distance uses the camera look-at X/Y (0x3575f64/68), not its eye: planar distance must be
  **<= render-range-cells <<9**, **0x45c104**. Default range is 11 cells (5632 world units).
  Existing entries are not distance-culled again.
- Projection must be in front of the **10-unit near plane** at birth and each update (**0x50f558**).
  Read-only PE constant checks: 0x3688520 = float 10; expiry limit 0x367c090 = float 0.
- The shared pool boundary check **0x57dfa4** removes entries whose map X/Y leave
  **[256, (dimension-2)*256]**, after the birth skip. No terrain collision stops the rising number.
- Most damage wrappers suppress the spawn when target `GameObj.flags &2` is set; they still
  call HP application. Archetype kind 3 returns inside HP application, **after** the spawn,
  so an immune archetype may display damage without losing HP. HP=0 targets return before spawning.
- The Earth at-object wrapper **0x459c48** explicitly omits the flag-2 test; healing **0x4585a8**
  also does not test it. The rebuild's supported damage routes use the usual check; the
  `Fighter.SuppressDamageNumbers` field represents that number gate for any target. The separate
  rebuild `Play.Invulnerable` option does not hide labels: original cheat flag 0x355632c is
  checked only after lethal hero damage in 0x45e1ac, after the number has already spawned.
- Invisible/hidden render geometry is not queried by these wrappers, nor is a cutscene flag
  checked at spawn. Zero damage is **not** suppressed.
- Rendering is separate: **0x5edbd4** skips `draw_cmd_widgets` in widescreen mode (0x357dba4,
  set by **0x4691b0**), and the widget loop only draws in game-screen mode (0x357db9c=0).
  Thus widescreen cutscenes and open menus hide labels without preventing their allocation.
  Ordinary script input locking alone is not a number suppression rule. Pool simulation
  continues whenever the simulation runs. The rebuild pauses simulation in menus by design.

## Rebuild and verification

`CombatSystem.Numbers` owns the engine-independent list. Melee, ranged and magic damage paths
supply the original kind of anchor; HP restoration supplies its capped gain. `PlaySession.Tick`
advances FX on the real-time clock; level changes and `HeroRestore` clear transient entries.
`FloatingNumberRenderer` projects through the current world viewport, centres/clamps the original
bitmap text, and renders through `UiRenderer`. Game and Formats retain no MonoGame reference.

`FloatingNumberTests` covers sign/font/text, zero, range/near/suppression boundaries, slot overflow
and reuse, birth skip, Euler rise, strict lifetime, fixed world position, camera crossing, map
bounds, both hero directions and NPC-versus-NPC, immune archetypes, melee contact versus miss,
real projectile collisions, spider/explicit-spell positions, elemental absorption, overkill,
consumable and spell healing, and restore clearing.

The existing melee contact solver, provisional bomb damage and supported spell catalogue retain
their documented rebuild limitations. This work adds their number presentation; it does not
claim to finish missing spells, weapon-clash collision, or original save flag-2 restoration for
arbitrary NPCs. The original's global 10,000-entry shared FX allocation failure is not simulated
by this independent list (the sixteen-number capacity is enforced). Live visual comparison,
GPU output, and exact original-resolution glyph placement remain unverified; no original game
was launched. Build/test results and logs are recorded in the task report.

Changed files:

- `src/Soulbringer.Game/Combat/FloatingNumber.cs`
- `src/Soulbringer.Game/Combat/FloatingNumbers.cs`
- `src/Soulbringer.Game/Combat/CombatSystem.cs`
- `src/Soulbringer.Game/Combat/Fighter.cs`
- `src/Soulbringer.Game/Combat/CombatRanged.cs`
- `src/Soulbringer.Game/Combat/CombatMagic.cs`
- `src/Soulbringer.Game/Combat/HeroRestore.cs`
- `src/Soulbringer.Game/Interaction/HudActions.cs`
- `src/Soulbringer.Game/Items/ItemUse.cs`
- `src/Soulbringer.Game/Play/PlaySession.cs`
- `src/Soulbringer.Platform.MonoGame/FloatingNumberRenderer.cs`
- `src/Soulbringer.Platform.MonoGame/TerrainViewer.cs`
- `tests/Soulbringer.Tests/FloatingNumberTests.cs`
- `docs/mechanics/floating-numbers.md`
