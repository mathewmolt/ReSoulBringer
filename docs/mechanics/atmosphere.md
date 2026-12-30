# Atmosphere: black distance fade and weather

Code: `Soulbringer.Atmosphere` (`DistanceFade`, `Weather`, `WeatherControl`, `EasedValue`, `MapWindow`), drawn by
`Platform.MonoGame.TerrainRenderer` / `WaterRenderer` / `CharacterRenderer` / `SnowRenderer` / `WeatherRenderer`,
wired in `TerrainViewer` (play mode). Runtime switches: `DevOptions.FogEnabled`, `DevOptions.SnowEnabled` (console
`--togglefog`, `--togglesnow`; `lightning` forces a strike). Tests: `AtmosphereTests`, `WeatherTests`. Shots: `build/shots/atmos/{before,after}/`, `compare_*.png`, original
reference `orig_eriv_walk.png`.

Time: the original's `g_frame_dt` counts 30 ms ticks (of the 1.5x game clock, movement.md). Every "duration" a
script passes is a timer decremented by `dt / 33` per frame, so it reads as ~seconds (0.99 s).

## 1. The black distance fade ("light radius")

Not a D3D fog: it is the per-vertex light. // was: gfx_project_visible_map_cells (0x50f710),
terrain_cell_shade_distance_faded (0x50f62c)

- **Centre:** the camera look-at point **B** (`g_camera_b_cur` 0x3575f64, camera.md: hero ground + 100), **x/y only**:
  `d = hypot(x - B.x, y - B.y)`. Not the eye; height is ignored.
- **Radii:** inner `g_terrain_fade_radius_min` 0x21404f0, outer `g_terrain_fade_radius_max` 0x3556334.
  `SetRadius n` / start-up `map_set_range_for_cell_count (0x543844)`: inner = (n-3)*256, outer = (n-1)*256,
  view window = B's cell +- n cells. Start-up n = **11** on the order-table renderer (the shipped D3D path,
  terrain.md), 16 otherwise (`game_init_and_run_main_loop` 0x58a100) -> **inner 2048, outer 2560**. The eye is
  2048 behind B (camera.md), so the fade band starts about as far ahead of the hero as the camera is behind him.
  Dev keys +/- change n in 1..64 (`input_poll_debug_hotkeys` 0x58caa0).
- **Curve:** linear in the light-ramp index, per vertex:
  `shade' = shade` if d < inner; `-128` if d > outer; else `shade - round((d - inner) / (outer - inner) * (shade + 128))`
  (FISTP, round to even). The ramp index is shade' + 128 (terrain.md), so the index goes linearly to 0 = black.
  The faded value also feeds the per-vertex colour record (0x21fd804) through the ramp at 0x34fa51c.
- **MODULATE2X:** the fade happens before the ramp, so the drawn colour is texture x ramp(faded) x 2; black at the
  outer radius whatever the texture. Our additive second pass draws the same faded colour, so it adds 0 there.
- **Applies to:** terrain (ground and raised features); placed objects (their vertex light is interpolated from
  the faded per-vertex grid, `map_sample_vertex_light_interp` 0x41e028, used by `xform_draw_model_with_mouse_pick`
  0x557384 etc.), and objects whose circle (dist - bias) is beyond the outer radius are not drawn at all
  (`gfx_draw_visible_xform_models` 0x4dcf20); characters (`gfx_calc_actor_shade` 0x543acc: faded cell shade + the
  actor's +0xa9 brightness, clamped). **Water is not faded** in the original (constant colour 0x80808080, list 4);
  it is only cut to the view window, so it can show at half opacity over the black.
  Beyond the window nothing is drawn; the clear colour is black.
- **Scripts:** `SetRadius n`, `RestoreRadius`, `ChangeRadiusNotLighting n` (window only),
  `SetInsideLightRadius r t`, `SetOutsideLightRadius r t` (ease the radius to r over t, linear),
  `RestoreInside/OutsideLightRadius t` (back to the value saved by the last Set). // was:
  script_handler_world_fx_sound_commands (0x5beb90). Per frame: `map_update_vis_cells_and_fade_bounds (0x5438d0)`:
  each radius `cur += (target - cur) * min(1, (dt/33) / timer)`, timer -= dt/33; if inner >= outer then
  outer = inner + 1. Used by few levels (demo, newhex, faith, wsoul: e.g. inner 512 / outer 1024 for a dark
  vignette, 1536..2560 to brighten); eriv, caves and interiors use the default. Interiors are not darker through
  this; they differ by region (below) and their own shades.

**Rebuild:** `DistanceFade.FadeShade` per vertex every frame for the triangles within reach (8x8-cell chunks,
`TerrainRenderer.UpdateFaded`); a cell whose four corners are dark
(faded shades add up to -507 or less, `map_draw_visible_cells_and_objects` 0x50cf60) is skipped, and object triangles
wholly beyond the outer radius. Until 2026-12-14 every triangle black at its three vertices was skipped, which left
holes inside lit rooms (moon's railing piece at (52,76)). Objects get the fade at
their own vertices (the original interpolates the faded grid at the vertex: same result up to the
interpolation). Character sprites are lit from the grid vertex of their cell (faded, through the ramp, x2; lighting.md B);
with the lights off they are multiplied by the linear factor `1 - t` at the skeleton centre. **Design deviation:** water is faded with the same factor (kept
consistent with the terrain under it instead of the original's half-bright water over black).

## 2. Weather: snow, rain, hail, mist, sand, lightning

// was: fx_weather_update (0x49bd50), called per frame from `fx_update_all_pools` (0x4dfc10). Five channels, each
{current, target, timer, carry}: 1 snow (0x209345c), 2 rain (0x209346c), 3 hail (0x209347c), 4 mist (0x209348c),
5 sand (0x209349c), plus a wind vector. Rebuild: `Weather` (all five, wind, lightning), `SnowRenderer` (snow),
`WeatherRenderer` (the rest), `LevelAudio.UpdateWeather` (the ambient loop).

**Enable:** `0x2093450 = SetWeather byte[region]` where region = current region (0x2a988b8, `.rom`); spawning
only happens when that byte is 1. `UpdateWeather` sets region 0 (outdoors) = 1 and the rest 0
(`misc_reset_8_bytes_flag` 0x67d0f0); `SetWeather b0..b7` sets them all (many levels: all 0). That is the indoor
suppression. `fx_update_all_pools` steps the pool **before** `fx_weather_update`, with the previous frame's byte:
- byte 0: pool entries with +0x40 = 0xff (every weather particle, snow included) are skipped, so they **freeze**,
  and `fx_render_particles_and_weapon_trails` (0x4def90) does not draw them. Back outdoors they carry on.
- byte 2 (only spell 0x10d sets it): they move and draw but nothing spawns.
- byte 1: move, draw, spawn.
New entries have +0x35 = 1 and skip their first pool pass. Callback order per entry: +0x50 move,
`map_is_pos_out_of_bounds`, +0x54 / +0x58 / +0x5c (any nonzero kills), +0x60 on death.

**FPS gate:** particles of every channel spawn only if `0x6b83c8 > 10` (frames per second of the last frame,
`sys_update_frame_timing` 0x589de0; default 20.0 from `misc_init_defaults`). The fraction is carried either way.
Rebuild: `Weather.FramesPerSecond`, set by `TerrainViewer` from the real frame time (the fixed 60 in scripted runs).

**Channel ease (all five):** `if timer > 0 && cur != target: f = min(1, (dt/33) / timer); cur += (target - cur) * f;
timer -= dt/33; else cur = target`. Spawn count per frame `n = dt * k * cur * R^2 + carry` with R = 11 (0x6b8140),
k = 0.01 (snow, rain, hail, mist) or 0.002 (sand); the integer part spawns, the fraction is carried.

**Script cues** (level tables in the exe):

| command | table | address |
|---|---|---|
| `CueSnow level t` | 0, 0.1, 0.5, 1, 1.5, 2 | `preset_e` 0x55fd08 |
| `CueRain level t` | 0, 0.5, 1, 2, 4, 8 | `preset_d` 0x55fc28 |
| `CueHail level t` | 0, 0.5, 1, 2, 4, 8 | `preset_c` 0x55fb48 |
| `CueMist level t` | 0, 0.25, 0.5, 1, 3, 6 | `preset_b` 0x55f9d8 |
| `CueSand level t` | 0, 0.5, 1, 2, 4, 8 | `preset` 0x55f8f8 |

`CueWind level angle t` -> speed {0,5,10,20,30,50}[level] units/tick towards `angle` degrees,
vector `(r cos(a - 90deg), r sin(a - 90deg))`: 90 = +x (east), 180 = +y (south); eased over t
(`misc_set_polar_vector` 0x4c5f3c, `misc_move_vec_ease_update` 0x560210, which also sets |wind| at 0x20934c0 /
0x20934c8 and the sand hover height 6 |wind| at 0x20934c4). The wind ease is the last step of `fx_weather_update`.

**Which levels:** every level's TempSetup sets `gd_WEATHER_TYPE` / `gd_WIND_TYPE` and runs `CueWeather` (common.s
468): all channels 0, `RunS WeatherControl`, `UpdateWeather`. `WeatherControl` (common.s 486), re-run on TENSEC:
type 0 snow; 1 none; 2 rain, `CueRain 0..4` at gentle wind or `1..5` at high wind (only level 5 reaches the
thunderstorm); 3 mist from a `RAND-16` table; 4 `CueSand 5 0`. Rain: rainbow and hadesrim (type 2, wind 1: no
storm), demo, and after Andrus's death (`AndrusWeather`) eriv, jake, market, emoors, southsq, nforest and faith
(wind 2: storms possible). Mist: efens, tortoise (type 3), rockpass. Sand: dune (type 4). Hail: no level; only
the `CueHail 0 0` in `CueWeather`.

**eriv:** at load (`eriv.s`) `AndrusWeather` sets gd_WEATHER_TYPE 0 (snow; 2 = rain after Andrus is dead),
gd_WIND_TYPE 1, then `CueWeather`. Gentle wind -> `CueSnow {0,1,1,2,2,2,3,3}[rand 8] 5`, wind
`CueWind` from the "variable northwesterly" table (4/16 calm, then level 1..4 at 90..180 deg, over 5).
The ferry vignette also does `CueSnow 4 50`.

**Save:** the original saves none of this: no channel, wind or region byte, and the effect pool is emptied on
load. What persists is `gd_WEATHER_TYPE` / `gd_WIND_TYPE`; the level's TempSetup cues the weather again on entry
(a new random pick). The rebuild does the same (`WeatherTests.SaveAndLoadCueTheWeatherAgainFromTheLevelScript`).

### Snow (channel 1)

- x, y = B +- R*256 (uniform, `rand * R*512 / 32768`), z = B.z + **1500**.
- velocity: x/y = the wind, re-copied every tick (`fx_particle_integrate_global_drift` 0x5678f0; the spawn's
  random vx/vy are overwritten), z = **-5 units/tick** (167 u/s; 9 s from spawn height to the ground).
- size (half-size of the billboard, world units) = 10 + rand*10/32768 = **10..19**.
- sprite: 16 frames, `frame += 0.5 * dt` wrapping at 16 (`misc_accum_wrap_by_period` 0x4f6ef0), records at
  0x2b91180 = page **0x44 (tpage68)**, 24x24 texels on a 32-texel grid: frames 0..7 at v 4..28, 8..15 at v 36..60
  (`map_edit_tile_uv_tables_init` 0x685c60). The page is a glow page (black background): drawn additive.
- each tick x/y are wrapped into the view window (`map_wrap_xy_into_vis_cell_window` 0x5686e0), so flakes follow
  the camera.
- dies when `(int)(z - ground(x, y)) < 0` (`fx_pool10k_cb54_hit_check_ground` 0x4f8610) and leaves a ground mark
  of the same frame, half-size 1.5 x size, whose four sides move in by 1/7 unit per tick until it closes
  (`0x567980`, `misc_drift_rect_step_exited` 0x568650): 7 x 1.5 x size ticks (~3..6 s). Pool limit 10000.
- billboard: screen-aligned square of half-size `size` at the flake (`gfx_draw_billboard_sprite` 0x5d84cc).

### Rain (channel 2)

`fx_pool10k_spawn_particle` (0x5bd200) flags 0x160: +0x60 = rain mark 0x52db70, +0x5c = window wrap 0x5686e0,
+0x4c = oriented draw. Its "lifetime" argument is the sprite size (+0x44).
- drop: x, y as snow, z = B.z + 1500, vz = **-25**/tick, size = trunc(rand*5/32768) + **22** (22..26); x/y velocity
  = the wind every tick (0x5678f0); dies on the same ground test as snow.
- sprite record 0x2b913c0: page 0x44 (68), texels (0, 96)-(32, 128), a streak.
- drawn by 0x5677b0: `gfx_draw_billboard_sprite_oriented` (0x4deb5c) along ((vx + wind.x) * 10, vz * 10,
  (vy + wind.y) * 10): the texture's "down" lies along the projected direction, corners at distance `size` from the
  centre (a square of side size * sqrt 2).
- landing (0x52db70): a splash at (trunc x, trunc y, ground + 1), size trunc(size * 0.5) (11..13), record 0x2b913e4
  = page 68 (32, 96)-(64, 128); its timer +0x48 = 1 drops 1 per tick (0x5753e0), so it shows for 2 ticks. Drawn by
  0x4f5a90 with zero velocity: the oriented draw then points up, so the splash is upside down.

**Ambient loop:** `snd_update_speed_sound_or_clear_message` (0x593c80), every frame from `game_run_frame`: with the
region byte != 0, `snd_update_speed_sound` (0x5a1680) plays **rain.wav** (wavs.dat line 23) while the rain channel
is non-zero, else **wind.wav** (line 28), looped, queued as kind 5 (`snd_queued_sound_update` 0x590ee4: follows the
camera). Volume = `misc_speed_ease_out_factor` (0x5a1890) 0.5 (1 - (1 - x)^2) with x = clamp(rain * 0.125) or
clamp(|wind| / 60), times the effects volume. Region byte 0 stops the loop by name. Rebuild:
`Weather.AmbienceRaining/AmbienceVolume`, `LevelAudio.UpdateWeather` (from `AudioComponent`).

### Lightning (with rain)

Before the rain ease: if rain current > **7** (so only `CueRain 5`, density 8), ONESEC is set (0x6b8518, raised by
`script_update_timers_and_run_triggers` 0x58ac70 after 1000 ms) and trunc(rand*8/32768) == 1, call
`fx_lightning_random_flash_or_strike` (0x566410):
- 2 in 3: if a second roll (1 in 2) is non-zero, every visible cell's shade += 10 (capped 0x7f); nothing else.
- 1 in 3, the strike: every visible cell's shade = 0x7f; a point at B + rand*(R*0x138)/32768 - R*0x9c in x and y;
  an 11-point bolt straight down from ground + 2000 to the ground, inner points jittered x/y +-128 and z -100..+155;
  sparks every 60 units along each segment, velocity 0.01 x segment, variant 0x20941bc + rand8 * 0x24 (page 87, the
  mine-cart arc sprites), size 40, timer 5, +0x50 a no-op; sound 0x12 (WAV_LIGHTNING) at the point through
  `snd_3d_request_indexed_sound_at_ground`.

So at density 8 about one strike every 24 s and one brightening every 24 s. The flash lasts until the cell shades
are rebuilt (the next light pass). Rebuild: `Weather.Lightning/Strike`, `LightningStrike.WeatherBolt`,
`Weather.ApplyLightning` (shades, `PlaySession.Strikes`, `PlaySession.Sounds`); the bolt is drawn by the mine-cart
spark path (`DoveRenderer.DrawStrikes`). Dev console `lightning` forces one strike (rebuild tool).

### Hail (channel 3)

Flags 0x840: +0x60 = hail hop 0x567bd0, +0x5c = wrap.
- stone: x, y as snow, z = B.z + 1500, vz = **-50**/tick, size **12**, record 0x2b916fc = page 68
  (224, 64)-(256, 96); x/y velocity = the wind. Drawn as a plain billboard (0x47c5f0 -> 0x5d84cc, half-side = size;
  the projected y points up, so the texture is upside down).
- landing (0x567bd0): a hop from (x, y, ground + 1): vx, vy = trunc(rand*20/32768) - 10, vz = trunc(rand*5/32768),
  acceleration z = -2, timer = rand256 + 64, flags 3 (+0x54 = bounce 0x568de0, +0x5c = timer 0x47c920). On ground
  contact the bounce sets vz *= -0.5 and z = ground - d, and kills the hop when vz < 10; so every hop dies on its
  first landing (vz <= 4 going up).

### Mist (channel 4)

`fx_spawn_ambient_particle_in_air` (0x49d160):
- at a random point of the view window, z = ground + rand*1500/32768; vz = trunc(rand*trunc(2|w|)/32768) - |w|;
  timer 33, size 3, width (+0x28) 20, length (+0x2c) 1.5, record 0x2b91864 = page 71 (202, 145)-(206, 157).
- move 0x5626b0: x/y velocity = 0.25 x wind, position += velocity; ground test 0x4f8610; window wrap 0x5686e0 in
  the +0x58 slot; timer 0x47c920.
- drawn as a streak (0x562820 -> `gfx_draw_segment_quad_lit` 0x56290c): the velocity raised to at least length 20
  (`math_vec3_set_min_length` 0x552c08), times the length 1.5, from the particle; half-width 10 units, the quad's
  ends 7.07 past both points. A zero velocity becomes NaN there: in calm air mist is not visible.

### Sand (channel 5)

`fx_pool10k_spawn_ground_particle_near_camera` (0x49da90):
- on the ground at a random window point; timer 400, size 5, width 20, length 1.5; record
  0x2b91918 + 0x34fa100 * 0x24 = page 71 (147 + 7n, 145)-(152 + 7n, 150) (0x34fa100 cycles with the console
  `mdrop`; 0 at start).
- slide (0x565430): position += velocity * dt; velocity += (wind / 3 - velocity) * 0.01 per frame; z <= ground
  -> z = ground; above the ground and trunc(rand*100/32768) < dt -> hover.
- hover (0x564d20): position += velocity * dt (z too); below the ground -> z = ground, vz = 0, back to slide;
  x/y velocity += (wind - v) * 0.01, vz += (6|w| - (z - ground)) * 0.01, then all * 0.99.
- window wrap keeping the height above the ground (0x562c30); drawn as a streak like mist.

Rebuild per-frame blends are applied per 30 ms tick (k = min(1, 0.01 * ticks), damping 0.99^ticks).

Shots (headless, scripted, `script Cue... ;script UpdateWeather` through `--console @...`):
`build/shots/weather/rain/` (rainbow, CueRain 4), `hail/` (rainbow, CueHail 5), `mist/` (efens, CueWind 3 45,
CueMist 5), `sand/` (dune, CueWind 3 90, CueSand 5), `lightning/` (emoors, CueRain 5 and `lightning`; the bolt in
`play_014.png`).

## Gaps

- Weather particles are not killed by `map_is_pos_out_of_bounds` (they are wrapped into the window every tick, so
  only a window at the map edge could differ).
- The snow flake's +0x35 "fresh" pass skip is ported for the new channels but not for snow.
- The lightning flash lasts until the next `LightGrid` rebuild (one 30 ms tick), not traced against the
  original's frame order; a headless shot rarely catches it.
- Ground marks are drawn as squares at the ground height of their corners; the original drapes them over
  the terrain cell edges (`misc_record36_emit_terrain_edge_split_at_cell`). Rebuild: each corner's height is
  clamped to the landing height +- the mark's half-width (`SnowSplat.CornerHeight`). The ground function
  includes features (buildings, jetty, walls), so a mark landing next to a wall used to put one or two corners
  on the wall top and draw a long thin vertical sliver. Within the clamp (all flat/gentle ground) corners are unchanged.
  Flakes have no wall collision (original and rebuild): they only die on the ground test, are always square
  billboards, and a mark on a roof is anchored at the roof height. Shots: `build/shots/snowwall_{before,after}/`,
  `build/shots/snowwall_compare.png` (Allis's hut wall, eriv).
- Snow sprites are not faded (the original's `gfx_emit_textured_quad` colour for them is not traced). The other
  channels follow the NF-012 cutoff below; snow does not.
- Region for the weather gate = the hero's region; 0x2a988b8 is "current region" (likely the camera/hero's), unconfirmed.
- WeatherControl's vignette condition `(TENSEC || ...) && gd_WEATHER_TYPE` is read as "runs every 10 s"; with
  type 0 that condition may be false in the original script engine, which would leave eriv at the CueSnow 4
  (density 1.5) of the intro. To check against the script engine (R-scripts) or a capture.
- Levels entered directly (Host `<level>` without a save) have no `common.s` (loaded by eriv's setup.s), so
  `CueWeather` is missing there and the weather stays off; the shots run `script UpdateWeather` by hand.

## Additive effects and Alt item tags (2026-10-25)

The rebuild (NF-012) applies `DistanceFade.Visible` before submitting GlowFountain/portal sparks,
hex dust, Carran particles, spell/projectile sprites, ground-item twinkles and the mine-cart / obelisk
lightning sparks (DoveRenderer strikes, added 2026-11-03). Their ground-plane
centre must be strictly inside the current outer radius about camera target B; height and sprite
size do not extend the cutoff. Inside, plain additive sprites keep their original brightness.
Alt item tags use the same cutoff at the item's bounding-box centre, before creating a label
or click target. Disabling fog disables these gates too.

Source distinction: original `fx_render_particles_and_weapon_trails` (0x4def90) rejects pool10k
centres on/outside the rectangular visible-cell bounds (0x35376ec..0x35376f8).
`gfx_draw_record_billboard_frame_plain` (0x47c5f0) calls `gfx_draw_billboard_sprite` (0x5d84cc)
without distance colour modulation; this path does **not** establish a radial alpha fade.
The circular outer-radius gate here is a choice of the rebuild, for even visibility in mist;
it is not a claim that the original plain-particle rectangle was circular. Existing terrain
radii still come from `map_set_range_for_cell_count` (0x543844): `(cells-3)*256` and `(cells-1)*256.
