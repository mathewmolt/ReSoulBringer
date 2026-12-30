// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Character
{
    // One pre-rendered view of a body part (a 0x5c-byte TyRender record in the original).
    //   +0x04 rotation, +0x08 elevation, +0x0c..+0x14 unit view direction,
    //   +0x18 quad UVs + page (gfx_quad_uv_set), +0x3c four (k0,k1) corner offsets.
    // was: gfx_ty_load_renders (0x595b00)
    public class TyRender
    {
        public float Rotation;      // radians, twist of the camera around the part axis
        public float Elevation;     // radians, 0 = looking along the axis from end b, pi/2 = side on
        public int Page;            // texture page id
        public int[] Uv = new int[8];          // four (u,v) texel corners of the sprite on the page
        public int[] OriginalUv = new int[8];  // the same four corners of the full render frame (may leave the page)
        public float Ratio;         // frame side / axis length

        // Derived on load like the original.
        public float[] Dir = new float[3];      // (sin rot sin elev, cos rot sin elev, cos elev)
        public float[] Corner = new float[8];   // per corner (k0, k1): k0 along the cross axis, k1 along the part axis, in axis lengths

        public void Derive()
        {
            double se = Math.Sin(Elevation);
            Dir[0] = (float)(Math.Sin(Rotation) * se);
            Dir[1] = (float)(Math.Cos(Rotation) * se);
            Dir[2] = (float)Math.Cos(Elevation);
            CalcCorners();
        }

        // was: gfx_ty_calc_quad_uvs (0x552640). Texel coordinates relative to the frame centre, projected
        // on the frame's two edge directions, each scaled so the shorter frame side spans `Ratio` units.
        void CalcCorners()
        {
            int[] o = OriginalUv;
            float cx = (float)((o[4] + o[6] + o[2] + o[0]) / 4);   // C integer division (truncates)
            float cy = (float)((o[5] + o[7] + o[3] + o[1]) / 4);
            float aux, auy, avx, avy;
            if (o[2] == o[4])
            {
                float ax = Math.Abs((float)(o[2] - o[0]));
                float ay = Math.Abs((float)(o[3] - o[5]));
                float s = Math.Min(ax, ay) / Ratio;
                aux = (o[2] - o[0]) * (s / ax);
                auy = 0;
                avx = 0;
                avy = (o[3] - o[5]) * (s / ay);
            }
            else
            {
                float a1 = Math.Abs((float)(o[2] - o[4]));
                float a2 = Math.Abs((float)(o[3] - o[1]));
                float s = Math.Min(a1, a2) / Ratio;
                aux = 0;
                auy = (o[3] - o[1]) * (s / a2);
                avx = (o[2] - o[4]) * (s / a1);
                avy = 0;
            }
            for (int i = 0; i < 4; i++)
            {
                int prev = (i + 3) % 4;
                int next = (i + 1) % 4;
                // was: gfx_quad_vertex_coord_inset (0x5528dc): corners on the max side move in by 0.996 texel.
                float px = Uv[i * 2];
                if (!(Uv[i * 2] < Uv[prev * 2] || Uv[i * 2] < Uv[next * 2]))
                    px -= 0.99609375f;
                float py = Uv[i * 2 + 1];
                if (!(Uv[i * 2 + 1] < Uv[prev * 2 + 1] || Uv[i * 2 + 1] < Uv[next * 2 + 1]))
                    py -= 0.99609375f;
                // was: gfx_quad_project_vertex_uv (0x552960)
                float dx = px - cx;
                float dy = py - cy;
                Corner[i * 2] = (aux * dx + auy * dy) / (aux * aux + auy * auy);
                Corner[i * 2 + 1] = (avx * dx + avy * dy) / (avx * avx + avy * avy);
            }
        }
    }
}
