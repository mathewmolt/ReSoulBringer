// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // The level's doves (DOVE / BODY / WING.ty7 of levels/<level>/<state>/Dove, packed into one atlas) and the FX_Obelisk bolts
    // (docs/mechanics/doves.md C, E). was: dove_draw_all (0x477d80), gfx_level_load_dove_models (0x478820)
    public class DoveRenderer : IDisposable
    {
        GraphicsDevice device;
        CharacterAsset asset;
        Texture2D atlas;
        AlphaTestEffect effect;
        BasicEffect glow;
        Texture2D glowTexture;
        public Texture2D CartTexture;
        static BlendState add;
        static DepthStencilState depthRead;

        int[] previousViews;
        static BlendState noColour;

        // `level`: the level directory; its story-state Dove model (DovePoser.ModelDir) with that state's pages.
        public DoveRenderer(GraphicsDevice device, IFileSystem fs, string level)
        {
            this.device = device;
            try
            {
                string path = DovePoser.ModelDir(fs, level);
                if (path == null)
                    throw new System.IO.IOException("no dove model in " + level);
                CharacterDir dir = CharacterDir.Load(fs, path, null);
                CharacterAtlasBuilder b = CharacterAtlasBuilder.Build(dir, new CharacterPageSource(fs, path));
                asset = b.Asset;
                atlas = new Texture2D(device, asset.AtlasWidth, asset.AtlasHeight);
                atlas.SetData(b.AtlasRgba);
                effect = new AlphaTestEffect(device);
                effect.Texture = atlas;
                effect.AlphaFunction = CompareFunction.Greater;
                effect.ReferenceAlpha = 128;
                effect.VertexColorEnabled = true;
                effect.DiffuseColor = new Vector3(2, 2, 2);
                previousViews = new int[asset.Parts.Count];
                for (int i = 0; i < previousViews.Length; i++)
                    previousViews[i] = -1;
            }
            catch (Exception)
            {
                asset = null;   // no dove art: the bolts still draw
            }
            glow = new BasicEffect(device);
            glow.TextureEnabled = true;
            glow.VertexColorEnabled = true;
            glowTexture = MakeGlow(device, 32);
            glow.Texture = glowTexture;
            if (add == null)
            {
                add = new BlendState();
                add.ColorSourceBlend = Blend.One;
                add.ColorDestinationBlend = Blend.One;
                add.AlphaSourceBlend = Blend.One;
                add.AlphaDestinationBlend = Blend.One;
                depthRead = new DepthStencilState();
                depthRead.DepthBufferEnable = true;
                depthRead.DepthBufferWriteEnable = false;
                noColour = new BlendState();
                noColour.ColorWriteChannels = ColorWriteChannels.None;
            }
        }

        static Texture2D MakeGlow(GraphicsDevice device, int n)
        {
            Color[] c = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                    float v = Math.Max(0, 1 - (float)Math.Sqrt(dx * dx + dy * dy));
                    v = v * v;
                    c[y * n + x] = new Color(v, v, v, v);
                }
            }
            Texture2D t = new Texture2D(device, n, n);
            t.SetData(c);
            return t;
        }

        public void Dispose()
        {
            if (atlas != null) atlas.Dispose();
            if (effect != null) effect.Dispose();
            glow.Dispose();
            glowTexture.Dispose();
        }

        public Soulbringer.Atmosphere.DistanceFade Fade;   // strikes beyond the mist are not drawn; null = no fog

        // `shade(x, y)`: the brightness at a map point (cell light and distance fade), 1 = full.
        public void Draw(DoveFlock doves, List<LightningStrike> strikes, Func<float, float, float> shade,
                         Vector3 eye, Matrix view, Matrix projection)
        {
            if (doves != null && asset != null && doves.Doves.Count > 0)
                DrawDoves(doves, shade, eye, view, projection);
            if (strikes != null && strikes.Count > 0)
                DrawStrikes(strikes, view, projection);
        }

        // The cards of each dove in painter's order (far first, the original's depth-sorted order table), drawn without
        // depth writes so the wings never cut into the body card; then a depth-only pass so later translucent
        // geometry stays behind (as CharacterRenderer).
        void DrawDoves(DoveFlock doves, Func<float, float, float> shade, Vector3 eye, Matrix view, Matrix projection)
        {
            List<VertexPositionColorTexture> v = new List<VertexPositionColorTexture>();
            Vec3 cam = new Vec3(eye.X, eye.Y, eye.Z);
            foreach (Dove d in doves.Doves)
            {
                float b = shade != null ? shade(d.X, d.Y) : 1.0f;
                if (b <= 0)
                    continue;
                Color col = new Color(b / 2, b / 2, b / 2);
                List<PartQuad> quads = DovePoser.Pose(asset, d, cam, previousViews);
                Vec3 dir = new Vec3(d.X - cam.X, d.Z - cam.Y, d.Y - cam.Z);
                quads.Sort((p, q) => VecMath.Dot(VecMath.Sub(q.Centre, cam), dir).CompareTo(VecMath.Dot(VecMath.Sub(p.Centre, cam), dir)));
                foreach (PartQuad q in quads)
                {
                    float[] uv = asset.Parts[q.Part].Views[q.View].AtlasUv;
                    VertexPositionColorTexture[] c4 = new VertexPositionColorTexture[4];
                    for (int k = 0; k < 4; k++)
                    {
                        Vec3 p = q.Corners[k];
                        c4[k] = new VertexPositionColorTexture(new Vector3(p.X, p.Y, p.Z), col,
                            new Vector2(uv[k * 2] / asset.AtlasWidth, uv[k * 2 + 1] / asset.AtlasHeight));
                    }
                    v.Add(c4[0]); v.Add(c4[1]); v.Add(c4[2]);
                    v.Add(c4[0]); v.Add(c4[2]); v.Add(c4[3]);
                }
            }
            if (v.Count == 0)
                return;
            device.RasterizerState = RasterizerState.CullNone;
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = depthRead;
            device.SamplerStates[0] = SamplerState.PointClamp;
            effect.World = Matrix.Identity;
            effect.View = view;
            effect.Projection = projection;
            VertexPositionColorTexture[] arr = v.ToArray();
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, arr, 0, arr.Length / 3);
            }
            device.BlendState = noColour;
            device.DepthStencilState = DepthStencilState.Default;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, arr, 0, arr.Length / 3);
            }
            device.BlendState = BlendState.Opaque;
        }

        // Cart arcs, obelisk and weather bolts all use the original eight page-87 spark sprites (0x4f5a90).
        void DrawStrikes(List<LightningStrike> strikes, Matrix view, Matrix projection)
        {
            foreach (LightningStrike st in strikes)
            {
                DrawStrike(st, view, projection);
            }
        }

        void DrawStrike(LightningStrike st, Matrix view, Matrix projection)
        {
            Matrix inv = Matrix.Invert(view);
            List<VertexPositionColorTexture> v = new List<VertexPositionColorTexture>();
            foreach (LightningStrike.Spark sp in st.Sparks)
            {
                if (!Soulbringer.Atmosphere.DistanceFade.Visible(Fade, sp.Position.X, sp.Position.Y))
                    continue;   // additive: cut at the mist like the other effects (DistanceFade.Visible)
                if (sp.Age >= LightningStrike.Life)
                    continue;
                float size = LightningStrike.Size * 0.70710678f;
                Vector3 r = inv.Right * size, u = inv.Up * size;
                Vector3 c = new Vector3(sp.Position.X, sp.Position.Z, sp.Position.Y);
                // 0x4deb5c rotates the sprite by the projected segment direction.
                Vector3 velocity = new Vector3(sp.Velocity.X, sp.Velocity.Z, sp.Velocity.Y);
                float x = Vector3.Dot(velocity, inv.Right), y = Vector3.Dot(velocity, inv.Up);
                float length = (float)Math.Sqrt(x*x+y*y);
                if (length > 0)
                {
                    r = (inv.Right*x + inv.Up*y)*(size/length);
                    u = (inv.Up*x - inv.Right*y)*(size/length);
                }
                Color col = Color.White;
                float u0 = sp.Variant * 26 / 256.0f;
                float u1 = (sp.Variant * 26 + 25) / 256.0f;
                float v0 = 234 / 256.0f;
                float v1 = 259 / 256.0f;
                VertexPositionColorTexture a = new VertexPositionColorTexture(c - r + u, col, new Vector2(u0, v0));
                VertexPositionColorTexture b = new VertexPositionColorTexture(c + r + u, col, new Vector2(u1, v0));
                VertexPositionColorTexture cc = new VertexPositionColorTexture(c + r - u, col, new Vector2(u1, v1));
                VertexPositionColorTexture d = new VertexPositionColorTexture(c - r - u, col, new Vector2(u0, v1));
                v.Add(a); v.Add(b); v.Add(cc);
                v.Add(a); v.Add(cc); v.Add(d);
            }
            if (v.Count == 0)
                return;
            device.RasterizerState = RasterizerState.CullNone;
            device.BlendState = add;
            device.DepthStencilState = depthRead;
            if (CartTexture == null)
                return;
            device.SamplerStates[0] = SamplerState.PointClamp;
            glow.Texture = CartTexture;
            glow.World = Matrix.Identity;
            glow.View = view;
            glow.Projection = projection;
            VertexPositionColorTexture[] arr = v.ToArray();
            foreach (EffectPass pass in glow.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, arr, 0, arr.Length / 3);
            }
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.Default;
        }
    }
}
