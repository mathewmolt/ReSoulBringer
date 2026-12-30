// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Items;

namespace Soulbringer.Platform.MonoGame
{
    // Draws the ground-item twinkles as camera-facing squares (half-size GroundSparkles.HalfSize) with the frame's
    // 16x16 cell of page 89, added to the frame (black = invisible), after the world and without the depth test, so a
    // twinkle on an item inside a bush, box or other larger object is still seen (rebuild choice,
    // 2026-10-23; the original's depth state for the record billboard is not traced). Only items in the drawn
    // region twinkle (TerrainViewer.GroundItemsInView), so this does not show items far behind walls.
    // was: gfx_draw_record_billboard_frame_plain (0x47c5f0), gfx_draw_billboard_sprite (0x5d84cc)
    public class SparkleRenderer
    {
        public Soulbringer.Atmosphere.DistanceFade Fade;
        GraphicsDevice device;
        BasicEffect effect;
        VertexPositionTexture[] verts = new VertexPositionTexture[60];
        static DepthStencilState depthOff;
        static BlendState add;

        public SparkleRenderer(GraphicsDevice device, Texture2D page)
        {
            this.device = device;
            effect = new BasicEffect(device);
            effect.TextureEnabled = true;
            effect.Texture = page;
            if (depthOff == null)
            {
                depthOff = new DepthStencilState();
                depthOff.DepthBufferEnable = false;
                depthOff.DepthBufferWriteEnable = false;
                add = new BlendState();
                add.ColorSourceBlend = Blend.One;
                add.ColorDestinationBlend = Blend.One;
                add.AlphaSourceBlend = Blend.One;
                add.AlphaDestinationBlend = Blend.One;
            }
        }

        public void Draw(List<Sparkle> sparkles, Matrix view, Matrix projection)
        {
            if (sparkles.Count == 0 || effect.Texture == null)
                return;
            if (verts.Length < sparkles.Count * 6)
                verts = new VertexPositionTexture[sparkles.Count * 6 + 60];
            Matrix inv = Matrix.Invert(view);
            Vector3 r = inv.Right * GroundSparkles.HalfSize, u = inv.Up * GroundSparkles.HalfSize;
            int n = 0;
            foreach (Sparkle s in sparkles)
            {
                if (!Soulbringer.Atmosphere.DistanceFade.Visible(Fade, s.X, s.Y)) continue;
                Vector3 c = new Vector3(s.X, s.Height, s.Y);
                int u0, v0, u1, v1;
                GroundSparkles.FrameUv(s.Variant, (int)s.Age, out u0, out v0, out u1, out v1);
                Vector2 ta = new Vector2(u0 / 256.0f, v0 / 256.0f), tb = new Vector2(u1 / 256.0f, v0 / 256.0f);
                Vector2 tc = new Vector2(u1 / 256.0f, v1 / 256.0f), td = new Vector2(u0 / 256.0f, v1 / 256.0f);
                Vector3 a = c - r + u, b = c + r + u, cc = c + r - u, d = c - r - u;
                verts[n++] = new VertexPositionTexture(a, ta);
                verts[n++] = new VertexPositionTexture(b, tb);
                verts[n++] = new VertexPositionTexture(cc, tc);
                verts[n++] = new VertexPositionTexture(cc, tc);
                verts[n++] = new VertexPositionTexture(d, td);
                verts[n++] = new VertexPositionTexture(a, ta);
            }
            if (n == 0) return;
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.PointClamp;
            device.BlendState = add;
            device.DepthStencilState = depthOff;
            effect.World = Matrix.Identity;
            effect.View = view;
            effect.Projection = projection;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, verts, 0, n / 3);
            }
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.Default;
        }
    }
}
