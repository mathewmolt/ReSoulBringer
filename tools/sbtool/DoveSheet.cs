// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Tools
{
    // Close-up dove contact sheet through DovePoser (docs/mechanics/doves.md C):
    //   sbtool dove [--level emoors] [--out build/shots/dove/sheet.png] [--cell 200]
    // Rows: sitting (state 2), flapping wing angles -1.2565 / 0 / +1.2565, circling (state 5, heading tangent);
    // columns: camera azimuth 0..315 in 45-degree steps around the bird's heading, at pitch 20 (and a 60-degree row).
    public static partial class CharacterCommands
    {
        public static int Dove(IFileSystem fs, string[] args)
        {
            string output = "build/shots/dove/sheet.png";
            int cell = 200;
            string level = "emoors";
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--out") output = args[++i];
                else if (args[i] == "--level") level = args[++i];
                else if (args[i] == "--cell") cell = int.Parse(args[++i], CultureInfo.InvariantCulture);
            }
            string path = DovePoser.ModelDir(fs, level) ?? "data";
            Console.WriteLine("dove model: " + path);
            CharacterDir dir = CharacterDir.Load(fs, path, null);
            CharacterAtlasBuilder built = CharacterAtlasBuilder.Build(dir, new CharacterPageSource(fs, path));
            CharacterAsset asset = built.Asset;
            DoveFlock flock = new DoveFlock(null, 100, 100);
            Dove d = flock.Place("DOVE", 0, 0);
            d.Z = 0;
            d.Heading = 0.3f;
            var rows = new List<Action>
            {
                () => { d.State = 2; },
                () => { d.State = 0; d.Wing = -DoveFlock.WingLimit; },
                () => { d.State = 0; d.Wing = 0; },
                () => { d.State = 0; d.Wing = DoveFlock.WingLimit; },
                () => { d.State = 5; d.Wing = 0.6f; },
            };
            float[] pitches = { 20, 60 };
            int cols = 8;
            List<byte[]> frames = new List<byte[]>();
            foreach (float pitch in pitches)
            {
                foreach (Action set in rows)
                {
                    set();
                    for (int c = 0; c < cols; c++)
                        frames.Add(Frame(asset, built, d, c * Math.PI / 4, pitch, cell));
                }
            }
            int nrows = frames.Count / cols;
            int w = cols * cell, h = nrows * cell;
            byte[] sheet = new byte[w * h * 4];
            for (int i = 0; i < frames.Count; i++)
            {
                int ox = (i % cols) * cell, oy = (i / cols) * cell;
                for (int y = 0; y < cell; y++)
                    Array.Copy(frames[i], y * cell * 4, sheet, ((oy + y) * w + ox) * 4, cell * 4);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            PngWriter.Write(output, w, h, sheet);
            Console.WriteLine("dove sheet: {0} frames -> {1}", frames.Count, output);
            return 0;
        }

        static byte[] Frame(CharacterAsset asset, CharacterAtlasBuilder built, Dove d, double az, float pitch, int size)
        {
            double h = d.Heading + az;
            double el = pitch * Math.PI / 180.0;
            // render space (x, height, y); forward of the bird = (sin h, cos h) in (x, y)
            Vec3 toCam = new Vec3((float)(Math.Sin(h) * Math.Cos(el)), (float)Math.Sin(el), (float)(Math.Cos(h) * Math.Cos(el)));
            Vec3 centre = new Vec3(d.X, d.Z, d.Y);
            Vec3 camera = VecMath.Add(centre, VecMath.Scale(toCam, 600.0f));
            Vec3 fwd = VecMath.Scale(toCam, -1);
            Vec3 right = VecMath.WithLength(VecMath.Cross(fwd, new Vec3(0, 1, 0)), 1);
            Vec3 up = VecMath.Cross(right, fwd);
            float scale = size / 160.0f;
            float offX = size / 2.0f - VecMath.Dot(centre, right) * scale;
            float offY = size / 2.0f + VecMath.Dot(centre, up) * scale;
            byte[] img = new byte[size * size * 4];
            for (int i = 0; i < size * size; i++)
            {
                img[i * 4] = 96; img[i * 4 + 1] = 112; img[i * 4 + 2] = 128; img[i * 4 + 3] = 255;
            }
            List<PartQuad> quads = DovePoser.Pose(asset, d, camera);
            quads.Sort((a, b) => VecMath.Dot(VecMath.Sub(b.Centre, camera), fwd).CompareTo(VecMath.Dot(VecMath.Sub(a.Centre, camera), fwd)));
            foreach (PartQuad q in quads)
            {
                CharacterAssetView v = asset.Parts[q.Part].Views[q.View];
                float[] sx = new float[4], sy = new float[4];
                for (int k = 0; k < 4; k++)
                {
                    sx[k] = offX + VecMath.Dot(q.Corners[k], right) * scale;
                    sy[k] = offY - VecMath.Dot(q.Corners[k], up) * scale;
                }
                FillTriangle(img, size, built.AtlasRgba, asset.AtlasWidth, sx, sy, v.AtlasUv, 0, 1, 2);
                FillTriangle(img, size, built.AtlasRgba, asset.AtlasWidth, sx, sy, v.AtlasUv, 0, 2, 3);
            }
            return img;
        }
    }
}
