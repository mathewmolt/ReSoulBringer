// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;

namespace Soulbringer.Gallery
{
    // A decoded texture page / screen graphic of the gallery (RGBA, alpha baked in).
    public class GalleryTexture
    {
        public int Width;
        public int Height;
        public byte[] Rgba;

        public static GalleryTexture Load(IFileSystem fs, GalleryItem item, Palette palette)
        {
            GalleryTexture t = new GalleryTexture();
            if (item.Entry != null)
            {
                t.Width = item.Entry.Width;
                t.Height = item.Entry.Height;
                t.Rgba = TextureCatalog.DecodeRgba(fs, item.Entry, palette);
                return t;
            }
            if (item.PackPage < 0)
                throw new FormatException(item.Source + ": not a readable page pack");
            PagePack pack = PagePack.Read(fs.ReadAllBytes(item.Source), item.Pack16);
            t.Width = PagePack.PageSide;
            t.Height = PagePack.PageSide;
            t.Rgba = pack.DecodeRgba(item.PackPage, palette);
            return t;
        }
    }
}
