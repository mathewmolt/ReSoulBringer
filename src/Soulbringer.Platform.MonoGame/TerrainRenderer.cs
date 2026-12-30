// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Formats.Gfx;
using Soulbringer.Render;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // Uploads a TerrainMesh and its texture pages and draws them.
    // World -> MonoGame space: (x, y, z) -> (x, z, y), so MonoGame Y is the original height axis.
    public class TerrainRenderer
    {
        GraphicsDevice device;
        Texture2D[] pages = new Texture2D[TerrainMesh.PageCount];
        VertexBuffer[] buffers = new VertexBuffer[TerrainMesh.PageCount];
        AlphaTestEffect effect;
        Texture2D missing;
        public RasterizerState Rasterizer = RasterizerState.CullNone;   // objects use CullCounterClockwise for one-sided faces
        public Matrix World = Matrix.Identity;   // a held weapon is built in model space and placed by this
        public float Tint = 1.0f;                // brightness multiplier (a held weapon takes its bearer's fade/shade)

        // Distance fade (docs/mechanics/atmosphere.md): when Fade is set, Draw only draws the triangles near the
        // look-at point, with every vertex light faded towards black between the fade radii (CPU, per frame).
        public Soulbringer.Atmosphere.DistanceFade Fade;
        // Point lights (docs/mechanics/lighting.md): when set, every vertex takes this frame's light from the grid
        // (VertexLight) before the fade, so the per-frame path also runs without the fade.
        public LightGrid Lights;
        // NF-036 occluder fade: triangles of a faded occluder leave the opaque passes and are drawn by DrawFaded
        // with their alpha (after the characters). Only when something is faded; otherwise the static buffers draw.
        public Soulbringer.Camera.OccluderFade Occluders;
        int[][] slots = new int[TerrainMesh.PageCount][];    // per triangle: index into occluderIds, -1 none
        int[] occluderIds = new int[0];
        float[] slotAlpha = new float[0];
        bool[] slotFaded = new bool[0];       // the faded set the buffers were last split by
        bool splitValid;
        // Faded triangles are grouped by occluder within each page's buffer, so the alpha is a per-draw effect
        // value and easing needs no vertex rebuild: (page, slot, first vertex, vertex count).
        List<int[]> groups = new List<int[]>();
        List<int>[] bySlot = new List<int>[0];
        DynamicVertexBuffer[] clear = new DynamicVertexBuffer[TerrainMesh.PageCount];
        TerrainVertex[][] underlay = new TerrainVertex[TerrainMesh.PageCount][];   // NF-036 ground under blocks
        DynamicVertexBuffer underlayBuffer;
        VertexPositionColorTexture[] underlayScratch = new VertexPositionColorTexture[0];
        int[] clearCount = new int[TerrainMesh.PageCount];
        VertexPositionColorTexture[] clearScratch = new VertexPositionColorTexture[0];
        bool dynamicFrame;
        const int ChunkCells = 8;
        TerrainVertex[][] source = new TerrainVertex[TerrainMesh.PageCount][];
        List<int>[][] chunks = new List<int>[TerrainMesh.PageCount][];   // triangle starts per chunk, per page
        int chunkCols, chunkRows;
        float pad;                    // largest vertex distance from its triangle's centroid
        DynamicVertexBuffer[] faded = new DynamicVertexBuffer[TerrainMesh.PageCount];
        int[] fadedCount = new int[TerrainMesh.PageCount];
        VertexPositionColorTexture[] scratch = new VertexPositionColorTexture[0];

        Soulbringer.Formats.Map.MapFile map;
        Texture2D[] pageCache;   // shared with other renderers of the same level (door parts); null: own pages

        public TerrainRenderer(GraphicsDevice device, LevelTerrain level, TerrainMesh mesh) : this(device, level, mesh, null)
        {
        }

        // `sharedPages` (TerrainMesh.PageCount entries, filled on demand) lets renderers that are rebuilt often
        // (animated doors) reuse loaded textures; Dispose then leaves them alone.
        public TerrainRenderer(GraphicsDevice device, LevelTerrain level, TerrainMesh mesh, Texture2D[] sharedPages)
        {
            pageCache = sharedPages;
            map = level.Map;
            this.device = device;
            CreateStates();
            effect = new AlphaTestEffect(device);
            effect.VertexColorEnabled = true;
            effect.AlphaFunction = CompareFunction.Greater;
            effect.ReferenceAlpha = 128;

            missing = new Texture2D(device, 1, 1);
            missing.SetData(new Color[] { Color.Magenta });

            for (int p = 0; p < TerrainMesh.PageCount; p++)
            {
                List<TerrainVertex> tris = mesh.Triangles[p];
                if (mesh.Underlay != null && mesh.Underlay[p] != null && mesh.Underlay[p].Count > 0)
                {
                    underlay[p] = mesh.Underlay[p].ToArray();
                    if (tris.Count == 0)
                        pages[p] = pageCache != null ? (pageCache[p] ?? (pageCache[p] = LoadPage(level, p))) : LoadPage(level, p);
                }
                if (tris.Count == 0)
                    continue;
                VertexPositionColorTexture[] v = new VertexPositionColorTexture[tris.Count];
                for (int i = 0; i < tris.Count; i++)
                {
                    TerrainVertex t = tris[i];
                    // The vertex colour is the ramp value itself; Draw doubles it (MODULATE2X), so 128 = texture colour.
                    int g = t.Light.R;
                    v[i] = new VertexPositionColorTexture(ToXna(t.Position), new Color(g, g, g, 255), new Vector2(t.U, t.V));
                }
                buffers[p] = new VertexBuffer(device, VertexPositionColorTexture.VertexDeclaration, v.Length, BufferUsage.WriteOnly);
                buffers[p].SetData(v);
                if (pageCache != null)
                {
                    if (pageCache[p] == null)
                        pageCache[p] = LoadPage(level, p);
                    pages[p] = pageCache[p];
                }
                else
                    pages[p] = LoadPage(level, p);
                source[p] = tris.ToArray();
            }
            BuildChunks(level);
            BuildSlots();
        }

        void BuildSlots()
        {
            Dictionary<int, int> index = new Dictionary<int, int>();
            List<int> ids = new List<int>();
            for (int p = 0; p < TerrainMesh.PageCount; p++)
            {
                TerrainVertex[] t = source[p];
                if (t == null)
                    continue;
                int[] sl = new int[t.Length / 3];
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    int id = t[i].Occluder, k = -1;
                    if (id != 0 && !index.TryGetValue(id, out k))
                    {
                        k = ids.Count;
                        index[id] = k;
                        ids.Add(id);
                    }
                    sl[i / 3] = k;
                }
                slots[p] = sl;
            }
            occluderIds = ids.ToArray();
            slotAlpha = new float[occluderIds.Length];
            slotFaded = new bool[occluderIds.Length];
            bySlot = new List<int>[occluderIds.Length];
            for (int k = 0; k < bySlot.Length; k++)
                bySlot[k] = new List<int>();
        }

        void BuildChunks(LevelTerrain level)
        {
            chunkCols = level.Map.Width / ChunkCells + 1;
            chunkRows = level.Map.Height / ChunkCells + 1;
            for (int p = 0; p < TerrainMesh.PageCount; p++)
            {
                TerrainVertex[] t = source[p];
                if (t == null)
                    continue;
                chunks[p] = new List<int>[chunkCols * chunkRows];
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    float cx = (t[i].Position.X + t[i + 1].Position.X + t[i + 2].Position.X) / 3.0f;
                    float cy = (t[i].Position.Y + t[i + 1].Position.Y + t[i + 2].Position.Y) / 3.0f;
                    for (int k = 0; k < 3; k++)
                    {
                        float dx = t[i + k].Position.X - cx, dy = t[i + k].Position.Y - cy;
                        float d = (float)System.Math.Sqrt(dx * dx + dy * dy);
                        if (d > pad)
                            pad = d;
                    }
                    int c = ChunkOf(cx, cy);
                    if (chunks[p][c] == null)
                        chunks[p][c] = new List<int>();
                    chunks[p][c].Add(i);
                }
            }
        }

        int ChunkOf(float x, float y)
        {
            int col = System.Math.Clamp((int)(x / (ChunkCells * 256)), 0, chunkCols - 1);
            int row = System.Math.Clamp((int)(y / (ChunkCells * 256)), 0, chunkRows - 1);
            return row * chunkCols + col;
        }

        // This frame's light of a vertex: the live light grid, or the shade it was built with.
        int LiveShade(TerrainVertex t)
        {
            if (Lights == null)
                return t.Shade;
            if (t.LightFrom == VertexLight.GridVertex)
                return Lights.Shade[t.LightVertex];
            if (t.LightFrom == VertexLight.Sampled)
                return Lights.Sample((int)t.Position.X, (int)t.Position.Y);
            return t.Shade;
        }

        int VertexShade(TerrainVertex t)
        {
            int s = LiveShade(t);
            return Fade != null ? Fade.FadeShade(s, t.Position.X, t.Position.Y) : s;
        }

        // A triangle that is black at all three vertices: terrain is drawn with its cell, an object's face inside the
        // fade radius (0x557384 has no light test). Left out, it was a hole in the wall.
        bool BlackDrawn(TerrainVertex[] t, int i)
        {
            if (t[i].Cell != 0)
                return Soulbringer.Render.TerrainMeshBuilder.CellDrawn(map, Lights, Fade, t[i].Cell - 1);
            for (int k = 0; k < 3; k++)
            {
                if (!Fade.Beyond(t[i + k].Position.X, t[i + k].Position.Y, 0))
                    return true;
            }
            return false;
        }

        // Rebuilds the per-page buffers of triangles within reach of the fade, with faded vertex light.
        // was: gfx_project_visible_map_cells (0x50f710) per-vertex fade; what lies beyond the outer radius is
        // black and left out (BlackDrawn; the clear colour is black too).
        void UpdateFaded(bool fading)
        {
            groups.Clear();
            Soulbringer.Atmosphere.DistanceFade f = Fade;
            float size = ChunkCells * 256;
            int c0 = 0, c1 = chunkCols - 1, r0 = 0, r1 = chunkRows - 1;
            if (f != null)
            {
                float reach = f.Outer.Current + pad;
                c0 = System.Math.Max(0, (int)((f.CentreX - reach) / size));
                c1 = System.Math.Min(chunkCols - 1, (int)((f.CentreX + reach) / size));
                r0 = System.Math.Max(0, (int)((f.CentreY - reach) / size));
                r1 = System.Math.Min(chunkRows - 1, (int)((f.CentreY + reach) / size));
            }
            for (int p = 0; p < TerrainMesh.PageCount; p++)
            {
                fadedCount[p] = 0;
                TerrainVertex[] t = source[p];
                if (t == null)
                    continue;
                if (scratch.Length < t.Length)
                    scratch = new VertexPositionColorTexture[t.Length];
                if (fading && clearScratch.Length < t.Length)
                    clearScratch = new VertexPositionColorTexture[t.Length];
                int[] sl = slots[p];
                int n = 0, m = 0;
                clearCount[p] = 0;
                if (fading)
                    foreach (List<int> b in bySlot)
                        b.Clear();
                for (int r = r0; r <= r1; r++)
                {
                    for (int c = c0; c <= c1; c++)
                    {
                        List<int> list = chunks[p][r * chunkCols + c];
                        if (list == null)
                            continue;
                        for (int j = 0; j < list.Count; j++)
                        {
                            int i = list[j];
                            int s0 = VertexShade(t[i]);
                            int s1 = VertexShade(t[i + 1]);
                            int s2 = VertexShade(t[i + 2]);
                            if (f != null && s0 == -128 && s1 == -128 && s2 == -128 && !BlackDrawn(t, i))
                                continue;
                            if (fading && sl[i / 3] >= 0 && slotFaded[sl[i / 3]])
                            {
                                bySlot[sl[i / 3]].Add(i);
                                continue;
                            }
                            scratch[n++] = Faded(t[i], s0);
                            scratch[n++] = Faded(t[i + 1], s1);
                            scratch[n++] = Faded(t[i + 2], s2);
                        }
                    }
                }
                if (fading)
                {
                    for (int k = 0; k < bySlot.Length; k++)
                    {
                        List<int> b = bySlot[k];
                        if (b.Count == 0)
                            continue;
                        int start = m;
                        foreach (int i in b)
                        {
                            clearScratch[m++] = Faded(t[i], VertexShade(t[i]));
                            clearScratch[m++] = Faded(t[i + 1], VertexShade(t[i + 1]));
                            clearScratch[m++] = Faded(t[i + 2], VertexShade(t[i + 2]));
                        }
                        groups.Add(new int[] { p, k, start, m - start });
                    }
                }
                if (m > 0)
                {
                    if (clear[p] == null || clear[p].VertexCount < m)
                    {
                        if (clear[p] != null)
                            clear[p].Dispose();
                        clear[p] = new DynamicVertexBuffer(device, VertexPositionColorTexture.VertexDeclaration, m * 2, BufferUsage.WriteOnly);
                    }
                    clear[p].SetData(clearScratch, 0, m, SetDataOptions.Discard);
                    clearCount[p] = m;
                }
                if (n == 0)
                    continue;
                if (faded[p] == null || faded[p].VertexCount < n)
                {
                    if (faded[p] != null)
                        faded[p].Dispose();
                    faded[p] = new DynamicVertexBuffer(device, VertexPositionColorTexture.VertexDeclaration,
                        System.Math.Max(n, System.Math.Min(t.Length, n * 2)), BufferUsage.WriteOnly);
                }
                faded[p].SetData(scratch, 0, n, SetDataOptions.Discard);
                fadedCount[p] = n;
            }
        }

        static VertexPositionColorTexture Faded(TerrainVertex t, int shade, byte alpha = 255)
        {
            int g = Soulbringer.Render.TerrainMeshBuilder.LightOf(shade).R;
            return new VertexPositionColorTexture(ToXna(t.Position), new Color(g, g, g, (int)alpha), new Vector2(t.U, t.V));
        }

        // NF-036: the faded occluders' triangles of the last Draw, over what is drawn. A depth-only prepass (alpha
        // tested, colour off) keeps the nearest faded surface; then texture x light x 2 as a blended pass plus an
        // added one, both weighted by the occluder's alpha (effect alpha per group) and depth-tested LessEqual,
        // so rear faces and the added half of a surface behind never show.
        public void DrawFaded(Matrix view, Matrix projection)
        {
            if (groups.Count == 0)
                return;
            device.RasterizerState = Rasterizer;
            device.SamplerStates[0] = SamplerState.LinearClamp;
            effect.World = World;
            effect.DiffuseColor = new Vector3(Tint, Tint, Tint);
            effect.View = view;
            effect.Projection = projection;
            DrawUnderlay();
            effect.ReferenceAlpha = 8;   // texture alpha cut-outs are 0 or 255; the effect alpha only scales them
            for (int pass = 0; pass < 3; pass++)
            {
                device.BlendState = pass == 0 ? noColour : pass == 1 ? BlendState.NonPremultiplied : BlendState.Additive;
                device.DepthStencilState = pass == 0 ? DepthStencilState.Default : depthLessEqualRead;
                foreach (int[] g in groups)
                {
                    effect.Alpha = pass == 0 ? 1.0f : slotAlpha[g[1]];
                    effect.Texture = pages[g[0]];
                    device.SetVertexBuffer(clear[g[0]]);
                    foreach (EffectPass ep in effect.CurrentTechnique.Passes)
                    {
                        ep.Apply();
                        device.DrawPrimitives(PrimitiveType.TriangleList, g[2], g[3] / 3);
                    }
                }
            }
            effect.Alpha = 1.0f;
            effect.ReferenceAlpha = 128;
        }

        // NF-036: the ground under the faded whole-cell blocks, opaque (texture x light x 2 like Draw), beneath the
        // faded walls. Unfaded blocks never draw theirs, so the normal image is the original's.
        void DrawUnderlay()
        {
            for (int p = 0; p < TerrainMesh.PageCount; p++)
            {
                TerrainVertex[] u = underlay[p];
                if (u == null || Occluders == null)
                    continue;
                if (underlayScratch.Length < u.Length)
                    underlayScratch = new VertexPositionColorTexture[u.Length];
                int n = 0;
                for (int i = 0; i + 2 < u.Length; i += 3)
                {
                    if (Occluders.Alpha(u[i].Occluder) >= 1.0f)
                        continue;
                    for (int k = 0; k < 3; k++)
                        underlayScratch[n++] = Faded(u[i + k], VertexShade(u[i + k]));
                }
                if (n == 0)
                    continue;
                if (underlayBuffer == null || underlayBuffer.VertexCount < n)
                {
                    if (underlayBuffer != null)
                        underlayBuffer.Dispose();
                    underlayBuffer = new DynamicVertexBuffer(device, VertexPositionColorTexture.VertexDeclaration, System.Math.Max(n, 600), BufferUsage.WriteOnly);
                }
                underlayBuffer.SetData(underlayScratch, 0, n, SetDataOptions.Discard);
                effect.Texture = pages[p];
                device.SetVertexBuffer(underlayBuffer);
                for (int pass = 0; pass < 2; pass++)
                {
                    device.BlendState = pass == 0 ? BlendState.Opaque : addOne;
                    device.DepthStencilState = pass == 0 ? depthWriteMark : depthEqualNoWrite;
                    foreach (EffectPass ep in effect.CurrentTechnique.Passes)
                    {
                        ep.Apply();
                        device.DrawPrimitives(PrimitiveType.TriangleList, 0, n / 3);
                    }
                }
            }
        }

        static BlendState noColour;
        static DepthStencilState depthLessEqualRead;

        // Frees the GPU buffers (and the pages unless shared).
        public void Dispose()
        {
            for (int p = 0; p < TerrainMesh.PageCount; p++)
            {
                if (buffers[p] != null) buffers[p].Dispose();
                if (faded[p] != null) faded[p].Dispose();
                if (clear[p] != null) clear[p].Dispose();
                clear[p] = null;
                if (pageCache == null && pages[p] != null && pages[p] != missing) pages[p].Dispose();
                buffers[p] = null;
                faded[p] = null;
            }
            if (underlayBuffer != null) underlayBuffer.Dispose();
            underlayBuffer = null;
            effect.Dispose();
            missing.Dispose();
        }

        public static Vector3 ToXna(Soulbringer.Maths.Vec3 p)
        {
            return new Vector3(p.X, p.Z, p.Y);
        }

        public Texture2D LoadPage(LevelTerrain level, int page)
        {
            if (level.PageDirectory != null)
            {
                string png = System.IO.Path.Combine(level.PageDirectory, TerrainAsset.PageFileName(page));
                if (!System.IO.File.Exists(png))
                {
                    // Not in the level pack: the global data/tpageN page loaded at start-up (ob-models.md "page";
                    // e.g. Bpoly.ob's black door backdrop uses tpage77). Imported to assets/textures/.
                    png = System.IO.Path.Combine(level.PageDirectory, "..", "..", "..", "textures", "tpage" + page + ".png");
                    if (!System.IO.File.Exists(png))
                        return missing;
                }
                using (System.IO.FileStream f = System.IO.File.OpenRead(png))
                    return Texture2D.FromStream(device, f);
            }
            if (level.Pages == null || !level.Pages.HasPage(page))
                return missing;
            byte[] rgba = level.Pages.DecodeRgba(page, level.Palette);
            Texture2D tex = new Texture2D(device, PagePack.PageSide, PagePack.PageSide, false, SurfaceFormat.Color);
            tex.SetData(rgba);
            return tex;
        }

        static BlendState addOne;             // additive second pass: dest + src
        static DepthStencilState depthEqualNoWrite;
        static DepthStencilState depthWriteMark;

        static void CreateStates()
        {
            if (addOne != null)
                return;
            noColour = new BlendState();
            noColour.ColorWriteChannels = ColorWriteChannels.None;
            depthLessEqualRead = new DepthStencilState();
            depthLessEqualRead.DepthBufferEnable = true;
            depthLessEqualRead.DepthBufferWriteEnable = false;
            depthLessEqualRead.DepthBufferFunction = CompareFunction.LessEqual;
            addOne = new BlendState();
            addOne.ColorSourceBlend = Blend.One;
            addOne.ColorDestinationBlend = Blend.One;
            addOne.AlphaSourceBlend = Blend.One;
            addOne.AlphaDestinationBlend = Blend.One;
            depthEqualNoWrite = new DepthStencilState();
            depthEqualNoWrite.DepthBufferEnable = true;
            depthEqualNoWrite.DepthBufferWriteEnable = false;
            depthEqualNoWrite.DepthBufferFunction = CompareFunction.LessEqual;
            // The second pass must add each pixel once. Without this, pixels on the shared edge of two cells were
            // added by both cells' triangles (the white seams between ground tiles): pass 1 marks stencil 1, pass 2
            // only draws where it is still 1 and bumps it to 2.
            depthEqualNoWrite.StencilEnable = true;
            depthEqualNoWrite.StencilFunction = CompareFunction.Equal;
            depthEqualNoWrite.ReferenceStencil = 1;
            depthEqualNoWrite.StencilPass = StencilOperation.Increment;
            depthWriteMark = new DepthStencilState();
            depthWriteMark.DepthBufferEnable = true;
            depthWriteMark.DepthBufferWriteEnable = true;
            depthWriteMark.StencilEnable = true;
            depthWriteMark.StencilFunction = CompareFunction.Always;
            depthWriteMark.ReferenceStencil = 1;
            depthWriteMark.StencilPass = StencilOperation.Replace;
        }

        // Texture x vertex light x 2 (D3DTOP_MODULATE2X), so ramp 128 is the texture colour and 255 brightens up to
        // twice. AlphaTestEffect has no 2x, so the primitives are drawn twice, the second time added: the same
        // fallback the original uses on cards without MODULATE2X (d3d_order_table_flush 0x10009550,
        // d3d_draw_vb_additive_pass 0x10009f00).
        public void Draw(Matrix view, Matrix projection)
        {
            device.RasterizerState = Rasterizer;
            device.SamplerStates[0] = SamplerState.LinearClamp;
            effect.World = World;
            effect.DiffuseColor = new Vector3(Tint, Tint, Tint);
            effect.View = view;
            effect.Projection = projection;
            bool fading = Occluders != null && Occluders.Any && occluderIds.Length > 0;
            bool changed = false;
            for (int k = 0; k < occluderIds.Length; k++)
            {
                slotAlpha[k] = fading ? Occluders.Alpha(occluderIds[k]) : 1.0f;
                bool f = slotAlpha[k] < 1.0f;
                if (f != slotFaded[k]) { slotFaded[k] = f; changed = true; }
            }
            dynamicFrame = Fade != null || Lights != null || fading;
            // Without the distance fade or point lights the split buffers only change with the faded set.
            if (dynamicFrame && (Fade != null || Lights != null || changed || !splitValid))
            {
                UpdateFaded(fading);
                splitValid = true;
            }
            if (!fading)
            {
                for (int p = 0; p < TerrainMesh.PageCount; p++)
                    clearCount[p] = 0;
                groups.Clear();
                splitValid = false;
            }
            DrawPass(BlendState.Opaque, depthWriteMark);
            DrawPass(addOne, depthEqualNoWrite);
        }

        void DrawPass(BlendState blend, DepthStencilState depth)
        {
            device.BlendState = blend;
            device.DepthStencilState = depth;
            for (int p = 0; p < TerrainMesh.PageCount; p++)
            {
                if (buffers[p] == null)
                    continue;
                VertexBuffer b = buffers[p];
                int count = b.VertexCount;
                if (dynamicFrame)
                {
                    b = faded[p];
                    count = fadedCount[p];
                    if (count == 0)
                        continue;
                }
                effect.Texture = pages[p];
                device.SetVertexBuffer(b);
                foreach (EffectPass pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    device.DrawPrimitives(PrimitiveType.TriangleList, 0, count / 3);
                }
            }
        }
    }
}
