# Reading and using scrolls

Source audit 2026-10-25, from the original's program, its constants and the shipped data.

## Use and release

`data/actions.dat` contains **13 `act100` (Read) actions**, bound by template name to
`obj.dat` in `spell_init_def_record_kind2` (0x416044) / `spell_init_all_defs` (0x68f430).
They are item actions, not book casts: no attunement or magic attribute requirement,
**zero mana cost, no elemental-school experience**. `spell_can_cast` (0x418f18) checks
living caster and possession recursively through bags, both before starting and at release.
`spell_use_by_index` (0x4168cc) selects the authored targeting mode; the Special animation
releases through `spell_cast_from_str` (0x417fc0). Generic actions use `MS2JA1`, release
frame 0. Quest actions use `RNMECT2`, release frame 280. Selection alone consumes nothing;
interruption or losing the last carried scroll before release prevents its effect.

Modes 0 read on self. Mode 2 requires a person; mode 8 accepts a person or ground point.
A valid selected person starts the cast immediately with an object argument; otherwise the targeting cursor stays armed.
The original cursor handler 0x417354 converts a mode-8 person click into a ground-position snapshot.
Thus Lightning deals its direct damage when started on an already selected person; aiming its cursor
at a person produces the ground FX path. This original distinction is preserved.
The target masks are data: 45 and 52 admit undead/demons, 46 and 49 admit all four classes.
The mask priority is cinfo +0x3c undead, +0x44 demon, +0x48 other, otherwise human
(`npc_archetype_allows_spell`, 0x4ece98).

The HUD and inventory item-action callback both use this path. Item information continues to
show the original localized obj.uni name/description, and `objact.uni` supplies “Read”.
There is no invented generic success/failure message or popup. Quest responses come from scripts.

## Complete usable catalogue

“Done” below means the action and gameplay handler are implemented and exercised headlessly;
release presentation has the separate limits below. The spell column identifies the shared handler,
not a second cast or mana payment. Data names/spell bindings, including apparent mistakes, are retained.

| Item | Action | Handler equivalent | Target | Effect and consumption | Status |
|---|---:|---:|---|---|---|
| mscroll_banish | 45 | 0x144 | person | 0x402450 → 0x4073fc: .1 emissions/FX tick for 165 ticks; each 0x4f45cc pulse draws a jagged bolt, checks spell 0x144's archetype mask, applies base 50 Spirit damage with its white ring (0x5b38f8); consume 1 at release | Done |
| mscroll_fireball | 46 | 0x121 | person/ground | 0x4024a0 → 0x5b696c: straight speed-64 missile; collision/ground explosion affects every living person within strictly 512 units, including caster; consume 1 | Done |
| mscroll_firefly | 47 | 0x128 | self | 0x4024f0 → 0x402540: sixteen wandering, lit fireflies; no damage or modifier; consume 1 | Done |
| mscroll_haste | 48 | 0x10a | self | 0x4037a0 → auto3, Speed +25 for 1980 FX ticks; refresh existing modifier; the Haste spell's rising sparks; consume 1 | Done |
| mscroll_lgtning | 49 | 0x107 | person/ground | 0x4037f0 → 0x5bbcfc: lightning flash/bolt and sound 0x12; person target receives base 250 Air damage, ground only FX; consume 1 | Done |
| mscroll_passage | 50 | direct utility | self | 0x403840 → 0x40971c: .2 hand seekers/FX tick for 165 ticks, towards a random t/m rectangle in the current region, or above hero if none; **does not teleport**; consume 1 | Done |
| mscroll_rage | 51 | 0x105 | self | 0x403890 → auto1, Combat +25 for 1980 ticks; refresh; the Rage spell's rising sparks; consume 1 | Done |
| mscroll_rundead | 52 | 0x124 | person | 0x4038e0 → four 0x5b48dc spirals around caster, lifetime 1000 ticks, collision 0x57c2a0; see shipped mismatch below; consume 1 | Done |
| mscroll_shield | 53 | 0x11c | self | 0x403930 → auto5, all four armour levels +25 for 1980 ticks; refresh; the Shield spell's orbiter (0x406dec → 0x5b444c); consume 1 | Done |
| mscroll_strength | 54 | 0x11f | self | 0x403980 → auto2, Strength +20 for 1980 ticks; refresh; the Strength spell's rising sparks; consume 1 | Done |
| talendrah | 65 | story flag | self | 0x403c30 consumes 1 and adds `gg_TELEPORT_TALEN`; common.s / TeleportTalen removes flag, vanishes/stops hero, waits, posts `t_TA_ARRIVE_1` | Done |
| mortan_scroll | 66 | script message | self | 0x403ca0 posts `MORTAN_TEL_SCROLL`; **handler does not consume**; stemptop.s owns conditions, deletion, reward and portal activation | Done |
| bart_scroll | 67 | script message | self | 0x403d00 posts `BART_SCROLL_ON_FAITHSTONE`; **handler has no location check and does not consume**; faith.s / TeleportToMiresPit deletes it and starts the gateway scene | Done |

Fireball (`fx_explosion_area_damage_b`, 0x56ed94) uses base Fire damage
`trunc((512 - max(0, distance - 40 - 256)) / 512 * 100)`, before elemental resistance/jitter.
Its named-corpse collision callback 0x57e184 sets `ELSBETH_BURNT` or `BKSTAT_1_BURNT`…
`BKSTAT_8_BURNT` even on dead bodies, without making a dead body stop the missile.
Damage can be absorbed as healing through the existing original elemental formula.

**Repel Undead's shipped mismatch:** action 52's target mask is undead/demon, but spiral
callback 0x57c2a0 explicitly checks **spell 0x124**, whose actions.dat mask is human-only.
An eligible collision invokes 0x4f4408 with intensity 30. Friendly actors ignore it; other
actors hear 0x2fe and get ai interface +0x2bc's timed flee-from-player controller, delay
`30 * 1.5 = 45` AI seconds. This mismatch is preserved, not silently repaired. The rebuild
uses its existing terrain-aware navigation for fleeing, rather than the original vertex graph.

## Mortan's temple portal and save state

`stemptop.s`, `TeleportGlows` / FIVESEC, emits blue at `pTEL_CENTRE` while the hero
carries `mortan_scroll` in **`NEAR_NORTAN_TEL`** (the typo is intentional shipped data).
After activation it emits white instead. The centre is (10528,10272).

`EnableMortanTeleport`, triggered by `MSG-MORTAN_TEL_SCROLL`, always emits blue at P.
Only `!gt_MORTAN_TEL_ENABLED && INAREA-P-NEAR_NORTAN_TEL` proceeds: freeze temple
monsters, add the flag, enter widescreen, delete the scrolls, cut camera, white/red/blue
centre glows separated by waits, award `xp_MORTAN_TELEPORT`, unfreeze, restore camera
and enable `ST_BOTTOM_OUT`. Elsewhere a read leaves the scroll intact and enables nothing.

The portal is a **travel rectangle**, not a guessed model: stemptop tele.dat's
`ST_BOTTOM_OUT` posts `t_SB_BOTTOM_IN`, maps.dat resolves SB to **stemple**, and its
`SB_BOTTOM_IN` is the arrival rectangle. The shipped `Tele3` vignette independently
handles `gt_MORTAN_TEL_ENABLED && INAREA-P-Tele3`, with vanish, stop, wait and the same message.
`TempSetup FALSE` contains dormant disable commands; it must not be invented as a load-time gate.

`gt_MORTAN_TEL_ENABLED` is in original `s_script.sav` flags. Inventory deletion and XP use
the existing original save sections; live glow emitters use EMSTART. The integration test
activates by actually reading, round-trips original save bytes, loads the world, uses the
restored travel rectangle and enters stemple. No new save extension or portal flag is needed.

## Sound, shared particles and remaining parity

`0x41aa38` begins item actions 0..99 at wavs.dat `0x32 + 2*id`, respecting each delay.
`0x41a878` releases item sounds only for 0..49 at `0x33 + 2*id`; **50..67 have no release
sample from that dispatcher**. Effects/scripts request their own additional sounds. Book-spell
sounds must not be substituted for a scroll. The existing delayed-sound queue is reused.

All scrolls also create behaviour-8 read spark emitters: rate .5, timer 100 FX ticks,
initializer 0x4f2ca0, tpage91 row48, sixteen-pixel eight-frame sprites, half-size50, .5 frame/tick.
Ground-box positions are owner x/y +/-50, terrain to terrain+256; horizontal integer velocity
points towards the box centre at normalized speed3; vertical velocity is 1 and acceleration +0.4. They use the shared `Fx/ParticleSystem`.
Fireball head/trail/32-spark explosion, lightning/jagged bolts, fireflies, Passage seekers and
Repel spirals likewise use original atlas art in that pool. See [spell-fx.md](spell-fx.md).

The four modifier scrolls call the same helpers as their spells, so each reading, a refresh included, also draws the
spell's release (`ParticleSystem.Release`, [spell-fx.md](spell-fx.md)): Shield 0x406dec one orbiter (0x5b444c, 1000
ticks, so it ends before the modifier's 1980); Strength 0x40502c, Haste 0x406c7c and Rage 0x406b0c one
`fx_spawn_particle_typed` emitter of behaviour 9 / 3 / 1, rate 0.4, timer 1980, initializers 0x4e6a60 / 0x4e6900 /
0x4e6bc0. Tests: `ShieldScrollDrawsTheShieldSpellsOrbiter`, `HasteRageAndStrengthScrollsDrawTheirSpellsRisingSparks`.

Not done / unverified presentation details: Repel's
secondary trail/fear-marker sprites, original lit/render-list equivalence, exact CRT random
ordering, byte-exact emitter-pool persistence for these newly supported generic scroll effects,
and live GPU/audio comparison. The existing shared pool also has the timing/order limits
listed in spell-fx.md. Mortan's persistent story state, inventory and GlowFountains save path
are covered separately and verified. Bart/Talendrah handlers and posted message/flag are
tested, but their complete destination cutscenes have not been played end to end here.

## Wands

The five wands in obj.dat are all group 1 templates with 5 max charges (obj.dat +0x6c). Each has one kind-2 item
action, bound to its template by `spell_init_def_record_kind2` (0x416044) from `spell_init_all_defs` (0x68f430,
handler slots 0x3669d30..0x3669db0). Because the template has charges, the action record's byte [1] is set. All of
them use the Special clip MGOSF1, release frame 268, cost 0, and give no school XP.

| template | record | value | name | action | target mode | handler -> effect |
|---|---|---|---|---|---|---|
| wand_fireball | 81 | 2000 | Wand of Fireballs | 55 | 8 | 0x4039d0 -> 0x5b696c, the Fireball scroll's missile (scroll 46) |
| wand_shards | 59 | 2250 | Wand of Shards | 56 | 8 | 0x403a20 -> 0x5bb5bc, Shards (spell 0x110): eight jittered bolts |
| wand_banish | 82 | 2500 | Wand of Banishing | 57 | 2 (undead / demon) | 0x403a70 -> 0x4073fc, the Banish scroll's emitter (scroll 45) |
| wand_lightning | 80 | 1800 | Wand of Lightning | 58 | 8 | 0x403ac0 -> 0x5bbcfc, the Lightning scroll's bolt (scroll 49) |
| wand_RIP | 79 | 2600 | Wand of Peaceful Rest | 59 | 8 | 0x403b10 -> 0x40734c, Rest in Peace (spell 0x10c's class mask: undead) |

Use:

- **Selection.** Selecting a wand from the HUD action column or the item info screen goes through
  `spell_use_by_index` (0x4168cc), the same path as a scroll. A valid selected person is the target at once.
  Otherwise the cursor is armed. In modes 7/8/9, a cursor click on a person becomes a ground snapshot (0x417354).
  Selecting spends nothing.
- **Charge check.** `spell_can_cast` (0x418f18) calls `spell_item_requirement_met` (0x4194b8), which needs a carried
  copy with charges (+0xc) != 0. It searches the backpack slots first, then container contents depth-first
  (0x41958c / `objmgr_container_find_item` 0x48a93c). The HUD greys the entry the same way (0x41ea30).
- **Start of the clip.** The B_ event (0x4180c0) takes the first carried copy in hand, charged or not (GameObj +0x17c
  via 0x41bbec).
- **Release.** At the S_ event, `spell_cast_from_str` (0x417fc0) checks `spell_can_cast` again and calls the
  handler. Each handler:
  1. puts the 0x4f2fc0 sparks on the caster (behaviour 8, rate 0.5 from 0x3676480..0x36764a0, 100 FX units);
  2. decrements the charges of the item in hand (`obj_sub17c_dec_count_finish_on_zero` 0x481604);
  3. at zero, consumes one unit of the template (`spell_consume_current_item_from_actor` 0x4817e4);
  4. runs the effect.
- **Sounds.** The begin sound is wav 0x32 + 2*id. There is no release sound (0x41a878 stops at id 0x31).
- **Original quirks.** The charge is an unsigned word. If the copy in hand is empty while another copy passed the
  check, it wraps to 65535 and nothing is consumed; the rebuild keeps this. A ground-clicked RIP wand does nothing
  (the original passes the x coordinate as an object id), but it still spends the charge.
- **Recharging.** Shops recharge partly used wands (shop modes 5 / 12).

Rebuild: `Items/WandUse.cs` (the charge search, the in-hand copy, charge spending), `Combat/CombatWands.cs`
(`HeroUseWand`, `ReleaseWand`), `HudActionKind.Wand`, and `SpellCast.InHand`. Tests: `WandTests`.

## Text-only scroll-shaped items

Scroll01 artwork does not imply a magic-use action. The following shipped templates have
no act100 handler and retain ordinary item information/reading behavior and original text:
`journal4` (det004), `flutescroll` (det006), `brignote` (det009), `tract` (det010),
`demonpapers2` (det011), `demonpapers4` (det012), `demonpapers3` (det013),
`demonpapers1` (det014), `gargos_letter` (det015), `contract` (det016),
`journal5` (det017), `treaty` (det018), `journal6` (det028), `journal7` (det029),
`journal8` (det034), `andrus_note` (det035). `mad_map` (dei046) and
`rainbow_chart` (dei072) also use Scroll01 artwork but are ordinary map/chart items.
The original read-screen helper `ui_show_item_read_screen` (0x62fe14) additionally runs a vignette for two
of these papers, outside the act100 path. Every time the item info screen opens on the item (inventory right
click 0x62fba0; also its callers 0x631da0 and the console command 0x617980), unless a shop is trading (byte 0x1e4ae6c, so not from the
shop's info screen), it compares the **template name** (stricmp, not the det text id) and calls
`script_run_named_script(name, 3, 1)` (0x5f483c: kind 3 VIG, force: the trigger is ignored and the node runs to
its end at once through 0x618fe0):

| template | vignette | effect (common.s) |
|---|---|---|
| `contract` (det016) | `ReadAboutContract` (2065) | `!gt_READ_ASSASSIN_DOC && !f_ASH_WARNED`: add the flag, `QLAdd ql024` (Warn Ash) |
| `flutescroll` (det006) | `ReadAboutFlute` (2047) | `!gt_READ_FLUTE_DOC && POS-P-dummyflute`: add the flag, messages off, delete `dummyflute`, award `flute`, messages on |

Repeats are guarded by the vignettes' own flags; the screen runs them on every opening, so reading the flute
scroll before owning Kaldarath's dummy flute does nothing yet and works on a later read. The paper is never
consumed. Rebuild: `Interaction.ReadScreen` (`VignetteFor`, `Open` -> `ScriptEngine.RunNotification`), called
through `InventoryScreen.InfoOpened` / `UiFlow.ItemInfoOpened` (host: TerrainViewer). The shop's info screen does
not call it. Tests: `FluteTests` (contract once, not after `f_ASH_WARNED`; flute swap with / without the dummy;
the inventory right click).

## Validation

Tests enumerate the actual shipped Read actions and scroll templates, exercise release and
consumption without learning/mana/XP, all generic handlers, recursive bag possession, dead
hero rejection, lost-item cancellation, target classes, quest messages/flag, and Mortan's
location gating, blue/white glows, script deletion and original-format save/load/travel.

Changed implementation files: `Items/ScrollUse.cs`, `Items/HudItems.cs`,
`Interaction/HudActions.cs`, `Combat/CombatScrolls.cs`, `Combat/CombatMagic.cs`,
`Combat/CombatMagicSound.cs`, `Combat/CombatSystem.cs`, `Combat/Fighter.cs`,
`Combat/HeroRestore.cs`, `Magic/ScrollBanishEmitter.cs`, `Magic/MagicProjectile.cs`,
`Fx/ScrollParticles.cs`, `Fx/ParticleSystem.cs`, `Fx/ParticleEmitter.cs`, `Fx/FxParticle.cs`,
`Fx/SpellFxTable.cs`, `Play/PlaySession.cs` (all under src/Soulbringer.Game), and
`tests/Soulbringer.Tests/ScrollTests.cs`. Documentation: this catalogue plus inventory.md,
hud-actions.md and spell-fx.md. Original data files and existing save bytes on disk are untouched.
