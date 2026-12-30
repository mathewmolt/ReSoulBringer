# Licence notes

ReSoulBringer is free software under the **GNU General Public License, version 3** (see `LICENSE`).

## Additional permission (GPL-3 section 7)

As an additional permission, you may link or combine this program with MonoGame (Microsoft Public License) and
with the .NET runtime and base class libraries, and distribute the result, without those components having to
be licensed under the GPL. The rest of the combined work stays under GPL-3.

## Game assets

This repository contains no assets from the original game (Soulbringer, 2000). To play, you need a legally
owned copy of the game; the program reads, and converts on your own machine, the files of that installation.
Converted assets are never committed or distributed.

## Third-party fonts and libraries

- **Cinzel** (Copyright 2020 The Cinzel Project Authors, https://github.com/NDISCOVER/Cinzel), from google/fonts
  `ofl/cinzel`, is licensed under the **SIL Open Font License 1.1**: `src/Soulbringer.Platform.MonoGame/Fonts/Cinzel/`
  (`Cinzel-Bold.ttf`, a static wght=700 instance of `Cinzel[wght].ttf` made with fonttools varLib.instancer, and `OFL.txt`). It is not covered by the GPL.
- **FontStashSharp** 1.6.2 (zlib License), NuGet package, draws it, with StbTrueTypeSharp and StbImageSharp (Unlicense)
  and Cyotek.Drawing.BitmapFont (MIT).
- **MonoGame** 3.8.5 (Ms-PL), with NVorbis (MIT).
- The ready-made downloads also hold the **.NET** runtime (MIT), **SDL 2** (zlib License) and **OpenAL Soft** (GNU LGPL
  2.0 or later, source: https://github.com/kcat/openal-soft). SDL and OpenAL are separate files beside the program, which
  you may replace with your own builds. All licence texts are in the downloads' folder `licences`.
