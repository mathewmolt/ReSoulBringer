// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Model;
using Xunit;

namespace Soulbringer.Tests
{
    public class ModelTests
    {
        const string SmallModel =
            "SJLOBFILEV1.0\r\n\r\nVTXS 4\r\nOBJS 1\r\nPOLY4 1\r\nPOLY3 0\r\nFACE4 0\r\n\r\nVTXS\r\n\r\n" +
            "-10,0,20\r\n10,0,20\r\n10,0,-20\r\n-10,50,-20\r\n\r\nOBJS\r\n\r\n4,0,1,0,0,0,0,0\r\n\r\n" +
            "POLY4\r\n\r\n0,1,2,3\r\n0,255,255,0,0,0,255,255\r\n63\r\n3\r\n\r\nPOLY3\r\n\r\nFACE4\r\n";

        [Fact]
        public void ParsesASmallModelWithAxisSwap()
        {
            ObModel m = ObModel.Parse(SmallModel, "small");
            Assert.Equal(4, m.Vertices.Length);
            Assert.Equal(-10, m.Vertices[0].X);
            Assert.Equal(20, m.Vertices[0].Y);   // file c -> Y (up)
            Assert.Equal(50, m.Vertices[3].Z);   // file b -> Z
            Assert.Single(m.Objects);
            Assert.Single(m.Quads);
            Assert.Equal(63, m.Quads[0].Page);
            Assert.Equal(3, m.Quads[0].Flags);
            Assert.Equal(255, m.Quads[0].U[1]);
            Assert.Equal(255, m.Quads[0].V[2]);
            Assert.Null(m.Validate());
        }

        [Fact]
        public void RejectsABadMagic()
        {
            Assert.Throws<FormatException>(() => ObModel.Parse("NOTAMODEL\r\n", "bad"));
        }

        [Fact]
        public void ParsesCollisionShapes()
        {
            string text = "F:\\x\\a.col\r\n\r\nAXIS_RECTS: 1\r\nPOLYS:      1\r\nCIRCLES:    1\r\n\r\nAXIS_RECTS:\r\n\r\n-56\r\n-96\r\n-1\r\n-2\r\n\r\n" +
                "POLYS:\r\n\r\n3\r\n0,0\r\n10,0\r\n0,10\r\n\r\nCIRCLES:\r\n\r\n150\r\n-520,-511\r\n\r\nFLAGS:\r\n\r\nCAN_COLLIDE\r\nIS_DOOR\r\n\r\n" +
                "SETTINGS:\r\n\r\nPOWER= 1\r\nMASS= 2\r\n\r\nCENTRE_OF_MASS:\r\n\r\n-28,-42\r\n";
            ColFile c = ColFile.Parse(text, "a.col");
            Assert.Single(c.Rects);
            Assert.Equal(-96, c.Rects[0].Y1);
            Assert.Equal(6, c.Polygons[0].Points.Length);
            Assert.Equal(150, c.Circles[0].Radius);
            Assert.Equal(-511, c.Circles[0].Y);
            Assert.True(c.CanCollide);
            Assert.True(c.IsDoor);
            Assert.False(c.CanMove);
            Assert.Equal(2.0f, c.Mass);
            Assert.Equal(-42, c.CentreY);
            Assert.Contains("\"circles\": [[150, -520, -511]]", c.ToJson());
        }

        static List<string> FilesWithExtension(IFileSystem fs, string extension)
        {
            List<string> result = new List<string>();
            List<string> dirs = new List<string>();
            dirs.Add("data");
            foreach (string d in fs.ListDirectories("levels"))
                dirs.Add("levels/" + d);
            foreach (string dir in dirs)
            {
                foreach (string name in fs.ListFiles(dir))
                {
                    if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                        result.Add(dir + "/" + name);
                }
            }
            return result;
        }

        [GameDataFact]
        public void EveryShippedObModelParses()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            List<string> files = FilesWithExtension(fs, ".ob");
            Assert.True(files.Count >= 1742, "found " + files.Count);
            foreach (string path in files)
            {
                ObModel m = ObModel.Parse(fs.ReadAllText(path), path);
                Assert.Null(m.Validate());
            }
        }

        [GameDataFact]
        public void EveryShippedColFileParses()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            List<string> files = FilesWithExtension(fs, ".col");
            Assert.True(files.Count >= 891, "found " + files.Count);
            foreach (string path in files)
            {
                ColFile c = ColFile.Parse(fs.ReadAllText(path), path);
                Assert.True(c.Rects.Length >= 0);
            }
        }

        [GameDataFact]
        public void BarrelExportsToGltf()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            ObModel m = ObModel.Parse(fs.ReadAllText("levels/eriv/barrel.ob"), "barrel");
            string dir = Path.Combine(Path.GetTempPath(), "sb_model_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(dir, "barrel.gltf");
                string[] uris = new string[256];
                for (int i = 0; i < 256; i++)
                    uris[i] = "pages/page_" + i.ToString("D2") + ".png";
                GltfWriter.Write(m, path, uris);
                Assert.True(File.Exists(path));
                Assert.True(File.Exists(Path.Combine(dir, "barrel.bin")));
                Assert.Contains("\"version\": \"2.0\"", File.ReadAllText(path));
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }
    }
}
