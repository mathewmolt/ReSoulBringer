// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Formats.Map;
using Soulbringer.Render;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // Draws the level's water surface each frame (docs/formats/water.md): the triangles of WaterMeshBuilder with
    // page 86, alpha blended at the vertex alpha (half), keyed texels (alpha 0) dropped, no depth writes.
    public class WaterRenderer
    {
        GraphicsDevice device;
        AlphaTestEffect effect;
        Texture2D page;
        List<TerrainVertex> tris = new List<TerrainVertex>();
        VertexPositionColorTexture[] verts = new VertexPositionColorTexture[0];
        static DepthStencilState depthReadOnly;

        public WaterRenderer(GraphicsDevice device, Texture2D page)
        {
            this.device = device;
            this.page = page;
            effect = new AlphaTestEffect(device);
            effect.VertexColorEnabled = true;
            effect.AlphaFunction = CompareFunction.Greater;
            effect.ReferenceAlpha = 0;
            if (depthReadOnly == null)
            {
                depthReadOnly = new DepthStencilState();
                depthReadOnly.DepthBufferEnable = true;
                depthReadOnly.DepthBufferWriteEnable = false;
            }
        }

        // Distance fade (docs/mechanics/atmosphere.md); the rebuild fades the water's colour like the terrain under it.
        public Soulbringer.Atmosphere.DistanceFade Fade;

        public void Draw(WaterSurface water, MapFile map, Matrix view, Matrix projection)
        {
            if (water == null || page == null)
                return;
            WaterMeshBuilder.Build(water, map, tris);
            if (tris.Count == 0)
                return;
            if (verts.Length < tris.Count)
                verts = new VertexPositionColorTexture[tris.Count];
            for (int i = 0; i < tris.Count; i++)
            {
                TerrainVertex t = tris[i];
                float k = Fade != null ? Fade.Factor(t.Position.X, t.Position.Y) : 1.0f;
                verts[i] = new VertexPositionColorTexture(TerrainRenderer.ToXna(t.Position),
                    new Color((int)(t.Light.R * k), (int)(t.Light.G * k), (int)(t.Light.B * k), (int)t.Light.A), new Vector2(t.U, t.V));
            }
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.LinearClamp;
            device.BlendState = BlendState.NonPremultiplied;
            device.DepthStencilState = depthReadOnly;
            effect.World = Matrix.Identity;
            effect.View = view;
            effect.Projection = projection;
            effect.Texture = page;
            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, verts, 0, tris.Count / 3);
            }
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.Default;
        }
    }
}
