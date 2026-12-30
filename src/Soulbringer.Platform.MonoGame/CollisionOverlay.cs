// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Physics;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // Debug overlay of the collision shapes around the hero (console --showcoll): terrain cell rectangles in red
    // with a cross, object .col polygons in yellow, circles in cyan, the doors' shapes (CollisionWorld.Extra)
    // in magenta and the hero's circle in green, drawn on the ground through everything.
    public class CollisionOverlay
    {
        readonly GraphicsDevice device;
        readonly BasicEffect effect;
        readonly List<VertexPositionColor> v = new List<VertexPositionColor>();

        public CollisionOverlay(GraphicsDevice device)
        {
            this.device = device;
            effect = new BasicEffect(device);
            effect.VertexColorEnabled = true;
        }

        public void Draw(CollisionWorld world, IGroundHeight ground, float heroX, float heroY, float heroRadius,
            Matrix view, Matrix projection, float range = 3000)
        {
            v.Clear();
            AddWorld(world, ground, heroX, heroY, false, range);
            if (world.Extra != null)
                AddWorld(world.Extra, ground, heroX, heroY, true, range);
            Circle(ground, heroX, heroY, heroRadius, Color.Lime);
            if (v.Count == 0)
                return;
            device.DepthStencilState = DepthStencilState.None;
            device.BlendState = BlendState.Opaque;
            device.RasterizerState = RasterizerState.CullNone;
            effect.World = Matrix.Identity;
            effect.View = view;
            effect.Projection = projection;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.LineList, v.ToArray(), 0, v.Count / 2);
            }
            device.DepthStencilState = DepthStencilState.Default;
        }

        void AddWorld(CollisionWorld w, IGroundHeight ground, float hx, float hy, bool extra, float range)
        {
            for (int i = 0; i < w.Polygons.Count; i++)
            {
                float[] p = w.Polygons[i];
                if (Math.Abs(p[0] - hx) > range || Math.Abs(p[1] - hy) > range)
                    continue;
                bool terrain = !extra && i < w.TerrainRectCount;
                Color c = extra ? Color.Magenta : terrain ? Color.Red : Color.Yellow;
                int n = p.Length / 2;
                for (int a = 0, b = n - 1; a < n; b = a++)
                    Line(ground, p[b * 2], p[b * 2 + 1], p[a * 2], p[a * 2 + 1], c);
                if (terrain)
                    Line(ground, p[0], p[1], p[4], p[5], c);
            }
            foreach (float[] c in w.Circles)
            {
                if (Math.Abs(c[0] - hx) <= range && Math.Abs(c[1] - hy) <= range)
                    Circle(ground, c[0], c[1], c[2], extra ? Color.Magenta : Color.Cyan);
            }
        }

        void Circle(IGroundHeight ground, float x, float y, float r, Color c)
        {
            const int Segments = 16;
            for (int i = 0; i < Segments; i++)
            {
                double a0 = i * Math.PI * 2 / Segments, a1 = (i + 1) * Math.PI * 2 / Segments;
                Line(ground, x + r * (float)Math.Cos(a0), y + r * (float)Math.Sin(a0),
                    x + r * (float)Math.Cos(a1), y + r * (float)Math.Sin(a1), c);
            }
        }

        // A line on the ground, split every 64 units so it follows the terrain.
        void Line(IGroundHeight ground, float x0, float y0, float x1, float y1, Color c)
        {
            float len = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            int n = Math.Max(1, (int)(len / 64));
            Vector3 prev = At(ground, x0, y0);
            for (int i = 1; i <= n; i++)
            {
                float t = (float)i / n;
                Vector3 next = At(ground, x0 + (x1 - x0) * t, y0 + (y1 - y0) * t);
                v.Add(new VertexPositionColor(prev, c));
                v.Add(new VertexPositionColor(next, c));
                prev = next;
            }
        }

        static Vector3 At(IGroundHeight ground, float x, float y)
        {
            return new Vector3(x, ground.GroundHeight(x, y) + 4, y);
        }
    }
}
