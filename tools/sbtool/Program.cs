// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Globalization;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Import;
using Soulbringer.Formats.Map;
using Soulbringer.Platform.MonoGame;
using Soulbringer.Render;
using Soulbringer.World;

namespace Soulbringer.Tools
{
    // sbtool: command line checks over the original data (SB_GAME_DIR, else the detected Steam/GOG install).
    //   sbtool savelib import <dir>          (copy decompile library saves into the save dir, with their provenance)
    //   sbtool savelib classify [--apply] [--library dir] [--backup dir]   (docs/save-provenance.md; dry run by default)
    //   sbtool saves audit [dir]             (SaveAudit.cs: broken / incomplete slots of the save folder; read only)
    //   sbtool info                           (install path, release, mods, file counts)
    //   sbtool audit roofs                      (OB-002 raw roof/wall inventory)
    //   sbtool validate terrain
    //   sbtool validate models | validate col | import models [dir ...] | import col [dir ...]   (ModelTool.cs)
    //   sbtool import all                     (everything the game needs, as its own first start does: AssetImport)
    //   sbtool import terrain [level ...]     (LevelLoader.AssetsDir())
    //   sbtool validate characters | import characters [dir ...] | character <name> [--view N] (CharacterCommands)
    //   sbtool import textures                (all loose texture pages, HUD/menu screens, level story packs)
    //   sbtool validate textures
    //   sbtool import ui                      (Soulbringer.Import: HUD/menu graphics, fonts, panel strings, layout.json)
    //   sbtool import audio | validate audio  (Soulbringer.Import: data/wavs -> assets/audio + audio.json)
    //   sbtool import dialogue | validate dialogue   (Soulbringer.Import: speech/quest/name texts, speakers)
    //   sbtool validate objects | import objects [level ...] | dump level <dir> [--atlas atlas.json]   (LevelObjectTool.cs)
    //   sbtool dossier [level ...] [--out dir] | dossier show <level> <ID>   (DossierTool.cs: world dossiers + index.json)
    //   sbtool catalog | validate data        (DossierTool.cs: every install file catalogued / parsed, docs/formats/data-map.md)
    //   sbtool gallery --check [--warnings]   (GalleryTool.cs)
    //   sbtool shot <level> <x> <y> <z> [--showcoll] [--top] [--yaw deg] [--pitch deg] [--dist d] [--size WxH]
    //        [--cam NAME | --eye x,y,z --at x,y,z] [--orig-focal F640 [--center cx,cy]]
    //                                   [--region n] [--out file.png] [--no-objects] [--no-water] [--original-roofs] [--original-trees] [--original-props]
    //        [--script-fx "cmd;cmd"] [--original-bodies]   (level-script commands first, e.g. "PlaceC DEAD_ADV_5 pADV_5 mcap"; OB-023 off)
    public static class Program
    {
        // Sets entry.json Provenance in SB_SAVE_DIR (default: the rebuild's own save folder). Only entry.json files that already
        // exist are rewritten, each backed up first; the save files themselves are never touched.
        static int SaveLibClassify(string[] args)
        {
            bool apply = false;
            string library = Environment.GetEnvironmentVariable("SB_SAVE_SAMPLES");
            if (string.IsNullOrEmpty(library))
                library = PlayerFolder.File("test-saves");
            string backup = System.IO.Path.Combine("build", "entry-backup");
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--apply") apply = true;
                else if (args[i] == "--library" && i + 1 < args.Length) library = args[++i];
                else if (args[i] == "--backup" && i + 1 < args.Length) backup = args[++i];
                else { Console.Error.WriteLine("usage: sbtool savelib classify [--apply] [--library dir] [--backup dir]"); return 2; }
            }
            if (!System.IO.Directory.Exists(library))
            {
                Console.Error.WriteLine("library " + library + " not found: library entries will be classified decompile (untrusted)");
                library = null;
            }
            SaveService saves = SaveService.FromEnvironment(null);
            Console.WriteLine("save dir " + saves.SaveDir + (apply ? "" : " (dry run; --apply writes)"));
            int changes = 0;
            int[] counts = new int[3];
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            foreach (SaveClassification c in saves.Classify(library))
            {
                if (c.Proposed == SaveProvenance.Original) counts[0]++;
                else if (c.Proposed == SaveProvenance.Decompile) counts[1]++;
                else counts[2]++;
                string name = c.Entry != null ? c.Entry.Name : "(no entry.json)";
                // NF-032: the incomplete tag only belongs to rebuild-written files (a library copy is what the original wrote)
                bool clearTag = c.Entry != null && c.Entry.IsIncomplete && c.Proposed != SaveProvenance.Rebuild;
                bool change = c.Entry != null && (c.Current != c.Proposed || clearTag);
                string tag = c.Entry != null && c.Entry.IsIncomplete ? (clearTag ? "\tincomplete tag dropped" : "\tincomplete: " + string.Join("; ", c.Entry.Incomplete)) : "";
                Console.WriteLine((change ? "* " : "  ") + System.IO.Path.GetFileName(c.Dir) + "\t" + (string.IsNullOrEmpty(c.Current) ? "-" : c.Current) +
                    " -> " + c.Proposed + "\t" + name + "\t" + c.Reason + tag);
                if (!change) continue;
                changes++;
                if (!apply) continue;
                string entry = System.IO.Path.Combine(c.Dir, "entry.json");
                string keep = System.IO.Path.Combine(backup, stamp, System.IO.Path.GetFileName(c.Dir));
                System.IO.Directory.CreateDirectory(keep);
                System.IO.File.Copy(entry, System.IO.Path.Combine(keep, "entry.json"), false);
                c.Entry.Provenance = c.Proposed;
                if (clearTag) c.Entry.Incomplete = null;
                SaveService.WriteEntry(c.Dir, c.Entry);
            }
            Console.WriteLine("original " + counts[0] + ", decompile " + counts[1] + ", rebuild " + counts[2] + "; " + changes +
                " entry.json " + (apply ? "updated (backups in " + System.IO.Path.Combine(backup, stamp) + ")" : "would change"));
            return 0;
        }

        public static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "savelib" && args[1] == "import")
            {
                try
                {
                    SaveService saves = SaveService.FromEnvironment(null);
                    foreach (SaveEntry entry in saves.ImportLibrary(args[2])) Console.WriteLine(entry.Id + ": " + entry.Name + " — " + entry.Note + " [" + entry.Provenance + "]");
                    return 0;
                }
                catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
            }
            if (args.Length >= 2 && args[0] == "savelib" && args[1] == "classify")
                return SaveLibClassify(args);
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            if (args.Length >= 5 && args[0] == "shot")
                return Shot(fs, args);
            if (args.Length == 4 && args[0] == "spellfx")
                return CharacterCommands.SpellFx(fs, args);
            if (args.Length >= 1 && args[0] == "info")
                return InfoCommand.Run(fs);
            if (fs == null)
            {
                Console.Error.WriteLine(InstallLocator.LastSource);
                return 1;
            }
            if (args.Length >= 2 && args[0] == "saves" && args[1] == "audit")
                return SaveAudit.Run(fs, args);
            if (args.Length == 2 && args[0] == "audit" && args[1] == "roofs")
                return RoofSurvey.Run(fs);
            if (args.Length == 2 && args[0] == "import" && args[1] == "all")
                return new AssetImport().Run(fs, new ImportJob()) ? 0 : 1;
            if (args.Length >= 2 && args[0] == "import" && args[1] == "ui")
                return AssetImport.Part(fs, "ui", Names(args), new ImportJob());
            if (args.Length >= 2 && args[0] == "import" && args[1] == "models")
                return ModelTool.ImportModels(fs, args);
            if (args.Length >= 2 && args[0] == "import" && args[1] == "col")
                return ModelTool.ImportCol(fs, args);
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "models")
                return ModelTool.ValidateModels(fs);
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "col")
                return ModelTool.ValidateCol(fs);
            if (args.Length >= 2 && args[0] == "import" && args[1] == "objects")
                return LevelObjectTool.Import(fs, args);
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "objects")
                return LevelObjectTool.Validate(fs);
            if (args.Length >= 2 && args[0] == "dump" && args[1] == "level")
                return LevelObjectTool.DumpLevel(fs, args);
            if (args.Length >= 2 && args[0] == "import" && args[1] == "terrain")
                return AssetImport.Part(fs, "terrain", Names(args), new ImportJob());
            if (args.Length >= 2 && args[0] == "import" && args[1] == "audio")
                return AssetImport.Part(fs, "audio", Names(args), new ImportJob());
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "audio")
                return AudioImport.Run(fs, false, new ImportJob());
            if (args.Length >= 2 && args[0] == "import" && args[1] == "dialogue")
                return AssetImport.Part(fs, "dialogue", Names(args), new ImportJob());
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "dialogue")
                return DialogueImport.Run(fs, false, new ImportJob());
            if (args.Length >= 2 && args[0] == "import" && args[1] == "textures")
                return AssetImport.Part(fs, "textures", Names(args), new ImportJob());
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "textures")
                return TextureImport.Validate(fs, new ImportJob());
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "terrain")
                return ValidateTerrain(fs);
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "characters")
                return CharacterCommands.Validate(fs);
            if (args.Length >= 2 && args[0] == "import" && args[1] == "characters")
                return AssetImport.Part(fs, "characters", Names(args), new ImportJob());
            if (args.Length >= 1 && args[0] == "dossier")
                return DossierTool.Run(fs, args);
            if (args.Length >= 1 && args[0] == "catalog")
                return DossierTool.Catalog(fs, false);
            if (args.Length >= 2 && args[0] == "validate" && args[1] == "data")
                return DossierTool.Catalog(fs, true);
            if (args.Length >= 2 && args[0] == "gallery" && args[1] == "--check")
                return GalleryTool.Check(fs, args);
            if (args.Length >= 2 && args[0] == "character")
                return CharacterCommands.Render(fs, args);
            if (args.Length >= 1 && args[0] == "dove")
                return CharacterCommands.Dove(fs, args);
            if (args.Length >= 2 && args[0] == "anim")
                return CharacterCommands.Anim(fs, args);
            Console.Error.WriteLine("usage: sbtool validate terrain | sbtool shot <level> <x> <y> <z> [options]");
            return 2;
        }

        static int ValidateTerrain(GameFileSystem fs)
        {
            int maps = 0;
            int failures = 0;
            long cells = 0;
            long features = 0;
            long faceUvs = 0;
            int pages = 0;
            foreach (string dir in fs.ListDirectories("levels"))
            {
                foreach (string name in fs.ListFiles("levels/" + dir))
                {
                    if (!name.EndsWith(".hed", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string mapName = name.Substring(0, name.Length - 4) + ".map";
                    if (!fs.Exists("levels/" + dir + "/" + mapName))
                        continue;
                    try
                    {
                        LevelTerrain t = LevelTerrain.Load(fs, dir, mapName);
                        int badRefs = CheckReferences(t);
                        int pageCount = t.Pages == null ? 0 : t.Pages.SlotCount;
                        Console.WriteLine("{0,-10} {1,-12} {2,3}x{3,-3} features {4,5} faceuvs {5,5} pages {6,3} points {7,3}{8}",
                            dir, mapName, t.Map.Width, t.Map.Height, t.Features.Length, t.FaceUvs.Length, pageCount, t.Points.Count,
                            badRefs == 0 ? "" : "  BAD REFS " + badRefs);
                        maps++;
                        cells += t.Map.Cells.Length;
                        features += t.Features.Length;
                        faceUvs += t.FaceUvs.Length;
                        pages += pageCount;
                        if (badRefs != 0)
                            failures++;
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine("{0,-10} {1,-12} FAILED: {2}", dir, mapName, e.Message);
                        failures++;
                    }
                }
            }
            Console.WriteLine("maps {0}, cells {1}, features {2}, face uvs {3}, texture pages {4}, failures {5}",
                maps, cells, features, faceUvs, pages, failures);
            return failures == 0 ? 0 : 1;
        }

        // Counts cells/features pointing at missing features, face UVs or texture pages.
        static int CheckReferences(LevelTerrain t)
        {
            int bad = 0;
            foreach (MapCell c in t.Map.Cells)
            {
                if (c.FeatureMask != 0 && c.FeatureIndex >= t.Features.Length)
                    bad++;
            }
            foreach (MapCellFeature f in t.Features)
            {
                if (f.Shape > FeatureShape.WholeCellTop)
                    bad++;
            }
            return bad;
        }

        static float[] ParseTriple(string s)
        {
            string[] p = s.Split(',');
            return new float[] { ParseFloat(p[0]), ParseFloat(p[1]), ParseFloat(p[2]) };
        }

        static int Shot(GameFileSystem fs, string[] args)
        {
            string levelDir = args[1];
            float x = ParseFloat(args[2]);
            float y = ParseFloat(args[3]);
            float z = ParseFloat(args[4]);
            bool top = false;
            float yaw = 0;
            float pitch = 35;
            float dist = 3000;
            int width = 1280;
            int height = 960;
            int region = -1;
            string output = null;
            bool showCollision = false;
            bool noObjects = false;
            bool originalRoofHeights = false;
            bool originalTreeHeights = false;
            bool originalPropHeights = false;
            bool noWater = false;
            int spellFx = 0, rangedFx = 0;
            string fxStage = "cast", scriptFx = null, meleeFx = null;
            string camName = null;
            float[] eye = null;
            float[] at = null;
            float origFocal = 0;
            float[] center = null;
            for (int i = 5; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--spell-fx") spellFx = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--script-fx") scriptFx = args[++i];
                else if (a == "--fx-stage") fxStage = args[++i];
                else if (a == "--fx-ticks") SpellFxShot.ReleaseTicks = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--ranged-fx") rangedFx = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--ranged-ticks") RangedFxShot.SettleTicks = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--ranged-back") RangedFxShot.Back = ParseFloat(args[++i]);
                else if (a == "--melee-fx") meleeFx = args[++i];
                else if (a == "--melee-ticks") MeleeFxShot.Ticks = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--victim") MeleeFxShot.Victim = RangedFxShot.Victim = args[++i];
                else if (a == "--melee-share") MeleeFxShot.Share = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--blood") MeleeFxShot.Blood = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--showcoll") showCollision = true;
                else if (a == "--top") top = true;
                else if (a == "--yaw") yaw = ParseFloat(args[++i]);
                else if (a == "--pitch") pitch = ParseFloat(args[++i]);
                else if (a == "--dist") dist = ParseFloat(args[++i]);
                else if (a == "--region") region = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--out") output = args[++i];
                else if (a == "--original-roofs") originalRoofHeights = true;
                else if (a == "--original-trees") originalTreeHeights = true;
                else if (a == "--original-props") originalPropHeights = true;
                else if (a == "--original-bodies") SpellFxShot.OriginalBodies = true;
                else if (a == "--no-objects") noObjects = true;
                else if (a == "--no-water") noWater = true;
                else if (a == "--cam") camName = args[++i];
                else if (a == "--eye") eye = ParseTriple(args[++i]);
                else if (a == "--at") at = ParseTriple(args[++i]);
                else if (a == "--orig-focal") origFocal = ParseFloat(args[++i]);
                else if (a == "--center") center = ParseTriple(args[++i] + ",0");
                else if (a == "--size")
                {
                    string[] s = args[++i].Split('x');
                    width = int.Parse(s[0], CultureInfo.InvariantCulture);
                    height = int.Parse(s[1], CultureInfo.InvariantCulture);
                }
            }
            LevelTerrain level = LevelLoader.Load(fs, levelDir);
            if (camName != null)
            {
                CameraNode n = CameraNode.Find(level.CameraNodes, camName);
                if (n == null)
                {
                    Console.Error.WriteLine("no cam.dat shot named " + camName);
                    return 1;
                }
                eye = new float[] { n.EyeX, n.EyeY, n.EyeZ };
                at = new float[] { n.TargetX, n.TargetY, n.TargetZ };
            }
            if (eye != null && at != null)
            {
                x = at[0];
                y = at[1];
                z = at[2];
            }
            if (region < 0 && top && level.StartPoint() != null)
                region = level.RegionAt(level.StartPoint().X, level.StartPoint().Y);
            if (region < 0)
                region = level.RegionAt((int)x, (int)y);
            TerrainMesh mesh = TerrainMeshBuilder.Build(level, (byte)region);
            ObjectMesh objectMesh = null;
            LevelObjects objects = null;
            if (!noObjects && fs != null)
            {
                objects = LevelObjects.Load(fs, levelDir, null);
                objectMesh = ObjectMeshBuilder.Build(level, objects, new ObModelCache(fs, levelDir), (byte)region, null, originalRoofHeights, originalTreeHeights, originalPropHeights);
            }
            if (output == null)
                output = "build/shots/" + levelDir + (top ? "_top" : "_shot") + ".png";
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(output)));

            using (TerrainViewer viewer = new TerrainViewer(level, mesh, 64, 64))
            {
                if (showCollision)
                {
                    var session = Soulbringer.Play.PlaySession.Start(fs, level, objects ?? LevelObjects.Load(fs, levelDir, null));
                    viewer.ShotCollision = session.Collision;
                }
                if (scriptFx != null) SpellFxShot.ConfigureFire(viewer, fs, level, x, y, scriptFx);
                if (spellFx != 0) SpellFxShot.Configure(viewer, fs, level, x, y, spellFx, fxStage);
                if (rangedFx != 0) RangedFxShot.Configure(viewer, fs, level, x, y, rangedFx, fxStage);
                if (meleeFx != null) MeleeFxShot.Configure(viewer, fs, level, x, y, meleeFx, fxStage);
                viewer.ShotPath = output;
                viewer.Objects = objectMesh;
                if (!noWater)
                    viewer.Water = WaterSurface.Load(fs, level, objects == null ? null : objects.Areas);
                viewer.Camera.TargetX = x;
                viewer.Camera.TargetY = y;
                viewer.Camera.TargetZ = z;
                viewer.Camera.Yaw = yaw * (float)Math.PI / 180.0f;
                viewer.Camera.Pitch = pitch * (float)Math.PI / 180.0f;
                viewer.Camera.Distance = dist;
                if (eye != null && at != null)
                    viewer.Camera.SetLookAt(eye[0], eye[1], eye[2], at[0], at[1], at[2]);
                if (origFocal > 0)
                {
                    viewer.Camera.OriginalFocal640 = origFocal;
                    if (center != null)
                    {
                        viewer.Camera.OriginalCenterX = center[0];
                        viewer.Camera.OriginalCenterY = center[1];
                    }
                }
                if (top)
                {
                    // Whole map at 16 world units per pixel, like the study's stitched maps.
                    viewer.Camera.TopDown = true;
                    viewer.Camera.OrthoUnitsPerPixel = 16.0f;
                    width = level.Map.Width * 16;
                    height = level.Map.Height * 16;
                    viewer.Camera.TargetX = width * 8.0f;
                    viewer.Camera.TargetY = height * 8.0f;
                }
                viewer.ShotWidth = width;
                viewer.ShotHeight = height;
                viewer.Run();
                if (viewer.Error() != null)
                {
                    Console.Error.WriteLine(viewer.Error());
                    return 1;
                }
            }
            Console.WriteLine("{0}: {1} triangles ({2} ground quads, {3} feature faces), region {4} -> {5}",
                levelDir, mesh.TriangleCount(), mesh.GroundQuads, mesh.FeatureFaces, region, output);
            if (objectMesh != null)
                Console.WriteLine("objects: {0} placed, {1} in other regions, {2} without model; {3} one-sided + {4} two-sided triangles",
                    objectMesh.Placed, objectMesh.Skipped, objectMesh.Missing, objectMesh.OneSided.TriangleCount(), objectMesh.TwoSided.TriangleCount());
            return 0;
        }

        // The names after `import <part>`: only those levels or characters.
        static System.Collections.Generic.List<string> Names(string[] args)
        {
            return new System.Collections.Generic.List<string>(args).GetRange(2, args.Length - 2);
        }

        static float ParseFloat(string s)
        {
            return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
