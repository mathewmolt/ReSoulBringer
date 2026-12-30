// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Combat;
using Soulbringer.Magic;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // Original descriptors from gfx_init_sprite_uv_tables (0x683ed0).
    public class SpiderRenderer : IDisposable
    {
        GraphicsDevice device;
        BasicEffect effect;
        Texture2D page88, page91;
        VertexPositionTexture[] vertices = new VertexPositionTexture[6];

        public SpiderRenderer(GraphicsDevice device)
        {
            this.device = device;
            effect = new BasicEffect(device);
            effect.TextureEnabled = true;
            page88 = Load(88); page91 = Load(91);
        }

        Texture2D Load(int page)
        {
            string path = Path.Combine(LevelLoader.AssetsDir(), "textures", "tpage" + page + ".png");
            if (!File.Exists(path)) return null;
            using (FileStream stream = File.OpenRead(path)) return Texture2D.FromStream(device, stream);
        }

        public void Draw(CombatSystem combat, Matrix view, Matrix projection)
        {
            effect.View = view; effect.Projection = projection; effect.World = Matrix.Identity;
            BlendState blend = device.BlendState;
            DepthStencilState depth = device.DepthStencilState;
            RasterizerState raster = device.RasterizerState;
            SamplerState sampler = device.SamplerStates[0];
            device.BlendState = BlendState.Additive;
            device.DepthStencilState = DepthStencilState.DepthRead;
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.LinearClamp;
            Matrix camera = Matrix.Invert(view);
            foreach (MagicProjectile p in combat.MagicProjectiles)
                if (p.NaturalDamage > 0) DrawGoo(p, camera);
            // the kraken's spit (0x148): art 0x20939b8 = Art(0), size 50, the same oriented draw 0x47c7e0
            foreach (MagicProjectile p in combat.KrakenMissiles)
                if (p.ActionId == CombatSystem.KrakenSpitSpell) DrawGoo(p, camera);
            foreach (SpiderEffect s in combat.SpiderEffects)
            {
                if (s.Decal)
                {
                    SpiderEffect.Art(s.Damage, out int page, out int x, out int y, out int w, out int h, out float size);
                    // 0x567490 splits at terrain cells rather than stretching one plane across a slope.
                    float r = s.Size;
                    for (float y0 = s.Y-r; y0 < s.Y+r;)
                    {
                        float y1 = Math.Min(s.Y+r, ((float)Math.Floor(y0 / 256) + 1) * 256);
                        for (float x0 = s.X-r; x0 < s.X+r;)
                        {
                            float x1 = Math.Min(s.X+r, ((float)Math.Floor(x0 / 256) + 1) * 256);
                            Quad(page, x + w * (x0 - s.X+r) / (2*r), y + h * (y0 - s.Y+r) / (2*r),
                                w * (x1-x0) / (2*r), h * (y1-y0) / (2*r),
                                Decal(combat, s, x0, y0), Decal(combat, s, x1, y0),
                                Decal(combat, s, x1, y1), Decal(combat, s, x0, y1));
                            x0 = x1;
                        }
                        y0 = y1;
                    }
                }
                else
                {
                    // 0x52c880: upright strips expanding radially, following terrain at each end.
                    float dx = (float)Math.Sin(s.Angle + 1.5706299) * s.Radius;
                    float dy = (float)Math.Cos(s.Angle + 1.5706299) * s.Radius;
                    Vector3 a = Ground(combat, s.X + dx, s.Y + dy), b = Ground(combat, s.X - dx, s.Y - dy);
                    Quad(s.RingPage, s.RingU, s.RingV, s.RingWidth, s.RingHeight, a + Vector3.Up * s.Size, b + Vector3.Up * s.Size, b, a);
                }
            }
            device.BlendState = blend; device.DepthStencilState = depth;
            device.RasterizerState = raster; device.SamplerStates[0] = sampler;
        }

        void DrawGoo(MagicProjectile p, Matrix camera)
        {
            SpiderEffect.Art(p.NaturalDamage, out int page, out int x, out int y, out int w, out int h, out float size);
            // 0x4ded7c: a camera-facing diamond whose orientation follows the projected velocity.
            Vector3 velocity = new Vector3(p.Vx, p.Vz, p.Vy);
            float vx = Vector3.Dot(velocity, camera.Right), vy = Vector3.Dot(velocity, camera.Up);
            double angle = -Math.Atan2(vx, -vy) + 0.78531495; // original pi/4 approximation, 0x3686838
            Vector3 along = camera.Right * (float)Math.Sin(angle) + camera.Up * (float)Math.Cos(angle);
            Vector3 across = -camera.Right * (float)Math.Cos(angle) + camera.Up * (float)Math.Sin(angle);
            Vector3 centre = new Vector3(p.X, p.Height, p.Y);
            Quad(page, x, y, w, h, centre + along * size, centre + across * size,
                centre - along * size, centre - across * size);
        }

        Vector3 Decal(CombatSystem combat, SpiderEffect s, float x, float y)
        {
            Soulbringer.World.IGroundHeight g = combat.Play.Ground;
            if (g == null) return new Vector3(x, 1, y);
            return new Vector3(x, Soulbringer.World.GroundDecal.Height(g, x, y, s.X, s.Y, g.GroundHeight(s.X, s.Y)) + 1, y);
        }

        Vector3 Ground(CombatSystem combat, float x, float y)
        {
            return new Vector3(x, (combat.Play.Ground != null ? combat.Play.Ground.GroundHeight(x, y) : 0) + 1, y);
        }

        void Quad(int page, float x, float y, float w, float h, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            effect.Texture = page == 88 ? page88 : page91;
            if (effect.Texture == null) return;
            Vector2 ta = new Vector2(x / 256f, y / 256f), tb = new Vector2((x+w) / 256f, y / 256f);
            Vector2 tc = new Vector2((x+w) / 256f, (y+h) / 256f), td = new Vector2(x / 256f, (y+h) / 256f);
            vertices[0] = new VertexPositionTexture(a, ta); vertices[1] = new VertexPositionTexture(b, tb);
            vertices[2] = new VertexPositionTexture(c, tc); vertices[3] = vertices[0];
            vertices[4] = vertices[2]; vertices[5] = new VertexPositionTexture(d, td);
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply(); device.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, 2);
            }
        }

        public void Dispose()
        {
            effect.Dispose(); page88?.Dispose(); page91?.Dispose();
        }
    }
}
