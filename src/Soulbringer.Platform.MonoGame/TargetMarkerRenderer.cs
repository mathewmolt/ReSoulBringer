// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Combat;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // The animated ring on the ground under the hero's target: a 160x160 square around its feet laid on the
    // terrain (split into a grid that follows the ground height), one 64x64 frame of page 85 (0x55), added to the
    // frame (black = invisible), dimmed with the world's distance fade. Green (rows 2-3) for a target that is not
    // fighting the hero, red (rows 0-1) for one that is. docs/mechanics/combat-melee.md A1b.
    // was: misc_record36_emit_for_actor_in_current_cell (0x4f99a0), misc_record36_emit_square_around_obj_pos
    //      (0x4636c4, green table 0x35564a4) / _b (0x463784, red table 0x3556384), map_edit_tile_uv_tables_init (0x685c60)
    public class TargetMarkerRenderer
    {
        public const int TexturePage = 0x55;
        const int Grid = 8;          // cells per side (the original splits at the 256-unit terrain cells)
        const float Lift = 2.0f;     // above the ground against z-fighting

        GraphicsDevice device;
        BasicEffect effect;
        VertexPositionTexture[] verts = new VertexPositionTexture[Grid * Grid * 6];
        DepthStencilState depthRead;
        BlendState add;

        public TargetMarkerRenderer(GraphicsDevice device, Texture2D page)
        {
            this.device = device;
            effect = new BasicEffect(device);
            effect.TextureEnabled = true;
            effect.Texture = page;
            depthRead = new DepthStencilState();
            depthRead.DepthBufferEnable = true;
            depthRead.DepthBufferWriteEnable = false;
            add = new BlendState();
            add.ColorSourceBlend = Blend.One;
            add.ColorDestinationBlend = Blend.One;
            add.AlphaSourceBlend = Blend.One;
            add.AlphaDestinationBlend = Blend.One;
        }

        // UV rectangle (texels) of frame 0..7: 4 frames per 64-texel row, red rows from v 0, green from v 128.
        public static void FrameUv(int frame, bool engaged, out int u0, out int v0)
        {
            frame &= 7;
            u0 = (frame & 3) * 64;
            v0 = (engaged ? 0 : 128) + (frame >> 2) * 64;
        }

        public void Draw(CombatSystem combat, IGroundHeight ground, Soulbringer.Atmosphere.DistanceFade fade, Matrix view, Matrix projection)
        {
            if (combat == null || effect.Texture == null)
                return;
            Fighter t = combat.Hero.Target;
            if (t == null || !t.Alive())
                return;
            float cx = t.Mover.X, cy = t.Mover.Y;
            float shade = fade != null ? fade.Factor(cx, cy) : 1.0f;
            if (shade <= 0.0f)
                return;
            int u0, v0;
            FrameUv((int)combat.MarkerPhase, combat.EngagedWithHero(t), out u0, out v0);
            float h = CombatSystem.MarkerHalfSize, step = 2 * h / Grid;
            anchorX = cx; anchorY = cy;
            anchorZ = ground != null ? ground.GroundHeight(cx, cy) : t.Mover.Z;
            int n = 0;
            for (int j = 0; j < Grid; j++)
            {
                for (int i = 0; i < Grid; i++)
                {
                    Vector3 a = Point(ground, cx - h + i * step, cy - h + j * step, t.Mover.Z);
                    Vector3 b = Point(ground, cx - h + (i + 1) * step, cy - h + j * step, t.Mover.Z);
                    Vector3 c = Point(ground, cx - h + (i + 1) * step, cy - h + (j + 1) * step, t.Mover.Z);
                    Vector3 d = Point(ground, cx - h + i * step, cy - h + (j + 1) * step, t.Mover.Z);
                    Vector2 ta = Uv(u0, v0, i, j), tb = Uv(u0, v0, i + 1, j), tc = Uv(u0, v0, i + 1, j + 1), td = Uv(u0, v0, i, j + 1);
                    verts[n++] = new VertexPositionTexture(a, ta);
                    verts[n++] = new VertexPositionTexture(b, tb);
                    verts[n++] = new VertexPositionTexture(c, tc);
                    verts[n++] = new VertexPositionTexture(c, tc);
                    verts[n++] = new VertexPositionTexture(d, td);
                    verts[n++] = new VertexPositionTexture(a, ta);
                }
            }
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.LinearClamp;
            device.BlendState = add;
            device.DepthStencilState = depthRead;
            effect.DiffuseColor = new Vector3(shade, shade, shade);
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

        float anchorX, anchorY, anchorZ;

        // Clamped against the ground under the target so no vertex climbs a terrain-step wall (GroundDecal).
        Vector3 Point(IGroundHeight ground, float x, float y, float z)
        {
            if (ground != null)
                z = GroundDecal.Height(ground, x, y, anchorX, anchorY, anchorZ);
            return new Vector3(x, z + Lift, y);
        }

        static Vector2 Uv(int u0, int v0, int i, int j)
        {
            return new Vector2((u0 + 0.5f + i * 63.0f / Grid) / 256.0f, (v0 + 0.5f + j * 63.0f / Grid) / 256.0f);
        }
    }
}
