# Original-game bugs deliberately fixed

New features that the original does not have are listed separately as NF-xxx in
[new-features.md](new-features.md).

This is the single list of original-game bugs the rebuild deliberately fixes. Preserve original
behaviour elsewhere, subject to the explicit design decisions in [design.md](design.md).
A proposal is not permission to change gameplay. Each confirmed patch must cite its OB id in code
and have a regression test. The rebuild reads the original data files exactly as shipped; every fix
is applied at run time (on load). Do not edit original assets or serialize corrections into saves.
Withdrawn entries ("(withdrawn)" in the heading) stay listed for the record: they are not fixes, and the rebuild
matches the original there.

## OB-001 — Invisible floor walls beside Bishop Mortan's pews

- **Where:** `stemple`, `hcoll.dat`, cells (43,28)..(43,31), plus the mirrored bare-floor
  strip (43,40)..(43,43). Map: `TBOT.map`, 256 × 128, 56-byte records.
- **Confirmed:** 2026-10-24, including permission to remove a matching right-side block
  only if equally on bare walkable floor with nothing drawn.
- **Original behaviour and evidence:** all eight cells have hcoll=1, feature mask=0, height=1024,
  HideGround=0, and invis bytes `00 00 00 00`. The disabled feature indices do not draw a pew.
  The original loader (game 0x58f810; hcoll reader 0x4c2a00) selects whole-cell shape 0;
  ai 0x10003cc0 maps it to type 9 and ai 0x100313d0 creates a movement-blocking rectangle.
  The later ai 0x10003f20 clears visibility flag 0x2000, not movement blocking.
  See [source investigation](research/mortan-collision.md) and
  [record inventory](research/mortan-collision-sources.csv).

| Cells | hcoll byte offsets | Map record offsets | Disabled feature indices |
|---|---|---|---|
| (43,28..31) | 0x1c2b, 0x1d2b, 0x1e2b, 0x1f2b | 0x62968, 0x66168, 0x69968, 0x6d168 | 182, 182, 182, 182 |
| (43,40..43) | 0x282b, 0x292b, 0x2a2b, 0x2b2b | 0x8c968, 0x90168, 0x93968, 0x97168 | 182, 190, 198, 206 |

The right strip was checked against the same raw map/hcoll/invis records and level placements:
it is also drawn ground with no enabled raised feature. Both strips occupy x=11008..11263;
the left spans y=7168..8191, the right y=10240..11263. Visible east-strip pews start at
x=11392 in column 44, leaving 128 units of open floor between each strip and the pew.
The nearby placed mauscol architecture is on rows 33/39, outside these strips.

- **Rebuild fix:** clear exactly these eight runtime hcoll bytes. Keep the visible pews, walls,
  and all other collision sources, including the altar's invis.dat strip at (38,31).
- **Code application:** `World/OriginalBugFixes.cs` contains a per-level cell patch table, each
  entry tagged `OB-001`. `PlaySession.EnterLevel` uses `CollisionHcoll` before constructing
  terrain collision on initial load, transitions, and save restoration. It copies the hcoll
  table and leaves raw/imported `LevelObjects` intact. Feature-bearing replacement cells are
  left alone. No format reader, importer, save state, or save writer is changed; the corrections
  are derived anew at entry and never saved.
- **Tests:** `OB001RemovesBareFloorBlocksAndKeepsVisiblePews` (raw and imported terrain),
  `OB001HeroWalksThroughBothFloorStripsAfterEveryLevelEntry` (hero movement and pew blocking),
  `OB001ChangesExactlyEightRuntimeBytesWithoutChangingAssetSerialization` (exact scope, repeatability,
  unrelated levels, source serialization), and `TempleAndOtherLevelsKeepCollisionSourcesAccountedFor`.

## OB-002 — Roofs floating above their terrain walls

- **Confirmed:** 2026-10-24; present in the original, including market's inn hut.
  This supersedes the former proposed market roof entry.
- **Original evidence:** `hutr1` in market placement 36 at (18688,14848), H=384, SY=1.2,
  has model eave y=380: `384 + 380*1.2 = 840`, over lowest wall top 816, gap 24.
  Original transform 0x67d120, called from 0x557384 / 0x558da8; terrain feature drawing
  0x4fb4fc. See [Roof height](formats/level-objects.md).
- **Survey:** all **58 level directories and 10,205 placements**, raw shipped readers, no region
  filtering. `sbtool audit roofs` reproduces the [83-placement inventory](research/roof-survey.csv)
  and [elevated-model family inventory](research/roof-families.csv). Roof classification includes
  `hutr*`, `roof*`, and roof geometry under other names (barnr1, farmr3, hamrof, miscr2,
  gettr, hallr, pubr, prisr, roruin*, manroof, sbarn, towert, fishr, skiffr, chantr, melisr,
  jroof, troof, and the remaining named families in `RoofSupport`). Arches, rails, battlements,
  beams, chimney decorations, market stalls/counters and complete ground-based buildings are
  distinguished from roofs over house walls; the candidate inventory retains their family counts.
- **Measurement:** transform the lowest vertices exactly as the renderer does. A convex hull of
  the lowest 16 model units includes uneven hand-modelled eaves (jroof/roof1/ROOF). Clip enabled
  terrain wall-top edges to that footprint, and measure the part within 128 world units inward
  of its edge (16-unit samples, including endpoints). Use **all** relevant `.spt` vertex heights,
  not just vertex 0; reject platform-only `WholeCellTop` features and low furniture/steps below
  128 units. The 74 wall-supported placements have **19 gaps >2**, **29 existing overlaps**,
  and 26 contacts/gaps of 0..1. The nine `none` entries have no supporting wall at their lowest
  ring (some have a degenerate or projecting low detail); they receive no correction.
  A bounding box alone misidentifies interior features as wall supports: shdock fishr's low
  furniture is 1168, but its perimeter walls are 1536. Tower roofs in rockpass sit on 2240
  tower tops, not the adjacent 1760 battlement (require relative wall height >=1000 for towert).
  Ravcar roruin2/167 sits on 1440 walls, not the interior 1232 feature (require >=300 for roruin2).
- **Rebuild fix:** the 19 explicit placement patches in `OriginalBugFixes.RoofPlacement` change
  **only H**; SY, SX/SZ, rotation, region and collision flags remain unchanged. Set
  `H' = H - ceil(original gap + 1)` for an overlap of 1..2 units. Match level, zero-based
  placement index, model, X/Y, original H and SY, so unrelated/replaced placements stay intact.
  Both static mesh building and static object collision use this runtime placement copy;
  initial entry, transitions and save restoration rebuild it from unmodified assets. No format
  reader, importer, source file, `LevelObjects` instance, save field or save writer is patched.
  Existing overlaps and contacts remain unchanged. **Sloped / unequal tops use the lowest**:
  emoors/116 uses 1406 (not 1423); jake/0, /25 and /201 use 1376, 1360 and 1360 respectively.
  Translation preserves the roof's shape, including its own non-planar details.
- **Tests:** `RoofGapTests` independently pins the raw inventory and original market values,
  checks gap <=1 for every supported inventory entry through both raw and imported objects,
  checks 1..2-unit overlap for every correction, compares every rendered vertex before/after,
  and verifies exact patch scope, repeatability, source JSON preservation and sloped wall vertices.

All measurements below are **original** world units; negative gaps are overlaps. `Wall top` is
minimum..maximum under the eave. `H after` differs only for the confirmed gaps. Placement indices
are zero-based; X/Y and the model-space minimum are also in the linked CSV.

| Level | Placement | Model | H | SY | Eave | Wall top | Gap | H after |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| emoors | 1 | barnr1 | 832 | 1 | 1729 | 1728 | 1 | 832 |
| emoors | 116 | hutr1 | 1044 | 1 | 1424 | 1406..1423 | 18 | 1025 |
| emoors | 151 | barnr1 | 832 | 1 | 1729 | 1712 | 17 | 814 |
| emoors | 209 | farmr3 | 1067 | 1 | 1536 | 1536 | 0 | 1067 |
| emoors | 210 | farmr3 | 1019 | 1 | 1488 | 1488 | 0 | 1019 |
| eriv | 14 | smithr | 384 | 1 | 757 | none | none | 384 |
| eriv | 24 | miscr2 | 448 | 0.9 | 899.8 | 912 | -12.2 | 448 |
| eriv | 31 | hamrof | 298 | 1 | 816 | 816 | 0 | 298 |
| extras | 36 | nortop2 | 704 | 0.41 | 915.15 | none | none | 704 |
| faith | 7 | apothr | 384 | 1 | 766 | none | none | 384 |
| faith | 13 | hallr | 384 | 1 | 792 | 800..1024 | -8 | 384 |
| faith | 20 | gettr | 384 | 1.1 | 875.7 | 880..896 | -4.3 | 384 |
| hadesrim | 429 | roof | 960 | 1 | 1473 | 1520..1536 | -47 | 960 |
| hadesrim | 430 | roof | 960 | 1 | 1473 | 1488 | -15 | 960 |
| jake | 0 | roof1 | 960 | 1 | 1394 | 1376..1504 | 18 | 941 |
| jake | 1 | roof1 | 1024 | 1.1 | 1501.4 | 1504 | -2.6 | 1024 |
| jake | 25 | roof1 | 1006 | 0.9 | 1396.6 | 1360..1504 | 36.6 | 968 |
| jake | 201 | roof1 | 960 | 1 | 1394 | 1360..1408 | 34 | 925 |
| market | 36 | hutr1 | 384 | 1.2 | 840 | 816..832 | 24 | 359 |
| market | 39 | pubr | 78 | 1.3 | 871 | 880..1200 | -9 | 78 |
| market | 46 | hutr1 | 580 | 0.7 | 846 | 832 | 14 | 565 |
| market | 48 | hutr1 | 436 | 1 | 816 | 816..832 | 0 | 436 |
| monex | 49 | roof | 896 | 0.9 | 1674.5 | 1696 | -21.5 | 896 |
| monex | 51 | roof | 896 | 0.9 | 1674.5 | 1680..1696 | -5.5 | 896 |
| monex | 53 | roof | 783 | 0.9 | 1561.5 | 1568..1648 | -6.5 | 783 |
| newshad | 38 | gullr | 1024 | 1 | 1414 | none | none | 1024 |
| newshad | 52 | wmtop | 1024 | 1 | 1526 | none | none | 1024 |
| newshad | 151 | prisr | 1036 | 1 | 1536 | 1536 | 0 | 1036 |
| newshad | 152 | prisr | 1036 | 1 | 1536 | 1536 | 0 | 1036 |
| nforest | 101 | hutr1 | 1156 | 1 | 1536 | 1536 | 0 | 1156 |
| nforest | 115 | nftop | 1344 | 0.2 | 1447.6 | none | none | 1344 |
| nforest | 117 | nftop | 960 | 0.5 | 1219 | none | none | 960 |
| ravcar | 43 | roruin | 1056 | 1 | 1824 | 1824 | 0 | 1056 |
| ravcar | 44 | roruin | 1056 | 1 | 1824 | 1824 | 0 | 1056 |
| ravcar | 69 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 70 | roruin2 | 1015 | 1 | 1440 | 1440 | 0 | 1015 |
| ravcar | 71 | roruin2 | 1015 | 1 | 1440 | 1440 | 0 | 1015 |
| ravcar | 72 | roruin2 | 1015 | 1 | 1440 | 1440 | 0 | 1015 |
| ravcar | 73 | roruin2 | 1015 | 1 | 1440 | 1440 | 0 | 1015 |
| ravcar | 74 | roruin2 | 1015 | 1 | 1440 | 1440 | 0 | 1015 |
| ravcar | 75 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 76 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 77 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 78 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 115 | manroof | 1024 | 1 | 1839 | 1840 | -1 | 1024 |
| ravcar | 147 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 148 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 149 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 162 | roruin2 | 1015 | 1 | 1440 | 1440 | 0 | 1015 |
| ravcar | 163 | roruin2 | 1015 | 1 | 1440 | 1440 | 0 | 1015 |
| ravcar | 164 | roruin2 | 1015 | 1 | 1440 | 1440 | 0 | 1015 |
| ravcar | 167 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 168 | roruin2 | 1024 | 1 | 1449 | 1440 | 9 | 1014 |
| ravcar | 190 | roruin2 | 1024 | 1 | 1449 | 1472 | -23 | 1024 |
| ravcar | 276 | manroof | 1024 | 1 | 1839 | 1840 | -1 | 1024 |
| ravcar | 277 | manroof | 1024 | 1 | 1839 | 1840..1856 | -1 | 1024 |
| rockpass | 0 | towert | 1024 | 1 | 2238 | 2240 | -2 | 1024 |
| rockpass | 1 | towert | 1024 | 1 | 2238 | 2240 | -2 | 1024 |
| rockpass | 30 | sbarn | 1024 | 1 | 1585 | 1584..2432 | 1 | 1024 |
| rockpass | 154 | towert | 1024 | 1 | 2238 | 2240 | -2 | 1024 |
| rockpass | 333 | towert | 1024 | 1 | 2238 | 2240 | -2 | 1024 |
| shadow | 5 | roof | 1024 | 1 | 1889 | 1888..1904 | 1 | 1024 |
| shadow | 6 | roof | 1024 | 1 | 1889 | 1904 | -15 | 1024 |
| shadow | 7 | roof | 1024 | 1 | 1889 | 1904 | -15 | 1024 |
| shadow | 9 | roof | 1024 | 1 | 1889 | 1888..1904 | 1 | 1024 |
| shadow | 119 | prisr | 1024 | 1 | 1524 | 1536 | -12 | 1024 |
| shadow | 120 | prisr | 1024 | 1 | 1524 | 1536 | -12 | 1024 |
| shadow | 337 | wmtop | 1024 | 1 | 1526 | none | none | 1024 |
| shadow1 | 11 | gullr | 1024 | 1 | 1414 | none | none | 1024 |
| shdock | 66 | fishr | 1024 | 1 | 1536 | 1536 | 0 | 1024 |
| shdock | 92 | skiffr | 1024 | 1 | 1536 | 1536 | 0 | 1024 |
| southsq | 21 | chantr | 416 | 0.9 | 818.3 | 832..864 | -13.7 | 416 |
| southsq | 48 | hutr1 | 384 | 1 | 764 | 736 | 28 | 355 |
| southsq | 88 | melisr | 329 | 1.1 | 618.3 | 544 | 74.3 | 253 |
| talen | 45 | roof1 | 1536 | 1 | 1536 | 1536 | 0 | 1536 |
| talen | 46 | roof1 | 1536 | 1 | 1536 | 1536 | 0 | 1536 |
| talen | 93 | roof1 | 1536 | 1 | 1536 | 1536 | 0 | 1536 |
| tortoise | 0 | troof | 1152 | 0.9 | 1566.9 | 1568 | -1.1 | 1152 |
| tortoise | 6 | jroof | 960 | 1 | 1719 | 1728 | -9 | 960 |
| tortoise | 18 | jroof | 960 | 1 | 1719 | 1728 | -9 | 960 |
| tortoise | 23 | jroof | 960 | 1 | 1719 | 1728 | -9 | 960 |
| tortoise | 250 | jroof | 960 | 1 | 1719 | 1728 | -9 | 960 |
| tortoise | 260 | troof | 1120 | 1 | 1581 | 1584 | -3 | 1120 |

`sbtool shot ... --original-roofs` draws the shipped roofs for comparison; it changes no game rule and no save.
`sbtool audit roofs` reproduces the checked-in list exactly.
All 19 patched placements were also checked against `DoorSet.Bind`: none is a dynamic door part,
so every correction uses the patched static path. Original data and saves were read only.

## OB-003 — Compass background specks and dialogue hover jump

- **Confirmed:** 2026-10-25: remove green compass fringe and keep unselected
  dialogue options stationary, with the original selection step.
- **Source:** `gfx_tex_load_b16` (0x492868) uploads the shipped words unchanged;
  `d3d_convert_argb1555_to_4byte_scaled` (0x100102b0) normally derives alpha from
  bit 15, with a separate optional RGB-key mode. `gfx_tex_create_all_slots`
  (0x6788a0) does not establish a green key. The shipped tpage89 hex crop
  (77,13,39,39) has 53 alpha-set RGB555 (0,14,0) background texels alongside
  886 alpha-clear copies of the same colour. We cannot claim that the original
  universally keyed these opaque texels out. The requested correction clears
  this exact background colour on the runtime compass page through
  `OriginalBugFixes.ClearCompassBackground`; imports and original bytes stay intact.
- **Filtering:** all UI PNGs are premultiplied before upload and image commands
  use premultiplied blending, including tint. This prevents hidden RGB from
  entering filtered edges. An audit of the five imported HUD pages found hidden
  RGB in transparent texels on every page, but no opaque compass-green texels.
  The exact green correction is restricted to tpage89 so other green art survives.
- **Dialogue:** `ui_text_driver_draw_entries` (0x549e40) explicitly uses x=20
  without hover, x=10 for unselected entries while hovering, x=30 for selected.
  Thus the original itself contains the jump. The requested exception keeps the
  original active positions (10 and 30), always using x=10 plus a 20-pixel step
  for the selected entry. Y, text, wrapping and hit testing are unchanged.
- **Regression tests:** shipped compass decode plus runtime preparation contains
  no visible background key; synthetic pixels verify premultiplication and
  preserve green on other pages; each dialogue selection moves only its own row.

No original game was run; GPU appearance at different scales/rotations remains
unverified. Formats and Game retain no MonoGame reference.

## OB-004 — Unreachable Elsbeth body Death's Recollection

- **Confirmed:** 2026-10-26: correct Elsbeth's reaction in memory at load time.
- **Where / description:** `ELSBETH_BODY`, profile `Rcitizen_ElsbethBody`, in `ravint1`.
  Casting Death's Recollection queues `DR_ELSBTH_BODY`, which cannot reach the scene.
- **Original evidence:** shipped `data/cinfo.dat` has `DR_ELSBTH_BODY`; shipped
  `data/script/ravint1.s` defines `VIG DR_Elsbeth MSG-DR_ELSBETH_BODY && !gt_DR_EL_BODY`.
  The handler sets `gt_DR_EL_BODY` and says `Hxdre1` only while `!f_ELSBETH_FREED`.
  The executable dispatch helper `npc_queue_dead_reaction_string` (0x5be9d4) uses the
  profile reaction verbatim. See [Death's Recollection](mechanics/deaths-recollection.md).
- **Load-time patch:** `OriginalBugFixes.CharacterReaction`, called by `CombatSystem.Create`
  after reading runtime profiles, changes only the exact shipped profile/reaction pair to
  `DR_ELSBETH_BODY`. Other profiles and replacement reactions remain unchanged. The format
  reader, shipped cinfo/script bytes and save writers remain unchanged; restored sessions
  derive the correction again from the original assets. There is no saved reaction override.
- **Tests:** `OB004ElsbethRecollectionReachesShippedHandlerAndPersists` casts on a restored
  corpse, checks `Hxdre1` and `gt_DR_EL_BODY`, then saves/reloads and checks silent repeat;
  `OB004FreedElsbethHasNoRecollectionSpeech` checks the freed gate. The raw catalogue and
  `OB004RuntimeLoadLeavesShippedCinfoBytesAndRawReactionUnchanged` retain the shipped mismatch.
  `OB004ChangesOnlyTheShippedProfileReaction` checks scope and idempotence; save regressions
  check original save bytes round-trip unchanged.

Audiovisual playback remains unverified; headless tests assert the shipped dialogue/voice request.

**Live-play addendum (2026-10-26):** the typo fix alone left the scene unreachable. The body is alive
(5000 HP), and the spell's release (`0x407450`) only queues the reaction for HP <= 0. The queue helper's
explicit living-ELSBETH_BODY exception was dead code. `OriginalBugFixes.LivingRecollection` lets exactly
that person through at release. Test: `LiveRecollectionTests` (a saved game and a fresh ravint1, live HUD/cursor path).

## OB-005 — Strength, Rage and Haste sparks appear on the caster

- **Confirmed:** 2026-10-26: when cast on another character, the sparks belong on the target.
- **Where / description:** release FX of Strength 0x11f (0x405020), Rage 0x105 (0x406b00) and
  Haste 0x10a (0x406c70). Cast on someone else, the rising page-65 sparks rise from the caster.
- **Original evidence:** each release handler calls `fx_spawn_particle_typed` (0x466bbc) with the
  target as emitter owner (behaviour 9 hand / 1 object point / 3 random mesh point, rate 0.4,
  timer 1980), then stores the caster over the emitter's owner field, so 0x4f3d40 emits from
  the caster's pose. Self-casts look correct because caster == target. The other releases
  (Stone Skin, Weaken, Slow, Flaw, heals, Recover) keep the target as owner.
- **Runtime fix:** `OriginalBugFixes.StatReleaseOwner` returns the target for exactly these three
  spells; `ParticleSystem.Release` (`Fx/SpellReleaseParticles.cs`) uses it for the emitter owner.
  `ParticleSystem.OriginalReleaseOwners = true` skips the fix (caster-owned, as shipped). Spark
  definitions, rates and timers are unchanged; no data or save state is involved.
- **Tests:** `OB005StatReleaseSparksFollowTargetUnlessFixesOff` (SpellFxTests): fixes on, the emitter
  and every emitted spark are owned by the target; fixes off, the emitter is the caster's;
  self-casts and Stone Skin owners are unchanged.

## OB-006 — Armour-piercing bolt invisible in flight

- **Confirmed:** 2026-10-26: give the ap_bolt the sprite the original evidently intended.
- **Where / description:** ranged action 227 `ap_bolt` (handler 0x404d30 -> spawner 0x47f8dc)
  uses UV record 0x2093ad8 for its +0x30 head. 0x683ed0 writes the page tag (88) of that record
  but never its quad, so the zero UVs sample transparent texel (0,0): the bolt flies unseen
  (hit, damage and resting copy are unaffected). See [ranged combat](mechanics/combat-ranged.md).
- **Choice of sprite:** the page-88 missile records are two parallel blocks of five 0x24-byte
  records. Arrows (row v=0xd0): 0x20939dc arrow u=0, 0x2093a00 sl u=0x60, 0x2093a24 ap u=0x30,
  0x2093a48 p u=0xc0, 0x2093a6c ex u=0x90. Bolts (row v=0xa0): 0x2093a90 bolt u=0, 0x2093ab4 sl
  u=0x60, **0x2093ad8 ap (unwritten)**, 0x2093afc p u=0xc0, 0x2093b20 ex u=0x90. The record order
  and every other u match exactly, and the only unused 48x48 cell on the bolt row is u=0x30, the
  ap_arrow column. So the intended ap_bolt head is page 88 (0x30,0xa0) 48x48, oriented, size 50.
- **Runtime fix:** `RangedMissiles` keeps the original unwritten record (width 0).
  `OriginalBugFixes.MissileHead` substitutes `ApBoltHead` only for action 227 whose head is still
  the unwritten 0x2093ad8; `SpellRenderer` draws missile heads through it. Rendering the raw
  `spec.Head` (fixes off) reproduces the invisible bolt. No asset, missile spec or save changes.
- **Tests:** `OB006ApBoltGetsSiblingBoltSpriteOnlyAtRender` (OriginalBugFixTests): the raw spec
  keeps width 0; the fixed head is page 88 (0x30,0xa0) 48x48 oriented, matching the ap_arrow
  column and bolt row; every other missile head is returned unchanged.

## OB-007 — Worn pieces hidden behind empty figure regions (usability deviation)

- **Confirmed:** 2026-10-26: the original inventory figure is fiddly too (cloak, gloves); a slight
  usability improvement over the original is allowed as long as layout and drawing stay original.
- **Where / description:** equipment hit regions of the inventory screen (`ui_build_inventory_screen`
  0x660990, cmds 8..19: the whole figure (90,100,245,350) for the cloak, then the nine body rects and the
  two hand discs; `ui_get_player_stat` 0x6347a4 maps them to cloak, head, arms, chest, belt, legs, feet x2,
  hands x2, rings). `hud_hover_stat_tooltip` 0x631da0 / `gfx_cmd_poll_mouse_hit` scan the commands last to
  first, so the topmost region under the pointer wins **even when its slot is empty**: a cloak worn without
  chest armour cannot be picked over the chest, the arms rect swallows the torso, and so on.
- **Runtime fix:** `OriginalBugFixes.DollSkipsEmptyRegion`: the scan passes over regions whose slot is
  empty and stops at the first one holding a worn piece (the topmost region still wins when none does, so
  drops behave as before). Region rects, their order and all drawing are unchanged.
  `InventoryScreen.OriginalDollHits = true` restores the original hit test.
- **Tests:** `OB007EmptyRegionsDoNotHideCloakUnlessFixesOff` (DollHitTests): cloak only, chest centre picks
  the cloak with the fix and the empty chest slot without; `DressedFigurePicksEachSlot` passes both ways.

## OB-008 — Curing empties every object's effect queue

- **Confirmed:** 2026-10-26.
- **Where / description:** `ptn_curing` 0x401880, `herb_cure` 0x401e30 and the Cure spell 0x146 (0x4083b0) share
  one loop over the object-effect queue 0x2092f68 (count 0x20933e8). An entry matches when its name stricmp's
  the target's and its +0x10 amount is positive (poison); a match is overwritten with the last entry. But the
  count is decremented and the index rewound on **every** pass, matched or not, so the loop always empties the
  whole queue: every NPC's poison and every regeneration (the hero's included) is wiped.
- **Intent:** the match test is name + amount > 0, so the loop means to remove **only the target's poison**
  entries; the target's own regeneration (negative amount) and all other objects' entries stay.
- **Runtime fix:** `CombatSystem.CureObjectEffects` (ObjectEffects.cs) via `OriginalBugFixes.CureRemovesAll`:
  swap-remove only matching entries. `CombatSystem.OriginalCureEmptiesQueue = true` restores the original loop.
  The queue is saved in the unchanged 0x24-byte format.
- **Tests:** `OB008CuringRemovesOnlyTheDrinkersPoison` (fix on, both items; exported entries original-sized),
  `OB008CureSpellRemovesOnlyTheTargetsPoison` (SpellUtilityTests); fix off: `CuringEmptiesTheWholeQueue`,
  `CurePreservesOriginalUnconditionalRemovalIncludingUnrelatedAndHealingEntries`.

## OB-009 — (withdrawn) Loaded NPC effects move onto the hero

- **Status:** withdrawn on 2026-12-07. It was confirmed on 2026-10-26 on a wrong reading of the load order.
  There is no bug and no fix: the rebuild now does what the original does, and there is no off switch.
- **The original claim:** `save_read_misc_section` 0x59bad0 reads the object-effect queue (0x2092f68, count
  0x20933e8) back with each entry's owner name (+0, written by `save_write_misc` 0x59bc70; the hero is "P"), and
  `level_finish_load_and_init` 0x58f810 then strcpy's "P" over every entry, so after a load an NPC's poison or
  regeneration would tick on the hero.
- **Why it was wrong** (`src/game` of the study):
  - A load does not call 0x58f810. `save_read_game_file` 0x598190 calls `misc_level_load_by_name` 0x58dc48 (line
    70), which only reads the level files (`map_load_level_files` 0x4c2a00). 0x58f810 runs on a new game (0x58a100)
    and a level change (`misc_level_load_with_loading_screen` 0x58bcf8, after `level_unload_objects_to_limbo`
    0x58eec0), never from 0x598190.
  - The load's own copy of that code, `level_load_cam_invis_models` 0x598bf0 (0x598190 line 72), has the same
    strcpy-"P" loops (0x598bf0 lines 129-133: modifiers 0x35559a4, then the queue). They run over the tables of the
    game being left, which `level_unload_objects_and_models` 0x465bc0 (0x598190 line 62) has already emptied of
    non-"P" entries.
  - Only then does 0x598190 call `save_load_world_sections` 0x5998a0 (line 74), and 0x5998a0 calls
    0x59bad0 (line 102), which reads the saved queue (0x59bad0 lines 24-25) and modifiers (lines 11-12) over them
    with their saved names. Nothing after that touches either table: `file_untrack_cur_and_fclose`,
    `model_reload_level_models_and_rebind_actors` 0x59d810, the ai.dll renderer slots +0x210/+0x214/+0x218/+0x21c,
    the mine-cart relinking, `EnteringMap` / `TempSetup`, `sys_frame_tick_with_dt` 0x4236a4 (sound and a render
    pass only), `model_reload_stage_model_and_tpages` 0x5949a0 and `inv_refresh_list_selection` 0x41ae30. Every
    writer of 0x2092f68 is the cure loops, the add path 0x41ac00 / 0x5ac150, the tick, the two unloads, 0x58f810,
    0x598bf0, and the save read/write.
  So a loaded entry keeps its saved owner; an NPC's effect never moves onto the hero.
- **What the original does with loaded entries, and the rebuild now does too:**
  - Each entry stays its saved owner's (`CombatSystem.ImportObjectEffects`, `ResolveLoadedObjectEffects` once the
    level's persons are back). "P" is the hero (the hero's object and PSTART record are named "P").
  - The tick `fx_tick_object_effect_entries` 0x5839d0 decrements every entry's timer each frame. While the entry's
    kind gate is shut (1000 / 5000 / 10000 ms, from 0x58ac70) it skips the entry. At an open gate it looks the owner
    up by name (stricmp over g_obj_table). With no object of that name, or a dead one, it removes the entry (swap
    with the last), as on expiry. So an entry whose owner is not on the loaded level waits under its saved name,
    applied to no one, and every save made meanwhile writes it with that name and its running timer. The rebuild
    keeps it (`ObjectEffect.OwnerName`), looks the name up at the gate and removes it there. It no longer drops it
    at the load.
  - A level change drops every entry not named "P" (0x58eec0 / 0x465bc0, `DropNpcObjectEffects` from
    `PlaySession.LeaveLevel`, not run by a load), and the hero's entries keep ticking.
  - The stat modifiers 0x35559a4 go through the same load order and keep their owners (save-continuity work,
    `CombatSystem.ImportNpcModifiers`). A record whose owner matches no object is removed by
    `obj_stat_modifiers_tick_and_apply` 0x46aa80 on the first frame. `MagicSave.Apply` now drops such a record (an
    owner neither live nor in the file's PSTART) instead of writing it again while on the same level.
- **Removed:** `OriginalBugFixes.LoadedEffectsToHero` and `CombatSystem.OriginalLoadedEffectsToHero`. The off switch
  reproduced a rename the original never does on a load. The rebuild also dropped an absent owner's entry at the
  load, which the original does not do.
- **Tests:**
  - LoadedObjectEffectTests, on an original save (library sample `start`) with entries added to its MISCSTART
    queue. None of the 546 original saves on disk holds an NPC entry, so the entries are added in memory in the
    0x41ac00 layout:
    - `OriginalSaveNpcEntriesStayOnTheirOwnersAndRoundTripUnchanged`: during the load no entry is the hero's. On
      the level, the person's poison and regeneration are on that person and the absent owner's entry waits under
      its name. A save made at once writes the queue byte for byte. One gate later the person lost 4 and regained
      5, and the hurt hero is unchanged.
    - `LoadedNpcPoisonTicksOnTheNpcAtTheOriginalRate`: 4 per 1000 ms gate on the person until the timer runs out.
    - `LoadedEntryOfAnAbsentOwnerWaitsUnappliedUntilItsGate`: kept and saved with its name and running timer;
      removed at its kind's first gate; nobody's HP changes.
    - `LevelChangeAfterALoadKeepsOnlyTheHerosEntries`: the person's and the absent owner's entries go, and the
      hero's poison keeps ticking and is saved.
    - `NpcPoisonedInTheRebuildIsStillPoisonedOnTheNpcAfterSaveAndLoad`: a person poisoned in the rebuild is still
      poisoned after a save and a load.
    - `LoadedModifiersKeepTheirOwnersAndAnAbsentOwnersRecordIsGoneAfterTheFirstFrame`: a person's modifier is back
      on that person and written unchanged; an absent owner's record is gone after the first frame.
  - PotionTests:
    - `LoadedNpcEntriesKeepTheirOwnerAndAnAbsentOwnersEntryWaitsForItsGate`: a waiting entry applies to a person
      of its name present at the gate.
    - `LevelChangeDropsNpcEntriesAndKeepsTheHeros`.
    - `SaveAndLoadMidPoisonResumesTicking`.
  - SaveContinuityTests: `LoadedNpcModifierIsBackOnItsOwnerAndWrittenUnchanged` (NF_HEX_SEEKER, a PSTART person).

## OB-010 — Item buffs refresh another object's modifier

- **Confirmed:** 2026-10-26.
- **Where / description:** the inline modifier add of `ptn_haste` 0x4015c0, `ptn_strength` 0x401720, `herb_str`
  0x403f60, `herb_magic` 0x404090 and `mshrm_mad` 0x4041f0 searches the global modifier list 0x35559a4 (all
  objects) by tag (+0x38) only; a record with the tag on any object is just re-timed. With an NPC carrying e.g.
  `auto7`, the hero's potion refreshes the NPC's buff and the hero gets nothing.
- **Runtime fix:** `CombatSystem.ItemModifier` (CombatItemUse.cs) via `OriginalBugFixes.ItemModifierGlobalLookup`:
  search only the drinker's records (refresh its own same-tag record, else add one). The 32-record global limit
  and the 0x4c record format are unchanged. `CombatSystem.OriginalItemModifierLookup = true` restores the global
  lookup. Not changed: Elemental Shield 0x407160 has the same global `auto4` lookup (combat-magic.md, kept).
- **Tests:** `OB010ItemBuffRefreshesOnlyTheDrinkersOwnModifier` (fix on and off).

## OB-011 — See-through hinge edge on the open town gate (gate1.ob)

- **Where:** model `gate1.ob` in `levels/faith` (doors `deriv_faith` #48/#49, `dfaith_nforest` #50/#51, `dmoor`
  #54/#55) and the other levels that place it (table below). Extended 2026-10-27 to every level where the bug shows.
- **Confirmed:** 2026-10-27; the same see-through hinge edge was seen in the original game.
- **Original behaviour and evidence:** gate1.ob is a closed, consistently wound shell of 24 one-sided triangles on
  page 18. The six triangles of the hinge edge (every corner at x = 0; triangles 10..15, y 0..640, z -21..18) map
  u 0..40, v 0..208 of page 18. Most of those texels are palette index 0, the transparent colour key
  (docs/formats/texture-pages.md), so the thin inner edge of the open Madrigal gate is mostly see-through.
  `Gate1HingeEdgeIsKeyedInTheOriginalData` pins the raw data.
- **Rebuild fix:** `OriginalBugFixes.GateHingeEdge` remaps only those six triangles onto a solid wooden strip of the
  gate's page in that level's own bins.bin (`OriginalBugFixes.GateEdgeStrips`). v follows the edge length (y 640 -> V0,
  y 0 -> V1), u its thickness (z -21 -> U0, z 18 -> U1), one texel inside the strip so filtering stays on wood. It acts
  only on the listed `levels/<level>/gate1.ob` and only when the model has one object, 24 triangles and exactly six
  x = 0 faces on the listed page with UVs inside u<=40, v<=208; anything else (including a modded gate1) is left
  untouched. Vertices, indices, pages, flags and all other faces are unchanged. Applied in `ObModelCache.Get` to the
  freshly parsed runtime copy; the file, `ObModel.Parse`, gallery, validator and saves are unaffected.

  Every shipped gate1.ob (keyed = palette-0 texels in the six hinge faces' raw UV boxes):

  | Level | gate1.ob | Placed (door) | Hinge page | Raw hinge texels keyed | Strip (solid) -> remap U0..U1, V0..V1 | Fix |
  |---|---|---|---|---|---|---|
  | faith | shared copy | 8 (`deriv_faith`, `dfaith_nforest`, `dmoor`) | 18 | ~80% | post u 192..198, v 40..159 -> 193..197, 41..158 | yes |
  | eriv | shared copy | 4 (`deriv_southsq`, `deriv_faith`) | 18 (identical to faith's page) | ~80% | as faith | yes |
  | nforest | shared copy | 2 (`dfaith_nforest`) | 18 (gate texture only; faith's strip is all 0 here) | ~79% | gate's left plank u 0..6, v 136..255 -> 1..5, 137..254 | yes |
  | southsq | shared copy | 2 (`deriv_southsq`) | 18 (identical to nforest's page) | ~79% | as nforest | yes |
  | market | own copy (page 29) | 2 (`dmarket_emoors`) | 29 (identical to nforest's page 18) | ~79% | as nforest | yes |
  | emoors | own copy (page 23) | 6 (2 in `dobelisk`) | 23 (stone above v 128, gate below) | ~15% (faces 12..15 cross the keyed band v 128..165) | left plank u 0..6, v 136..183 -> 1..5, 137..182 | yes |
  | faith1 | shared copy | 0 | 18 | 100% | none (u 192..198 also 0) | no: never placed |
  | market1 | own copy (page 29) | 0 | 29 | 100% | none | no: never placed |
  | ravcar | own copy (page 3) | 2 (`rav_hrpass`) | 3, u 192..205, v 128..255 | 0% | - | no: hinge already solid |
  | hadesrim | different 2-triangle model | 79 | - | - | - | no: not the gate shape (guard) |

- **Off switch:** `ObModelCache.OriginalModels = true` keeps the shipped UVs.
- **Tests:** `OB011HingeEdgeSamplesOnlySolidTexelsUnlessFixesOff` (GateHingeEdgeTests, one case per fixed level): the
  raw hinge UVs sample keyed texels; fix on, the six faces' UV boxes (+1 texel) contain only non-zero texels and all
  other faces/vertices match the raw data; fix off, all UVs equal the raw data. `OB011LeavesOtherModelsUntouched`:
  faith1, market1, ravcar and hadesrim gate1 and a non-gate model keep their shipped UVs.

- **Checked in pictures** (a saved game at the gate, `--load`,
  `teleport FS_EAST_ARCH` then `teleport 20450 22400 90`, looking through the open deriv_faith gate). The pixels differ only on
  the two leaves' hinge edges, which now show a solid wooden strip.
  nforest (`Soulbringer.Host nforest --menu game --console "door dfaith_nforest open;teleport 14980 31600 180"`,
  in a separate save folder): both open leaves' hinge
  edges change from see-through to a solid dark wooden strip; nothing else differs.

## OB-012 — Magma lava pools burn for an uninitialised amount

- **Where:** Magma (spell 0x123) lava pools, hit check `fx_missile_hit_check_ring_burst` 0x4f6ff0.
- **Confirmed:** 2026-10-27, fixed amount 40 approved.
- **Original behaviour and evidence:** the hit burns its target with Fire for trunc(particle +0x44), but neither the
  emitter 0x4f2490 nor the init callback 0x4e6e30 writes +0x44 (checked in a second review). A fresh pool slot holds
  0 (no damage); a recycled slot holds whatever the previous particle left (swap-with-last removal 0x4c6424; during
  a Magma storm usually a Fireball-trail spark's size, 35..45). The damage is effectively random.
- **Rebuild fix:** `OriginalBugFixes.LavaPoolDamage` gives a constant 40 (`CombatSystem.LavaPoolAmount`), in the
  middle of the stale values the original usually reads. Timer cut (-200), hit-once and everything else unchanged.
- **Off switch:** `CombatSystem.OriginalLavaDamage = true` uses the fresh-slot value 0.
- **Tests:** `OB012LavaPoolDamageIsFixedUnlessFixesOff` (SpellGroundTests, fix on and off).

## OB-014 — Death's Recollection accepted on living persons (usability fix)

- **Where:** Death's Recollection (spell 301 / `0x12d`), any living person.
- **Confirmed:** 2026-10-27: the spell should not be possible on living NPCs.
- **Original behaviour and evidence:** the spell's target test accepts any person, so a living target is cast on:
  five mana are paid and the Spirit sparks play, but the release `fx_spawn_dead_actor_reaction_particle` (0x407450)
  returns for HP > 0 before `npc_queue_dead_reaction_string` (0x5be9d4), so nothing else happens. No shipped
  handler can depend on a living target, since none ever received one. See
  [Death's Recollection](mechanics/deaths-recollection.md).
- **Rebuild fix:** `OriginalBugFixes.RecollectionTargetAllowed`, checked in `CombatSystem.StartSpell`, makes a living
  person an invalid target, refused as other invalid targets are (`spell_pending_action_on_object` 0x417354 keeps the
  cursor armed): no cast, no mana, no sparks. As with every refused HUD spell in the original, there is no message or
  sound. `HeroUseSpell` with a living selected target arms the cursor instead of casting. The OB-004 exception
  (`LivingRecollection`, Elsbeth's 5000-HP body) is still a valid target. Scripted scenes are unaffected:
  no script casts the spell, and Andrus is at 1 HP only until Tamaran kills him; his handler needs the corpse.
- **Off switch:** `CombatSystem.OriginalLivingRecollection = true` restores the original living cast.
- **Tests:** `RecollectionTests.OB014LivingPersonIsRefusedWithoutManaOrSparks` (aimed and HUD-selected living
  target, then a corpse on the same armed cursor), `OB014ElsbethLivingBodyStillAcceptsTheSpell`,
  `OB014OffRestoresTheOriginalLivingCast`; `ReleaseSpawnsTargetSparksAndSpiritTrailsEvenForLivingTargets` runs its
  living case with the switch off; `SpellFxTests.EveryCastableSpellReleaseLeavesVisibleParticlesOrMissile` casts 301
  on a corpse instead of the living hero. `LiveRecollectionTests` and the OB-004 tests still pass.

## OB-015 — DeathOfAndrus never ends without Tamaran's kill

- **Confirmed:** 2026-10-27.
- **Where / description:** nforest.s `VIG DeathOfAndrus` adds `f_ANDRUS_DEAD`, sets ANDRUS to 1 HP and loops
  `WHILE !ISDEAD-ANDRUS` / `Wait 500` / `ENDWHILE`, relying on NF_HEX_SEEKER's (Tamaran's) combat AI for the kill
  (`Andrus_v_Tamaran` stops refreshing their HP once `f_ANDRUS_DEAD` is set). If Tamaran is dead, absent or cannot
  strike (Pax, daze, path blocked, frozen) the loop never ends: widescreen stays on and the player has no control.
- **Runtime fix:** `ScriptEngine.BeforeWhile` -> `ScriptWorld.AndrusDeathWait`, keyed on exactly that loop (block
  `DeathOfAndrus` from nforest*, condition `!ISDEAD-ANDRUS`). When NF_HEX_SEEKER is dead or missing, or
  `ScriptWorld.AndrusDeathTimeout` (45 game-time units = 30 s real) has passed since the loop was first tested, ANDRUS
  takes his remaining HP through `CombatSystem.Damage` (normal `Die`: fall, dead state, corpse, recollection identity).
  The script then continues unchanged. No data file is edited.
- **Timeout evidence:** in the rebuild (`DeathOfAndrusRunsToTheEnd`) Tamaran's kill lands
  15.1 game-time units (~10 s) after `SetHP ANDRUS 1` when the scene is watched and 4.3 when skipped; 45 units is
  3x the watched case, so normal play (Tamaran's kill, `LastHitBy` = seeker) is unchanged.
- **Off switch:** `PlaySession.OriginalAndrusDeathWait = true` waits forever as the original does.
- **Tests (MeetNFRaalTests):** `DeathOfAndrusRunsToTheEnd` / `SkippingDeathOfAndrusEnds` (seeker's kill, inside the
  timeout); `OB015DeadTamaranStillEndsDeathOfAndrus`; `OB015StuckTamaranEndsDeathOfAndrusAfterTimeout` (frozen seeker,
  death >= 45 units after the scene began); `OB015OffDeathOfAndrusWaitsForever`.

## OB-016 — Camp fires stack up on every reload

- **Confirmed:** 2026-10-28.
- **Where / description:** `AddBigFire x y` (fx_spawn_ground_fire_at_c 0x561468) makes a permanent fire emitter that
  is saved in EMSTART. `save_read_game_file` (0x598190) restores the saved emitters and then reruns the level's
  `TempSetup` without clearing the effect pool, so each `AddBigFire` still in TempSetup (e.g. emoors.s camps whose
  brigands are alive) adds a second fire and light on the saved one, and one more per save/load.
- **Runtime fix:** `OriginalBugFixes.BigFireAlreadyBurning`, checked in `ScriptWorld.CmdAddBigFire`: a spot where a
  permanent big fire already burns gets no second fire or light. Saved fires still load and save byte-identically.
- **Off switch:** `PlaySession.OriginalBigFireDuplicates = true` stacks them as the original does.
- **Tests:** `ScriptFireTests.OB016BigFireIsNotStackedUnlessFixesOff`;
  `StatusEffectSaveTests.LoadingASaveBringsBackTheRollTheDazeAndTheEmitters` (saved fires only, no duplicate).

## OB-017 — The flute does nothing on Jaard's Well platform (usability fix)

- **Where / description:** level `well` (map JAARD), `areas.dat` area `NEAR_WELL`. well.s `FluteTune_1..4`
  (`MSG-FLUTEn || MSG-iFLUTEn`) and `MeetCultists` all require `INAREA-P-NEAR_WELL`. The area rings the well but
  leaves out the well's whole 4×4 terrain-cell block, cells 103..106 × 21..24 (x 26369..27391, y 5377..6399), so a
  hero standing on the well's walkable platform and playing a tune gets nothing; he has to step off it.
- **Confirmed:** 2026-12-07: the platform is where a player naturally tries the flute, so it is part of the area that
  starts the scene.
- **Original behaviour and evidence:** `NEAR_WELL` is 27 rectangles (ushort x1, y1, x2, y2 in map units, all on
  256-unit cell boundaries). `INAREA` (0x5f1140) calls `npc_is_in_named_bounds_group` (0x4870c8), which tests the
  actor's map x / y with `misc_point_in_bounds_entry` (0x688f40, inclusive on all four edges). The nearest rectangles
  end at x 26368 / start at x 27392 and end at y 5376 / start at y 6400, so the block's interior is outside. Its
  collision is terrain cells only (level_finish_load_and_init 0x58f810): the outer ring is hcoll-reopened feature
  cells, walkable; the inner 2×2 is the shaft, a 512-unit square wall at x 26624..27136, y 5632..6144. The playtest
  hero stood at (26591, 5879), on the platform, and his tunes fired nothing.
- **Rebuild fix:** `OriginalBugFixes.ScriptAreas`, applied in `PlaySession.EnterLevel`, gives level `well`'s
  shipped `NEAR_WELL` (27 rectangles, block left out) a 28th rectangle `26368, 5376, 27392, 6400`: the whole 4×4 block,
  cell-aligned in the original's format (the area record holds up to 32). The shaft stays solid (collision is
  untouched), so only the platform ring can actually be stood on. `ScriptWorld.InArea` (INAREA, CARTINAREA,
  OBJINAREA) reads `PlaySession.ScriptAreas()`. The loaded `LevelObjects.Areas` and the area files stay as shipped;
  nothing is written into saves. `MeetCultists` uses the same area, so the cultist ambush can now also start on the
  platform, which matches the intent (the well's surroundings).
- **Off switch:** `PlaySession.OriginalNearWellArea = true` tests the original rectangles.
- **Tests:** `FluteTests.OB017FluteOnTheWellPlatformSummonsTheChimera` (the patched record, the playtest position
  is `INAREA-P-NEAR_WELL`, a FLUTE2 there runs `FluteTune_2` -> `SummonChimera`, the 1250-HP Chimera; the shaft walls
  still stop the hero), `FluteTests.OB017OffTheWellPlatformPlaysNothing` (switch off: not in the area, no tune flag,
  no Chimera; shaft solid); `CollisionTests.OasisWellIsTheOriginalTerrainCellsAndNearWellLeavesThePlatformOut` checks
  the original rectangles with the switch off; `FluteTests.TheSecondTuneAtTheWellSummonsTheChimera` still passes.

## OB-018 — Will never comes back to the inn after the rat siege

- **Where / description:** level `market1` (the Madrigal inn), market1.s SETUP, block "AFTER RAT INVASION" (lines
  79-95, `mj_BARTS_ASSAULT && mj_DEFEAT_BART && gd_INN_PLACED_RATS`). It does `RemoveC WILL`, `RemoveC EMMA`,
  `KillC PB_RAT_1..3`, puts Emma back (`PlaceC EMMA pEMMA_BAR`, `RunS EmmaActions`) and leaves Will's return
  commented out (lines 89-93):
  ```
  //IF !f_WILL_DEAD
  //	PlaceC WILL pWILL_BAR
  //	RunS WillActions
  //	ChangeProfileToDestiny    mcitizen_will
  //ENDIF
  ```
  `VIG PubInvasionWillDeath mj_BARTS_ASSAULT && !f_WILL_DEAD && ISDEAD-WILL` (line 173) then adds `f_WILL_DEAD`, and
  ISDEAD- is true for a person who is not on the level (`objmgr_person_name_not_alive` 0x5f6d64). So a hero who
  entered the inn during the siege and comes back after Bart's defeat always finds Will dead, even when he survived
  the cellar fight: Emma says ema407 instead of ema408 (market1.s 1428; ema409 at 1434 is only for a living Will) and
  the epilogue shows eplog3 instead of eplog4 (wsoul.s 241). The fight itself is written for a mortal Will
  (PubInvasionPart2: `MeleeAttack WILL`, `ChangeProfileToNotDestiny mcitizen_will`, `SetHP WILL 500`, AwardOb'd
  shortsword), so the dead outcome is meant for a Will who actually died.
- **Confirmed:** 2026-12-07. Will was meant to be able to die in the rat fight, and the dead outcome should only follow
  if he actually died: he is back behind the bar when he survives the cellar, and stays dead when he falls there; Emma's
  lines and the epilogue follow what happened. The rats must also be able to kill him, with Will fighting back.
  Checked against the original command by command (combat-melee.md B5): that part needs no deviation. The original
  already lets the rats kill him, and the rebuild already plays it that way: he fights back with the club of his
  `M_CLUB` macro (the shortsword stays in his pack), the rats' blows cost him HP, and at 0 HP he falls, stays as a body
  and `PubInvasionWillDeath` sets `f_WILL_DEAD`. In the playtest of 2026-12-06 the level-31 hero simply killed the
  rats (14 and 19 s) before they got through his 500 HP.
- **Original order on level entry:** `script_load_map_script_and_enter` (0x596d04) loads the map script and calls
  `script_run_map_entry_scripts` (0x5f46e0), which runs the first SETUP node, then EnteringMap and TempSetup, each
  through `script_run_node_frame` (0x618fe0). Trigger conditions are tested only by
  `script_update_timers_and_run_triggers` (0x58ac70) from the main loop (0x58a100), after the load. The rebuild does
  the same: `ScriptEngine.EnterMap` queues the three entry blocks, marks the current tick as scanned and runs them;
  the first trigger pass comes with the next `Tick`. So a `PlaceC WILL` in SETUP comes before PubInvasionWillDeath
  can test `ISDEAD-WILL`.
- **Rebuild fix:** the five comment lines run as written. The parser keeps comment lines in their block as no-op lines,
  so `OriginalBugFixes.WillBackBehindTheBar`, called through `ScriptEngine.AfterParse` from `ScriptWorld` each time
  market1.s is loaded, replaces exactly those five lines of the parsed SETUP block with the live `IF !f_WILL_DEAD`,
  `PlaceC WILL pWILL_BAR`, `RunS WillActions`, `ChangeProfileToDestiny mcitizen_will`, `ENDIF`, keeping their line
  numbers. It only matches the whole shipped `IF gd_INN_PLACED_RATS ... ENDIF` block, comments included, in the first
  SETUP of market1.s; other text, such as a mod, is left alone. The script file and the saves are never written.
  Why this way and not a C# step after the block: the interpreter then runs the designers' own lines, in their place
  (after `RunS EmmaActions`, inside `IF gd_INN_PLACED_RATS`) and with the normal command semantics. `PlaceC` takes
  Will back from limbo with what he carries and the HP he had at the end of the fight, as the original's
  `obj_place_or_spawn_by_name` (0x5c9640) does. `WillActions` replaces his attack controller with his bar routine, and
  `ChangeProfileToDestiny` sets archetype +0x28 again (`misc_char_archetype_set_field_28` 0x5f3a94; already
  implemented as `CmdProfileDestiny`). This leaves no re-implemented commands and no timing assumptions.
  - **Survived:** `f_WILL_DEAD` is unset, so SETUP places him at pWILL_BAR before any trigger pass. PubInvasionWillDeath
    finds him alive, and Emma (ema408) and the epilogue (eplog4) take the alive branch. SETUP repeats this on every
    later visit, as it does for Emma.
  - **Died in the cellar:** PubInvasionWillDeath set `f_WILL_DEAD` on the trigger pass after his death, while the hero
    was still in the inn. `IF !f_WILL_DEAD` is false, nothing is placed, and his body goes to limbo with the original
    `RemoveC WILL`.
  - **No inn visit during the siege:** `gd_INN_PLACED_RATS` was never set, so the whole after-siege block is skipped,
    in the original as in the rebuild, with the fix on or off. Will stays where the earlier SETUP put him (pWILL_BAR,
    WillActions; or the `gt_PLACED_WILL_EMMA_STAGE1` placement on the first visit) and `f_WILL_DEAD` stays unset.
  - **Saves:** a save where `f_WILL_DEAD` is already set (the original removed him) stays as it is. The fix never
    clears the flag, and SETUP keeps him away.
  - **Not modelled:** the destiny death itself (`ui_destiny_character_killed` 0x45fb54 from 0x45e1ac). A Will killed
    later, behind the bar, would end the game in the original as it did before the siege. The rebuild does not model
    that for any character yet (combat-melee.md A6).
- **Off switch:** `PlaySession.OriginalWillGone = true` leaves the block commented out: Will is removed after the siege
  and `f_WILL_DEAD` follows.
- **Tests (WillSiegeTests):**
  - `OB018WillWhoSurvivedTheCellarIsBackBehindTheBar`: the siege with the cellar fight; the hero kills the rats; travel
    to market; `mj_DEFEAT_BART`; back to market1. Will is alive near pWILL_BAR running WillActions
    (`SequenceControl`), not hostile, destiny 1, the rats are gone, `f_WILL_DEAD` is unset, and Emma says ema408.
  - `WillKilledInTheCellarFallsAndStaysDead`: two rats kill the idle hero's Will in about 35 s (19 blows; he swings
    back). Fall clip, his body stays, club and shortsword are dropped, `f_WILL_DEAD` is set the next tick. After Bart's
    defeat there is no living Will, and Emma says ema407.
  - `OB018OffWillIsGoneAfterTheSiegeEvenIfHeSurvived`: the switch is off, so the survivor is removed, `f_WILL_DEAD`
    is set, and Emma says ema407.
  - `WithoutAnInnVisitDuringTheSiegeWillNeverLeavesTheBar`: fix on and off.
  - `OB018MakesExactlyTheCommentedBlockLive`: only lines 89-93 change, line numbers are kept, there is no double patch,
    and a changed block is left alone.
  - `TheEpilogueFollowsWillsFate`: wsoul `epi` shows eplog4 without `f_WILL_DEAD` and eplog3 with it.
  - `WillFightsTheRatsTakesTheirBlowsAndSurvivesWhenTheHeroIsQuick`: the fight with the original commands.

## OB-019 — A hole in the Thardolin jetty's gangway rail drops the hero to the sea floor

- **Where / description:** level `thard` (map `thar.map`, 128 × 128), `hcoll.dat` cell (48,105), x 12288..12543,
  y 26880..27135; hcoll byte offset 0x34b0, map record offset 0xb8680. The gangway from the jetty (row 107) up to the
  moored ship's deck (rows 101..104) is column 47, between two drail rails at x 12032 and x 12288 (placements 225 and
  224, y 26923..27392). East of the gangway's top cell, (48,105) is bare sea (height 1104, feature mask 0) with
  hcoll 0, while its sea neighbours (49,105), (48,106), (49,104) are hcoll 1 (whole-cell block, shape 0). Walking east
  off the gangway at about (12160, 26950) the hero passes through the rail and drops from the walkway (1728) to the
  sea floor (1104), where he can walk as far as the blocked cell east of it (x 12512).
- **Confirmed:** 2026-12-07, after a playtest on 2026-12-06 in which the hero fell through the rail to the sea floor
  (hero on the gangway at (12249, 26956); the playlog has him down in the cell at (12511, 27103) at 13:55).
- **Original behaviour and evidence:** the original builds terrain collision from the same data:
  `map_load_level_files` (0x4c2a00) reads `hcoll.dat`, `level_finish_load_and_init` (0x58f810) gives a bare cell with
  hcoll 0 the open shape and a bare cell with hcoll 1 shape 0, which ai 0x10003cc0 / ai 0x100313d0 turn into a
  whole-cell movement block (as in OB-001). Neither drail nor the hull models (dhull*) have a `.col` file, so the cell
  grid is the only fence. `pathfind.tyy` (ai_pathfind_grid_read ai 0x10031260) also counts the cell as floor: its wall
  segments run along x 12544 (y 26624..27135) and y 27136 (x 12288..12543), none along the rail at x 12288 for
  y 26880..27135. Hero movement has no step-up cap (ai 0x1001a0b0 / 0x10019640) and `map_get_height_at` (0x692460)
  gives 1104 over the whole cell, so the drop and the walk back up are the original's. Not checked in the original
  game itself; the data and rules are the same.
- **Rebuild fix:** `OriginalBugFixes.CollisionHcoll` sets that one runtime hcoll byte to 1 (cell patch table entry
  tagged `OB-019`, beside OB-001), applied in `PlaySession.EnterLevel` on every entry, transition and load. The cell
  becomes a whole-cell block like its sea neighbours; the gangway (47,105..106), the deck and the jetty are unchanged.
  `hcoll.dat`, the loaded `LevelObjects` and saves stay as shipped. No spos/tele/hexstone/rtr point lies in or near
  the cell (nearest: pDELGAR2 at (13064, 28058)); the areas over it are `water3` (SetLiquid surface) and `boat`, which
  no script tests; no pathfind vertex or edge lies in it (the rebuild's planner works on the patched collision).
  A hero placed inside the closed cell (a save made down there, in the original or before this fix) would be stuck in
  its block, so `PlaySession.Teleport` (arrival, save loading) puts him on the gangway cell west of it at the same y,
  where the original lets him walk back up (`OriginalBugFixes.JettyHoleArrival`).
- **Not included (same data pattern, different place; left as shipped, decided 2026-12-07: the
  cabin cells and the sea strip cannot be reached in normal play, and the quay gap is a visible opening, probably
  intended):** the ships' cabins (dhull2, bpoly
  doorways with the tele triggers `TD_BOAT1_OUT` / `TD_BOAT2_OUT`) stand over bare hcoll-0 sea cells, reachable from
  the deck by walking through the cabin's front wall beside the door: (40,104) z 1104 and (40,101) (sloped
  corner, centre 1424) on the ship at the gangway, (45,94) z 1104 on the ship to the north (behind it, (45,95..96)
  slope down to 1104, reachable only through the door trigger or from (45,94)). (70,115): a sloped quay-edge cell
  (1728 to 1104) in a visible gap of the quay railing (drail ends at y 29319 / 30073). (88,90..94): a five-cell sea
  strip beside the third ship, not reachable on foot from the rest of the level.
- **Off switch:** `PlaySession.OriginalJettyHole = true` (read at `EnterLevel`) keeps the shipped open cell and the
  sea-floor arrival.
- **Tests:** `JettyHoleTests.OB019BlocksOnlyTheJettyCellAndHasAnOffSwitch` (exactly one runtime byte, asset JSON
  unchanged, feature-cell guard, other levels and OB-001 untouched, the arrival rule),
  `OB019ShippedCellIsOpenSeaBesideTheGangwayAndNoPointUsesIt` (raw hcoll/map/ground values, neighbours, the rail
  placement without `.col`, no point near the cell), `OB019HeroStopsAtTheGangwayRailAfterEveryLevelEntry` (east off
  the gangway stops at the rail at 1728, the deck edge above the cell holds, the gangway walks both ways, a planned
  route crosses it), `OB019OffSwitchDropsTheHeroToTheSeaFloorAsTheOriginal` (drop to 1104 at x 12512, walk back up),
  `OB019UserSaveAtTheGapLoadsOnTheGangwayAndTheRailHolds` and `OB019SaveMadeOnTheSeaFloorLoadsOnTheGangway` (a
  save at the gap; a save made on the sea floor with the switch on loads
  on the gangway with the fix, and on the sea floor with the switch).

## OB-020 — Allis's "Go away, brigand" line at his locked hut door never plays

- **Where / description:** level `eriv`, door `dallis` (Allis's hut). eriv.s `VIG ErivAllisDoor gd_ALLIS_LOCKED_DOOR &&
  MSG-c_o_dALLIS` says `ah0005` once ("Go away, brigand. The only person who's going to come in here already has a
  key!", guarded by `gd_ALLIS_TALKED_1`) when the hero tries the hut door Allis locked behind him after the bell scene
  (eriv.s ~554, `IdoorLocked dallis` + `Add gd_ALLIS_LOCKED_DOOR`; the lock is lifted after the night at Andrus's,
  eriv.s 38).
- **Confirmed:** 2026-12-07 (the rebuild already played
  the line until 420de31).
- **Original behaviour and evidence:** nothing ever posts `c_o_<door>` as a script message. `c_o_` is only the
  world-click command string (0x367dccc) that `ui_handle_world_mouse_click` (0x58a820) hands to
  `script_zone_cmd_dispatch` (0x544d28), which posts only `i_` commands as messages and turns `o_` into a walk to
  `p_<door>`; `door_activate_by_name` (0x48b784) then posts `od_<door>` (0x367dec4). So in the original the vignette
  never runs and the hero only gets "Locked.". See [interaction](mechanics/interaction.md).
- **Rebuild fix:** `OriginalBugFixes.AllisDoorMessage`, used by `DoorSet.Activate`: using eriv's `dallis` also posts
  `c_o_dallis` (unique, like every door message), under the same condition as `od_<door>`. ErivAllisDoor then runs as
  written: the line plays once while `gd_ALLIS_LOCKED_DOOR` is set; the door stays locked. No other door or level
  posts a `c_o_` message.
- **Off switch:** `PlaySession.OriginalAllisDoorSilent = true` posts `od_dallis` only, as the original does.
- **Tests:** `QuestTests.OB020AllisLockedDoorPlaysHisLineOnce` (new game in eriv: the locked door runs ErivAllisDoor
  once, `gd_ALLIS_TALKED_1` set, door still locked, a second try consumes the message without repeating the line),
  `QuestTests.OB020OtherDoorsPostNoClickMessage`; `QuestTests.LockedDoorUsePostsTheDoorMessage` runs with the switch on
  (`od_dallis` queued, the vignette does not run).

## OB-021 — Shadowguard's pine and a bare tree float above the ground

- **Where:** level `newshad` (Shadowguard), `shadowy.dat`. Placement 41 (zero-based) `pine.ob`, X=21828, Y=33522,
  H=1184, SX/SZ 1.1, SY 1.2, at the foot of a bank south-west of the prison; also placement 1 `tree.ob` (bare tree
  among the graves), X=15197, Y=27132, H=1097, scale 0.9.
- **Confirmed:** 2026-12-07, for the pine and for placement 1, which has the same data quirk: a 75-unit gap with the
  gravestones visible under the trunk. Approved the same day for any further tree of this kind: a tree that visibly floats
  above the ground at its placement point (same data quirk) may be added to this entry's table, with its own before/after shot and a
  test, without asking again. Trees that sink into the ground stay as shipped.
- **Original behaviour and evidence:** H is absolute. `map_dat_load_object_placements` (0x55dc34) stores it unchanged
  at xform +0x04, and `gfx_transform_and_project_vertices` (0x67d120, from 0x557384 / 0x558da8) draws a vertex at
  `H + y*SY`. No load step snaps an object to the ground: `map_load_models_and_index_xforms` (0x6865e0) only chains
  cells and flags large models, the `rtr.dat` pass in `map_load_level_files` (0x4c2a00) sets message and id,
  `gfx_transform_sample_map_byte` (0x4da8f4) the region byte, `level_finish_load_and_init` (0x58f810) X/Y of objects
  back from limbo, and `save_load_world_sections` (0x5998a0) writes +0x04 only for door parts. Same data and loader,
  so the original draws the same gap. Both models' lowest vertices are at y=2. The pine's trunk base is at 1186.4,
  but the ground under it is 1033: the bank rises from the 1024 corridor (y >= 33536) to about 1195 at y 33266,
  and H=1184 matches the bank near y 33300. That is 153 units of gap. Tree 1's base is at 1098.8 on flat 1024
  ground, a 75-unit gap. The level editor places an object at the ground height of its point
  (`map_edit_place_xform_at_cursor` 0x4dbe40 -> `map_get_height_at_b` 0x5d9678, the ground triangles). 15 of the
  level's 20 trees still have exactly that H (28 is off by 1), so these two were moved, or the terrain changed,
  after placement.
- **Rebuild fix:** `OriginalBugFixes.TreePlacement` (table `floatingTrees`) gives the runtime copy the editor's
  height: H' = the ground height at X/Y. Pine 41: 1184 -> **1033**. Tree 1: 1097 -> **1024**. Only H changes; the
  entry matches level, index, model, X/Y, H and SY. `OriginalBugFixes.StaticPlacement` combines it with OB-002 for
  `ObjectMeshBuilder.Build` and `PlaySession.LoadCollision`. The files, `LevelObjects`, imported JSON and saves are
  untouched.
  **Choice of base:** the trunk centre's ground, the rule the other trees follow. `pine.ob` is four vertical
  half-planes around the centre axis. On page 29 the trunk is texels u 189..195 (about 20 units wide), with a root
  flare of up to 21 texels (about 130 units) on the east and north planes. The east-west planes run along the
  bank's contour, where the ground is 1033 across their width, so they meet it exactly (+2.4, like every tree).
  The north flare runs into the rising bank. On the downhill side, only a sliver about 10 units wide is over the
  1024 corridor, at most 11 units up, and the corridor floor hides it in the renders below. The lowest footprint
  point (1024) would sink the contour planes 9 units and break the editor rule, and it gains nothing visible.
- **Collision:** unchanged by H. `pine.col` and `tree.col` are one circle each (r 99 and 129).
  `xform_place_collision_object` (0x67d5c0) places them from X/Y (+0x00/+0x08), the angle and SX/SZ, never +0x04,
  and collision has no z ranges (docs/mechanics/movement.md B4). The collision pass uses the same runtime copy.
- **Left alone:** tree 2 (H 969, 55 below its 1024 ground), tree 26 (H 896, 128 below) and tree 39 (H 1139 on a
  ridge crease, 12..27 below the ground under its bottom ring). They are sunk, not floating. No gap shows, and
  they read as trees with shorter trunks (tree 26 rendered beside a render of the correctly placed tree 27 from the
  same camera offset).
- **Off switch:** `PlaySession.OriginalFloatingTrees = true` keeps the shipped H (`ObjectMeshBuilder.Build(...,
  originalTreeHeights: true)`; `sbtool shot ... --original-trees` for renders).
- **Tests (FloatingTreeTests):** `OB021FloatingTreesStandOnTheGroundAtTheirPlacementPoint` pins the raw values (H
  1184 / 1097). Through raw and imported objects, it checks that the corrected H equals the ground height at X/Y
  in a featureless cell, that all other fields are unchanged, and that the switch returns the loaded placement. The
  other 18 trees and every other placement are left alone, and the source JSON is unchanged.
  `OB021SessionMeshUsesTheGroundHeightUnlessFixesOff` uses `PlaySession.BuildStaticObjects`. Each tree's lowest
  vertex is at ground + 2*SY with the fix and at H + 2*SY with the switch on. No other mesh vertex moves.
  `OB021UsesExactPlacementSignatureAndNeverChangesSource` checks the signature and that the fix is not cumulative.
- **Renders** (rebuild; `sbtool shot newshad <x> <y> <z> --eye .. --at ..
  [--original-trees]`). Pine from the corridor east of it, `21828 33522 1100 --eye 22700,33760,1090 --at
  21828,33500,1120`: before, the trunk ends in the air above the bank; after, it stands at the bank's foot. The same
  holds from the west (`--eye 20800,33680,1150 --at 21828,33522,1120`), close up (`--eye 22150,33770,1100 --at
  21828,33480,1130`) and from above (`--eye 22500,32700,1700 --at 21828,33522,1150`). Tree 1 low, `15197 27132 1024
  --eye 15750,27450,1060 --at 15197,27132,1110`: before, the gravestones show under the trunk; after, it stands on
  the grass.

## OB-022 — A barrel and the jetty rails float above the ground at the Eastern River jetty

- **Where:** level `eriv`, `east.dat`. Placement 26 (zero-based) `barrel.ob`, raw line
  `O=8,X=16553,Y=4026,H=384,RX=6.264114,S*=1,DF=0,COL=0`, the empty barrel by the jetty (rtr.dat id `none`, message
  `c_r_empty;`). Placements 46..49 `jetham.ob`, the jetty rail (posts, chains and lamp in one large model):
  46 and 48 at X=19712, Y=4608, 47 and 49 at X=19712, Y=4096, all H=0, angle 0, scale 1 (46/48 and 47/49 are
  exact duplicates).
- **Confirmed:** 2026-12-10, for the barrel and for lowering the whole rail.
- **Original behaviour and evidence:** H is absolute, as in OB-021: `map_dat_load_object_placements` (0x55dc34) stores
  it at xform +0x04, and `gfx_transform_and_project_vertices` (0x67d120) draws a vertex at `H + y*SY`, called from
  0x557384 / 0x558da8 and from the large-model pass `gfx_draw_visible_xform_models` (0x4dcf20), which draws jetham
  (horizontal radius 1794 > 1000). No load step snaps an object (OB-021's chain: 0x6865e0, the rtr pass in 0x4c2a00,
  0x58f810, 0x5998a0). The original draws the same gaps.
  **Barrel 26:** the model's lowest vertices (y 0) form a six-corner ring whose centre is about 88 units south of
  the placement point, around (16565, 4114). The ground at X/Y is 339. Under the ring it is 320..340 on a
  south-east slope with no feature. The ring hangs 44..64 above it. Its neighbour, barrel 25 (H 407), stands on its
  ground.
  **Rails:** the shore-end posts are at world x ~17923 (bottom y 297) and ~18190 (bottom 300/301). They stand over
  the plank deck at 256: cols 68..71, rows 16..18 at the deck edge, no feature, corner heights 256, rising to 263
  at the far side of rail 46's x 17923 post. Their bottoms hang 34..45 above it. Toward the lamp, the posts at
  x ~18688 (bottom 200) and ~19200 (bottom 105) already reach the ground: beside the deck the shore slope is at
  217..223 and 61..63, and the deck's feature cells (top 256) hide their lower ends. The lamp posts at ~19670 have their bottoms at 0/-1 on the sea floor at 0.
- **Rebuild fix:** `OriginalBugFixes.PropPlacement` (table `floatingProps`) gives the runtime copy a corrected H.
  Only H changes. An entry matches the whole shipped signature: level, index, model, X/Y, H, angle and SX/SY/SZ.
  **Barrel 26: 384 -> 320.** That is the ground under the ring's lowest corner (16640, 4116). The ring meets the
  ground there, and the uphill side sinks up to 20. **Rails 46..49: 0 -> -44.** The whole rail goes down, chains
  and lamp included. The x ~18190 posts end at 256/257 on the deck. The x ~17923 posts end at 253, 3..10 below the
  deck and its rising edge. The x ~19200 posts end at 61 on the shore ground, under the water surface (80 ± 20).
  `OriginalBugFixes.StaticPlacement` combines the fix with OB-002 / OB-021 for `ObjectMeshBuilder.Build`,
  `PlaySession.LoadCollision` and `PlaySession.BuildUsableObjects`. The entries never stack, because a corrected
  copy no longer matches its H. The files, `LevelObjects`, imported JSON and saves are untouched.
  **Choice of base:** for the barrel, the lowest ground under its footprint, so no part of the ring floats. The
  centre point's ground (339) would leave the downhill side 19 in the air. For the rail, one shift for all four
  placements, because posts, chains and lamp are one model: the 18190 posts set it, since they stand flat on the
  256 deck. Lowering the shore end further would sink those posts. The water-end posts already reach below the
  water, so the lower end is not visible.
- **Run-time readers of H:** the barrel's rtr message makes it a usable object. In the original, its click (`c_r_empty`
  -> `script_zone_cmd_dispatch` 0x544d28 -> `gfx_player_render_place_at_nearest_point` 0x537518) takes the model
  vertex nearest the hero, at `y*SY + H` from the same xform +0x04, as the hand's reach point. Picking is on the
  drawn model (0x557384). The rebuild's pick mesh (`UsableObjects`, which also gives `PickAction` its reach point)
  is therefore built from the corrected copy, keeping the reach point on the barrel as drawn. Its target is now 64
  lower, so from most sides the hero picks with the low clip (`pickl`) instead of `pickm`. Its id is `none`, so no
  script `SwapObj` can address it. jetham has no rtr record. No script or other code path reads either
  placement's H.
- **Collision:** unchanged by H. `barrel.col` and `jetham.col` are placed by `xform_place_collision_object`
  (0x67d5c0). It reads +0x00, +0x08, +0x0c, +0x10, +0x18, +0x20 and +0x38, never +0x04, and collision has no
  z ranges (docs/mechanics/movement.md B4). Both placements load shapes (COL bit 0 clear). The session's
  collision shapes are identical with the fix on and off.
- **Left alone:** barrel 25 (on its ground) and every other `east.dat` placement.
- **Off switch:** `PlaySession.OriginalFloatingProps = true` keeps the shipped H for the mesh, the pick mesh and
  collision (read when the meshes are built and at `EnterLevel`). For renders, use `ObjectMeshBuilder.Build(...,
  originalPropHeights: true)` or `sbtool shot ... --original-props`.
- **Tests (FloatingPropTests):** `OB022FloatingPropsMeetTheGroundUnderThem` pins the raw values (count 110;
  index, model, X/Y, H, angle, scales, DF), through both raw and imported objects. For the barrel it checks: the
  ring (6 corners, centre 80..95 south of the point), the ground 339 at X/Y and 320..340 under the ring with no
  feature, H' = 320, and barrel 25 = its ground and untouched. For the rails it checks: the duplicates, the post
  bottoms 297 / 300 / 105 in the model, the shore gap 34..45, the x ~18190 posts at 256 ± 1 after the fix, the
  x ~17923 posts at 253 (3..10 down), and the x ~19200 posts at 61. It also checks that only H changes, that the
  switch returns the loaded placement, that every other placement is untouched, and that the source JSON is
  unchanged. `OB022SessionMeshUsesTheCorrectedHeightUnlessFixesOff` uses `PlaySession.BuildStaticObjects`. The
  barrel corner lands at 320 with the fix (384 with the switch) and the 18190 posts at 256 ± 1 (300 ± 1). Only the
  barrel's vertices (-64) and the rails' (-44) move. The barrel's pick mesh bottom follows (320 / 384 across
  `EnterLevel`), and the collision shapes are equal. `OB022UsesExactPlacementSignatureAndNeverChangesSource` checks
  every signature field, other indices and levels, and that the fix is not cumulative. OB-021's `FloatingTreeTests`
  still pass unchanged.
- **Renders** (rebuild; `sbtool shot eriv <x> <y> <z> --region 0 --eye .. --at
  .. [--original-props]`). Rail, `18050 4500 300 --eye 18520,4540,310 --at 17900,4612,285`: before, the two shore
  posts end in the air above the deck; after, they stand on it, and the barrel behind them sits on the ground.
  Barrel, `16553 4026 384 --eye 16250,4400,480 --at 16553,4026,400`: before, the ground shows under its bottom
  ring; after, the ring meets the slope. Lamp end, `19700 4608 100 --eye 19600,5400,420 --at 19700,4608,300`:
  the lamps and chains are 44 lower, and the posts still reach the ground. Side view of the whole rail, `18800
  4608 250 --eye 18700,5600,700 --at 18800,4608,250`.

## OB-023 — The Ravenscar basement bodies and Credo's body float above the floor

- **Where:** `tert1` (Ravenscar basement), DEAD_ADV_1..5, placed by tert1.s SETUP `PlaceC DEAD_ADV_n pADV_n mcap`;
  `efens`, DEAD_CREDO, efens.s `PlaceC DEAD_CREDO pDEAD_CREDO mcap`. chars.s 1123..1128 give all six
  `SetMCap <person> cM_V5_GET_OFF_BED1 1 freeze`.
- **Confirmed:** 2026-12-11.
- **Original behaviour and evidence:** vigmcap.dat maps cM_V5_GET_OFF_BED1 to `mcap/SPECIAL/Mv5k1` (734 frames, a man
  getting off a bed). Frames 0..2 show him lying on the bed. At frame 1 the body points 0..28 are 37.6..161 above the
  actor origin, and the lowest is point 12 at 37.58. The pelvis is at 44, and he stands about 287 tall at the clip
  end. `obj_spawn_npc_from_info` (0x613ff0) builds `special\Mv5k1` for a `PlaceC ... mcap` and creates the ai actor in
  it (ai 0x100041b0 `ai_actor_motion_obj_create_and_register_from_resource` -> `ai_actor_motion_init_from_resource`
  ai 0x10052770, start frame = the SetMCap frame). "freeze" holds that frame for good.
  `ai_body_compute_joint_positions_on_ground` (ai 0x10033f40) puts every joint at the ground height under the actor
  (`map_get_height_at_float_cb` 0x52f110) plus the clip's own height. Only the feet get the +-30 slope fit.
  `ai_obj_build_wrapper_chain` (ai 0x10054f60) adds no vertical offset. tert1 has no bier object at the pADV points,
  and the floor there is flat at 448, so in the original the bodies hang 37.6 (lowest point) to about 45 (torso)
  above it. Screenshots of the vanilla original show the same gap under DEAD_ADV_n. The
  rebuild's `HeroAnimator.Pose` + `GroundFit` follow the same rule and `CombatSystem.PoseMcap` sets
  the same clip and frame, so the rebuild drew the same gap. Credo lies on grass at 1023 near a terrace edge, with
  the same pose and the same gap.
- **Rebuild fix:** `OriginalBugFixes.FloatingBodyDrop` (list `FloatingBodies`). When `CombatSystem.PoseMcap` puts
  one of the six persons in its shipped SetMCap signature (capture cM_V5_GET_OFF_BED1, frame 1, freeze;
  `IsFloatingBody`) into the capture, it samples the held frame. It stores the lowest of the body points 0..28
  (**37.58**, point 12) as `HeroAnimator.HeldDrop`. `HeroAnimator.Pose` draws the held pose that much lower, while
  `Held` is set and the capture is the playing action. Every point moves straight down by the same amount, and the
  feet's ground fit still uses the actor's ground. On tert1's flat floor, point 12 then lies exactly on the floor
  and no body point is under it. On efens, the lowest point over its own ground is again 0.
  **Choice of amount:** the lowest body point, measured from the clip at run time, not a guess. It is the most the
  body can come down without any joint going under the floor. The body parts are billboards around the joints.
  In the renders the back and the limbs rest on the floor, with no visible clipping. The weapon points 29..34 are
  not part of the body and do not set the amount.
  **Run time only:** nothing is written anywhere. The save keeps the capture time (`McapTime`, s_ai playback),
  never the drop, and a load poses the body again from chars.s. The files, the save bytes and the person's
  position (`Mover`, the save's X/Y) are unchanged. Picking a body (Death's Recollection) and effects at its
  points use the same posed points, so they follow the body as drawn.
  **A body that gets up:** no shipped script refers to DEAD_ADV_n or DEAD_CREDO except their PlaceC lines (no
  FreezeC/UnFreezeC, Capture, MoveC or KillC). If anything ever plays another action on them, or plays the
  capture on, `PlayAction` clears `Held` and `HeldDrop`, and the person is drawn at its own height again.
- **Left alone:** HORATH (barrowin), with the same SetMCap line (chars.s 1129) on his raised slab
  (`PlaceC HORATH pHORATH_BODY mcap`, `FreezeC HORATH`). The stemple skeletons SB_SKEL_n (cM_RISE_LIKE_ZOMBIE3,
  "run") are also left alone.
- **Off switch:** `PlaySession.OriginalFloatingBodies = true`, read when a body is posed (PlaceC, level entry, load).
  Host: `--original-bodies`. Renders: `sbtool shot ... --script-fx "PlaceC <person> <point> mcap"
  --original-bodies`.
- **Tests (FloatingBodyTests):** `OB023Tert1BodiesRestOnTheFloor` and `OB023CredoRestsOnTheGround` enter the level
  with its scripts. For each body they pin the signature and the held frame's lowest point (point 12, 37.58,
  sampled straight from the clip). They check: `HeldDrop` equals it; the lowest posed body point is on the ground
  (+-0.01) as placed and when posed again; with the switch on, the same pose is 37.58 above the ground; every point
  differs only by the drop in height. They also check tert1's floor at 448. `OB023LeavesHorathOnHisSlab`: HORATH's
  drop is 0 and his pose stays 37.58 above his ground. `OB023MatchesOnlyTheShippedSignature` covers the names,
  frame, run/freeze and capture. `OB023DropEndsWithTheHeldCapture`: replaying the capture clears the drop.
  `OB023IsPoseTimeOnlyAcrossSaveAndLoad`: a tert1 save (temp folder) loaded with the fix and with the switch puts
  the bodies at 0 and 37.58 above the floor from the same files. `AuthoredCorpsePoseTests` still pass unchanged.
- **Renders** (rebuild; `sbtool shot <level> 0 0 0 --script-fx "PlaceC ..."
  --eye .. --at .. [--original-bodies]`, the hero standing at the `--at` point). DEAD_ADV_5, `tert1`, `PlaceC
  DEAD_ADV_5 pADV_5 mcap`, side `--eye 3950,2620,540 --at 3380,3160,470` and low `--eye 3850,2720,470 --at
  3380,3160,460`: before, the floor shows under the whole body; after, it lies on the floor. DEAD_ADV_3 and 4
  together, `--eye 6650,1860,560 --at 7650,1860,460`. DEAD_CREDO, `efens`, `--eye 11000,27950,1120 --at
  10450,27380,1040` and from the west `--eye 10000,27560,1110 --at 10900,27640,1030`. HORATH with the fix on,
  `barrowin`, `--eye 25350,6650,820 --at 24600,7100,720`: unchanged on his slab.

## OB-024 — The hero walks into the wall by a pillar in Mortan's temple

- **Where / description:** level `stemple`, `hcoll.dat` cell (52,32), x 13312..13567, y 8192..8447, hcoll byte offset
  0x2034. The end wall beside the pillar (feature 334, 656 high, west strip) has hcoll 1. The hero walks into it from
  the west; the cells north, east and south of it are solid.
- **Confirmed:** 2026-12-12, found in play at (13400,8337).
- **Original behaviour and evidence:** `level_finish_load_and_init` (0x58f810) inverts hcoll on a cell with a drawn
  feature: a flagged one is open. The cell opposite, (52,39), is bare with hcoll 1 and so solid. Read from the data and
  the code; not checked in the running original.
- **Rebuild fix:** cell patch `OB-024` in `OriginalBugFixes.CollisionHcoll` clears that one runtime byte, so the
  feature's own shape (StripWest) blocks. It applies only while the cell holds feature 334. A hero placed inside the
  cell (a save made there) goes to the floor west of it at the same y (`PillarHoleArrival`, from
  `PlaySession.Teleport`). Files, loaded `LevelObjects` and saves are unchanged.
- **Left alone:** the other flagged feature cells of the level (pew rows at x 45..49 and others).
- **Off switch:** `PlaySession.OriginalPillarHole = true` (read at `EnterLevel`).
- **Tests:** `PillarHoleTests`.

## OB-025 — The Giant Gauntlets of Strength give no bonus

- **Where / description:** item `ar_plt_hd_str`, sold by Hammer for 1000 after the shadow ambush. Its description
  (e_de0005) promises more strength for a lower combat rating, but wearing it changes neither.
- **Confirmed:** 2026-12-12, both the +10 strength and the -5 combat.
- **Original behaviour and evidence:** `inv_player_recalc_equipment_armour` (0x46b1e0) has the bonus, but tests the name
  only among feet pieces (body type 5); obj.dat makes the gauntlets hands armour (type 4). 116 sample saves wear them
  with effective strength = base ([stats.md](mechanics/stats.md)).
- **Rebuild fix:** `OriginalBugFixes.GiantGauntlets`, from `Armour.Compute`, adds strength +10 and combat -5 for the worn
  type-4 piece, with the original's amounts. Everything that reads effective attributes follows (damage, carry limit,
  weapon move minimums, character screen).
- **Saves:** `OriginalSave` computes the effective attributes it writes without the bonus, as the original would.
- **Off switch:** `Inventory.OriginalGiantGauntlets = true`.
- **Tests:** `StatsTests.StrengthEquipmentRaisesCarryLimit`, `OB025GauntletsBonusIsNotWrittenToTheSave`,
  `SampleSavesRecompute` (every sample save, with the bonus off).

## OB-026 — Three music tracks lie in the wrong folder and never play

- **Where / description:** `Rpg25.wav` (21 s), `Rpg29.wav` (13 s) and `Rpg32.wav` (4 s), stereo 22050 Hz like all music,
  are in `data/wavs`; every other track is in `data/wavs/music`. Nine scenes ask for them and stay silent:

| track | script line | scene |
|---|---|---|
| rpg25 | barrowex.s:50 | arriving outside the barrow |
| rpg25 | faith.s:699 | meeting Bart (`MeetBartIntro`) |
| rpg29 | barrowin.s:112 | Lord Gargos's trap (`GargosTrap`) |
| rpg29 | blood.s:551 | `DeadVampire07` |
| rpg32 | barrowin.s:290 | picking up the anvil (`PickedUpAnvil`) |
| rpg32 | misc1.s:21 | the shadows arrive (`ShadowsArrive`) |
| rpg32 | stemple.s:76 | Bishop Mortan attacks (`BishopMortanAttacks`) |
| rpg32 | talen.s:538 | `TheHeartBarth` |
| rpg32 | well.s:344 | the chimera (`SummonChimera`) |

- **Confirmed:** 2026-12-13: the three tracks play in the scenes they were meant for.
- **Original behaviour and evidence:** `snd_stream_voice_play_music_wav` (0x5a6c28) opens `<0x347a54c>\<name>`, then
  `<0x347a34c>\MUSIC\<name>`; `sys_init_data_paths` (0x6871a0) sets these to `\data\wavs\music` and `\data\wavs`, so both are
  the same folder. When the fopen fails the old track has already been stopped: silence. (Without `rpg11.wav` in
  the install the first folder is the CD's. The retail CD was not checked; it may hold the tracks.)
- **Rebuild fix:** `OriginalBugFixes.MusicFile`, from `LevelAudio.UpdateMusic`, takes exactly these three names from
  `data/wavs` when the music folder has no such file. Nothing else is searched for there; `rpg13.wav` (stemptop.s:209,
  ravint1.s:146) is not shipped anywhere and stays silent. `Rpg30.wav` is also misplaced, but no script asks for it.
- **Saves:** not involved.
- **Off switch:** `AudioSettings.OriginalMissingMusic = true`.
- **Tests:** `LevelMusicTests.OB026MisplacedTracksPlay`, `OB026NineScenesAskForThem`.

## OB-027 — Characters vanish on pitch-black floor tiles

- **Where / description:** `moon`, the ramp up to a lectern, cells (53,76) and (53,77): the hero standing there is not
  drawn at all, in the middle of a lit room. Any walkable cell with shade -128 does the same; most are at map edges and
  in cave mouths.
- **Confirmed:** 2026-12-13, found in play: characters stay faintly visible there.
- **Original behaviour and evidence:** `gfx_calc_actor_shade` (0x543acc) takes the faded shade of the character's cell
  and `gfx_draw_actor_model_parts` (0x4f9de4) returns at once when it is -128, the value of everything beyond the
  distance fade. The map paints those two cells -128. Read from the code and data; not watched in the running original.
- **Rebuild fix:** `OriginalBugFixes.CharacterCellShade`, from `LightGrid.CharacterShade`, reads a -128 cell as -112 (1/8
  brightness, the darkest shade common on walkable floors) before the distance fade, for the hero and all persons, with
  their weapons. Beyond the fade, and when an effect fades a person out, they are still not drawn. The floor itself,
  objects and all other shades are unchanged.
- **Left alone:** the dove, which is meant to vanish in the dark (emoors' `pDOVE_VANISH` is on such a cell).
- **Side effect:** persons in pitch-black cave mouths and archways are faintly visible too.
- **Saves:** not involved.
- **Off switch:** `PlaySession.OriginalBlackTiles = true`.
- **Tests:** `BlackTileTests`.

## OB-028 — The scene outside the Tower of Blood can be missed

- **Where / description:** level `blood`, blood.s `EndOFTowerOfBlood` (line 762): after Lightstealer's death the hero
  steps out of the tower, Chant says "The Vampire King is defeated..." and the party is taken to the White Moon. A hero
  who runs on from the door can leave the area before it is tested, and nothing happens.
- **Confirmed:** 2026-12-17, missed in play (the hero walked back to Shadowguard; on a second visit to the tower the
  scene came). The scene is tested every half second or second. The hero was running at speed 4 (the console's `speed`).
- **Original behaviour and evidence:** the condition is `FIVESEC && gt_BLOOD_DONE && INAREA-P-NEAR_TOWER`. `FIVESEC` is
  true in one trigger pass after more than 5000 ms (`script_update_timers_and_run_triggers` 0x58ac70). `NEAR_TOWER`
  (areas.dat) is one rectangle, x 11776..12544, y 10496..12544, right outside the door. In the rebuild a hero running
  straight out is in it for 2.5 s (0.65 s at speed 4, which the original does not have), one who cuts sharply round its
  side for about 0.6 s. Read from the code and data; not watched in the running original.
- **Rebuild fix:** `OriginalBugFixes.TowerSceneEveryHalfSecond`, applied when blood.s is parsed
  (`ScriptWorld.ApplyScriptFixes`), replaces that one `FIVESEC` by `HALFSEC`. A changed condition (a mod) is left alone;
  the area, the scene and all other triggers are unchanged. One second was measured too: at speed 4 it still missed 5 of 14
  straight runs. At speed 4 a sharp turn at the door can miss even the half-second check.
- **If it is missed anyway** (the original, or the switch off): entering the White Moon starts the ceremony by itself, and
  going back to the tower door gives the scene another chance.
- **Saves:** nothing is written; a save made after a missed scene still gets it at the tower door.
- **Off switch:** `PlaySession.OriginalTowerSceneCheck = true`.
- **Tests:** `TowerSceneTests` (runs out of the real door at several angles and timer positions, at speed 1 and 4: never
  missed with the fix, missed by the original check in some; only the shipped condition is patched).

## OB-029 — A kraken's body, even a dead one, hits on every tick

- **Where / description:** the krakens of the Deep Desert (`dune`, K1..K8). Walking close to or through a kraken's body
  gives a stream of hits, shown as "0, 0, 0, ..." when the armour absorbs them; a dead kraken does the same.
- **Confirmed:** 2026-12-29, seen in play. A dead kraken does no harm. A living one may hurt whoever comes too close, but
  not on every tick; the interval of one second is the rebuild's choice.
- **Original behaviour and evidence:** the controller's slot 4 (ai 0x1002dcf0) calls the blow (host +0xc8, 50 damage,
  game 0x45ac40) whenever the target it sees is nearer than 130, before its state logic and with no test of the kraken's
  hp. On death `ai_obj_release_sub_objs_reset` (ai 0x1000a780) deletes every creature's controllers except those of
  character type 4, the kraken, which needs its controller for the Dying state. Each blow also wears the armour. Read
  from the code; not watched in the running original.
- **Rebuild fix:** `OriginalBugFixes.KrakenBodyBlow`, asked in `ScriptWorld.TickKraken`: no body blow from a dead kraken;
  a living one hits at once and then at most once per second of play (1.5 s of the AI clock) while the hero stays within
  130. Damage, sound and range are unchanged, and so are the tentacle slams, the spit and the rings.
- **Saves:** nothing is written; the time of the last blow is not kept.
- **Off switch:** `PlaySession.OriginalKrakenContact = true`.
- **Tests:** `KrakenPlacementTests` (`ADeadKrakensBodyDoesNotHit`, `ALivingKrakensBodyHitsOnceASecond`).

## OB-030 — The hero is invisible in a scene right after a hex-stone arrival

- **Where / description:** the Palace of Souls (`wsoul1`), reached by the hex stone while pursuing Skorn: his talk
  (`SkornTauntsPlayer`) starts on arrival and the hero is not seen until it ends. Any letterboxed scene that starts
  within the few seconds after a hex-stone arrival is affected the same way.
- **Confirmed:** 2026-12-29, seen in the rebuild: the hero is missing from the scene.
- **Original behaviour and evidence:** hexstns.s hides the hero (`FX_Invisible P`, `gg_PLAYER_INVIS`); `Invis` sets
  `gg_READY_FOR_VIS` and `MakeVis` (`FIVESEC`) shows them. The trigger pass (0x58ac70) runs a vignette to its end before
  the next one is tested, so a scene that starts first holds `MakeVis` back. The hidden bit (object +0xa8, 2) survives
  the level change: 0x58eec0 stores the whole object record and 0x5c9640 / 0x545d88 copy it back. Read from the code and
  scripts; not watched in the running original.
- **Rebuild fix:** `OriginalBugFixes.ShowHeroForScene`, asked in `ScriptWorld.CmdWidescreen`: when the letterbox comes up
  while the hero is hidden and one of the two flags is set, both flags go and `FX_Visible P` runs (its usual sound, dust
  and fade-in). A hero hidden by a scene of its own has neither flag and stays hidden.
- **Saves:** nothing new is written.
- **Off switch:** `PlaySession.OriginalHexArrivalHidden = true`.
- **Tests:** `HexArrivalSceneTests`.

## OB-031 — Skorn can be killed before he gets away

- **Where / description:** Skorn has to get away alive twice: from the Dark Hex (`dhex2`) and from the Palace of Souls
  (`wsoul1`). Nothing keeps a blow from killing him first. In the Dark Hex the story then stops: `SkornLeaves` tests
  `INAREA-SKORN-NEAR_EXIT`, so `gt_PURSUE_SKORN_TO_UPPERWELL` is never set. In the Palace `SkornEscapes` runs all the same
  (`CC-` is true for a dead person), and he lies dead in the Well of Souls: no final fight.
- **Confirmed:** 2026-12-29, after killing him twice in the Palace while he fled: he tries to get away earlier and faster,
  and is seen to survive a killing blow. Without the fix he does lie dead in the well afterwards (checked in play).
- **Original behaviour and evidence:** wsoul1.s `SkornFlees` (`ONESEC`, below `hp_SKORN_WELL` = 1000 of 3750) sets
  `SetWalkType SKORN run` and then `MoveC SKORN pSKORN_EXIT`. A `MoveC` without a mode passes 0, "walk" (0x5c4130,
  0x5ca7f0); ai 0x10004730 stores it in the go-to task (+0x60 = 1, +0x64 = mode) and the task's step 0x10020470 sets the
  person's walk type from it, so he walks. dhex2.s writes `MoveC SKORN pSKORN3 run`, and there he runs. Read from the code
  and scripts; not watched in the running original.
- **Rebuild fix:** `OriginalBugFixes.SkornGetsAway`, applied when the two scripts are parsed:
  - A killing blow leaves him at 1 health (`SkornOutlivesBlow`, asked in `CombatSystem.Damage`) until he has got away from
    that level. A short letterboxed scene (`OB031_SkornSlipsAway`) follows: the camera on him, he falls to his knees and
    vanishes with the level's own effect (`FX_Teleport` / `FX_BurnPerson`), and the story flag is set. He goes on with
    1000 health from the Palace and 2000 from the Dark Hex, the two shipped thresholds. No experience is given for that blow.
  - Struck down in the Dark Hex before his allies have come, he stays up and `AmbushAtPentagram` runs as shipped.
  - Palace only: `SkornFlees` is tested every half second, below 1250 health, and his `MoveC` says `run`. Not higher than
    1250: he comes from the Dark Hex with under 2000 (1633 in one saved game), so 2000 would leave no fight.
- **Saves:** nothing new is written; `hp_SKORN_WELL` keeps its shipped value.
- **Off switch:** `PlaySession.OriginalSkornEscape = true` (before the level's script is loaded).
- **Tests:** `SkornGetsAwayTests`.

## OB-032 — Necromicron always rises on the same statue and is stuck against it

- **Where / description:** the Garden of Souls (`hadesrim`). While a statue is unburnt, Necromicron comes back each time he
  is killed, always on the first unburnt one (statue 1 until that burns), and there he hardly gets away from it.
- **Confirmed:** 2026-12-29, seen in the rebuild: he gets stuck in his statues; he now rises at random from the unlit ones.
- **Original behaviour and evidence:** hadesrim.s `NecronomDead` tests `gt_STAT_1_OK` .. `gt_STAT_7_OK` in order and does
  `PlaceC NECRONOM pS_n`. The statue's person `BKSTAT_n` stands on that same point (SETUP; `MakeInvisible`, `Lock`). `Lock`
  sets bit 0 of the ai body flags (ai 0x1000ace0), which does not take the body out of the collision test (ai 0x1001a6a0),
  and a step into a body is rejected without a slide. In the rebuild the two are pushed apart, he lands on the statue's
  west side, and with the hero across the ring he pushed against it for 22 of 25 seconds without moving. Read from the
  code and script; not watched in the running original.
- **Rebuild fix:** `OriginalBugFixes.NecromicronRisesAnywhere`, applied when hadesrim.s is parsed: the chain is replaced by a
  draw (`SWITCH RAND-8`) among the unburnt statues. `NecromicronStepsOut` (in `PlaceC`) puts him 200 units in front of the
  statue, towards the middle of the ring; the white fire stays on the statue. The rest of the scene is as shipped.
- **Saves:** the draw's helper flag is removed in the same pass; nothing new is saved.
- **Off switch:** `PlaySession.OriginalNecromicronRises = true` (before the level's script is loaded).
- **Tests:** `NecromicronRisesTests`.

## OB-033 — Skorn is hidden behind the wall when the hero meets him in the well

- **Where / description:** the Well of Souls (`wsoul`), the first scene (`FinalCombat`): the hero comes in by a gate and
  Skorn speaks to them, but the camera is still outside, behind the high wall.
- **Confirmed:** 2026-12-29, seen in the rebuild: high walls hide the scene.
- **Original behaviour and evidence:** wsoul.s `FinalCombat` has no `CamCut` / `CamPan`, so the follow camera stays as it was.
  The walls are feature cells 832 above the floor. The original's lift over terrain (0x452410) looks only at the line to
  the hero, which is clear through the gate, so Skorn should stay hidden there too. Read from the code and script; not
  watched in the running original. The rebuild does not have that lift (camera.md B5, not implemented).
- **Rebuild fix:** `OriginalBugFixes.WellSceneFromAbove`, asked by `Widescreen TRUE`: while this scene's letterbox is up the
  follow camera's pitch goal is 60 degrees instead of 26, so it looks down over the wall. `Widescreen FALSE` (or leaving
  the level) brings the usual pitch back. Direction and distance are unchanged.
- **Saves:** nothing new is written.
- **Off switch:** `PlaySession.OriginalWellSceneCamera = true`.
- **Tests:** `WellSceneCameraTests` (in by all four gates; hero and Skorn in view through the scene).
