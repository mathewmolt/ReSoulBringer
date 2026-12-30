// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Import;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Tools
{
    // Character commands (docs/formats/characters.md):
    //   sbtool validate characters
    //   sbtool import characters [dir ...]             -> assets/characters/<dir>/character.json + atlas.png
    //   sbtool character <name|dir> [--view N] [--pitch deg] [--motion stand|walk|<mcap path>] [--frame F]
    //                    [--size px] [--out file.png]
    public static partial class CharacterCommands
    {
        public static int Validate(IFileSystem fs)
        {
            int ty7 = 0, ty9 = 0, renders = 0, dirs = 0, scaling = 0, proportions = 0, failures = 0;
            foreach (string dir in CharacterImport.FindCharacterDirs(fs))
            {
                try
                {
                    CharacterDir c = CharacterDir.Load(fs, dir, null);
                    dirs++;
                    foreach (CharacterPart p in c.Parts)
                    {
                        ty7++;
                        renders += p.Views.Renders.Count;
                    }
                    foreach (KeyValuePair<string, TyFile> e in c.ExtraViews)
                    {
                        ty7++;
                        renders += e.Value.Renders.Count;
                    }
                    if (c.Skirt != null) ty9++;
                    if (c.Wing != null) ty9++;
                    if (c.Scaling != null) scaling++;
                    if (c.Proportions.ValuesRead > 0) proportions++;
                }
                catch (Exception e)
                {
                    Console.WriteLine("{0}: FAILED: {1}", dir, e.Message);
                    failures++;
                }
            }
            int skeletons = 0, clips = 0, frames = 0;
            foreach (string type in fs.ListDirectories("mcap"))
            {
                string setPath = "mcap/" + type + "/SET.TY8";
                if (!fs.Exists(setPath))
                    continue;
                try
                {
                    LimbSkeleton s = LimbSkeleton.Parse(fs.ReadAllText(setPath));
                    skeletons++;
                    foreach (string sub in fs.ListDirectories("mcap/" + type))
                    {
                        foreach (string f in fs.ListFiles("mcap/" + type + "/" + sub))
                        {
                            string lower = f.ToLowerInvariant();
                            if (!lower.EndsWith(".cc0") && !lower.EndsWith(".mpb"))
                                continue;
                            string path = "mcap/" + type + "/" + sub + "/" + f;
                            try
                            {
                                MotionClip m = LoadClip(fs, path, s.PointCount);
                                clips++;
                                frames += m.FrameCount;
                            }
                            catch (Exception e)
                            {
                                Console.WriteLine("{0}: FAILED: {1}", path, e.Message);
                                failures++;
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine("{0}: FAILED: {1}", setPath, e.Message);
                    failures++;
                }
            }
            Console.WriteLine("character dirs {0}, .ty7 {1} ({2} views), .ty9 {3}, scaling.dat {4}, proportions.dat {5}, skeletons {6}, motion clips {7} ({8} frames), failures {9}",
                dirs, ty7, renders, ty9, scaling, proportions, skeletons, clips, frames, failures);
            return failures == 0 ? 0 : 1;
        }

        public static MotionClip LoadClip(IFileSystem fs, string path, int pointCount)
        {
            if (path.EndsWith(".mpb", StringComparison.OrdinalIgnoreCase))
            {
                string trk = path.Substring(0, path.Length - 4) + ".trk";
                return MotionClip.ReadMpb(fs.ReadAllBytes(path), fs.Exists(trk) ? fs.ReadAllBytes(trk) : null);
            }
            return MotionClip.ReadCc0(fs.ReadAllBytes(path), pointCount);
        }

        static string[] TypeNames(IFileSystem fs)
        {
            List<string> lines = TextLines.Split(fs.ReadAllText("mcap/ctypes.txt"));
            return lines.ToArray();
        }

        public static int Render(IFileSystem fs, string[] args)
        {
            string dir = CharacterImport.ResolveName(fs, args[1]);
            int view = 0;
            float pitch = 30;
            string motion = "stand";
            int frame = -1;
            int size = 320;
            string output = null;
            for (int i = 2; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--view") view = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--pitch") pitch = float.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--motion") motion = args[++i];
                else if (a == "--frame") frame = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--size") size = int.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--out") output = args[++i];
            }
            CharacterAtlasBuilder built = CharacterImport.BuildAsset(fs, dir);
            CharacterAsset asset = built.Asset;
            string type = new CharacterTypes(fs).Name(asset.Name, asset.TypeOverride);
            LimbSkeleton skeleton = CharacterImport.SkeletonFor(fs, asset.TypeOverride, asset.Name);
            string clipPath;
            if (motion == "stand")
                clipPath = "mcap/" + type + "/NORM/stopl.cc0";
            else if (motion == "walk")
                clipPath = "mcap/" + type + "/NORM/walkl.mpb";
            else
                clipPath = motion;
            MotionClip clip = string.Equals(type, "spider", StringComparison.OrdinalIgnoreCase) ?
                Soulbringer.Animation.SpiderMotion.Create(motion == "stand" || motion == "walk" ? "step" : motion).Clip :
                LoadClip(fs, clipPath, skeleton.PointCount);
            if (string.Equals(type, "spider", StringComparison.OrdinalIgnoreCase))
                clipPath = "procedural spider/" + (motion == "stand" || motion == "walk" ? "step" : motion);
            if (frame < 0)
                frame = motion == "stand" && type != "spider" ? clip.FrameCount - 1 : 0;
            if (frame >= clip.FrameCount)
                frame = clip.FrameCount - 1;

            // Camera: azimuth view * 45 degrees around the character (0 = in front, it faces +x),
            // `pitch` degrees above the horizon, far away (near-orthographic). Capture space: y up.
            double az = view * Math.PI / 4.0;
            double el = pitch * Math.PI / 180.0;
            Vec3 toCam = new Vec3((float)(Math.Cos(az) * Math.Cos(el)), (float)Math.Sin(el), (float)(Math.Sin(az) * Math.Cos(el)));
            Vec3 centre = new Vec3(0, 140, 0);
            Vec3 camera = VecMath.Add(centre, VecMath.Scale(toCam, 100000.0f));
            Vec3 fwd = VecMath.Scale(toCam, -1);
            Vec3 right = VecMath.WithLength(VecMath.Cross(fwd, new Vec3(0, 1, 0)), 1);
            Vec3 up = VecMath.Cross(right, fwd);

            List<PartQuad> quads = CharacterPoser.Pose(asset, skeleton, clip, frame, camera, fwd, null);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (PartQuad q in quads)
            {
                foreach (Vec3 c in q.Corners)
                {
                    float sx = VecMath.Dot(c, right), sy = VecMath.Dot(c, up);
                    minX = Math.Min(minX, sx); maxX = Math.Max(maxX, sx);
                    minY = Math.Min(minY, sy); maxY = Math.Max(maxY, sy);
                }
            }
            float scale = (size - 16) / Math.Max(maxX - minX, maxY - minY);
            float offX = size / 2.0f - (minX + maxX) / 2 * scale;
            float offY = size / 2.0f + (minY + maxY) / 2 * scale;
            byte[] img = new byte[size * size * 4];
            for (int i = 0; i < size * size; i++)
            {
                img[i * 4] = 96; img[i * 4 + 1] = 112; img[i * 4 + 2] = 128; img[i * 4 + 3] = 255;
            }
            foreach (PartQuad q in quads)
            {
                CharacterAssetView v = asset.Parts[q.Part].Views[q.View];
                float[] sx = new float[4];
                float[] sy = new float[4];
                for (int k = 0; k < 4; k++)
                {
                    sx[k] = offX + VecMath.Dot(q.Corners[k], right) * scale;
                    sy[k] = offY - VecMath.Dot(q.Corners[k], up) * scale;
                }
                FillTriangle(img, size, built.AtlasRgba, asset.AtlasWidth, sx, sy, v.AtlasUv, 0, 1, 2);
                FillTriangle(img, size, built.AtlasRgba, asset.AtlasWidth, sx, sy, v.AtlasUv, 0, 2, 3);
            }
            if (output == null)
                output = "build/characters/" + asset.Name.ToLowerInvariant() + "_" + motion.Replace('/', '_') + "_view" + view + ".png";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            PngWriter.Write(output, size, size, img);
            Console.WriteLine("{0}: {1} parts, {2} frame {3}, view {4} (azimuth {5} deg, pitch {6}) -> {7}",
                dir, quads.Count, clipPath, frame, view, view * 45, pitch, output);
            foreach (PartQuad q in quads)
            {
                CharacterAssetView v = asset.Parts[q.Part].Views[q.View];
                Console.WriteLine("  {0,-7} view {1,3} rot {2,6:F3} elev {3,6:F3}", asset.Parts[q.Part].Name, q.View, v.Rotation, v.Elevation);
            }
            return 0;
        }

        // Affine-textured triangle with nearest sampling and an alpha test (transparent texels skipped).
        internal static void FillTriangle(byte[] img, int size, byte[] atlas, int atlasWidth, float[] sx, float[] sy, float[] uv, int i0, int i1, int i2)
        {
            float x0 = sx[i0], y0 = sy[i0], x1 = sx[i1], y1 = sy[i1], x2 = sx[i2], y2 = sy[i2];
            float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
            if (Math.Abs(area) < 1e-6f)
                return;
            int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
            int maxX = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
            int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
            int maxY = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
            int atlasHeight = atlas.Length / 4 / atlasWidth;
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float w1 = ((px - x0) * (y2 - y0) - (x2 - x0) * (py - y0)) / area;
                    float w2 = ((x1 - x0) * (py - y0) - (px - x0) * (y1 - y0)) / area;
                    float w0 = 1 - w1 - w2;
                    if (w0 < 0 || w1 < 0 || w2 < 0)
                        continue;
                    float u = w0 * uv[i0 * 2] + w1 * uv[i1 * 2] + w2 * uv[i2 * 2];
                    float v = w0 * uv[i0 * 2 + 1] + w1 * uv[i1 * 2 + 1] + w2 * uv[i2 * 2 + 1];
                    int tu = (int)Math.Floor(u), tv = (int)Math.Floor(v);
                    if (tu < 0 || tv < 0 || tu >= atlasWidth || tv >= atlasHeight)
                        continue;
                    int s = (tv * atlasWidth + tu) * 4;
                    if (atlas[s + 3] == 0)
                        continue;
                    int d = (y * size + x) * 4;
                    img[d] = atlas[s];
                    img[d + 1] = atlas[s + 1];
                    img[d + 2] = atlas[s + 2];
                    img[d + 3] = 255;
                }
            }
        }
    }
}
