// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Atmosphere
{
    // One rain, hail, mist or sand particle: the fields of the g_fx_pool10k entry (0x64 bytes) that the weather
    // channels use. Snow keeps its own SnowFlake / SnowSplat.
    public struct WeatherParticle
    {
        public WeatherParticleKind Kind;
        public float X, Y, Z;          // +0/+4/+8, world units
        public float VelX, VelY, VelZ; // +0xc/+0x10/+0x14, units per tick
        public float AccZ;             // +0x20, units per tick^2 (hail bounce: -2)
        public float Width;            // +0x28, streak width (mist, sand: 20)
        public float Length;           // +0x2c, streak length factor (mist, sand: 1.5)
        public float Size;             // +0x44, sprite size in world units
        public float Timer;            // +0x48, ticks left (or frames for the rain splash)
        public int Variant;            // sprite record (sand: 0..4)
        public bool Hovering;          // sand: +0x50 is the hover callback 0x564d20 instead of the slide 0x565430
        public bool Fresh;             // +0x35: a new entry skips the next pool pass
    }
}
