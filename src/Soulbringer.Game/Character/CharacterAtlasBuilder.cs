// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Character;

namespace Soulbringer.Character
{
    // Import step: cuts every view sprite of a character out of its texture pages and packs them into one
    // RGBA atlas (shelf packing, identical crops shared), producing the CharacterAsset that describes it.
    public class CharacterAtlasBuilder
    {
        public const int AtlasWidth = 1024;
        const int Padding = 1;

        public CharacterAsset Asset;
        public byte[] AtlasRgba;

        class Crop
        {
            public int Page, X, Y, W, H;
            public int AtlasX, AtlasY;
        }

        public static CharacterAtlasBuilder Build(CharacterDir dir, CharacterPageSource pages)
        {
            CharacterAtlasBuilder b = new CharacterAtlasBuilder();
            CharacterAsset a = new CharacterAsset();
            a.Source = dir.Path;
            a.Name = dir.Name;
            a.TypeOverride = dir.TypeOverride;
            a.UpperBody = dir.Proportions.UpperBody;
            a.LeftArm = dir.Proportions.LeftArm;
            a.RightArm = dir.Proportions.RightArm;
            a.ShoulderWidthOffset = dir.Proportions.ShoulderWidthOffset;
            a.Scale = dir.Proportions.Scale;

            List<Crop> crops = new List<Crop>();
            Dictionary<string, Crop> byKey = new Dictionary<string, Crop>();
            List<KeyValuePair<CharacterAssetView, Crop>> placed = new List<KeyValuePair<CharacterAssetView, Crop>>();
            List<KeyValuePair<CharacterAssetView, TyRender>> sources = new List<KeyValuePair<CharacterAssetView, TyRender>>();
            List<CharacterPart> parts = new List<CharacterPart>(dir.Parts);
            if (dir.Wing != null)
            {
                for (int i = 0; i < 2; i++)
                {
                    string name = "wng" + i;
                    if (dir.ExtraViews.ContainsKey(name))
                    {
                        CharacterPart bone = new CharacterPart();
                        bone.Name = name;
                        bone.Views = dir.ExtraViews[name];
                        parts.Add(bone);
                    }
                }
            }
            foreach (CharacterPart p in parts)
            {
                CharacterAssetPart ap = new CharacterAssetPart();
                ap.Name = p.Name;
                ap.HasViews = p.Views != null;
                ap.Oriented = p.Views != null && p.Views.Oriented;
                ap.AxisScale = p.AxisScale;
                ap.CentreFraction = p.CentreFraction;
                a.Parts.Add(ap);
                if (p.Views == null)
                    continue;
                foreach (TyRender r in p.Views.Renders)
                {
                    CharacterAssetView v = new CharacterAssetView();
                    v.Rotation = r.Rotation;
                    v.Elevation = r.Elevation;
                    v.Page = r.Page;
                    v.PageUv = (int[])r.Uv.Clone();
                    v.OriginalUv = (int[])r.OriginalUv.Clone();
                    v.Ratio = r.Ratio;
                    v.Corner = (float[])r.Corner.Clone();
                    int x0 = Math.Min(Math.Min(r.Uv[0], r.Uv[2]), Math.Min(r.Uv[4], r.Uv[6]));
                    int x1 = Math.Max(Math.Max(r.Uv[0], r.Uv[2]), Math.Max(r.Uv[4], r.Uv[6]));
                    int y0 = Math.Min(Math.Min(r.Uv[1], r.Uv[3]), Math.Min(r.Uv[5], r.Uv[7]));
                    int y1 = Math.Max(Math.Max(r.Uv[1], r.Uv[3]), Math.Max(r.Uv[5], r.Uv[7]));
                    string key = r.Page + ":" + x0 + ":" + y0 + ":" + x1 + ":" + y1;
                    Crop c;
                    if (!byKey.TryGetValue(key, out c))
                    {
                        c = new Crop();
                        c.Page = r.Page;
                        c.X = x0;
                        c.Y = y0;
                        c.W = Math.Max(1, x1 - x0);
                        c.H = Math.Max(1, y1 - y0);
                        byKey[key] = c;
                        crops.Add(c);
                    }
                    ap.Views.Add(v);
                    placed.Add(new KeyValuePair<CharacterAssetView, Crop>(v, c));
                    sources.Add(new KeyValuePair<CharacterAssetView, TyRender>(v, r));
                }
            }

            // The skirt quad (skirt.ty9) is one more crop.
            Crop skirtCrop = null;
            int[] skirtUv = null;
            if (dir.Skirt != null)
            {
                skirtUv = dir.Skirt.NormalisedUv();
                int x0 = Math.Min(Math.Min(skirtUv[0], skirtUv[2]), Math.Min(skirtUv[4], skirtUv[6]));
                int x1 = Math.Max(Math.Max(skirtUv[0], skirtUv[2]), Math.Max(skirtUv[4], skirtUv[6]));
                int y0 = Math.Min(Math.Min(skirtUv[1], skirtUv[3]), Math.Min(skirtUv[5], skirtUv[7]));
                int y1 = Math.Max(Math.Max(skirtUv[1], skirtUv[3]), Math.Max(skirtUv[5], skirtUv[7]));
                skirtCrop = new Crop();
                skirtCrop.Page = dir.Skirt.Page;
                skirtCrop.X = x0;
                skirtCrop.Y = y0;
                skirtCrop.W = Math.Max(1, x1 - x0 + 1);
                skirtCrop.H = Math.Max(1, y1 - y0 + 1);
                crops.Add(skirtCrop);
            }

            Crop wingCrop = null;
            int[] wingUv = null;
            if (dir.Wing != null)
            {
                wingUv = dir.Wing.NormalisedUv();
                int x0 = Math.Min(Math.Min(wingUv[0], wingUv[2]), Math.Min(wingUv[4], wingUv[6]));
                int x1 = Math.Max(Math.Max(wingUv[0], wingUv[2]), Math.Max(wingUv[4], wingUv[6]));
                int y0 = Math.Min(Math.Min(wingUv[1], wingUv[3]), Math.Min(wingUv[5], wingUv[7]));
                int y1 = Math.Max(Math.Max(wingUv[1], wingUv[3]), Math.Max(wingUv[5], wingUv[7]));
                wingCrop = new Crop();
                wingCrop.Page = dir.Wing.Page;
                wingCrop.X = x0;
                wingCrop.Y = y0;
                wingCrop.W = Math.Max(1, x1 - x0 + 1);
                wingCrop.H = Math.Max(1, y1 - y0 + 1);
                crops.Add(wingCrop);
            }

            // Shelf packing, tallest first.
            List<Crop> order = new List<Crop>(crops);
            order.Sort(delegate (Crop p, Crop q) { return q.H != p.H ? q.H.CompareTo(p.H) : q.W.CompareTo(p.W); });
            int x = 0, y = 0, shelf = 0;
            foreach (Crop c in order)
            {
                if (x + c.W > AtlasWidth)
                {
                    x = 0;
                    y += shelf + Padding;
                    shelf = 0;
                }
                c.AtlasX = x;
                c.AtlasY = y;
                x += c.W + Padding;
                shelf = Math.Max(shelf, c.H);
            }
            int height = 1;
            while (height < y + shelf)
                height *= 2;
            a.AtlasWidth = AtlasWidth;
            a.AtlasHeight = height;
            b.AtlasRgba = new byte[AtlasWidth * height * 4];

            Dictionary<int, byte[]> pageCache = new Dictionary<int, byte[]>();
            foreach (Crop c in crops)
            {
                byte[] page;
                if (!pageCache.TryGetValue(c.Page, out page))
                {
                    string src;
                    page = pages.Decode(c.Page, out src);
                    pageCache[c.Page] = page;
                    if (page == null)
                        a.MissingPages.Add(c.Page.ToString());
                }
                if (page == null)
                    continue;
                for (int row = 0; row < c.H; row++)
                {
                    int sy = c.Y + row;
                    if (sy < 0 || sy >= 256)
                        continue;
                    for (int col = 0; col < c.W; col++)
                    {
                        int sx = c.X + col;
                        if (sx < 0 || sx >= 256)
                            continue;
                        int s = (sy * 256 + sx) * 4;
                        int d = ((c.AtlasY + row) * AtlasWidth + c.AtlasX + col) * 4;
                        b.AtlasRgba[d] = page[s];
                        b.AtlasRgba[d + 1] = page[s + 1];
                        b.AtlasRgba[d + 2] = page[s + 2];
                        b.AtlasRgba[d + 3] = page[s + 3];
                    }
                }
            }

            for (int i = 0; i < placed.Count; i++)
            {
                CharacterAssetView v = placed[i].Key;
                Crop c = placed[i].Value;
                TyRender r = sources[i].Value;
                v.AtlasRect = new int[] { c.AtlasX, c.AtlasY, c.W, c.H };
                v.AtlasUv = new float[8];
                for (int k = 0; k < 4; k++)
                {
                    v.AtlasUv[k * 2] = r.Uv[k * 2] - c.X + c.AtlasX;
                    v.AtlasUv[k * 2 + 1] = r.Uv[k * 2 + 1] - c.Y + c.AtlasY;
                }
                int[] o = r.OriginalUv;
                float cx = (o[0] + o[2] + o[4] + o[6]) / 4;
                float cy = (o[1] + o[3] + o[5] + o[7]) / 4;
                v.Anchor = new float[] { cx - c.X + c.AtlasX, cy - c.Y + c.AtlasY };
            }
            if (skirtCrop != null)
            {
                CharacterAssetSkirt sk = new CharacterAssetSkirt();
                sk.Shape = dir.SkirtShape != null ? dir.SkirtShape : new SkirtDat();
                sk.Page = dir.Skirt.Page;
                sk.PageUv = skirtUv;
                for (int k = 0; k < 4; k++)
                {
                    sk.AtlasUv[k * 2] = skirtUv[k * 2] - skirtCrop.X + skirtCrop.AtlasX;
                    sk.AtlasUv[k * 2 + 1] = skirtUv[k * 2 + 1] - skirtCrop.Y + skirtCrop.AtlasY;
                }
                a.Skirt = sk;
            }
            if (wingCrop != null)
            {
                CharacterAssetWing sk = new CharacterAssetWing();
                sk.Shape = dir.WingShape != null ? dir.WingShape : new WingDat();
                sk.Page = dir.Wing.Page;
                sk.PageUv = wingUv;
                for (int k = 0; k < 4; k++)
                {
                    sk.AtlasUv[k * 2] = wingUv[k * 2] - wingCrop.X + wingCrop.AtlasX;
                    sk.AtlasUv[k * 2 + 1] = wingUv[k * 2 + 1] - wingCrop.Y + wingCrop.AtlasY;
                }
                a.Wing = sk;
            }
            b.Asset = a;
            return b;
        }
    }
}
