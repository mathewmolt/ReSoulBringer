// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Atmosphere;
using Soulbringer.Formats.Map;

namespace Soulbringer.World
{
    // The terrain's per-vertex light at run time (docs/mechanics/lighting.md). The map's baked shade (MapCell +0x28,
    // lit and shadowed in the editor) is the base; every frame the original restores it for the visible cells and
    // then the point lights (fires, torches, spell effects) add to it, so a light lasts one frame unless it is added
    // again. Ground, raised features, placed objects and characters all read this grid before the distance fade.
    // was: map_update_vis_cells_and_fade_bounds (0x5438d0) restore from 0x348cefc; fx_update_all_pools callbacks
    public class LightGrid
    {
        public const int FireIntensity = 0x20;       // AddBigFire and FX_Torch (callbacks 0x4f3fc0 / 0x4f3eb0)
        public const int FireHeight = 25;            // AddBigFire: centre of its box h+5..h+45 (0.5 * (min + max))
        const int Unit = MapFile.UnitsPerCell;

        public int Width, Height;
        public sbyte[] Base;                         // the map's shade as loaded (copy 0x348cefc)
        public sbyte[] Shade;                        // base + this frame's lights (MapCell +0x28 in the original)
        public List<PointLight> Lights = new List<PointLight>();
        public int Revision;                         // bumped whenever Shade is recomputed
        CrtRandom random = new CrtRandom(1);
        MapFile map;
        MapCellFeature[] features;
        double ticks;

        public LightGrid(MapFile map, MapCellFeature[] features)
        {
            this.map = map;
            this.features = features;
            Width = map.Width;
            Height = map.Height;
            Base = new sbyte[Width * Height];
            for (int i = 0; i < Base.Length; i++)
                Base[i] = map.Cells[i].Shade;
            Shade = (sbyte[])Base.Clone();
        }

        // Advances `elapsed` 30 ms game ticks. The original re-rolls the flicker once per rendered frame; the rebuild
        // does it once per tick so the flicker rate does not depend on the frame rate.
        public void Update(double elapsed)
        {
            ticks += elapsed;
            if (ticks < 1.0 && Revision > 0)
                return;
            double whole = Math.Floor(ticks);
            ticks -= whole;
            Apply();
            if (whole >= 1)
                ExpireTimed(whole);
        }

        // Timed lights (FX_Lava's 0x4f3d70): lit on this tick, then timer -= dt; once it would drop below 0 the entry is
        // removed without storing it, so a light with timer t is lit on floor(t) + 1 ticks.
        // was: fx_pool10k_draw_flicker_light_intensity32_at_entry_pos_tick_timer18 (0x4f3d70)
        void ExpireTimed(double elapsed)
        {
            for (int i = Lights.Count - 1; i >= 0; i--)
            {
                PointLight l = Lights[i];
                if (l.Remaining < 0)
                    continue;
                if (l.Remaining - elapsed < 0)
                    Lights.RemoveAt(i);
                else
                    l.Remaining -= (float)elapsed;
            }
        }

        // Shade = base + every light, once.
        public void Apply()
        {
            Array.Copy(Base, Shade, Base.Length);
            for (int i = 0; i < Lights.Count; i++)
            {
                PointLight l = Lights[i];
                if (l.Flicker)
                    AddFlicker(l.X, l.Y, l.Z, l.Intensity);
                else
                    Add(l.X, l.Y, l.Z, l.Intensity);
            }
            Revision++;
        }

        // The light with a random jitter: intensity + rand * (I/4) / 32768 - I/8, so 0x20 gives 28..35.
        // was: map_add_point_light_shade_flicker (0x4e001c)
        public void AddFlicker(int x, int y, int z, int intensity)
        {
            int quarter = intensity / 4;
            int jitter = (int)((double)random.Next() * quarter * (1.0 / 32768.0));
            Add(x, y, z, jitter - intensity / 8 + intensity);
        }

        // Adds a point light to the 4x4 grid vertices around (x, y): each gets max(0, I - d^2 / 2048) (d in world
        // units, so the radius is sqrt(2048 I): 256 for I = 32), clamped to 127. A light above the ground is
        // weaker: I -= I * (z - ground) / 1024, and none at all from 1024 up.
        // was: map_add_point_light_shade (0x5d6e1c), misc_radial_falloff (0x5437ec)
        public void Add(int x, int y, int z, int intensity)
        {
            int diff = z - TerrainHeight.HeightAt(map, features, x, y);
            if (diff > 0)
            {
                intensity = (int)(intensity - 0.0009765625 * diff * intensity);
                if (intensity < 0)
                    return;
            }
            int cx = x / Unit;
            int cy = y / Unit;
            for (int row = 0; row < 4; row++)
            {
                int gy = cy - 1 + row;
                if (gy < 0 || gy >= Height)
                    continue;
                for (int col = 0; col < 4; col++)
                {
                    int gx = cx - 1 + col;
                    if (gx < 0 || gx >= Width)
                        continue;
                    int add = Falloff(gx * Unit - x, gy * Unit - y, intensity);
                    int i = gy * Width + gx;
                    int sum = Shade[i] + add;
                    Shade[i] = (sbyte)(sum > 127 ? 127 : sum);
                }
            }
        }

        // The 3x3 variant: the vertices cx..cx+2, cy..cy+2 (the light's cell corner and the two to the east/south, so not
        // centred on the light) get max(0, I - d^2 / 512), clamped to 127; the same height weakening as Add.
        // was: map_add_point_light_shade_b (0x4f8c9c), misc_distance_falloff
        public void Add3x3(int x, int y, int z, int intensity)
        {
            int diff = z - TerrainHeight.HeightAt(map, features, x, y);
            if (diff > 0)
            {
                intensity = (int)(intensity - 0.0009765625 * diff * intensity);
                if (intensity < 0)
                    return;
            }
            int cx = x / Unit;
            int cy = y / Unit;
            for (int row = 0; row < 3; row++)
            {
                int gy = cy + row;
                if (gy < 0 || gy >= Height)
                    continue;
                for (int col = 0; col < 3; col++)
                {
                    int gx = cx + col;
                    if (gx < 0 || gx >= Width)
                        continue;
                    int add = Falloff512(gx * Unit - x, gy * Unit - y, intensity);
                    int i = gy * Width + gx;
                    int sum = Shade[i] + add;
                    Shade[i] = (sbyte)(sum > 127 ? 127 : sum);
                }
            }
        }

        // was: misc_distance_falloff (signed d^2 / 512, truncated toward zero)
        public static int Falloff512(int dx, int dy, int intensity)
        {
            int d2 = unchecked(dx * dx + dy * dy);
            int r = intensity - d2 / 512;
            return r < 0 ? 0 : r;
        }

        // was: misc_radial_falloff (0x5437ec)
        public static int Falloff(int dx, int dy, int intensity)
        {
            int d2 = unchecked(dx * dx + dy * dy);
            int r = intensity - (d2 >> 11);
            return r < 0 ? 0 : r;
        }

        // The shade a character at (x, y) is drawn with: the grid vertex of its cell (point lights included), faded by
        // distance, plus its own brightness byte (+0xa9). -128: not drawn (0x4f9de4). originalBlack: OB-027 off.
        // was: gfx_calc_actor_shade (0x543acc)
        public int CharacterShade(float x, float y, DistanceFade fade, int offset, bool originalBlack)
        {
            int col = Math.Clamp((int)x / Unit, 0, Width - 1);
            int row = Math.Clamp((int)y / Unit, 0, Height - 1);
            int s = OriginalBugFixes.CharacterCellShade(originalBlack, Shade[row * Width + col]);
            if (fade != null)
                s = fade.FadeShade(s, x, y);
            return Math.Clamp(s + offset, -128, 127);
        }

        // Light under a world point from this frame's grid (map_sample_vertex_light_interp, as for placed objects).
        public int Sample(int x, int y)
        {
            return SampleShade(Shade, Width, Height, x, y);
        }

        // Terrain light under a world point: the four corner lights of the cell, blended in quarter-cell steps.
        // was: map_sample_vertex_light_interp (0x41e028)
        public static int SampleShade(sbyte[] shade, int width, int height, int x, int y)
        {
            if (x < 0 || y < 0 || x >= (width - 1) * Unit || y >= (height - 1) * Unit)
                return -128;
            int col = x / Unit;
            int row = y / Unit;
            int fx = x & 0xff;
            int fy = y & 0xff;
            int i = row * width + col;
            int a = shade[i];
            int b = shade[i + 1];
            int c = shade[i + width];
            int d = shade[i + width + 1];
            if (fx < 0x40)
            {
                if (fy < 0x40) return a;
                if (fy < 0x80) return Blend53(a, c);
                if (fy < 0xc0) return Blend53(c, a);
                return c;
            }
            if (fx < 0x80)
            {
                if (fy < 0x40) return Blend53(a, b);
                if (fy < 0x80) return Blend211(a, b, c);
                if (fy < 0xc0) return Blend211(c, a, d);
                return Blend53(c, d);
            }
            if (fx < 0xc0)
            {
                if (fy < 0x40) return Blend53(b, a);
                if (fy < 0x80) return Blend211(b, a, d);
                if (fy < 0xc0) return Blend211(d, b, c);
                return Blend53(d, c);
            }
            if (fy < 0x40) return b;
            if (fy < 0x80) return Blend53(b, d);
            if (fy < 0xc0) return Blend53(d, b);
            return d;
        }

        static int Blend53(int a, int b)
        {
            return (sbyte)((5 * a + 3 * b) / 8);
        }

        static int Blend211(int a2, int b, int c)
        {
            return (sbyte)((2 * a2 + b + c) / 4);
        }
    }
}
