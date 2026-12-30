// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Model;
using Soulbringer.Items;

namespace Soulbringer.Ui
{
    // Item models drawn in inventory slots as the original does (inv_draw_item_model_at_screen 0x53d63c,
    // inv_draw_item_model_animated_at_screen 0x53ef7c): the item's own world model, recentred on its bounding box,
    // turned by its three icrot.dat angles, scaled so its largest radius is 22 art pixels (0x6b84cc = 0x16, x 1/768 of
    // the screen width), orthographic, flat-shaded by a headlight. The item on the cursor wobbles (three sines of
    // +-0.3927 rad) and is 1.1 times larger.
    public class ItemIcons
    {
        public const float RadiusPixels = 22.0f;        // 0x6b84cc (22) x 1/768 (0x368a8f8) of the screen width
        public const float HeldScale = 1.1f;            // 0x368a910
        public const float WobbleAmplitude = 0.392657475f;
        public static readonly float[] WobbleRates = { 0.019154023f, 0.013424187f, 0.005994771f };   // per game tick
        public const float TicksPerSecond = 60.0f;      // assumption: the timer tick the rates are per (0x355912c)

        public Soulbringer.World.ObModelCache Models;
        Dictionary<string, float[]> angles = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, ItemIconMesh> cache = new Dictionary<string, ItemIconMesh>(StringComparer.OrdinalIgnoreCase);
        float[] phase = new float[3];
        Item wobbling;

        public ItemIcons(IFileSystem fs, Soulbringer.World.ObModelCache models)
        {
            Models = models;
            if (fs != null && fs.Exists("data/icrot.dat"))
                ReadAngles(fs.ReadAllText("data/icrot.dat"));
        }

        // data/icrot.dat: "<model>.ob" then "a,b,c" per model (the model record's +0x20/+0x24/+0x28; the
        // console's misc_icrot_dat_save 0x4c7390 writes the same layout).
        void ReadAngles(string text)
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string name = lines[i].Trim();
                string[] p = lines[i + 1].Trim().Split(',');
                if (name.Length == 0 || p.Length < 3)
                    continue;
                if (name.EndsWith(".ob", StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - 3);
                float[] a = new float[3];
                for (int k = 0; k < 3; k++)
                    a[k] = float.Parse(p[k], CultureInfo.InvariantCulture);
                angles[name] = a;
            }
        }

        public float[] Angles(string model)
        {
            float[] a;
            return model != null && angles.TryGetValue(model, out a) ? a : new float[3];
        }

        // Advances the cursor item's wobble; phases restart when the item changes (0x21827a8).
        public void Update(Item held, float seconds)
        {
            if (held != wobbling)
            {
                wobbling = held;
                phase[0] = phase[1] = phase[2] = 0;
            }
            if (held == null)
                return;
            float ticks = seconds * TicksPerSecond;
            for (int k = 0; k < 3; k++)
                phase[k] += ticks * WobbleRates[k];
        }

        // The icon of an item (gold by amount); held = the wobbling, enlarged cursor version.
        public ItemIconMesh Get(Item it, bool held)
        {
            string name = Soulbringer.Play.PlaySession.ItemModelName(it);
            if (name == null || Models == null)
                return null;
            if (!held)
            {
                ItemIconMesh m;
                if (cache.TryGetValue(name, out m))
                    return m;
            }
            ObModel model = Models.Get(name);
            if (model == null)
            {
                if (!held)
                    cache[name] = null;
                return null;
            }
            float[] a = Angles(name);
            float aa = a[0], ab = a[1], ac = a[2], scale = 1.0f;
            if (held)
            {
                aa += (float)Math.Sin(phase[0]) * WobbleAmplitude;
                ab += (float)Math.Sin(phase[1]) * WobbleAmplitude;
                ac += (float)Math.Sin(phase[2]) * WobbleAmplitude;
                scale = HeldScale;
            }
            ItemIconMesh mesh = Build(model, aa, ab, ac, RadiusPixels * scale);
            if (!held)
                cache[name] = mesh;
            return mesh;
        }

        struct P
        {
            public float X, Y, Z;
        }

        // was: the vertex and face passes of inv_draw_item_model_at_screen.
        public static ItemIconMesh Build(ObModel model, float a, float b, float c, float radius)
        {
            int n = model.Vertices.Length;
            float minX = 32767, maxX = -32767, minY = 32767, maxY = -32767, minZ = 32767, maxZ = -32767;
            for (int i = 0; i < n; i++)
            {
                ObVertex v = model.Vertices[i];
                float x = v.X * 0.01f, y = v.Y * 0.01f, z = v.Z * 0.01f;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
                if (z < minZ) minZ = z;
                if (z > maxZ) maxZ = z;
            }
            int ox = (int)(-(maxX + minX) * 0.5), oy = (int)(-(maxY + minY) * 0.5), oz = (int)(-(maxZ + minZ) * 0.5);
            float maxR = 1.0f;
            P[] cen = new P[n];
            for (int i = 0; i < n; i++)
            {
                ObVertex v = model.Vertices[i];
                cen[i].X = v.X * 0.01f + ox;
                cen[i].Y = v.Y * 0.01f + oy;
                cen[i].Z = v.Z * 0.01f + oz;
                float r = (float)Math.Sqrt(cen[i].X * cen[i].X + cen[i].Y * cen[i].Y + cen[i].Z * cen[i].Z);
                if (r > maxR)
                    maxR = r;
            }
            float scale = radius / maxR;
            double ca = Math.Cos(a), sa = Math.Sin(a), cb = Math.Cos(b), sb = Math.Sin(b), cc = Math.Cos(c), sc = Math.Sin(c);
            P[] scr = new P[n];
            float eMinX = 0, eMaxX = 0, eMinY = 0, eMaxY = 0;
            for (int i = 0; i < n; i++)
            {
                double nx = ca * cen[i].X - cen[i].Y * sa;
                double ny = ca * cen[i].Y + sa * cen[i].X;
                double z = cen[i].Z;
                double y2 = cb * ny - sb * z;
                double z2 = sb * ny + cb * z;
                double x3 = z2 * sc + cc * nx;
                double z3 = -nx * sc + cc * z2;
                scr[i].X = (float)(scale * x3);
                scr[i].Y = (float)(scale * y2);
                scr[i].Z = (float)(scale * z3 + 8000.0);
                if (cen[i].X < eMinX) eMinX = cen[i].X;
                if (cen[i].X > eMaxX) eMaxX = cen[i].X;
                if (cen[i].Y < eMinY) eMinY = cen[i].Y;
                if (cen[i].Y > eMaxY) eMaxY = cen[i].Y;
            }
            // centring by the (unrotated) extents, as the original
            float px = (int)(-(eMaxX * scale + eMinX * scale) * 0.5f), py = (int)(-(eMaxY * scale + eMinY * scale) * 0.5f);
            List<Tri> tris = new List<Tri>();
            foreach (ObObject obj in model.Objects)
            {
                for (int k = 0; k < obj.TriangleCount; k++)
                    AddFace(tris, model.Triangles[obj.FirstTriangle + k], obj, scr, px, py);
                for (int k = 0; k < obj.QuadCount; k++)
                    AddFace(tris, model.Quads[obj.FirstQuad + k], obj, scr, px, py);
            }
            // back to front: larger z is further (order key = average z)
            tris.Sort(CompareDepth);
            ItemIconMesh mesh = new ItemIconMesh();
            foreach (Tri t in tris)
            {
                mesh.Vertices.Add(t.A);
                mesh.Vertices.Add(t.B);
                mesh.Vertices.Add(t.C);
                mesh.Pages.Add(t.Page);
                mesh.Shades.Add(t.Shade);
            }
            return mesh;
        }

        class Tri
        {
            public ItemIconMesh.Vertex A, B, C;
            public float Z;
            public int Page;
            public byte Shade;
        }

        static int CompareDepth(Tri p, Tri q)
        {
            return q.Z.CompareTo(p.Z);
        }

        static void AddFace(List<Tri> tris, ObFace f, ObObject obj, P[] scr, float px, float py)
        {
            AddTri(tris, f, obj, scr, px, py, 0, 1, 2);
            if (f.Corners == 4)
                AddTri(tris, f, obj, scr, px, py, 0, 2, 3);
        }

        // Flat shade: the angle between the face normal and the vector from the screen centre to the face (a
        // viewer 1000 in front): (1 - angle / pi) * 64 - 32 into the 256-entry colour ramp at +0x80. Faces without
        // flags & 3 are back-face culled.
        static void AddTri(List<Tri> tris, ObFace f, ObObject obj, P[] scr, float px, float py, int i0, int i1, int i2)
        {
            P a = scr[obj.FirstVertex + f.Index[i0]], b = scr[obj.FirstVertex + f.Index[i1]], c = scr[obj.FirstVertex + f.Index[i2]];
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
            double vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            double avgZ = (a.Z + b.Z + c.Z) / 3.0;
            if ((f.Flags & 3) == 0 && nz > 0)
                return;   // facing away (the original's y-up screen space, z into the screen: gfx_tri_submit_if_front_facing_b 0x41e3e0)
            double lx = (a.X + b.X + c.X) / 3.0, ly = (a.Y + b.Y + c.Y) / 3.0, lz = avgZ - 1000.0;
            double nl = Math.Sqrt(nx * nx + ny * ny + nz * nz) * Math.Sqrt(lx * lx + ly * ly + lz * lz);
            double cos = nl > 0 ? (nx * lx + ny * ly + nz * lz) / nl : 1.0;
            if (cos > 1) cos = 1;
            if (cos < -1) cos = -1;
            double angle = Math.Acos(cos);
            int shade = (int)((1.0 - angle * 0.31834361487706303) * 64.0 - 32.0);
            Tri t = new Tri();
            t.A = V(a, f, i0, px, py);
            t.B = V(b, f, i1, px, py);
            t.C = V(c, f, i2, px, py);
            t.Z = (float)avgZ;
            t.Page = f.Page;
            // the colour ramp is not decoded: shade -32..32 -> brightness 0.45..1.0
            t.Shade = (byte)Math.Max(0, Math.Min(255, 185 + shade * 2));
            tris.Add(t);
        }

        static ItemIconMesh.Vertex V(P p, ObFace f, int k, float px, float py)
        {
            ItemIconMesh.Vertex v = new ItemIconMesh.Vertex();
            // The original builds y up and submits screen height - y (0x53d63c): flip into the UI's y-down space.
            // Culling and shading above stay in the original's y-up space, so winding and light are unchanged.
            v.X = p.X + px;
            v.Y = -(p.Y + py);
            v.U = f.U[k] / 256.0f;
            v.V = f.V[k] / 256.0f;
            return v;
        }
    }
}
