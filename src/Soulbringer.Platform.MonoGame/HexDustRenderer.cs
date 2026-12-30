// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Fx;

namespace Soulbringer.Platform.MonoGame
{
    // Original hex dust: page 91, first eight 16x16 frames at v=48 (0x683ed0).
    public class HexDustRenderer : System.IDisposable
    {
        public Soulbringer.Atmosphere.DistanceFade Fade;
        GraphicsDevice device;
        BasicEffect effect;
        VertexPositionTexture[] verts = new VertexPositionTexture[60];
        static DepthStencilState depthRead;
        static BlendState add;

        public HexDustRenderer(GraphicsDevice device, Texture2D page)
        {
            this.device = device;
            effect = new BasicEffect(device);
            effect.TextureEnabled = true;
            effect.Texture = page;
            if (depthRead == null)
            {
                depthRead = new DepthStencilState();
                depthRead.DepthBufferEnable = true;
                depthRead.DepthBufferWriteEnable = false;
                add = new BlendState();
                add.ColorSourceBlend = Blend.One;
                add.ColorDestinationBlend = Blend.One;
                add.AlphaSourceBlend = Blend.One;
                add.AlphaDestinationBlend = Blend.One;
            }
        }

        public void Dispose()
        {
            effect.Dispose();
        }

        public void Draw(List<HexDustParticle> particles, Matrix view, Matrix projection)
        {
            if (particles.Count == 0 || effect.Texture == null)
                return;
            if (verts.Length < particles.Count * 6)
                verts = new VertexPositionTexture[particles.Count * 6 + 60];
            Matrix inv = Matrix.Invert(view);
            Vector3 right = inv.Right, up = inv.Up;
            int n = 0;
            foreach (HexDustParticle s in particles)
            {
                if (!Soulbringer.Atmosphere.DistanceFade.Visible(Fade, s.X, s.Y)) continue;
                Vector3 r = right * s.HalfSize, u = up * s.HalfSize;
                Vector3 c = new Vector3(s.X, s.Height, s.Y);
                int u0, v0, u1, v1;
                u0 = (int)s.Age * 16; u1 = u0 + 16; v0 = 48; v1 = 64;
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
            device.DepthStencilState = depthRead;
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
