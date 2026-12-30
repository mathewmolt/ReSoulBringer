# Asset pipeline: convert once, load simple formats

Decision (2026-10-21): simplify wherever possible. Instead of the engine parsing the original's raw data
at run time, an **import step** converts the user's installed game files into simple, standard formats once,
into a local asset folder (never committed or shipped). The engine and tools then load only those.

| Original | Converted to | Notes |
|---|---|---|
| texture pages, palettes, alpha tables, fonts, menu/HUD/screen graphics | PNG (RGBA, alpha baked in), font atlas PNG + JSON metrics | menus, HUD, inventory and screens become ordinary images |
| `.ob` models | glTF (or OBJ+MTL) | Blender-viewable |
| `.ty7/.ty9` character part sheets | PNG atlases + JSON (parts, views, offsets) | billboard view selection stays engine logic |
| sounds, music | WAV / OGG | |
| text tables (`.uni/.ppu`) | UTF-8 JSON per language | |
| level tables, global `.dat` tables, scripts | JSON (scripts: parsed AST or kept as text) | readable and diffable |
| terrain `.map/.hed/.rom/.spt/.spg` | JSON + PNG layers, or a compact binary of our own | only where a simple form fits |
| saves | read directly (import of original saves) | |

Rules:
- Every format still gets a spec in `docs/formats/` and a reader in `Soulbringer.Formats`; the reader is used by
  the importer (`sbtool import` → `assets/`), not by the game at run time.
- Prefer the simple format; keep reading raw data at run time only where conversion loses something the game
  needs or costs more than it saves, and say why in the format doc.
- The import is deterministic and re-runnable; `assets/` and any converted output are gitignored.
- Modding works on the converted files (an overlay directory over `assets/`).

## Who runs the import

The converters are in `src/Soulbringer.Game/Import/`; `AssetImport` runs them all and writes `import.json` last, so a
folder without that stamp, or with an older `Version`, is not complete. Raise `AssetImport.Version` whenever a converted
format changes: players' files are then converted again at the next start.

- Players: the setup window (`SetupWindow`) at the first start, into `assets/` in the user's data folder, with
  `import.log` beside the files. `--setup` opens it again.
- Developers: `sbtool import all` into `./assets`, or one part, e.g. `sbtool import dialogue`.
