// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.World;

namespace Soulbringer.Fx
{
    public partial class ParticleSystem
    {
        // Frost 0x4e45f0: record 0x2b8fc7c = 0x2b8fa3c table row 2 = page 91 (0,0) 16x16, 8 frames,
        // +0x3c rate 0.1, +0x34 8 frames (0x4f6f60 kill at age 8 = 80 units), billboard 0x47c5f0, no motion.
        public static readonly ParticleDefinition FrostSpark = new ParticleDefinition {
            Address = 0x4e45f0, Page = 91, U = 0, V = 0, Width = 16, Height = 16,
            Frames = 8, FrameRate = 0.1f, Lifetime = 80, Size = 15, SizeRandom = 10 };

        // Weather sparks need no per-frame callback beyond the generic aging.
        void UpdateWeather(float dt, IGroundHeight ground) { }
    }
}
