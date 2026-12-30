// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Atmosphere
{
    // The visible cell window: B's cell +- RangeCells, clamped to the map. was: gfx_update_viewport_clip_rect
    // (0x510110), g_map_vis_cell_min_x.. (0x35376ec..f8)
    public struct MapWindow
    {
        public int MinX, MinY, MaxX, MaxY;   // cells

        public static MapWindow Around(float bx, float by, int rangeCells, int mapWidth, int mapHeight)
        {
            MapWindow w = new MapWindow();
            w.MinX = Clamp((int)(bx / 256.0f - rangeCells), mapWidth - 1);
            w.MinY = Clamp((int)(by / 256.0f - rangeCells), mapHeight - 1);
            w.MaxX = Clamp((int)(bx / 256.0f + rangeCells), mapWidth - 1);
            w.MaxY = Clamp((int)(by / 256.0f + rangeCells), mapHeight - 1);
            return w;
        }

        static int Clamp(int v, int hi)
        {
            if (v > hi) v = hi;
            if (v < 0) v = 0;
            return v;
        }

        // Particles that leave the window re-enter on the opposite side. was: map_wrap_xy_into_vis_cell_window (0x5686e0)
        public void Wrap(ref float x, ref float y)
        {
            Axis(ref x, MinX, MaxX);
            Axis(ref y, MinY, MaxY);
        }

        static void Axis(ref float p, int min, int max)
        {
            if (min * 256 > p)
                p += (max - min) * 256;
            if (!(max * 256 >= p))
                p -= (max - min) * 256;
        }
    }
}
