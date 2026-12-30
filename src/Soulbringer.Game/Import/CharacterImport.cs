// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.World;

namespace Soulbringer.Import
{
    // The characters: assets/characters/<dir>/character.json + atlas.png (docs/formats/characters.md).
    public static class CharacterImport
    {
        // names: those only ("hero", "allis", a directory); empty = all.
        public static int Run(IFileSystem fs, List<string> names, ImportJob job)
        {
            List<string> dirs = names.ConvertAll(n => ResolveName(fs, n));
            if (dirs.Count == 0)
                dirs = FindCharacterDirs(fs);
            int failures = job.Each(dirs, i =>
            {
                CharacterAtlasBuilder b = BuildAsset(fs, dirs[i]);
                string outDir = AssetDir(dirs[i]);
                Directory.CreateDirectory(outDir);
                PngWriter.Write(Path.Combine(outDir, b.Asset.Atlas), b.Asset.AtlasWidth, b.Asset.AtlasHeight, b.AtlasRgba);
                b.Asset.Save(Path.Combine(outDir, "character.json"));
                if (b.Asset.MissingPages.Count > 0)
                    job.Line("{0}: missing pages {1}", dirs[i], string.Join(",", b.Asset.MissingPages));
            });
            job.Line("characters: {0} converted, {1} failed", dirs.Count - failures, failures);
            return failures == 0 ? 0 : 1;
        }

        public static string AssetDir(string dir)
        {
            return Path.Combine(LevelLoader.AssetsDir(), "characters", dir.ToLowerInvariant().Replace('/', Path.DirectorySeparatorChar));
        }

        public static CharacterAtlasBuilder BuildAsset(IFileSystem fs, string dir)
        {
            CharacterDir raw = CharacterDir.Load(fs, dir, null);
            LimbSkeleton skeleton = SkeletonFor(fs, raw.TypeOverride, raw.Name);
            CharacterDir c = CharacterDir.Load(fs, dir, skeleton);
            // Directories that are not skeleton characters (doves, wing sets) keep their file order.
            bool any = false;
            foreach (CharacterPart p in c.Parts)
            {
                if (p.Views != null)
                    any = true;
            }
            if (!any)
                c = raw;
            return CharacterAtlasBuilder.Build(c, new CharacterPageSource(fs, dir));
        }

        // Every directory holding .ty7 files (data/, data/PCStageN/PCStageN, levels/*/*/*, levels/*).
        public static List<string> FindCharacterDirs(IFileSystem fs)
        {
            List<string> result = new List<string>();
            Walk(fs, "data", 0, result);
            Walk(fs, "levels", 0, result);
            return result;
        }

        static void Walk(IFileSystem fs, string dir, int depth, List<string> result)
        {
            if (CharacterDir.IsCharacterDir(fs, dir))
                result.Add(dir);
            if (depth >= 3)
                return;
            foreach (string sub in fs.ListDirectories(dir))
                Walk(fs, dir + "/" + sub, depth + 1, result);
        }

        // Skeleton for a character: type.dat overrides the cinfo model's creature type.
        public static LimbSkeleton SkeletonFor(IFileSystem fs, int typeOverride, string model = null)
        {
            string type = new CharacterTypes(fs).Name(model, typeOverride);
            return LimbSkeleton.Parse(fs.ReadAllText("mcap/" + type + "/SET.TY8"));
        }

        // "hero" / "hero2".."hero5" / "allis", a game-relative directory, or a character directory name.
        public static string ResolveName(IFileSystem fs, string name)
        {
            string lower = name.ToLowerInvariant();
            if (lower == "hero" || lower == "hero1")
                return "data/PCStage1/PCStage1";
            if (lower.StartsWith("hero") && lower.Length == 5)
                return "data/PCStage" + lower.Substring(4) + "/PCStage" + lower.Substring(4);
            if (lower == "allis")
                return "levels/eriv/ER1/AllisHam";
            if (fs.ResolveDirectory(name) != null)
                return name.TrimEnd('/');
            foreach (string d in FindCharacterDirs(fs))
            {
                if (d.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase))
                    return d;
            }
            throw new Exception("no character directory named " + name);
        }
    }
}
