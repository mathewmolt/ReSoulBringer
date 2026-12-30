// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;

namespace Soulbringer.Gallery
{
    // A character directory built for the gallery straight from the game files: its parts packed into an atlas
    // (CharacterAtlasBuilder), its skeleton (type.dat, else cinfo model type) and the clips of that type.
    // Same steps as `sbtool import characters`, without writing anything.
    public class GalleryCharacter
    {
        public string Source;
        public string Type;                  // mcap type directory ("male", "female", "spider" ...)
        public CharacterAsset Asset;
        public byte[] AtlasRgba;
        public LimbSkeleton Skeleton;
        public List<string> Clips = new List<string>();   // "SET/name" of every .cc0/.mpb of the type
        public int DrawableParts;            // parts with at least one view

        public static string[] TypeNames(IFileSystem fs)
        {
            return TextLines.Split(fs.ReadAllText("mcap/ctypes.txt")).ToArray();
        }

        public static GalleryCharacter Load(IFileSystem fs, string dir)
        {
            GalleryCharacter g = new GalleryCharacter();
            g.Source = dir;
            CharacterDir raw = CharacterDir.Load(fs, dir, null);
            g.Type = new CharacterTypes(fs).Name(raw.Name, raw.TypeOverride);
            g.Skeleton = LimbSkeleton.Parse(fs.ReadAllText("mcap/" + g.Type + "/SET.TY8"));
            CharacterDir c = CharacterDir.Load(fs, dir, g.Skeleton);
            // Directories that are not skeleton characters (doves, wing sets) keep their file order.
            bool any = false;
            foreach (CharacterPart p in c.Parts)
            {
                if (p.Views != null)
                    any = true;
            }
            if (!any)
                c = raw;
            CharacterAtlasBuilder b = CharacterAtlasBuilder.Build(c, new CharacterPageSource(fs, dir));
            g.Asset = b.Asset;
            g.AtlasRgba = b.AtlasRgba;
            foreach (CharacterAssetPart p in g.Asset.Parts)
            {
                if (p.HasViews)
                    g.DrawableParts++;
            }
            g.Clips = ListClips(fs, g.Type);
            return g;
        }

        public static List<string> ListClips(IFileSystem fs, string type)
        {
            List<string> clips = new List<string>();
            foreach (string set in fs.ListDirectories("mcap/" + type))
            {
                foreach (string f in fs.ListFiles("mcap/" + type + "/" + set))
                {
                    string lower = f.ToLowerInvariant();
                    if (lower.EndsWith(".cc0") || lower.EndsWith(".mpb"))
                        clips.Add(set + "/" + f.Substring(0, f.Length - 4));
                }
            }
            if (string.Equals(type, "spider", StringComparison.OrdinalIgnoreCase))
            {
                clips.Add("NORM/step");
                clips.Add("NORM/bite");
                clips.Add("NORM/fall1");
            }
            return clips;
        }

        // The standing clip when the type has one (NORM/stopl), else the first clip; -1 without clips.
        public int DefaultClip()
        {
            for (int i = 0; i < Clips.Count; i++)
            {
                if (string.Equals(Clips[i], "NORM/stopl", StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return Clips.Count > 0 ? 0 : -1;
        }
    }
}
