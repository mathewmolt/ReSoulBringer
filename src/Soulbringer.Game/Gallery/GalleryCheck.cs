// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;

namespace Soulbringer.Gallery
{
    // Loads every gallery entry the way the viewer does (and each character's default clip) and counts
    // results. A failure is an exception while loading; missing texture pages are counted separately
    // (the game shows those faces with whatever the slot holds).
    public class GalleryCheck
    {
        public int Models, Characters, Textures;
        public int ModelTriangles, CharacterParts, Clips;
        public int ModelsMissingPages;
        public List<string> Failures = new List<string>();
        public List<string> Warnings = new List<string>();
        public Dictionary<string, int> PerGroup = new Dictionary<string, int>();

        public static GalleryCheck Run(IFileSystem fs)
        {
            GalleryCheck r = new GalleryCheck();
            Palette palette = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
            List<GalleryItem> items = GalleryCatalog.Scan(fs);
            Dictionary<string, bool> clipChecked = new Dictionary<string, bool>();
            foreach (GalleryItem it in items)
            {
                int n;
                r.PerGroup.TryGetValue(it.Group, out n);
                r.PerGroup[it.Group] = n + 1;
                try
                {
                    if (it.Kind == GalleryKind.Model)
                    {
                        GalleryModel m = GalleryModel.Load(fs, it.Source);
                        r.Models++;
                        r.ModelTriangles += m.TriangleCount();
                        if (m.MissingPages.Count > 0)
                        {
                            r.ModelsMissingPages++;
                            r.Warnings.Add(it.Source + ": no texture page " + string.Join(",", m.MissingPages));
                        }
                    }
                    else if (it.Kind == GalleryKind.Character)
                    {
                        GalleryCharacter c = GalleryCharacter.Load(fs, it.Source);
                        r.Characters++;
                        r.CharacterParts += c.DrawableParts;
                        if (c.Asset.MissingPages.Count > 0)
                            r.Warnings.Add(it.Source + ": no texture page " + string.Join(",", c.Asset.MissingPages));
                        // Every clip of each skeleton type once, through the same animator the viewer uses.
                        if (!clipChecked.ContainsKey(c.Type))
                        {
                            clipChecked[c.Type] = true;
                            foreach (string clip in c.Clips)
                            {
                                try
                                {
                                    GalleryAnimator a = new GalleryAnimator(fs, c.Type, c.Skeleton, clip);
                                    a.Step(a.FrameCount() / 2);
                                    a.Points();
                                    r.Clips++;
                                }
                                catch (Exception e)
                                {
                                    r.Failures.Add("mcap/" + c.Type + "/" + clip + ": " + e.Message);
                                }
                            }
                        }
                    }
                    else
                    {
                        GalleryTexture.Load(fs, it, palette);
                        r.Textures++;
                    }
                }
                catch (Exception e)
                {
                    r.Failures.Add(it.Source + (it.PackPage >= 0 ? "#" + it.PackPage : "") + ": " + e.Message);
                }
            }
            return r;
        }
    }
}
