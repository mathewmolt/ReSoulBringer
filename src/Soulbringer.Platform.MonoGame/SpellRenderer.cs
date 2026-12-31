// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Combat;
using Soulbringer.Magic;
using Soulbringer.Fx;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // The original UV grids (0x683ed0) and camera-facing sprites (0x47c5f0 / 0x4f4ea0).
    public class SpellRenderer : IDisposable
    {
        static readonly BlendState additive = new BlendState { ColorSourceBlend = Blend.One,
            ColorDestinationBlend = Blend.One, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One };
        public Soulbringer.Atmosphere.DistanceFade Fade;
        GraphicsDevice device;
        AlphaTestEffect effect;
        Dictionary<int, Texture2D> pages = new Dictionary<int, Texture2D>();
        Dictionary<int, List<VertexPositionTexture>> batches = new Dictionary<int, List<VertexPositionTexture>>();
        // Keyed (alpha) art: arrow/bolt/bomb heads (0x47c7e0 / 0x47c6f0) are not additive black-backed pages.
        Dictionary<int, List<VertexPositionTexture>> keyed = new Dictionary<int, List<VertexPositionTexture>>();
        Dictionary<int, List<VertexPositionTexture>> target;
        // The ground marks waiting to be drawn, and the one-page set Flush takes them in.
        List<VertexPositionTexture> groundBatch = new List<VertexPositionTexture>();
        Dictionary<int, List<VertexPositionTexture>> ground = new Dictionary<int, List<VertexPositionTexture>>();
        VertexPositionTexture[] vertices = new VertexPositionTexture[6];
        VertexPositionTexture[] batchVertices = new VertexPositionTexture[600];
        public SpellRenderer(GraphicsDevice device)
        {
            this.device = device;
            effect = new AlphaTestEffect(device);
            effect.AlphaFunction = CompareFunction.Greater;
            effect.ReferenceAlpha = 0;
        }

        Texture2D Page(int page)
        {
            Texture2D texture;
            if (pages.TryGetValue(page, out texture)) return texture;
            string path = Path.Combine(LevelLoader.AssetsDir(), "textures", "tpage" + page + ".png");
            if (File.Exists(path))
                using (FileStream stream = File.OpenRead(path)) texture = Texture2D.FromStream(device, stream);
            pages[page] = texture;
            return texture;
        }

        public void Draw(CombatSystem combat, Matrix view, Matrix projection)
        {
            effect.View = view; effect.Projection = projection; effect.World = Matrix.Identity;
            BlendState blend = device.BlendState;
            DepthStencilState depth = device.DepthStencilState;
            RasterizerState raster = device.RasterizerState;
            SamplerState sampler = device.SamplerStates[0];
            device.BlendState = additive;
            device.DepthStencilState = DepthStencilState.DepthRead;
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.LinearClamp;
            foreach (var batch in batches.Values) batch.Clear();
            foreach (var batch in keyed.Values) batch.Clear();
            Matrix camera = Matrix.Invert(view);
            target = keyed;
            foreach (Projectile p in combat.Projectiles)
            {
                ParticleDefinition head = OriginalBugFixes.MissileHead(p.Spec); // OB-006
                if (head == null || head.Width == 0) continue;
                // Resting copies keep their last velocity, so they stay oriented along the flight.
                DrawDefinition(head, 0, p.X, p.Y, p.Height, p.Spec.Size, p.Vx, p.Vy, p.Vz, camera);
            }
            target = batches;
            foreach (MagicProjectile p in combat.MagicProjectiles)
            {
                if (p.NaturalDamage > 0) continue;
                ParticleDefinition head = SpellFxTable.Head(p.ActionId);
                if (head == null) continue;
                // Magma's falling fireballs (0x4e6e30) carry their own size +0x44 = 10..19.
                float size = head.MagnitudeSize || (p.ActionId == 0x121 && p.Magnitude > 0) ? p.Magnitude : head.Size;
                DrawDefinition(head, SpellFxTable.HeadFrame(head, p.Age),
                    p.X, p.Y, p.Height, size, p.Vx, p.Vy, p.Vz, camera);
            }
            // The kraken's ring (0x149): plain billboard 0x47c5f0, its frame wrapped by 0x4f6ef0.
            foreach (MagicProjectile p in combat.KrakenMissiles)
            {
                if (p.ActionId != CombatSystem.KrakenRingSpell) continue;
                ParticleDefinition head = CombatSystem.KrakenRingArt;
                DrawDefinition(head, SpellFxTable.HeadFrame(head, p.Age), p.X, p.Y, p.Height, head.Size, p.Vx, p.Vy, p.Vz, camera);
            }
            foreach (FxParticle p in combat.Particles.Particles)
            {
                // keyed creature art (lit billboards 0x47c6f0 / 0x47c7e0) is alpha-tested, not added
                target = p.Definition.Keyed ? keyed : batches;
                if (p.Corners != null) DrawCorners(p);
                else DrawDefinition(p.Definition, p.Frame(), p.X, p.Y, p.Height, p.Size, p.Vx, p.Vy, p.Vz, camera);
            }
            target = batches;
            foreach (WeaponTrail t in combat.Trails) DrawTrail(t, combat.TrailClock);
            device.BlendState = BlendState.NonPremultiplied;
            Flush(keyed);
            device.BlendState = additive;
            Flush(batches);
            // 0x567490 / 0x5672b0: blood-impact and glyph art is mapped to the ground, not the camera plane.
            // In their order, those of one page and blend in a row together: a fight leaves hundreds of blood marks.
            if (combat.Play.Ground != null) {
                GroundSprite last = null;
                foreach (GroundSprite p in combat.Particles.GroundSprites) {
                    if (Page(p.Page) == null) continue;
                    if (last != null && (last.Page != p.Page || last.Additive != p.Additive)) FlushGround(last);
                    AddGround(p, combat.Play.Ground);
                    last = p;
                }
                if (last != null) FlushGround(last);
            }
            device.BlendState = blend; device.DepthStencilState = depth;
            device.RasterizerState = raster; device.SamplerStates[0] = sampler;
        }

        void Flush(Dictionary<int, List<VertexPositionTexture>> set)
        {
            foreach (var batch in set) {
                if (batch.Value.Count == 0) continue;
                effect.Texture = Page(batch.Key);
                if (effect.Texture == null) continue;
                if (batchVertices.Length < batch.Value.Count) batchVertices = new VertexPositionTexture[batch.Value.Count];
                batch.Value.CopyTo(batchVertices);
                foreach (EffectPass pass in effect.CurrentTechnique.Passes) {
                    pass.Apply();
                    device.DrawUserPrimitives(PrimitiveType.TriangleList, batchVertices, 0, batch.Value.Count / 3);
                }
            }
        }

        void FlushGround(GroundSprite like)
        {
            device.BlendState = like.Additive ? additive : BlendState.NonPremultiplied;
            ground.Clear();
            ground[like.Page] = groundBatch;
            Flush(ground);
            groundBatch.Clear();
        }

        void AddGround(GroundSprite p, Soulbringer.World.IGroundHeight ground)
        {
            // Split at cell edges so each piece follows the same ground as the original terrain decal.
            for (float x = p.MinX; x < p.MaxX;) {
                float x1 = Math.Min(p.MaxX, ((float)Math.Floor(x / 256) + 1) * 256);
                for (float y = p.MinY; y < p.MaxY;) {
                    float y1 = Math.Min(p.MaxY, ((float)Math.Floor(y / 256) + 1) * 256);
                    GroundVertex(0, x, y, p, ground);
                    GroundVertex(1, x1, y, p, ground);
                    GroundVertex(2, x1, y1, p, ground);
                    vertices[3] = vertices[0]; vertices[4] = vertices[2];
                    GroundVertex(5, x, y1, p, ground);
                    for (int i = 0; i < 6; i++) groundBatch.Add(vertices[i]);
                    y = y1;
                }
                x = x1;
            }
        }

        void GroundVertex(int index, float x, float y, GroundSprite p, Soulbringer.World.IGroundHeight ground)
        {
            float u = (p.U + p.Width * (x - p.MinX) / (p.MaxX - p.MinX)) / 256;
            float v = (p.V + p.Height * (y - p.MinY) / (p.MaxY - p.MinY)) / 256;
            vertices[index] = new VertexPositionTexture(new Vector3(x, Soulbringer.World.GroundDecal.Height(ground, x, y,
                0.5f * (p.MinX + p.MaxX), 0.5f * (p.MinY + p.MaxY), ground.GroundHeight(0.5f * (p.MinX + p.MaxX), 0.5f * (p.MinY + p.MaxY))) + 1, y), new Vector2(u, v));
        }

        // 0x52c880 / 0x56c5c0 / 0x56a5f0: a world-space quad; corners carry the UV order (u,v) (u+w,v)
        // (u+w,v+h) (u,v+h). Cull none (both sides of a wall are seen), same additive blend as the billboards.
        void DrawCorners(FxParticle p)
        {
            ParticleDefinition d = p.Definition;
            if (!Soulbringer.Atmosphere.DistanceFade.Visible(Fade, p.X, p.Y)) return;
            if (Page(d.Page) == null) return;
            int frame = p.Frame();
            int u = d.U + frame * d.Width, v = d.V;
            float u0 = u / 256f, v0 = v / 256f, u1 = (u + d.Width) / 256f, v1 = (v + d.Height) / 256f;
            Vector2[] uv = { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            for (int i = 0; i < 4; i++) {
                Soulbringer.Maths.Vec3 c = p.Corners[i];
                vertices[i] = new VertexPositionTexture(new Vector3(c.X, c.Z, c.Y), uv[i]);
            }
            AddQuad(d.Page);
        }

        // Piece k between the samples k and k + 1, far edge first; additive, like every plain quad (0x42c730).
        // was: fx_weapon_trail_draw_segment (0x4df69c)
        void DrawTrail(WeaponTrail t, double now)
        {
            int pieces = t.Pieces(now);
            for (int k = 0; k < pieces; k++) {
                Soulbringer.Maths.Vec3[] corners = { t.FarPoints[k], t.FarPoints[k + 1], t.NearPoints[k + 1], t.NearPoints[k] };
                if (!Soulbringer.Atmosphere.DistanceFade.Visible(Fade, corners[0].X, corners[0].Z)) continue;
                int u, v, width;
                t.PieceArt(k, pieces, out u, out v, out width);
                float u0 = u / 256f, v0 = v / 256f, u1 = (u + width) / 256f, v1 = (v + WeaponTrail.Height) / 256f;
                Vector2[] uv = { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
                for (int i = 0; i < 4; i++)
                    vertices[i] = new VertexPositionTexture(new Vector3(corners[i].X, corners[i].Y, corners[i].Z), uv[i]);
                AddQuad(WeaponTrail.Page);
            }
        }

        // The quad in vertices[0..3], into the page's batch.
        void AddQuad(int page)
        {
            if (Page(page) == null) return;
            vertices[5] = vertices[3]; vertices[3] = vertices[0]; vertices[4] = vertices[2];
            List<VertexPositionTexture> batch;
            if (!target.TryGetValue(page, out batch)) {
                batch = new List<VertexPositionTexture>(); target[page] = batch;
            }
            for (int i = 0; i < 6; i++) batch.Add(vertices[i]);
        }

        void DrawDefinition(ParticleDefinition d, int frame, float x, float y, float z, float size,
            float vx, float vy, float vz, Matrix camera)
        {
            // UV records are consecutive; an animation starting mid-row (0x4e6900) continues on the next row.
            int u = d.U + frame * d.Width, v = d.V;
            if (d.Width > 0 && u + d.Width > 256) { int perRow = 256 / d.Width; int index = u / d.Width; u = index % perRow * d.Width; v += index / perRow * d.Height; }
            Sprite(d.Page, u, v, d.Width, d.Height, x, y, z, size, camera,
                d.Oriented ? new Vector3(vx, vz, vy) : Vector3.Zero);
        }

        void Sprite(int page, int u, int v, int width, int height, float x, float y, float z, float size, Matrix camera, Vector3 velocity)
        {
            if (!Soulbringer.Atmosphere.DistanceFade.Visible(Fade, x, y)) return;
            if (Page(page) == null) return;
            Vector3 centre = new Vector3(x, z, y), right = camera.Right * size, up = camera.Up * size;
            if (velocity.LengthSquared() > 0.001f)
            {
                // Project velocity into the billboard plane; retain a square sprite, rotate its axes.
                Vector3 direction = camera.Right * Vector3.Dot(velocity, camera.Right) + camera.Up * Vector3.Dot(velocity, camera.Up);
                if (direction.LengthSquared() > 0.001f)
                {
                    direction.Normalize(); up = direction * size;
                    right = Vector3.Cross(direction, camera.Backward) * size;
                }
            }
            Vector2 a = new Vector2(u / 256f, v / 256f), b = new Vector2((u + width) / 256f, v / 256f);
            Vector2 c = new Vector2((u + width) / 256f, (v + height) / 256f), d = new Vector2(u / 256f, (v + height) / 256f);
            vertices[0] = new VertexPositionTexture(centre - right + up, a);
            vertices[1] = new VertexPositionTexture(centre + right + up, b);
            vertices[2] = new VertexPositionTexture(centre + right - up, c);
            vertices[3] = vertices[0]; vertices[4] = vertices[2];
            vertices[5] = new VertexPositionTexture(centre - right - up, d);
            // Additive particles commute, so group their vertices by page for one draw per texture.
            List<VertexPositionTexture> batch;
            if (!target.TryGetValue(page, out batch)) {
                batch = new List<VertexPositionTexture>(); target[page] = batch;
            }
            for (int i = 0; i < 6; i++) batch.Add(vertices[i]);
        }

        public void Dispose()
        {
            effect.Dispose();
            foreach (Texture2D page in pages.Values) page?.Dispose();
        }
    }
}
