// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Fx
{
    // FX_HexStone posid: the terrain under a hex stone pulses light and dark. was: script_handler_world_fx_sound_commands
    // (0x5beb90), FX_HexStone: sound 0x2d5 at the rect, then one invisible 10k-pool entry on every 256-unit grid point
    // of the rect, x from x >> 8 to (x >> 8) + (w >> 8) and y likewise (both inclusive), level +0x24 = 0, rate
    // +0x28 = 8, timer +0x48 = 330, +0x58 = 0x526ea0. Each update adds its level to its terrain cell's shade
    // (CombatLights.cs), clamped to -127..127.
    public partial class ParticleSystem
    {
        public class HexStonePulse
        {
            public float X, Y;          // the grid point (map units)
            public float Level;         // +0x24
            public float Rate = 8;      // +0x28
            public float Timer = 330;   // +0x48
            public bool Fading;         // +0x58 switched to 0x527090
            public bool Skip = true;    // +0x35: a new entry skips its first update (pool_alloc)
        }
        public List<HexStonePulse> HexStonePulses = new List<HexStonePulse>();
        public const int HexStoneSound = 0x2d5;

        // One entry per grid point; stops when the pool is full.
        public void HexStone(int x, int y, int w, int h)
        {
            int x0 = x >> 8, x1 = (w >> 8) + x0;
            int y0 = y >> 8, y1 = y0 + (h >> 8);
            for (int gx = x0; gx <= x1; gx++)
                for (int gy = y0 << 8; gy <= (y1 << 8); gy += 0x100) {
                    if (Particles.Count + GroundSprites.Count + HexStonePulses.Count >= ParticleLimit) return;
                    HexStonePulses.Add(new HexStonePulse { X = gx << 8, Y = gy });
                }
        }

        // fx_pool10k_step_add_pulsing_shade_to_terrain_cell_at_entry (0x526ea0): level += dt * rate, timer -= dt; past
        // 127 the level is held there and the rate turns to -8 (to -2 and the fade 0x527090 once the timer is below 0);
        // below -127 it is held and the rate turns to +8. The fade
        // (fx_pool10k_step_add_decaying_shade_to_terrain_cell_at_entry 0x527090): level += dt * rate; the entry dies
        // once the level is within (-2, 2).
        void UpdateHexStonePulses(float dt)
        {
            for (int i = HexStonePulses.Count - 1; i >= 0; i--) {
                HexStonePulse e = HexStonePulses[i];
                if (e.Skip) { e.Skip = false; continue; }
                if (e.Fading) {
                    e.Level = dt * e.Rate + e.Level;
                    if (2 > e.Level && -2 < e.Level) HexStonePulses.RemoveAt(i);
                    continue;
                }
                e.Level = dt * e.Rate + e.Level;
                e.Timer -= dt;
                if (!(127 >= e.Level)) {
                    e.Level = 127;
                    e.Rate = -8;
                    if (!(e.Timer >= 0)) { e.Rate = -2; e.Fading = true; }
                }
                if (-127 > e.Level) { e.Level = -127; e.Rate = 8; }
            }
        }

        // The cell shade after the entry's add: clamped to -127..127 (0x526ea0 / 0x527090).
        public static int PulseShade(int shade, float level)
        {
            float sum = level + shade;
            if (!(127 >= sum)) return 127;
            if (-127 > sum) return -127;
            return (int)sum;
        }
    }
}
