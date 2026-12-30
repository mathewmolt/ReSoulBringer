// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Model;
using Soulbringer.World;

namespace Soulbringer.Tools
{
    // sbtool commands for .ob models and .col collision shapes.
    //   sbtool validate models | validate col
    //   sbtool import models [dir ...]     -> assets/models/<dir>/<name>.gltf  (dir "data" = global models)
    //   sbtool import col [dir ...]        -> assets/collision/<dir>/<name>.json
    public static class ModelTool
    {
        // Directories (relative to the game dir) that hold files with the extension; "data" plus every level dir.
        static List<string> SourceDirs(IFileSystem fs, string extension)
        {
            List<string> dirs = new List<string>();
            dirs.Add("data");
            foreach (string d in fs.ListDirectories("levels"))
                dirs.Add("levels/" + d);
            List<string> result = new List<string>();
            foreach (string d in dirs)
            {
                foreach (string name in fs.ListFiles(d))
                {
                    if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Add(d);
                        break;
                    }
                }
            }
            return result;
        }

        static string ShortDir(string dir)
        {
            return dir.StartsWith("levels/") ? dir.Substring(7).ToLowerInvariant() : dir;
        }

        public static int ValidateModels(IFileSystem fs)
        {
            int files = 0;
            int failures = 0;
            long verts = 0, tris = 0, quads = 0, objects = 0;
            foreach (string dir in SourceDirs(fs, ".ob"))
            {
                foreach (string name in fs.ListFiles(dir))
                {
                    if (!name.EndsWith(".ob", StringComparison.OrdinalIgnoreCase))
                        continue;
                    files++;
                    try
                    {
                        ObModel m = ObModel.Parse(fs.ReadAllText(dir + "/" + name), dir + "/" + name);
                        string problem = m.Validate();
                        if (problem != null)
                            throw new FormatException(problem);
                        verts += m.Vertices.Length;
                        tris += m.Triangles.Length;
                        quads += m.Quads.Length;
                        objects += m.Objects.Length;
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine("{0}/{1}: FAILED: {2}", dir, name, e.Message);
                        failures++;
                    }
                }
            }
            Console.WriteLine("models {0}, objects {1}, vertices {2}, triangles {3}, quads {4}, failures {5}", files, objects, verts, tris, quads, failures);
            return failures == 0 ? 0 : 1;
        }

        public static int ValidateCol(IFileSystem fs)
        {
            int files = 0;
            int failures = 0;
            long rects = 0, polys = 0, circles = 0;
            foreach (string dir in SourceDirs(fs, ".col"))
            {
                foreach (string name in fs.ListFiles(dir))
                {
                    if (!name.EndsWith(".col", StringComparison.OrdinalIgnoreCase))
                        continue;
                    files++;
                    try
                    {
                        ColFile c = ColFile.Parse(fs.ReadAllText(dir + "/" + name), dir + "/" + name);
                        rects += c.Rects.Length;
                        polys += c.Polygons.Length;
                        circles += c.Circles.Length;
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine("{0}/{1}: FAILED: {2}", dir, name, e.Message);
                        failures++;
                    }
                }
            }
            Console.WriteLine("col files {0}, rects {1}, polygons {2}, circles {3}, failures {4}", files, rects, polys, circles, failures);
            return failures == 0 ? 0 : 1;
        }

        // Texture id -> page PNG, as the game fills its slots: gfx_tex_load_tpage_range (0x4c45c0) loads tpageN
        // into id N at start-up, then the level's page pack (bins.bin) overwrites the ids it holds. Level models use
        // the level's pack page when there is one, else the global tpage; data/ models use the global tpages
        // (all their ids, 60..64, are outside the level packs). Needs `import terrain` and `import textures` first.
        static string[] PageUris(string assets, string levelDir)
        {
            string[] uris = new string[256];
            for (int id = 0; id < 256; id++)
            {
                string packPage = "page_" + id.ToString("D2") + ".png";
                if (levelDir != null && File.Exists(Path.Combine(assets, "levels", levelDir, "pages", packPage)))
                    uris[id] = "../../levels/" + levelDir + "/pages/" + packPage;
                else
                    uris[id] = "../../textures/tpage" + id + ".png";
            }
            return uris;
        }

        public static int ImportModels(IFileSystem fs, string[] args)
        {
            string assets = LevelLoader.AssetsDir();
            int failures = 0;
            int written = 0;
            foreach (string dir in SourceDirs(fs, ".ob"))
            {
                if (!Wanted(args, dir))
                    continue;
                string shortDir = ShortDir(dir);
                string[] pageUris = PageUris(assets, dir == "data" ? null : shortDir);
                foreach (string name in fs.ListFiles(dir))
                {
                    if (!name.EndsWith(".ob", StringComparison.OrdinalIgnoreCase))
                        continue;
                    try
                    {
                        ObModel m = ObModel.Parse(fs.ReadAllText(dir + "/" + name), dir + "/" + name);
                        string baseName = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
                        GltfWriter.Write(m, Path.Combine(assets, "models", shortDir, baseName + ".gltf"), pageUris);
                        written++;
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine("{0}/{1}: FAILED: {2}", dir, name, e.Message);
                        failures++;
                    }
                }
            }
            Console.WriteLine("models written {0}, failures {1} -> {2}", written, failures, Path.Combine(assets, "models"));
            return failures == 0 ? 0 : 1;
        }

        public static int ImportCol(IFileSystem fs, string[] args)
        {
            string assets = LevelLoader.AssetsDir();
            int failures = 0;
            int written = 0;
            foreach (string dir in SourceDirs(fs, ".col"))
            {
                if (!Wanted(args, dir))
                    continue;
                string outDir = Path.Combine(assets, "collision", ShortDir(dir));
                Directory.CreateDirectory(outDir);
                foreach (string name in fs.ListFiles(dir))
                {
                    if (!name.EndsWith(".col", StringComparison.OrdinalIgnoreCase))
                        continue;
                    try
                    {
                        ColFile c = ColFile.Parse(fs.ReadAllText(dir + "/" + name), dir + "/" + name);
                        File.WriteAllText(Path.Combine(outDir, Path.GetFileNameWithoutExtension(name).ToLowerInvariant() + ".json"), c.ToJson());
                        written++;
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine("{0}/{1}: FAILED: {2}", dir, name, e.Message);
                        failures++;
                    }
                }
            }
            Console.WriteLine("collision files written {0}, failures {1} -> {2}", written, failures, Path.Combine(assets, "collision"));
            return failures == 0 ? 0 : 1;
        }

        // args[2..] name the directories to convert (short names, "data" for global); none = all.
        static bool Wanted(string[] args, string dir)
        {
            if (args.Length <= 2)
                return true;
            for (int i = 2; i < args.Length; i++)
            {
                if (string.Equals(args[i], ShortDir(dir), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
