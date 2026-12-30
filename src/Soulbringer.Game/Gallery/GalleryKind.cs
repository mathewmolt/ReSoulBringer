// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Gallery
{
    // What a gallery entry shows.
    public enum GalleryKind
    {
        Model = 0,       // .ob model
        Character = 1,   // a directory of .ty7/.ty9 parts, posed on its mocap skeleton
        Texture = 2      // a texture page / screen graphic, loose or from a page pack
    }
}
