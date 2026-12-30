# Lighting: terrain vertex light, point lights, interiors

Code: `Soulbringer.World.LightGrid`, `PointLight`, `LevelSetupLights`; `Render.TerrainMeshBuilder` (corner light of
feature faces), `Render.VertexLight`; drawn by `Platform.MonoGame.TerrainRenderer` / `CharacterRenderer`; current
region in `Play.PlaySession.CurrentRegion`, camera pull-in in `Camera.FollowCamera`. Tests: `LightingTests`. Shots:
`build/shots/light/{before,after}/` (eriv: `allis` = Allis's hut, `hammer` = Hammer's house, `fire` = by the hearth,
`start`, `village`), `after/fire_diff.png` (x8 difference with the lights off).

## A. The original

Terrain, objects and characters are drawn with precomputed vertex colours, not D3D lights. All their light is the per-vertex
**shade** byte of the map grid (MapCell +0x28, -128..127, docs/formats/terrain.md), looked up in the grey ramp and
drawn with MODULATE2X.

1. **Static light is baked into the map.** The map editor computes it (`map_build_vertex_light_with_shadows` 0x4dcaa0,
   `map_compute_vertex_light` 0x50ac04: average of the four `map_cell_light_a..d` of the cells around a vertex plus an
   ambient global, a sun-shadow ray march; edge cells -128) and saves it in `<map>.map`. In play it is only read.
   Interiors are dark because their shades are (eriv: Allis's hut -104..+8, Hammer's house down to -120), not because
   of any inside/outside switch.
2. **Per frame** `map_update_vis_cells_and_fade_bounds` (0x5438d0) copies the saved shades (0x348cefc) back into the
   visible cells, then the fx pool callbacks (`fx_update_frame_effects` 0x4dd420 -> `fx_update_all_pools`) add the
   point lights for this frame, then `gfx_project_visible_map_cells` (0x50f710) fades them with distance
   (atmosphere.md). A light therefore lasts one frame unless re-added.
3. **Point light** `map_add_point_light_shade` (0x5d6e1c): `diff = z - ground(x, y)`; if `diff > 0`,
   `I = trunc(I - I * diff / 1024)` (none when negative). For the 4x4 grid vertices around the light's cell (columns
   cx-1..cx+2, rows cy-1..cy+2): `shade = min(127, shade + max(0, I - (d^2 >> 11)))` (`misc_radial_falloff` 0x5437ec,
   d in world units). So intensity 32 reaches 256 units: a fire lights the vertices of its own cell and its neighbours.
   `map_add_point_light_shade_b` (0x4f8c9c) is the 3x3 variant some spell trails use.
4. **Flicker** `map_add_point_light_shade_flicker` (0x4e001c): `I + trunc(rand() * (I/4) / 32768) - I/8`, a new
   `rand()` every frame: 0x20 gives 28..35.
5. **Sources** (all intensity 0x20, flickering):
   - `AddBigFire x y` (script) -> `fx_spawn_ground_fire_at_c` (0x561468): an fx box (x-50, y-50, h+5)..(x+50, y+50, h+45),
     light at its centre (`fx_pool10k_draw_light_at_box_center` 0x4f3fc0), i.e. 25 above the ground.
   - `FX_Torch x y z` (script, 0x5beb90) and the dev command `autotorch` (`cmd_autotorch` 0x4da5a0, a torch at every
     `sconce2` model): light at (x, y, z) (`fx_pool10k_draw_flicker_light_at_entry_pos` 0x4f3eb0).
   - `FX_Lava` (`fx_spawn_particle_at_named_rect_ground` 0x518df8, timed), the light-source table entry `P`
     (a light on the player, 0x40, `fx_update_frame_effects`), spell projectiles and impacts (`*_lit_*` callbacks),
     pulsing/decaying single-cell shades (0x526ea0 / 0x527090), lightning flashes.
   Level scripts place them in their `VIG TempSetup` vignette: eriv `AddBigFire 1416 2712` (the hearth of Allis's hut),
   manorint 4 fires + 3 torches, dhex1/gthor/stemptop fires, moon/hadesrim/wsoul/newhex torches. `candel.ob` is only a
   model; there are no candle lights.
6. **What reads the grid**: ground and feature faces (each face vertex takes the light of a named cell corner, below),
   placed objects (`map_sample_vertex_light_interp` 0x41e028 at each vertex), characters (`gfx_calc_actor_shade`
   0x543acc: the faded shade of the grid vertex of their cell + the actor's +0xa9 byte). Water is not lit.
7. **Feature faces** (`map_draw_cell_feature` 0x4fb4fc): a face vertex is either a projected feature vertex with the
   light of a cell corner (`PV(k, corner)`) or a whole terrain corner record (`TV(corner)`). The corner is the
   vertex's own when it is on one; an in-cell coordinate goes to the side the shape stands on (strip east / NE / SE
   corners -> x = 256, south shapes -> y = 256, else 0). Faces are back-face culled (screen-space winding of the
   first triangle, `gfx_fill_quad_triangles_from_points_lit_cull` 0x50e870).
8. **Interiors** are cells of another `.rom` region. `game_run_frame` (0x5edbd4) sets the current region
   (0x2a988b8) every frame from the player's cell, so walking through a doorway or a teleport both switch what is
   drawn (terrain.md `.rom`), and the follow camera's eye is pulled in to the region's boundary (camera.md A6 c), so
   it looks down from inside the room. `SetInside/OutsideLightRadius` are the fade radii (atmosphere.md), not an
   interior light.

9. **Effect lights (dynamic).** There is no separate light list: a "light" is a g_fx_pool10k entry (100 bytes:
   xyz +0/+4/+8, timer +0x48, callbacks +0x4c..+0x60) or a particle whose per-frame callback calls
   `map_add_point_light_shade` at its own truncated xyz. So the light's colour is the grey shade ramp only (no RGB),
   its radius is sqrt(2048 I), it weakens with height (A3), it follows the effect because it is re-added at the
   entry's current position every frame, and it ends the frame the entry is removed. There is no cap or priority
   beyond the pool sizes (10000 entries) and the 127 clamp; overlapping lights simply add. No D3D lights are used
   for terrain/objects/characters.
   - **Flare** (0x10b, handler 0x4074c0 -> spawner `fx_pool10k_spawn_lobbed_projectile_g` 0x5b647c): the flying entry
     has +0x58 = `fx_pool10k_draw_shade_light_at_entry_pos_intensity64` (0x5b6850, `mov [esp+0xc],0x40` at 0x5b6949):
     intensity **64**, no flicker, at the flare's position, every frame of the flight. On death (ground hit; Flare has
     no actor collision) +0x60 = 0x5b6640 appends a stationary marker at the dying entry's xyz with the same +0x58
     light and +0x5c = `misc_float_timer_tick_expired` (0x47c920) on +0x48 = **1000.0** (0x5b66e4) frame-time units
     (30 ms each, i.e. 30 s); +0x44 = 20. The pool loop short-circuits +0x54 || +0x58 || +0x5c, so the marker
     still lights on the frame its timer runs out. (Its 300-unit fountain particle is 0x4f39a0, spell-fx.md.)
   - **Elemental arrows** 230..234 (Fire/Earth/Air/Spirit/Water; trails `0x5747b0`, `0x574230`, `0x573cb0`,
     `0x5731b0`, `0x573730`): intensity **0x20** at the arrow every frame while it flies (not at rest). All five
     light, not only Fire (combat-ranged.md said Fire).
   - **All callers** of `map_add_point_light_shade` / `_flicker` / `_b` (edges in the study's database; who installs each
     callback found by scanning `SoulbringeVCnoeax.exe` for the pointer; spell id from the handler table 0x3669650,
     stride 0x20, filled at 0x68f430):

     | creator | installed by / effect | light | rebuild |
     |---|---|---|---|
     | 0x4f3fc0 | AddBigFire (0x561468) | flicker 0x20 at the box centre (ground + 25), permanent | done (ScriptWorld `AddBigFire`) |
     | 0x4f3eb0 | FX_Torch, `autotorch` | flicker 0x20 at (x, y, z), permanent | done (`FX_Torch`; `autotorch` not ported) |
     | 0x4f3d70 | FX_Lava rect z (0x518df8) | flicker 0x20 at the rect centre, ground + z; timer +0x18 = 10 + trunc(rand * 10 / 32768), lit until timer - dt < 0 | done (`FX_Lava`, timed `PointLight`); its lava sparks (init 0x5195a0) not drawn |
     | 0x4dd420 table | light-source table entry "P" (0x3686760), filled by Flaming Sword 0x129 (0x40a910 -> 0x407c0c) | flicker **0x40** at the player, z = ground, once per frame before the pools | done (was a steady 64; now flickers 56..71) |
     | 0x4e6d20 | Flaming Sword sparks 0x455410 | **3x3 variant** 0x4f8c9c, intensity 2 | done (`LightGrid.Add3x3`; was the 4x4 one) |
     | 0x5b6850 | Flare head and marker | 0x40 | done (before this pass) |
     | 0x5747b0 .. 0x5731b0 | elemental arrows 230..234 | 0x20 while flying | done (before this pass) |
     | 0x572124 / 0x5726a4 / 0x5711f4 / 0x571ba4 / 0x572c24 | Secubolt 0x104 heads (Air/Earth/Spirit/Water/Fire, steered by 0x52e430..0x52e570) | 0x20 at the head every frame | done |
     | 0x575630 | Flare fountain spark death 0x4f5bd0 (fx_pool10k_alloc_at_pos) | timer 100, I = trunc(50 - abs(t - 50)), lit then t -= dt, removed below 0 | done (`ParticleSystem.PulseLights`) |
     | 0x5b5350 | Firefly 0x128 / mscroll_firefly wisps (0x402540) | 30 | done (before this pass, `LightScrollEffects`) |
     | 0x575410 | spell 0x149's straight ground-hugging missile 0x409a90 (death copy) | 0x20 | not ported: 0x149 has no rebuild handler |
     | 0x574f80 | homing orb, installed only by 0x5bdaf0 | 10 | not ported: no reference to 0x5bdaf0 in the exe (dead code) |
     | 0x5d6430, 0x5d7bf0, 0x543750 | - | - | not ported: no pointer or call reference in the exe (dead code) |

     Lightning flashes (`utilityLightningFlashes`, the scroll flash) are whole-grid shade boosts, not point lights.
     `FX_GreenFire` / `FX_BlueFire` / `FX_YellowFire` / `*Burn` / `*FireGlow` add no light: their emitters (0x52a418,
     0x529e68, 0x52a9c8) use the plain timer 0x4f3d40, not a light callback.
   - **The 3x3 variant** `map_add_point_light_shade_b` (0x4f8c9c): same height weakening, then the vertices cx..cx+2,
     cy..cy+2 (not centred: the light's own cell corner and the next two east/south) get
     max(0, I - d^2 / 512) (`misc_distance_falloff`, signed division), clamped to 127.

## B. The rebuild

- `LightGrid`: `Base` = the map's shades, `Shade` = base + lights, recomputed once per 30 ms game tick
  (`PlaySession.Tick`; **design change**: the flicker re-rolls per tick, not per rendered frame, so it does not speed
  up with the frame rate). `Add`, `AddFlicker`, `Falloff` port A3/A4 (with bounds checks the original lacks).
- `TerrainVertex.LightFrom`: terrain corners and feature faces read `Shade[LightVertex]`; objects sample the grid at
  their position; `TerrainRenderer` applies it before the fade every frame (also with the fade off).
- Feature faces take per-vertex corner light (A7). Before, every vertex of a feature used the cell's own (NW) corner,
  so a wall whose NW corner is in a dark corner of a room was dark along its whole length, or light where it should
  be dark.
- Terrain is drawn with back faces culled (A7), as the objects already were.
- Characters: with the lights on, the sprite colour is ramp(faded grid shade of their cell) x 2 (1.0 at shade 0). A pitch-black cell (-128) counts as -112 for them, so they do not vanish on it (OB-027).
- `PlaySession.CurrentRegion` follows the hero every tick; the viewer rebuilds the terrain/object meshes when it
  changes (A8). `FollowCamera.Regions` enables the pull-in.
- **Stopgap until the script engine**: `LevelSetupLights` reads the level script's `VIG TempSetup` block for
  `AddBigFire` / `FX_Torch`, taking `IF !flag` branches and skipping `IF flag` (a new game, all flags clear).
- **Effect lights** (A9): `CombatSystem.LightEffects` (Combat/CombatLights.cs) runs after each light-grid pass in
  `PlaySession.Tick` (next to the scroll lights) and adds Flare's 64 at the flying flare and then at its marker
  (`MagicProjectile.LightHeight` keeps the death z; the marker is drawn at ground + 10) until the marker's 1000 units
  run out, and 0x20 under every flying elemental arrow. Difference: the marker is removed on the tick its age
  reaches 1000 and is not lit on that tick (original: lit on its last frame), and like the fires the lights are
  re-added per 30 ms tick, not per rendered frame. Scenario shots (`sbtool shot --spell-fx/--ranged-fx`) now draw
  with the session's light grid (`TerrainViewer.BindShotLights`); `SB_NO_FX_LIGHT=1` leaves the effect lights out.
  Tests: `FlareLightTests` (constants read from the shipped exe, vertex formula, follow/marker/expiry). Shots:
  `build/flarelight/eriv_hut_flare_flight.png` (Allis's hut, flare in flight), `_nolight.png`, `_diff.png` (x8).
- **Remaining effect lights** (A9 table): Secubolt heads 0x20, Flare fountain ground pulses (0..50..0 over 100
  units), Flaming Sword's player light now flickers (0x40, was a steady 64) and its sparks use the 3x3 variant, and
  `FX_Lava rect z` adds a timed flicker light (`PointLight.Remaining`; `LightGrid.Update` lights then counts it down
  per tick). Tests: `EffectLightTests` (immediates/constants read from the shipped exe, flicker range 28..35 / 56..71,
  3x3 vertex formula, pulse curve, timed expiry, FX_Lava on barrowin's rect `a`, eriv's hearth from its own
  TempSetup vignette at its vertex). `sbtool shot --script-fx` now takes `;`-separated commands with arguments.
  Shots (`build/lights/`, `_lit` / `_nolight` (SB_NO_FX_LIGHT=1) / `_diff` x8): `manorint_torches_*` (the three
  FX_Torch lights round the brazier), `manorint_fires_*` (two AddBigFire hearths), `eriv_secubolt_*` (Secubolt heads
  in Allis's hut). Unverified against the original game (no capture).
- Console: `togglelights [on|off]`, `lights` (list), `addbigfire x y`, `fxtorch x y z`.

**Before/after** (eriv): before, the camera stayed 2048 units behind the hero outside the room (beyond the map edge
for Allis's hut), so the interior was black apart from objects, with walls seen from the wrong side; walking through
a doorway did not switch the region. After, the room is seen from inside with the original's corner light and the
hearth's flickering light (`fire_diff.png`: +1.6 mean grey over the shot, up to ~30 shade units at the hearth).

Open: no fire/torch/lava particles are drawn yet (only their light); spell 0x149's light (no handler); the actor brightness byte +0xa9; the original's 9-vertex feature ground heights (terrain.md);
no original interior capture to compare with (the top-down captures in the study's `build/maps/` are taken from
region 0 and show only the fire's particle at Allis's hut).
