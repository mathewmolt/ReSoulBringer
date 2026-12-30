// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Atmosphere;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // Draws Weather's flakes as camera-facing squares (half-size = flake size in world units) and the ground marks
    // as flat squares, both with the animation frame's 24x24 cell of page 68, added to the frame (the glow pages
    // are additive: black = invisible). was: gfx_draw_record_billboard_frame_plain (0x47c5f0),
    // gfx_draw_billboard_sprite (0x5d84cc)
    public class SnowRenderer
    {
        GraphicsDevice device;
        Texture2D page;
        BasicEffect effect;
        VertexPositionTexture[] verts = new VertexPositionTexture[0];
        static DepthStencilState depthRead;
        static BlendState add;

        public SnowRenderer(GraphicsDevice device, Texture2D page)
        {
            this.device = device;
            this.page = page;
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

        public void Draw(Weather w, IGroundHeight ground, Matrix view, Matrix projection)
        {
            int count = w.Flakes.Count + w.Splats.Count;
            if (count == 0 || page == null)
                return;
            if (verts.Length < count * 6)
                verts = new VertexPositionTexture[count * 6 + 600];
            Matrix inv = Matrix.Invert(view);
            Vector3 right = inv.Right;
            Vector3 up = inv.Up;
            int n = 0;
            for (int i = 0; i < w.Flakes.Count; i++)
            {
                SnowFlake f = w.Flakes[i];
                Vector3 c = new Vector3(f.X, f.Z, f.Y);
                Vector3 r = right * f.Size, u = up * f.Size;
                Quad(ref n, c - r + u, c + r + u, c + r - u, c - r - u, (int)f.Frame);
            }
            for (int i = 0; i < w.Splats.Count; i++)
            {
                SnowSplat s = w.Splats[i];
                Quad(ref n, Ground(ground, s, s.X0, s.Y0), Ground(ground, s, s.X1, s.Y0), Ground(ground, s, s.X1, s.Y1),
                    Ground(ground, s, s.X0, s.Y1), s.Frame);
            }
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.LinearClamp;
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

        static Vector3 Ground(IGroundHeight g, SnowSplat s, float x, float y)
        {
            return new Vector3(x, s.CornerHeight(g.GroundHeight(x, y)) + 2.0f, y);
        }

        void Quad(ref int n, Vector3 a, Vector3 b, Vector3 c, Vector3 d, int frame)
        {
            int u0, v0, u1, v1;
            Weather.FrameUv(frame, out u0, out v0, out u1, out v1);
            Vector2 ta = new Vector2(u0 / 256.0f, v0 / 256.0f), tb = new Vector2(u1 / 256.0f, v0 / 256.0f);
            Vector2 tc = new Vector2(u1 / 256.0f, v1 / 256.0f), td = new Vector2(u0 / 256.0f, v1 / 256.0f);
            verts[n++] = new VertexPositionTexture(a, ta);
            verts[n++] = new VertexPositionTexture(b, tb);
            verts[n++] = new VertexPositionTexture(c, tc);
            verts[n++] = new VertexPositionTexture(c, tc);
            verts[n++] = new VertexPositionTexture(d, td);
            verts[n++] = new VertexPositionTexture(a, ta);
        }
    }
}
