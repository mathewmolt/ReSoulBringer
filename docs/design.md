# Design decisions

The rebuild plays the original game from the player's own files and keeps the original's rules. This page lists the
choices that shape everything else. Single differences from the original are numbered and listed in
[original-bug-fixes.md](original-bug-fixes.md) (OB) and [new-features.md](new-features.md) (NF).

- **The original's behaviour is the specification.** Rules, numbers and timings come from the original program and its
  data files. A fault of the original is only fixed when it is listed as confirmed; everything else stays as it was.
- **Players bring their own copy of the game** (as with OpenMW for Morrowind). The project holds only its own code and
  content: never original files, nor anything converted from them.
- **Convert once, then load simple files.** An import step turns the original's pictures, sounds, texts and levels
  into ordinary formats on the player's computer: [asset-pipeline.md](asset-pipeline.md).
- **Fixes happen while loading.** The original's files and saves are never changed; corrections are applied in memory.
- **Saves use the original's own format**: [formats/savegame.md](formats/savegame.md). What the original has no place for
  goes into a separate file beside them.
- **Walking with W A S D** (NF-014) in place of clicking the ground, which still works. Speeds, turning and step heights
  are the original's. Holding the right mouse button turns the camera at the original's fixed downward angle; the wheel
  zooms (NF-020). The free cursor and the left button are for people, items and the panels. **E** does what a left click
  on the nearest thing would do (NF-015).
- **Modern display** (NF-025): a window of any size or fullscreen, 1920x1080 by default. The 3D view widens with the
  window; panels and menus are laid out in the original's 640x480 and scaled as a whole. "Retro look" (NF-030) brings
  the low resolution back.
- **Animation is kept exactly.** The original's motion-captured movements are played with its own timing, blending and
  root motion: [mechanics/animation.md](mechanics/animation.md).
- **The items' star** (NF-026): each item on the ground twinkles now and then, every 8 to 16 seconds of game time,
  instead of about every 1.5 seconds.
- **Inventory text in Cinzel**: only the inventory's texts use this font, drawn at the screen's own resolution. Menus,
  subtitles and the shop keep the original's fonts.
- **Plain C#**, with the game itself knowing nothing of MonoGame: [csharp-style.md](csharp-style.md).
