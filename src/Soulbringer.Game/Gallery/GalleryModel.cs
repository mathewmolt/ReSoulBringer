// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Model;
using Soulbringer.Maths;

namespace Soulbringer.Gallery
{
    // A .ob model ready to draw on its own: triangles per texture page in model space (render order x, up, z,
    // the file's axes after ObModel's swap) and the RGBA of every page it uses. Pages are found like a character's
    // (CharacterPageSource): the model's directory (tpageN files, then its packs), its parents, then data/.
    public class GalleryModel
    {
        public const int PageCount = 256;

        public string Source;
        public ObModel Model;
        public List<GalleryVertex>[] Triangles = new List<GalleryVertex>[PageCount];
        public bool[] TwoSided = new bool[PageCount];    // a page with any two-sided face is drawn without culling
        public byte[][] PageRgba = new byte[PageCount][];
        public List<int> MissingPages = new List<int>();
        public Vec3 Min;
        public Vec3 Max;

        public static GalleryModel Load(IFileSystem fs, string source)
        {
            GalleryModel g = new GalleryModel();
            g.Source = source;
            g.Model = ObModel.Parse(fs.ReadAllText(source), source);
            string problem = g.Model.Validate();
            if (problem != null)
                throw new FormatException(problem);
            for (int p = 0; p < PageCount; p++)
                g.Triangles[p] = new List<GalleryVertex>();
            g.Min = new Vec3(float.MaxValue, float.MaxValue, float.MaxValue);
            g.Max = new Vec3(float.MinValue, float.MinValue, float.MinValue);
            foreach (ObObject obj in g.Model.Objects)
            {
                for (int k = 0; k < obj.TriangleCount; k++)
                    g.AddFace(obj, g.Model.Triangles[obj.FirstTriangle + k]);
                for (int k = 0; k < obj.QuadCount; k++)
                    g.AddFace(obj, g.Model.Quads[obj.FirstQuad + k]);
            }
            if (g.Min.X > g.Max.X)
            {
                g.Min = new Vec3(0, 0, 0);
                g.Max = new Vec3(0, 0, 0);
            }
            // A pseudo character path in the model's directory, so the page search starts there.
            string stem = source.Substring(0, source.Length - 3);
            CharacterPageSource pages = new CharacterPageSource(fs, stem);
            for (int p = 0; p < PageCount; p++)
            {
                if (g.Triangles[p].Count == 0)
                    continue;
                string from;
                g.PageRgba[p] = pages.Decode(p, out from);
                if (g.PageRgba[p] == null)
                    g.MissingPages.Add(p);
            }
            return g;
        }

        void AddFace(ObObject obj, ObFace f)
        {
            GalleryVertex[] v = new GalleryVertex[f.Corners];
            for (int k = 0; k < f.Corners; k++)
            {
                ObVertex m = Model.Vertices[obj.FirstVertex + f.Index[k]];
                v[k].Position = new Vec3(m.X, m.Y, m.Z);
                v[k].U = f.U[k] / 256.0f;
                v[k].V = f.V[k] / 256.0f;
                Min = new Vec3(Math.Min(Min.X, m.X), Math.Min(Min.Y, m.Y), Math.Min(Min.Z, m.Z));
                Max = new Vec3(Math.Max(Max.X, m.X), Math.Max(Max.Y, m.Y), Math.Max(Max.Z, m.Z));
            }
            int page = f.Page;
            if ((f.Flags & 3) != 0)
                TwoSided[page] = true;
            List<GalleryVertex> list = Triangles[page];
            list.Add(v[0]);
            list.Add(v[1]);
            list.Add(v[2]);
            if (f.Corners == 4)
            {
                list.Add(v[0]);
                list.Add(v[2]);
                list.Add(v[3]);
            }
        }

        public int TriangleCount()
        {
            int n = 0;
            for (int p = 0; p < PageCount; p++)
                n += Triangles[p].Count / 3;
            return n;
        }
    }
}
