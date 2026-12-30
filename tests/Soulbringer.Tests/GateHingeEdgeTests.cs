// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Model;
using Xunit;

namespace Soulbringer.Tests
{
    // Seen in play: the open town gate (levels/faith door deriv_faith, parts gate1#48/#49, and the other gate1 doors)
    // shows a see-through strip on its thin hinge-side edge. Root cause is the original data, not the rebuild:
    // gate1.ob is a closed shell with consistent winding (all 24 faces load, none lost to culling), but the six
    // hinge-edge triangles (the x = 0 plane) map u 0..40, v 0..208 of page 18, and most of those texels are
    // palette index 0, the transparent key (docs/formats/texture-pages.md). The original keys them out too.
    public class GateHingeEdgeTests
    {
        [GameDataFact]
        public void Gate1HingeEdgeIsKeyedInTheOriginalData()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ObModel m = ObModel.Parse(System.Text.Encoding.ASCII.GetString(fs.ReadAllBytes("levels/faith/gate1.ob")), "gate1");
            Assert.Null(m.Validate());
            Assert.Equal(24, m.Triangles.Length);
            Assert.Empty(m.Quads);

            // Consistent winding: no edge is used twice in the same direction (the hinge corners have T-junctions, so
            // closure is not checked edge by edge).
            Dictionary<long, int> edges = new Dictionary<long, int>();
            foreach (ObFace f in m.Triangles)
            {
                Assert.Equal(0, f.Flags & 3);   // one-sided: drawn with culling
                for (int k = 0; k < 3; k++)
                {
                    long key = f.Index[k] * 100L + f.Index[(k + 1) % 3];
                    Assert.False(edges.ContainsKey(key), "edge used twice in the same direction: winding flipped");
                    edges[key] = 1;
                }
            }
            // The hinge edge (all corners at x = 0) samples mostly transparent texels of page 18.
            PagePack pack = PagePack.Read(fs.ReadAllBytes("levels/faith/bins.bin"), false);
            int src = PagePack.DataOffset + pack.SlotOfPage[18] * pack.SlotSize;
            int hinge = 0, keyed = 0, samples = 0;
            foreach (ObFace f in m.Triangles)
            {
                if (m.Vertices[f.Index[0]].X != 0 || m.Vertices[f.Index[1]].X != 0 || m.Vertices[f.Index[2]].X != 0)
                    continue;
                hinge++;
                Assert.Equal(18, f.Page);
                for (int i = 1; i < 10; i++)
                    for (int j = 1; j < 10 - i; j++)
                    {
                        float wa = i / 10f, wb = j / 10f, wc = 1 - wa - wb;
                        int u = (int)(f.U[0] * wa + f.U[1] * wb + f.U[2] * wc);
                        int v = (int)(f.V[0] * wa + f.V[1] * wb + f.V[2] * wc);
                        samples++;
                        if (pack.Data[src + v * PagePack.PageSide + u] == 0) keyed++;
                    }
            }
            Assert.Equal(6, hinge);
            Assert.True(keyed * 2 > samples, keyed + " of " + samples + " hinge texels keyed");
        }

        // OB-011 (docs/original-bug-fixes.md): at run time the six hinge triangles of each listed level's gate1.ob are
        // remapped onto a solid wooden strip of that level's gate page; every other face and all raw data stay as shipped,
        // and the off switch keeps the shipped UVs.
        [GameDataTheory]
        [InlineData("faith", 18)] [InlineData("eriv", 18)] [InlineData("nforest", 18)] [InlineData("southsq", 18)]
        [InlineData("market", 29)] [InlineData("emoors", 23)]
        public void OB011HingeEdgeSamplesOnlySolidTexelsUnlessFixesOff(string level, int page)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string path = "levels/" + level + "/gate1.ob";
            ObModel raw = ObModel.Parse(fs.ReadAllText(path), path);
            PagePack pack = PagePack.Read(fs.ReadAllBytes("levels/" + level + "/bins.bin"), false);
            int src = PagePack.DataOffset + pack.SlotOfPage[page] * pack.SlotSize;

            ObModel fixedModel = new Soulbringer.World.ObModelCache(fs, level).Get("gate1");
            Soulbringer.World.ObModelCache off = new Soulbringer.World.ObModelCache(fs, level);
            off.OriginalModels = true;
            ObModel offModel = off.Get("gate1");

            int changed = 0, rawKeyed = 0;
            for (int t = 0; t < raw.Triangles.Length; t++)
            {
                ObFace r = raw.Triangles[t], f = fixedModel.Triangles[t], o = offModel.Triangles[t];
                Assert.Equal(r.U, o.U);
                Assert.Equal(r.V, o.V);
                Assert.Equal(r.Index, f.Index);
                Assert.Equal(r.Page, f.Page);
                Assert.Equal(r.Flags, f.Flags);
                bool hinge = raw.Vertices[r.Index[0]].X == 0 && raw.Vertices[r.Index[1]].X == 0 && raw.Vertices[r.Index[2]].X == 0;
                if (!hinge)
                {
                    Assert.Equal(r.U, f.U);
                    Assert.Equal(r.V, f.V);
                    continue;
                }
                changed++;
                Assert.Equal(page, f.Page);
                rawKeyed += KeyedInBox(pack, src, r, 0);
                // Every texel in the face's UV box, widened by one texel for filtering, is non-zero.
                Assert.Equal(0, KeyedInBox(pack, src, f, 1));
                int u0 = System.Math.Min(f.U[0], System.Math.Min(f.U[1], f.U[2])), u1 = System.Math.Max(f.U[0], System.Math.Max(f.U[1], f.U[2]));
                int v0 = System.Math.Min(f.V[0], System.Math.Min(f.V[1], f.V[2])), v1 = System.Math.Max(f.V[0], System.Math.Max(f.V[1], f.V[2]));
                Assert.True(v1 - v0 > u1 - u0, "edge length runs along v");
            }
            Assert.Equal(6, changed);
            Assert.True(rawKeyed > 0, "the shipped hinge UVs sample keyed texels (the bug shows)");
            Assert.Equal(raw.Vertices, fixedModel.Vertices);
        }

        static int KeyedInBox(PagePack pack, int src, ObFace f, int pad)
        {
            int u0 = 255, u1 = 0, v0 = 255, v1 = 0, keyed = 0;
            for (int k = 0; k < 3; k++)
            {
                u0 = System.Math.Min(u0, f.U[k]); u1 = System.Math.Max(u1, f.U[k]);
                v0 = System.Math.Min(v0, f.V[k]); v1 = System.Math.Max(v1, f.V[k]);
            }
            for (int v = v0 - pad; v <= v1 + pad; v++)
                for (int u = u0 - pad; u <= u1 + pad; u++)
                    if (pack.Data[src + (v & 255) * PagePack.PageSide + (u & 255)] == 0) keyed++;
            return keyed;
        }

        // Skipped levels (OB-011 table): faith1/market1 never place gate1; ravcar's gate1 maps its hinge onto solid texels
        // of page 3; hadesrim's gate1 is a different 2-triangle model. All stay exactly as shipped, as does a non-gate model.
        [GameDataTheory]
        [InlineData("faith1", "gate1")] [InlineData("market1", "gate1")] [InlineData("ravcar", "gate1")]
        [InlineData("hadesrim", "gate1")] [InlineData("eriv", "barrel")]
        public void OB011LeavesOtherModelsUntouched(string level, string model)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string path = "levels/" + level + "/" + model + ".ob";
            ObModel raw = ObModel.Parse(fs.ReadAllText(path), path);
            ObModel m = new Soulbringer.World.ObModelCache(fs, level).Get(model);
            for (int t = 0; t < raw.Triangles.Length; t++)
            {
                Assert.Equal(raw.Triangles[t].U, m.Triangles[t].U);
                Assert.Equal(raw.Triangles[t].V, m.Triangles[t].V);
            }
        }
    }
}
