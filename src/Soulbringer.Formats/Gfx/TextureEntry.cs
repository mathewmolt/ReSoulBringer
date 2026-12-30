// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Gfx
{
    // What a loose graphics file is, decided by its extension and size.
    public enum TextureKind
    {
        Page8,        // 256x256 palette indices (.bin, 65536 bytes)
        Page16,       // 256x256 A1R5G5B5 (.b16, 131072 bytes)
        Screen8,      // 640x400 palette indices (UI.BIN, UI2.BIN, 256000 bytes): HUD layouts
        Tile8,        // 64x64 palette indices (BACK*.BIN, 4096 bytes)
        Cursor8       // 16x16 palette indices (MOUSE.BIN, 256 bytes)
    }

    // One convertible graphics file of the install.
    public class TextureEntry
    {
        public string Name;          // output name: game-relative path below data/, lower case, no extension
        public string SourcePath;    // game-relative path of the file that is decoded
        public string OtherPath;     // the 8-bit twin of a .b16 (null when none); not converted
        public TextureKind Kind;
        public int Width;
        public int Height;
    }
}
