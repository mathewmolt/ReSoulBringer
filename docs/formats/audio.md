# Audio: sound files, sound tables, music, world sounds, footsteps

Source: the original's program, `SoulbringeVC.exe` constants, the shipped
data. Readers: `Soulbringer.Formats.Audio`; import: `sbtool import audio`; runtime: `Soulbringer.Audio.LevelAudio`
(Game) over `IAudio`, MonoGame backend `MonoGameAudio` + `AudioComponent` (Platform), wired by `Host/AudioHost.cs`.

## Files

| File | What |
|---|---|
| `data/wavs/*.wav` (593) | sound effects, flat directory, mixed-case names (`IG_2.wav`, `FT_3X.wav`) |
| `data/wavs/music/*.wav` (19) | music tracks, stereo 22050 Hz, streamed |
| `data/wavs/screams/<voice>/{short,long,death}/*.wav` | pain/death screams per character voice (COuchSFXGroupList) |
| `data/wavs/vo/<language>/*.wav` | dialogue speech (stream voice 0x20081e0) |
| `data/wavs.dat` | indexed sound table (sounds the code plays by number) |
| `data/wsfx.dat` | world sound effects per level and area |
| `data/tnames.dat` | per arrival point: banner text, EAX environment, footstep surface |
| `data/eax0..6.dat` | EAX 2.0 reverb presets (15 values each; not used by the rebuild yet) |
| `data/doorsfx.dat` | door type -> door sound kind (`door_play_sound_by_type`, 0x48d634; not used yet) |

Counts (Steam release): 2380 WAVs, 14205 s, 689 MB; wavs.dat 783 entries, wsfx.dat 378, tnames.dat 262.

### WAV

Every shipped file is RIFF/WAVE PCM (tag 1), 16 bit: 569 mono 22050 Hz, 15 mono 44100, 1 mono 11025, 8 stereo
22050 at the top level, all music stereo 22050. No file has a truncated data chunk. The loaders scan chunks for
`fmt ` and `data` (`snd_channel_load_wav` 0x698eb0 for effects, loaded whole into a channel; `snd_stream_voice_open`
0x696900 for music/speech, streamed, which also accepts IMA ADPCM 0x11 — unused by the data).

**Import:** already PCM, so the import keeps WAV (lossless, loaded directly by MonoGame) and writes a canonical
44-byte-header copy to `assets/audio/<path under data/wavs, lower case>`; no OGG encode (no encoder dependency,
nothing gained for 22 kHz PCM). `assets/audio/audio.json` holds the file list (channels, rate, bits, frames) and the
three tables below, plus `Missing`: names the tables/scripts reference that are not shipped — `ig_106.wav`,
`m-f-ex1.wav`, `scaree.wav`, music `rpg13/25/29/32.wav` (and `PlayMusic 0`). The original silently plays nothing
for those (fopen fails); so does the rebuild, except for `rpg25/29/32.wav`, which are shipped one folder too high, in
`data/wavs`: OB-026 plays them from there (docs/original-bug-fixes.md). `rpg13.wav` is not shipped at all.

### wavs.dat (`SoundTable`)

Text, CRLF, one entry per line: `<index><NAME> <file> <volume> <value2> // comment`, tab separated, the decimal
index glued to the symbolic name (`4WAV_ERIVLOOP  IG_2.wav  1  0  //`). File `none` = silent slot. Volume is 1
everywhere; value2 is 0 or 700 (potion drinks; read into 0x2006fd0, use not traced). `snd_system_init` (0x67bb80)
reads it into the 32-byte name table 0x1ffdfd0; `snd_3d_request_indexed_sound` (0x5a5c9c) plays by index.

### wsfx.dat (`WorldSfxTable`)

A record count, then whitespace-separated records `<wav> <area> <level> <interval> <mode> <volume>`
(`snd_sfx_record_list_load_setup` 0x5fd3f0, `snd_sfx_record_load` 0x5fd630; CSoundFX record +0 wav, +4 area,
+8 level, +0xc interval, +0x10 mode, +0x14 volume). Records are prepended to the list (reverse file order).
`area` names an entry of the level's `areas.dat` (docs/formats: `AreaRecord`), `level` the level directory.

| mode | meaning | updater |
|---|---|---|
| 0 | looping sound placed at the **nearest point of the area** to the camera goal, repositioned every frame; (re)started for the areas whose region (terrain region under the centre of the area's first rectangle) equals the camera's region whenever the camera's region changes | `snd_sfx_list_update_region_emitters` 0x61e624, queued sound source mode 2 in `snd_queued_sound_update` 0x590ee4 |
| 1 | one-shot at a **random point of the area**; each frame (if the frame is < 100 ms) plays when `rand * interval_ms / 32768 <= frame ms`, i.e. on average once per `interval` seconds; only while the camera is in the area's region | `snd_sfx_list_update_level_sounds` 0x5848c4 → `snd_3d_start_named_sound_in_region` |
| 2 | non-positional (listener-relative), while the camera is inside the area and its region; restarted when finished but at most every 5 s; stopped when the camera leaves | `snd_sfx_list_update_region_ambient_sounds` 0x61e034 |

Volume is percent: gain = volume × 0.01 (× effects volume, below).

### tnames.dat (`PlaceSoundTable`)

Whitespace records `<key> <text id> <eax> <surface> <value3>` to end of file (`teleport_name_list_init` 0x6742f0).
When the hero arrives through teleport point `key` (level entry, door, `MoveC_1tel`), `ui_message_set_current_by_key`
(0x54c434) shows the banner text and sets the **EAX environment** (0x34fa158, 0..6: outside, narrow pass, inside,
inside large, sewers, small cave, large cave) and the **footstep surface** (0x2183758, 0..8, below). Both hold until
the next arrival — the surface is per place, not per ground cell.

## Runtime rules

### Music

Music is script-driven: `PlayMusic <file>` in the level scripts (`data/script/*.s`) and the console `music` /
`musicloop` set the pending track (0x200d40c, loop flag 0x200d50c) and start a fade (0x200d3fc). Every frame
`snd_update_stream_fade_in` (0x423f50) advances the fade by frame time × 0.02 (unit of 0x355912c taken as ms: a
50 ms fade), sets the old track's volume to (1 − fade) × 100 × music volume, and at 1.0 calls
`snd_stream_voice_play_music_wav` (0x5a6c28): `None` stops; the file is looked up in the wav directory's
`music/` (then the CD's `\MUSIC\`); missing → silence. `PlayMusic` loops never; `musicloop` loops. Level unload
fades to `none` (`level_unload_objects_to_limbo` 0x58eec0).

The stream and its request are global in the original, so a request made by a level's entry scripts (SETUP, TempSetup)
starts after the load. Rebuild: each level has its own `LevelAudio`, made after the entry scripts ran;
`ScriptWorld.SetAudio` moves the music state to it (`LevelAudio.TakeMusic`). Leaving a level and loading a world ask
for `none` before the entry scripts run (`LevelAudio.UnloadMusic`; original: the unload, 0x58eec0, and for loads
`level_unload_objects_and_models` 0x465bc0), so the track fades to silence unless the new level asks for one.
A load runs no SETUP, in the original and since 2026-12-29 in the rebuild, so a track only SETUP asks for (faith,
market, thard ...) does not start on a load. Tests: `LevelMusicTests`.

**eriv:** `ErivFerryVig` (the intro, `eriv.s`) does `PlayMusic Rpg11.wav` after Allis's first line. The prototype
host starts `Rpg11.wav` once at level start.

### Positional sound (3D)

- Positions in map units (x east, y south, height); DS3D gets them × 1/256 (one cell = 1 unit), y/z swapped.
- Each buffer: min distance 10, max distance 50 (cells), default rolloff → gain 1 within 10 cells, 10/d beyond,
  held at 0.2 past 50 cells (`snd_3d_start_named_sound` 0x5a6f40 pos3d block). Pan/HRTF by DirectSound3D from the
  listener orientation.
- Listener: midpoint of camera eye and target, camera orientation (`snd_listener_update_from_camera` 0x593a80).
- Sources sit 200 units above the ground (`map_get_height_at + 200`).
- A sound does not start if the terrain region under it differs from the current region (0x2a988b8).
- Volume: `volume × effects (0..10) × 100` permille → DirectSound attenuation by a lookup table
  (`misc_permille_table_lookup` 0x69c880; the table is built at run time). Rebuild: linear gain permille/1000.
- 64 channels (0x20083f0, 0x130 bytes each); a full table reuses a random non-playing channel.

### Footsteps

One footstep per walk/run clip end (docs/mechanics/animation.md A9): `fx_footstep_print_and_sound_if_near_camera`
(0x5335d0) — skipped beyond (11 − 2) cells of the camera goal; footprint decal on soft surfaces (not in the
rebuild); then `snd_play_footstep_at_pos_if_near` (0x534b28): culled by `gfx_pos_far_from_camera(8)`, picks
`snd_pick_footstep_sfx` (0x5a66b4) and plays it at the foot, volume 0.3. The variant (0x200d510) advances by
1..3 mod 4, so the same file never plays twice in a row. Table `g_snd_footstep_table` (0x6b8628, 4 per surface):

| surface | files |
|---|---|
| 0 generic, 2 light sand & stone | FT_3, FT_4, FT_3X, FT_4X |
| 1 gravel | FT_32, FT_33, FT_32X, FT_33X |
| 3 deep sand | FT_5, FT_6, FT_5X, FT_6X |
| 4 stone tiled | FT_24, FT_25, FT_24X, FT_25X |
| 5 wet ground | FT_11, FT_12, FT_11X, FT_12X |
| 6 wooden floor | FT_28, FT_29, FT_28X, FT_29X |
| 7 icy ground | FT_15, FT_16, FT_15X, FT_16X |
| 8 carpet | FT_26, FT_27, FT_26X, FT_27X |

### Volume settings

Options sliders 0..10, both default 10: music 0x6b86c0, effects 0x6b86bc. Rebuild: `AudioSettings`
(set from the options, kept in `options.ini`; `SB_MUSIC`/`SB_EFFECTS` 0..10 for one run; `SB_NO_AUDIO=1` disables sound).

## eriv

Arrival `ER_ALLIS_HUT_OUT`: surface 0 generic (FT_3/4), EAX 0 outside. Inside Allis's hut (`ER_ALLIS_HUT_IN`):
stone tiled, EAX inside. wsfx.dat records:

| wav | area | mode | interval | vol |
|---|---|---|---|---|
| ig_2 (river) | river1 | area loop | | 25 |
| ig_5 (lapping water) | lap | area loop | | 100 |
| ig_253 (fire) | fire | area loop | | 50 |
| ig_260 (creak) | creak | random | 10 s | 30 |
| dog1..dog5 | dog | random | 100 s each | 100 |
| ig_221 (fox) | fox | random | 15 s | 100 |
| ig_222 (owl) | owl | random | 30 s | 80 |

Script one-shots (`PlaySFXPerson IG_52.WAV` bell, `PlaySFXPosid IG_65/IG_68` anvil/forge) belong to vignettes,
not played yet.

## Rebuild design (what we keep, what differs)

- Kept: tables, region gating, area placement, falloff numbers, footstep table and variant rule, music fade.
- Area loops also start on arrival (the original only starts them on a region *change* after the first frame;
  presumably a level-entry path covers it — not traced).
- Pan is a stereo approximation of DS3D (dot product with the camera's right vector); no HRTF, no Doppler.
- Not yet: EAX reverb (`Environment` is tracked only), indexed sounds (combat/UI), speech, door sounds,
  script SFX commands.
