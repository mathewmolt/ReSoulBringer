// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Gfx;

namespace Soulbringer.Gallery
{
    // One browsable asset: its kind, the group it belongs to ("global" for data/, else the level directory),
    // a display name and the game-relative source path.
    public class GalleryItem
    {
        public GalleryKind Kind;
        public string Group;
        public string Name;
        public string Source;          // .ob file, character directory, texture file or page pack file

        // Textures: a loose file (Entry) or one page of a pack (Source + PackPage, Pack16).
        public TextureEntry Entry;
        public int PackPage = -1;
        public bool Pack16;
    }
}
