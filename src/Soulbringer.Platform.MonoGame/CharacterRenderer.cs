// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;

namespace Soulbringer.Platform.MonoGame
{
    // Draws an imported character (character.json + atlas.png) as billboarded part quads from posed skeleton
    // points (x, height, y order, the MonoGame axes). Parts come back far to near; they are drawn in that order
    // with depth test and no depth write (painter's order within the character, occluded by the world).
    public class CharacterRenderer : System.IDisposable
    {
        GraphicsDevice device;
        CharacterAsset asset;
        LimbSkeleton skeleton;
        Texture2D atlas;
        AlphaTestEffect effect;
        int[] previousViews;
        DepthStencilState depthRead;
        static BlendState noColour;
        public int LastQuadCount;
        public uint WingPhase;
        public int WingState;

        public CharacterRenderer(GraphicsDevice device, string assetDir, LimbSkeleton skeleton)
        {
            this.device = device;
            this.skeleton = skeleton;
            asset = CharacterAsset.Load(Path.Combine(assetDir, "character.json"));
            if (asset == null)
                throw new IOException("no imported character in " + assetDir + " (run `sbtool import characters`)");
            using (FileStream f = File.OpenRead(Path.Combine(assetDir, asset.Atlas)))
                atlas = Texture2D.FromStream(device, f);
            Initialise();
        }

        public CharacterRenderer(GraphicsDevice device, CharacterAsset asset, Texture2D atlas, LimbSkeleton skeleton)
        {
            this.device = device;
            this.asset = asset;
            this.atlas = atlas;
            this.skeleton = skeleton;
            ownsAtlas = false;
            Initialise();
        }

        bool ownsAtlas = true;

        public void Dispose()
        {
            if (ownsAtlas) atlas.Dispose();
            effect.Dispose();
            depthRead.Dispose();
        }

        void Initialise()
        {
            effect = new AlphaTestEffect(device);
            effect.Texture = atlas;
            effect.AlphaFunction = CompareFunction.Greater;
            effect.VertexColorEnabled = true;
            effect.DiffuseColor = new Vector3(2, 2, 2);
            effect.ReferenceAlpha = 128;
            previousViews = new int[asset.Parts.Count];
            ResetViews();
            depthRead = new DepthStencilState();
            depthRead.DepthBufferEnable = true;
            depthRead.DepthBufferWriteEnable = false;
            if (noColour == null)
            {
                noColour = new BlendState();
                noColour.ColorWriteChannels = ColorWriteChannels.None;
            }
        }

        public void ResetViews()
        {
            for (int i = 0; i < previousViews.Length; i++)
                previousViews[i] = -1;
        }

        // The sprites are flat cards centred on the limb axes, so the foot card reaches below the sole points, which
        // stand on the ground (feet within 1 unit of HeightAt). The original never cuts them: it draws through a
        // depth-sorted order table with no z-test between terrain and sprites. We keep the depth buffer (walls and
        // objects must hide the hero) and pull the cards this far toward the eye instead, so the ground no longer
        // clips the feet on flat ground or slopes.
        public float DepthPull = DefaultDepthPull();

        static float DefaultDepthPull()
        {
            string e = System.Environment.GetEnvironmentVariable("SB_DEPTH_PULL");
            return string.IsNullOrEmpty(e) ? 48.0f : float.Parse(e, System.Globalization.CultureInfo.InvariantCulture);
        }

        // Distance fade (docs/mechanics/atmosphere.md): the sprite is darkened by the fade at its centre, as the
        // original fades the actor's cell shade (gfx_calc_actor_shade 0x543acc).
        public Soulbringer.Atmosphere.DistanceFade Fade;
        public Soulbringer.World.LightGrid Lights;   // when set, the character is lit like the original (ActorShade)

        // The light of the grid vertex of the cell the character stands in (point lights included), faded: the
        // shade value (0 = full, darker indoors, brighter by a fire) that LightOf turns into a colour. The actor's own
        // brightness byte (+0xa9) supplies ShadeOffset. was: gfx_calc_actor_shade (0x543acc)
        public int ShadeOffset;
        public bool OriginalBlackTiles;   // OB-027 off: a character on a pitch-black floor cell is not drawn

        int ActorShadeValue(float x, float y)
        {
            return Lights.CharacterShade(x, y, Fade, ShadeOffset, OriginalBlackTiles);
        }

        // Shade value -> brightness through the ramp, doubled (MODULATE2X): 1.0 for shade 0.
        static float Brightness(int shade)
        {
            if (shade < -128) shade = -128;
            if (shade > 127) shade = 127;
            return Soulbringer.Render.TerrainMeshBuilder.LightOf(shade).R / 128.0f;
        }

        // The brightness the character is drawn with: the distance fade at its centre, through the cell light
        // when the light grid is bound. 0: hidden in the dark mist.
        public float Shade(Vec3[] points)
        {
            if (Lights != null)
                return Brightness(ActorShadeValue(points[4].X, points[4].Z));
            return Brightness(ShadeOffset) * (Fade != null ? Fade.Factor(points[4].X, points[4].Z) : 1.0f);   // points are (x, height, y)
        }

        // A skirt quad's brightness: the actor shade plus its facing offset (gfx_draw_actor_wrapped_grid_mesh).
        float SkirtShade(Vec3[] points, int offset)
        {
            if (Lights != null)
            {
                int s = ActorShadeValue(points[4].X, points[4].Z);
                return s <= -128 ? 0 : Brightness(s + offset);
            }
            float f = Fade != null ? Fade.Factor(points[4].X, points[4].Z) : 1.0f;
            return f * Brightness(offset + ShadeOffset);
        }

        public void Draw(Vec3[] points, Vector3 eye, Matrix view, Matrix projection)
        {
            if (points.Length == 0) return;
            float shade = Shade(points);
            if (shade <= 0.0f)
                return;
            Vec3 cam = new Vec3(eye.X, eye.Y, eye.Z);
            Vec3 centre = points[points.Length > 4 ? 4 : 0];
            Vec3 dir = new Vec3(centre.X - cam.X, centre.Y - cam.Y, centre.Z - cam.Z);
            List<PartQuad> quads = CharacterPoser.Pose(asset, skeleton, points, cam, dir, previousViews);
            List<SkirtQuad> skirt = null;
            if (asset.Skirt != null)
                skirt = SkirtMesh.Quads(asset.Skirt, SkirtMesh.Build(asset.Skirt.Shape, skeleton, points), cam);
            if (asset.Wing != null)
            {
                if (skirt == null) skirt = new List<SkirtQuad>();
                skirt.AddRange(WingMesh.Quads(asset, skeleton, points, cam, WingPhase, WingState));
            }
            int skirtCount = skirt == null ? 0 : skirt.Count;
            LastQuadCount = quads.Count + skirtCount;
            if (LastQuadCount == 0)
                return;
            // Billboards and skirt quads share one painter's order (the original's depth-sorted order table).
            int total = quads.Count + skirtCount;
            float[] depth = new float[total];
            int[] order = new int[total];
            for (int i = 0; i < total; i++)
            {
                Vec3 c = i < quads.Count ? quads[i].Centre : skirt[i - quads.Count].Centre;
                depth[i] = VecMath.Dot(VecMath.Sub(c, cam), dir);
                order[i] = i;
            }
            System.Array.Sort(depth, order);
            System.Array.Reverse(order);
            VertexPositionColorTexture[] v = new VertexPositionColorTexture[total * 6];
            int n = 0;
            VertexPositionColorTexture[] c4 = new VertexPositionColorTexture[4];
            // Vertex colours carry half the brightness and the effect doubles it, so a fire's light (> 1) survives
            // the byte colour (MODULATE2X as the original).
            Color white = new Color(shade / 2, shade / 2, shade / 2);
            foreach (int idx in order)
            {
                Vec3[] corners;
                float[] uv;
                Color col = white;
                if (idx < quads.Count)
                {
                    PartQuad q = quads[idx];
                    corners = q.Corners;
                    uv = asset.Parts[q.Part].Views[q.View].AtlasUv;
                }
                else
                {
                    SkirtQuad q = skirt[idx - quads.Count];
                    corners = q.Corners;
                    uv = q.Uv;
                    float b = SkirtShade(points, q.Shade);
                    col = new Color(b / 2, b / 2, b / 2);
                }
                for (int k = 0; k < 4; k++)
                {
                    Vec3 p = corners[k];
                    Vector3 pos = new Vector3(p.X, p.Y, p.Z);
                    Vector3 toEye = eye - pos;
                    float len = toEye.Length();
                    if (len > DepthPull * 2)
                        pos += toEye * (DepthPull / len);
                    c4[k] = new VertexPositionColorTexture(pos, col,
                        new Vector2(uv[k * 2] / asset.AtlasWidth, uv[k * 2 + 1] / asset.AtlasHeight));
                }
                v[n++] = c4[0]; v[n++] = c4[1]; v[n++] = c4[2];
                v[n++] = c4[0]; v[n++] = c4[2]; v[n++] = c4[3];
            }
            device.RasterizerState = RasterizerState.CullNone;
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = depthRead;
            device.SamplerStates[0] = SamplerState.PointClamp;
            effect.World = Matrix.Identity;
            effect.View = view;
            effect.Projection = projection;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, v, 0, total * 2);
            }
            // The colour pass above doesn't write depth (the cards of one body overlap and must not clip each other);
            // this depth-only pass then records the silhouette so the translucent water drawn later is hidden behind
            // a character standing in front of it (the original's depth-sorted order table gives the same result).
            device.BlendState = noColour;
            device.DepthStencilState = DepthStencilState.Default;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, v, 0, total * 2);
            }
            device.BlendState = BlendState.Opaque;
        }
    }
}
