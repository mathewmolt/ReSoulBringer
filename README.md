# ReSoulBringer

A new engine for **Soulbringer** (2000), written in good old human-readable C# with the excellent open-source
[MonoGame](https://monogame.net) framework. It plays the original game from the original's own files, with the original's
rules, on a modern computer.

**You need your own copy of the game.** This repository holds no levels, models, pictures, sounds, texts or
programs of the original. The rebuild reads them from your installation (for example the Steam or GOG release) and
converts what it needs on your own computer. This is an independent fan project, not affiliated with or endorsed by
the owners of Soulbringer IP. Our goal is that the game could be preserved and reach a potential new audience since the 
original engine stopped working smoothly with more modern hardware.

## Status

The game can be played from the first scene to both endings. It has been played through twice by hand, and all 58
levels have been visited.

Known gaps compared with the original:

- skeletons do not come apart, and the Blood option's Gore shows no severed limbs
- women move with the men's movements
- enemies' cooldowns and attack state, and timed effects, start afresh when a game is loaded
- some script commands are simplified: [docs/mechanics/scripting-coverage.md](docs/mechanics/scripting-coverage.md)

It is developed on Linux, where both playthroughs were made. The Windows version has been set up and tried on a real
Windows computer without trouble, but not yet played through: reports are welcome. macOS has not been tried.

## What is different from the original

The rules, numbers, timing, story and voices are the original's. Everything that differs on purpose has a number:

- **NF** (new feature): an improvement or comfort the original does not have.
  Full list: [docs/new-features.md](docs/new-features.md)
- **OB** (original bug): a fault of the original that is fixed here.
  Full list, with the evidence for each: [docs/original-bug-fixes.md](docs/original-bug-fixes.md)

If it is in neither list, it is meant to be as in the original. Fixes are applied while the game runs: your original
files and saves are never changed.

### Improvements (NF)

| Now | In the original | No. |
|---|---|---|
| Walk with W A S D; clicking the ground still works | clicking only | NF-014 |
| E uses or talks to what is nearest, Q draws or puts away the weapon | mouse only; weapon drawn automatically | NF-015, 016 |
| The mouse wheel zooms | hold Z (still works) | NF-020 |
| The camera is behind you when you enter a place | it faced you, so you turned round first | NF-029 |
| Walls and trees between you and the camera fade | they hid you | NF-036 |
| Any window size, fullscreen and wide screen | fixed sizes, 4:3 | NF-025 |
| Retro look (F4) brings the coarse pixels back | | NF-030 |
| As many saves as you like, quick save and quick load | five saves | NF-013, 022 |
| World map at any time (M) | only when travelling by hex stone | NF-019 |
| Left Alt shows the names of items on the ground | | NF-003 |
| Names and explanations when you point at items and abilities | | NF-002, 038 |
| Skip a scene (Esc) or just its pauses (Space) | `.` ran a scene out (still works), Space ended the spoken line | NF-004, 027 |
| All menus work with the keyboard | mouse only | NF-021 |
| Smiths also repair what you are wearing | only what is in the backpack | NF-042 |
| The spell Spot Item marks every item in view for ten seconds | a short burst of sparks | NF-045 |
| When you die the picture turns red and stays, so you can load at once (F9) | a click, then the title screen | NF-046 |

A few change the challenge: you cannot save in the middle of a fight (NF-037), and one late enemy is back at full
health when you meet again (NF-044).

### Fixed bugs of the original (OB)

About thirty, among them:

- **Story:** scenes that could be missed or never ended, a line that never played, a person who never came back, and
  an enemy who could die before the story let him escape (OB-015, 018, 020, 028, 031)
- **World:** invisible walls, a hole in a jetty that dropped you to the sea floor, and roofs, trees, barrels and bodies
  that floated in the air (OB-001, 002, 019, 021 to 024)
- **Magic and items:** gauntlets of strength that gave none, sparks on the wrong person, an invisible bolt, and cures
  and enchantments that disturbed each other (OB-005, 006, 008, 010, 025)
- **Picture and sound:** three pieces of music that never played, characters that vanished on dark floors, and a hero
  who was hidden in his own scenes (OB-026, 027, 030, 033)

## Getting started

1. Install your own copy of Soulbringer, for example from Steam or GOG.
2. Download the file for your system from the [Releases](../../releases) page, under *Assets*, and unpack the whole
   folder anywhere. Nothing else needs to be installed.
   - Windows: the file ending in `win-x64.zip`
   - Linux: the file ending in `linux-x64.tar.gz`

   Not the "Source code" files: those are for developers and hold no ready-made game.
3. Start `ReSoulBringer`. The first time, it looks for your copy of the game, or asks you for its folder, and converts
   the files once. That takes about a minute and 2 GB of free space. After that it starts straight into the title menu.

Windows may warn about an unknown publisher at the first start: choose *More info*, then *Run anyway*. To convert the
files again or choose another copy of the game, start the program with `--setup`. `ffmpeg` is optional: it is only used
to play the opening movie.

Your saves and options are kept in the user's data folder (`~/.local/share/ReSoulBringer` on Linux), never in
the original's folder. Saves use the original's own format. The game also keeps a [log](docs/playlog.md) of what happened,
to help find faults; it stays on your computer, and `SB_PLAYLOG=0` turns it off.

### Building it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet run --project src/Soulbringer.Host               # the game, with the same first start as the download
dotnet run --project tools/sbtool -- info               # which copy of the original was found
dotnet run --project tools/sbtool -- import all         # converts to ./assets, which git ignores
python3 scripts/release.py build/release                # the downloads for Linux and Windows
```

`SB_GAME_DIR` names the original's folder if it is not found by itself. `SB_ASSETS_DIR` names another folder for the
converted files; without it, `./assets` is used if it exists, else the user's data folder.

## Controls

| Key | Does |
|---|---|
| W A S D, or click the ground | walk (Shift: run, Caps Lock: always run) |
| hold the right mouse button | turn the camera; the wheel zooms |
| E, or left click | use, talk, pick up |
| Q | draw or put away the weapon |
| 1 to 5, F | use an action slot; use the selected slot |
| Ctrl+1 to Ctrl+0 | run a combo |
| I or Tab, C, J, M, K | inventory, character, journal, map, combos |
| Left Alt | show the names of items on the ground |
| F6, F9 | quick save, quick load |
| F2 and F3, F4, F11 | brightness, retro look, fullscreen |
| Space | next line, or skip ahead in a scene |
| Esc | game menu |

## The code

About 80,000 lines of plain C#: ordinary classes, loops and conditions, names that say what things are, and comments that
say why. No `unsafe` code and no clever tricks, so that anyone who knows a little C# can open a file, follow what the game
does and change it. [MonoGame](https://monogame.net) takes care of the window, graphics, sound and input, and is kept in a
layer of its own: the rules of the game know nothing about it. The [style guide](docs/csharp-style.md) is short.

| Folder | Holds |
|---|---|
| `src/Soulbringer.Formats` | readers and writers for the original's file formats |
| `src/Soulbringer.Game` | the game itself: rules, combat, magic, people, scripts, quests; knows nothing of MonoGame |
| `src/Soulbringer.Platform.MonoGame` | drawing, sound and input |
| `src/Soulbringer.Host` | the program that starts it all |
| `tests` | the tests |
| `tools/sbtool` | import, checks and screenshots |
| `docs` | [design decisions](docs/design.md), file formats, game mechanics and the research behind them |

The rules were worked out by meticulously inspecting the original: its program, its data files and how it behaves when
played. The working material of that study is a separate project and not included here. A comment such as
`was: ui_hover_test_character (0x508c68)` gives our name for a function of the original and its address there. Pictures
that the docs name under `build/` were made on the developer's computer and are not published, as they show the original's art.

## Tests

```sh
dotnet test
```

Tests that need the original's files are skipped when no copy of the game is found, and tests that need sample saves
are skipped without those (`SB_SAVE_SAMPLES`).

## Contributing

Start with [docs/design.md](docs/design.md) and [docs/csharp-style.md](docs/csharp-style.md). **Never commit files of the
original game**, or anything converted from them: programs, data, pictures, sounds or saves.

## Licence

GNU General Public License, version 3, with an additional permission for MonoGame and .NET: see [LICENSE](LICENSE)
and [NOTICE.md](NOTICE.md). The Cinzel font has its own licence, the SIL Open Font License.

---

[♥ If you enjoy this, please buy the developer a coffee!](https://buymeacoffee.com/coldstream)
