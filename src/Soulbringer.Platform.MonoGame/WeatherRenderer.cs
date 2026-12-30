// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Atmosphere;

namespace Soulbringer.Platform.MonoGame
{
    // Draws Weather's rain, hail, mist and sand (snow: SnowRenderer), added to the frame like the other g_fx_pool10k
    // sprites (black-backed pages 68 and 71), depth-tested, not written. Three shapes, all in the camera plane:
    //   oriented square (rain drop, splash): texture "down" along the projected direction, corners at the sprite size
    //     from the centre (a square of side size * sqrt 2); a still splash points up, so it is drawn upside down.
    //     was: gfx_draw_billboard_sprite_oriented (0x4deb5c) via 0x5677b0 (drop: direction (vel + wind) * 10) and
    //     0x4f5a90 (splash: velocity 0)
    //   plain square (hail): half-side = size, the texture upside down. was: gfx_draw_billboard_sprite (0x5d84cc)
    //   streak (mist, sand): from the particle along its velocity (at least 20 long) x 1.5, half-width 10, the ends
    //     reaching 7 past both points. was: fx_pool10k_draw_streak_quad (0x562820), gfx_draw_segment_quad_lit (0x56290c)
    // NF-012: like the other additive effects, nothing is drawn beyond the outer fade radius.
    public class WeatherRenderer
    {
        const float Diagonal = 0.70710678f;
        GraphicsDevice device;
        Texture2D dropPage, streakPage;
        BasicEffect effect;
        VertexPositionTexture[] drops = new VertexPositionTexture[0];
        VertexPositionTexture[] streaks = new VertexPositionTexture[0];
        static DepthStencilState depthRead;
        static BlendState add;
        public DistanceFade Fade;

        public WeatherRenderer(GraphicsDevice device, Texture2D dropPage, Texture2D streakPage)
        {
            this.device = device;
            this.dropPage = dropPage;
            this.streakPage = streakPage;
            effect = new BasicEffect(device);
            effect.TextureEnabled = true;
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

        public void Draw(Weather w, Matrix view, Matrix projection)
        {
            int count = w.Particles.Count;
            if (count == 0)
                return;
            if (drops.Length < count * 6)
            {
                drops = new VertexPositionTexture[count * 6 + 600];
                streaks = new VertexPositionTexture[count * 6 + 600];
            }
            Matrix inv = Matrix.Invert(view);
            Vector3 right = inv.Right;
            Vector3 up = inv.Up;
            float wx = w.WindX.Current, wy = w.WindY.Current;
            int nd = 0, ns = 0;
            for (int i = 0; i < count; i++)
            {
                WeatherParticle p = w.Particles[i];
                if (!DistanceFade.Visible(Fade, p.X, p.Y))
                    continue;
                int u0, v0, u1, v1;
                Weather.SpriteUv(p, out u0, out v0, out u1, out v1);
                Vector3 c = new Vector3(p.X, p.Z, p.Y);
                switch (p.Kind)
                {
                    case WeatherParticleKind.RainDrop:
                        Oriented(drops, ref nd, c, new Vector3((p.VelX + wx) * 10, p.VelZ * 10, (p.VelY + wy) * 10),
                            right, up, p.Size * Diagonal, u0, v0, u1, v1);
                        break;
                    case WeatherParticleKind.RainSplash:
                        Oriented(drops, ref nd, c, Vector3.Zero, right, up, p.Size * Diagonal, u0, v0, u1, v1);
                        break;
                    case WeatherParticleKind.Hail:
                    case WeatherParticleKind.HailBounce:
                        Oriented(drops, ref nd, c, Vector3.Zero, right, up, p.Size, u0, v0, u1, v1);
                        break;
                    default:
                        Streak(streaks, ref ns, c, new Vector3(p.VelX, p.VelZ, p.VelY), p.Length, right, up,
                            p.Width * 0.5f * Diagonal, u0, v0, u1, v1);
                        break;
                }
            }
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.LinearClamp;
            device.BlendState = add;
            device.DepthStencilState = depthRead;
            effect.World = Matrix.Identity;
            effect.View = view;
            effect.Projection = projection;
            Submit(dropPage, drops, nd);
            Submit(streakPage, streaks, ns);
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.Default;
        }

        void Submit(Texture2D page, VertexPositionTexture[] verts, int n)
        {
            if (n == 0 || page == null)
                return;
            effect.Texture = page;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, verts, 0, n / 3);
            }
        }

        // The screen direction of `dir` as camera-plane axes: d = texture down, s = texture right (d turned a quarter
        // anticlockwise on screen). A zero projection counts as straight up (FPATAN(0, 0) = 0).
        static void Axes(Vector3 dir, Vector3 right, Vector3 up, out Vector3 d, out Vector3 s)
        {
            float dx = Vector3.Dot(dir, right), dy = Vector3.Dot(dir, up);
            float len = (float)System.Math.Sqrt(dx * dx + dy * dy);
            if (len == 0)
            {
                dx = 0;
                dy = 1;
            }
            else
            {
                dx /= len;
                dy /= len;
            }
            d = right * dx + up * dy;
            s = right * -dy + up * dx;
        }

        static void Oriented(VertexPositionTexture[] verts, ref int n, Vector3 c, Vector3 dir, Vector3 right, Vector3 up,
            float k, int u0, int v0, int u1, int v1)
        {
            Vector3 d, s;
            Axes(dir, right, up, out d, out s);
            d *= k;
            s *= k;
            Quad(verts, ref n, c - s - d, c + s - d, c + s + d, c - s + d, u0, v0, u1, v1);
        }

        static void Streak(VertexPositionTexture[] verts, ref int n, Vector3 c, Vector3 vel, float length, Vector3 right,
            Vector3 up, float k, int u0, int v0, int u1, int v1)
        {
            float len = vel.Length();
            if (len == 0)
                return;   // the original scales a zero vector to NaN (math_vec3_set_min_length 0x552c08): nothing shows
            if (len <= 20.0f)
                vel *= 20.0f / len;   // 0x368d46c
            Vector3 end = c + vel * length;
            Vector3 d, s;
            Axes(end - c, right, up, out d, out s);
            d *= k;
            s *= k;
            Quad(verts, ref n, c - s - d, c + s - d, end + s + d, end - s + d, u0, v0, u1, v1);
        }

        static void Quad(VertexPositionTexture[] verts, ref int n, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            int u0, int v0, int u1, int v1)
        {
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
