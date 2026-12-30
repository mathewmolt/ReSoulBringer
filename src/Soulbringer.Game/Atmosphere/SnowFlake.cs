// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Atmosphere
{
    // One falling flake: a g_fx_pool10k entry spawned by weather channel 1 (fx_weather_update 0x49bd50).
    public struct SnowFlake
    {
        public float X, Y, Z;       // +0/+4/+8, world units
        public float VelZ;          // +0x14, units per tick (-5); x/y velocity is the wind, copied every tick
        public float Size;          // +0x44, billboard half-size in world units (10..19)
        public float Frame;         // +0x38, animation frame 0..16, +0.5 per tick
    }
}
