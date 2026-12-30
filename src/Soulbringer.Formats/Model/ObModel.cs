// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Model
{
    // A parsed .ob model file ("SJLOBFILEV1.0", text).  See docs/formats/ob-models.md.
    public class ObModel
    {
        public const string Magic = "SJLOBFILEV1.0";

        public string Name;
        public ObVertex[] Vertices;
        public ObObject[] Objects;
        public ObFace[] Triangles;   // POLY3 list
        public ObFace[] Quads;       // POLY4 list followed by the FACE4 list

        // was: model_load_ob_file (0x55e4e4)
        public static ObModel Parse(string text, string name)
        {
            TextTokens t = new TextTokens(text, name);
            ObModel m = new ObModel();
            m.Name = name;
            t.Expect(Magic);
            t.Expect("VTXS");
            int nVerts = t.NextInt();
            t.Expect("OBJS");
            int nObjs = t.NextInt();
            t.Expect("POLY4");
            int nPoly4 = t.NextInt();
            t.Expect("POLY3");
            int nPoly3 = t.NextInt();
            t.Expect("FACE4");
            int nFace4 = t.NextInt();
            if (nVerts < 0 || nObjs < 0 || nPoly4 < 0 || nPoly3 < 0 || nFace4 < 0)
                throw new FormatException(name + ": negative count in header");

            t.Expect("VTXS");
            m.Vertices = new ObVertex[nVerts];
            for (int i = 0; i < nVerts; i++)
            {
                int a = t.NextInt();
                int b = t.NextInt();
                int c = t.NextInt();
                m.Vertices[i].X = a;
                m.Vertices[i].Y = c;
                m.Vertices[i].Z = b;
            }

            t.Expect("OBJS");
            m.Objects = new ObObject[nObjs];
            for (int i = 0; i < nObjs; i++)
            {
                ObObject o = new ObObject();
                o.VertexCount = t.NextInt();
                o.TriangleCount = t.NextInt();
                o.QuadCount = t.NextInt();
                o.Face4Count = t.NextInt();
                o.FirstTriangle = t.NextInt();
                o.FirstQuad = t.NextInt();
                o.FirstFace4 = t.NextInt();
                o.FirstVertex = t.NextInt();
                m.Objects[i] = o;
            }

            t.Expect("POLY4");
            m.Quads = new ObFace[nPoly4 + nFace4];
            for (int i = 0; i < nPoly4; i++)
            {
                ObFace f = new ObFace();
                f.Corners = 4;
                for (int k = 0; k < 4; k++)
                    f.Index[k] = t.NextInt();
                for (int k = 0; k < 4; k++)
                    f.U[k] = t.NextInt();
                for (int k = 0; k < 4; k++)
                    f.V[k] = t.NextInt();
                f.Page = (byte)t.NextInt();
                f.Flags = t.NextIntOnFollowingLine() ? (byte)t.NextInt() : (byte)0;   // levels/mine/store.ob omits it
                m.Quads[i] = f;
            }

            t.Expect("POLY3");
            m.Triangles = new ObFace[nPoly3];
            for (int i = 0; i < nPoly3; i++)
            {
                ObFace f = new ObFace();
                f.Corners = 3;
                for (int k = 0; k < 3; k++)
                    f.Index[k] = t.NextInt();
                for (int k = 0; k < 3; k++)
                    f.U[k] = t.NextInt();
                for (int k = 0; k < 3; k++)
                    f.V[k] = t.NextInt();
                f.Page = (byte)t.NextInt();
                f.Flags = t.NextIntOnFollowingLine() ? (byte)t.NextInt() : (byte)0;
                m.Triangles[i] = f;
            }

            t.Expect("FACE4");
            for (int i = 0; i < nFace4; i++)
            {
                ObFace f = new ObFace();
                f.Corners = 4;
                f.Index[0] = t.NextInt();
                f.Index[1] = t.NextInt();
                for (int k = 0; k < 4; k++)
                    f.U[k] = t.NextInt();
                for (int k = 0; k < 4; k++)
                    f.V[k] = t.NextInt();
                f.Page = (byte)t.NextInt();
                f.Flags = (byte)t.NextInt();
                f.Extra = t.NextInt();
                m.Quads[nPoly4 + i] = f;
            }
            return m;
        }

        // Checks that object ranges and face indices stay inside the file's lists; returns a message or null.
        public string Validate()
        {
            for (int i = 0; i < Objects.Length; i++)
            {
                ObObject o = Objects[i];
                if (o.FirstVertex < 0 || o.FirstVertex + o.VertexCount > Vertices.Length)
                    return "object " + i + " vertex range outside the file";
                if (o.FirstTriangle < 0 || o.FirstTriangle + o.TriangleCount > Triangles.Length)
                    return "object " + i + " triangle range outside the file";
                if (o.FirstQuad < 0 || o.FirstQuad + o.QuadCount > Quads.Length)
                    return "object " + i + " quad range outside the file";
                for (int k = 0; k < o.TriangleCount; k++)
                {
                    string r = CheckFace(Triangles[o.FirstTriangle + k], o);
                    if (r != null)
                        return "object " + i + " triangle " + k + ": " + r;
                }
                for (int k = 0; k < o.QuadCount; k++)
                {
                    string r = CheckFace(Quads[o.FirstQuad + k], o);
                    if (r != null)
                        return "object " + i + " quad " + k + ": " + r;
                }
            }
            return null;
        }

        static string CheckFace(ObFace f, ObObject o)
        {
            for (int c = 0; c < f.Corners; c++)
            {
                if (f.Index[c] < 0 || f.Index[c] >= o.VertexCount)
                    return "vertex index " + f.Index[c] + " outside 0.." + (o.VertexCount - 1);
            }
            return null;
        }

        public int FaceCount()
        {
            return Triangles.Length + Quads.Length;
        }
    }
}
