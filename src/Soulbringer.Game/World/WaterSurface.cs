// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;

namespace Soulbringer.World
{
    // The animated liquid surface of a level (docs/formats/water.md). The level script's `SetLiquid area level amp
    // speed` lines mark the cells of an area whose terrain dips to level+amp or below; each marked cell draws one
    // water quad at `level`, its corners bobbing by amp*cos(cell phase + time phase), textured with one of the 16
    // animated 64x64 tiles of page 86 at half opacity.
    // was: map_anim_tiles_init (0x67b5e0), map_anim_cells_mark_below_level (0x678560),
    // script_handler_world_fx_sound_commands (0x5beb90) "SetLiquid", gfx_water_draw_cell_rect (0x677de0),
    // fx_update_frame_effects (0x4dd420) phase/frame update
    public class WaterSurface
    {
        public const int TexturePage = 0x56;            // 86: the 4x4 animated water tiles
        public const float FrameUnit = 1.0f / 0.03f;     // g_frame_dt counts 30 ms units
        const float TwoPi = 6.2825196f;                  // the original's constant (0x3686768)

        // One SetLiquid record (0x14 bytes at 0x1fcd928).
        public class Liquid
        {
            public string Area;
            public float Level;     // +0xc base height
            public float Amp;       // +0x0 wave amplitude
            public float Speed;     // +0x8 radians per 30 ms unit (script value * 0.01)
            public float Phase;     // +0x4
            public List<int[]> CellRects = new List<int[]>();   // [x0, y0, x1, y1) in cells
        }

        public int Width, Height;
        public byte[] Flags;        // per cell: 1 marked, 8 animated corner (2, 4: interior, unused by this draw path)
        public float[] CellPhase;   // per cell: ((x + y) & 7) * 0.125 * 2pi
        public List<Liquid> Liquids = new List<Liquid>();
        public float TileClock;     // 0..16
        public int MarkedCells;

        public static WaterSurface Create(MapFile map)
        {
            WaterSurface w = new WaterSurface();
            w.Width = map.Width;
            w.Height = map.Height;
            w.Flags = new byte[map.Width * map.Height];
            w.CellPhase = new float[map.Width * map.Height];
            for (int x = 0; x < map.Width; x++)
            {
                for (int y = 0; y < map.Height; y++)
                    w.CellPhase[y * map.Width + x] = ((x + y) & 7) * 0.125f * TwoPi;
            }
            return w;
        }

        // The level's liquid from the SetLiquid lines of data/script/<level>.s; null when it has none.
        public static WaterSurface Load(Soulbringer.Formats.IO.IFileSystem fs, LevelTerrain level, List<AreaRecord> areas)
        {
            string path = "data/script/" + level.Directory + ".s";
            if (fs == null || !fs.Exists(path))
                return null;
            WaterSurface w = Create(level.Map);
            w.ApplyScript(fs.ReadAllText(path), level.Map, areas);
            return w.Liquids.Count == 0 ? null : w;
        }

        // Reads every `SetLiquid` line of a level script text (comments `//` skipped) and applies it.
        // The script's IF blocks are not evaluated: every shipped level sets its liquid unconditionally at load.
        public void ApplyScript(string script, MapFile map, List<AreaRecord> areas)
        {
            string[] lines = script.Split('\n');
            foreach (string raw in lines)
            {
                string line = raw;
                int c = line.IndexOf("//", StringComparison.Ordinal);
                if (c >= 0)
                    line = line.Substring(0, c);
                string[] w = line.Split(new char[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length != 5 || !string.Equals(w[0], "SetLiquid", StringComparison.OrdinalIgnoreCase))
                    continue;
                float level = ParseFloat(w[2]);
                float amp = ParseFloat(w[3]);
                float speed = ParseFloat(w[4]) * 0.01f;
                Add(map, areas, w[1], level, amp, speed);
            }
        }

        static float ParseFloat(string s)
        {
            return float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        }

        // was: script SetLiquid -> map_anim_cells_mark_below_level per area rectangle
        public bool Add(MapFile map, List<AreaRecord> areas, string area, float level, float amp, float speed)
        {
            List<int[]> rects = AreaRects(map, areas, area);
            if (rects == null)
                return false;
            Liquid l = new Liquid();
            l.Area = area;
            l.Level = level;
            l.Amp = amp;
            l.Speed = speed;
            foreach (int[] r in rects)
            {
                int[] cr = { r[0] >> 8, r[1] >> 8, r[2] >> 8, r[3] >> 8 };
                l.CellRects.Add(cr);
                MarkBelowLevel(map, cr[0], cr[1], cr[2], cr[3], (int)level + (int)amp);
            }
            Liquids.Add(l);
            MarkedCells = 0;
            for (int i = 0; i < Flags.Length; i++)
            {
                if (Flags[i] != 0)
                    MarkedCells++;
            }
            return true;
        }

        // Area lookup is case-insensitive; "ALL" is the whole-map area the game appends after areas.dat.
        // was: area_load_table_from_file (0x688d60), str_table_find
        static List<int[]> AreaRects(MapFile map, List<AreaRecord> areas, string name)
        {
            if (areas != null)
            {
                foreach (AreaRecord a in areas)
                {
                    if (string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
                        return new List<int[]>(a.Rects);
                }
            }
            if (string.Equals(name, "ALL", StringComparison.OrdinalIgnoreCase))
            {
                List<int[]> all = new List<int[]>();
                all.Add(new int[] { 0, 0, map.Width * 256 - 1, map.Height * 256 - 1 });
                return all;
            }
            return null;
        }

        // was: map_anim_cells_mark_below_level (0x678560), passes 1 and 2 (bit 1 marked, bit 8 animated)
        void MarkBelowLevel(MapFile map, int x0, int y0, int x1, int y1, int level)
        {
            int w = map.Width;
            x0 = Clamp(x0, map.Width - 2);
            x1 = Clamp(x1, map.Width - 2);
            y0 = Clamp(y0, map.Height - 2);
            y1 = Clamp(y1, map.Height - 2);
            for (int y = y0; y < y1; y++)
            {
                for (int x = x0; x < x1; x++)
                {
                    int i = y * w + x;
                    if (level >= map.Cells[i].Height || level >= map.Cells[i + 1].Height ||
                        level >= map.Cells[i + w + 1].Height || level >= map.Cells[i + w].Height)
                        Flags[i] = 1;
                }
            }
            for (int y = y0; y < y1; y++)
            {
                for (int x = x0; x < x1; x++)
                {
                    int i = y * w + x;
                    byte v = Flags[i];
                    if (v != 0 || Flags[i - 1] != 0 || Flags[i - w] != 0 || Flags[i - w - 1] != 0)
                    {
                        v |= 8;
                        Flags[i] = v;
                    }
                    if (v != 0 && Flags[i - 1] != 0 && Flags[i - w] != 0 && Flags[i - w - 1] != 0)
                        Flags[i] = (byte)(v | 2);
                }
            }
        }

        static int Clamp(int v, int max)
        {
            if (v > max) v = max;
            if (v < 1) v = 1;
            return v;
        }

        // Advances the wave phases and the tile animation by real seconds (the original uses g_frame_dt, real time
        // in 30 ms units, not the 1.5x AI clock).
        // was: fx_update_frame_effects (0x4dd420)
        public void Update(float seconds)
        {
            float units = seconds * FrameUnit;
            foreach (Liquid l in Liquids)
            {
                l.Phase += units * l.Speed;
                while (l.Phase > TwoPi)
                    l.Phase -= TwoPi;
            }
            TileClock += units * TileSpeed;
            while (TileClock >= 16.0f)
                TileClock -= 16.0f;
        }

        // Tile frames per 30 ms (0x6b86e0): 0.5, or SetWaterAnimSpeed n (n * 0.01) until the next level load.
        public float TileSpeed = 0.5f;

        public int TileFrame()
        {
            int f = (int)TileClock;
            return f < 0 ? 0 : (f > 15 ? 15 : f);
        }

        // Water height at grid corner `cell` for a liquid.
        public float CornerHeight(Liquid l, int cell)
        {
            if ((Flags[cell] & 8) == 0)
                return l.Level;
            return (float)(Math.Cos(CellPhase[cell] + l.Phase) * l.Amp + l.Level);
        }
    }
}
