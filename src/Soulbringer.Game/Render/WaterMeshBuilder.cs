// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Map;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Render
{
    // The water triangles of the current frame (docs/formats/water.md): one quad per marked cell whose water lies
    // above the terrain at some corner, all with the current animation tile of page 86. The original clips quads
    // that cross the terrain against it (no depth buffer); the depth test does that here.
    // was: gfx_water_draw_cell_rect (0x677de0), gfx_water_draw_cell_triangles* (0x642b1c...)
    public static class WaterMeshBuilder
    {
        // Vertex light 255 with alpha 128: the renderer draws texture x 1 at half opacity (list-4 colour 0x80808080
        // under MODULATE2X).
        static readonly Color32 Light = new Color32(255, 255, 255, 128);

        public static void Build(WaterSurface water, MapFile map, List<TerrainVertex> output)
        {
            output.Clear();
            int frame = water.TileFrame();
            int[] us = TerrainMeshBuilder.Inset(new int[] {
                (frame & 3) * 0x400000, ((frame & 3) + 1) * 0x400000, ((frame & 3) + 1) * 0x400000, (frame & 3) * 0x400000 });
            int va = (frame >> 2) * 0x400000, vb = ((frame >> 2) + 1) * 0x400000;
            int[] vs = TerrainMeshBuilder.Inset(new int[] { va, va, vb, vb });
            int w = map.Width;
            foreach (WaterSurface.Liquid l in water.Liquids)
            {
                foreach (int[] r in l.CellRects)
                {
                    for (int x = r[0]; x < r[2] && x < map.Width - 1; x++)
                    {
                        for (int y = r[1]; y < r[3] && y < map.Height - 1; y++)
                        {
                            int cell = y * w + x;
                            if (water.Flags[cell] == 0)
                                continue;
                            int[] corner = { cell, cell + 1, cell + w + 1, cell + w };
                            Vec3[] p = new Vec3[4];
                            bool anyAbove = false, allEqual = true;
                            for (int k = 0; k < 4; k++)
                            {
                                float h = water.CornerHeight(l, corner[k]);
                                int t = map.Cells[corner[k]].Height;
                                if (t < h) anyAbove = true;
                                if (t != h) allEqual = false;
                                int cx = x + (k == 1 || k == 2 ? 1 : 0);
                                int cy = y + (k >= 2 ? 1 : 0);
                                p[k] = new Vec3(cx * 256, cy * 256, h);
                            }
                            if (!anyAbove && !allEqual)
                                continue;
                            TerrainVertex a = Make(p[0], us[0], vs[0]);
                            TerrainVertex b = Make(p[1], us[1], vs[1]);
                            TerrainVertex c = Make(p[2], us[2], vs[2]);
                            TerrainVertex d = Make(p[3], us[3], vs[3]);
                            output.Add(a); output.Add(b); output.Add(c);
                            output.Add(c); output.Add(d); output.Add(a);
                        }
                    }
                }
            }
        }

        static TerrainVertex Make(Vec3 p, int u, int v)
        {
            TerrainVertex t = new TerrainVertex();
            t.Position = p;
            t.U = u / 65536.0f / 256.0f;
            t.V = v / 65536.0f / 256.0f;
            t.Light = Light;
            return t;
        }
    }
}
