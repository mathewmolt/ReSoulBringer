// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Fx
{
    // Parameters transcribed from original descriptor initialisers; units are 30 ms FX ticks.
    public class ParticleDefinition
    {
        public uint Address;
        public int Page, U, V, Width = 32, Height = 32, Frames = 8;
        public float FrameRate = 0.5f, Size = 30, SizeRandom;
        public float Gravity, VelocityRandom, VelocityBias, EmissionRate;
        public int BurstCount;
        public bool GroundKill, Moving, Loop, Oriented, MagnitudeSize;
        // Frames run 0 -> Frames-1 -> 0 ... (misc_frame_pos_bounce_update 0x47cad4: the rate flips at either end).
        public bool PingPong;
        // Keyed art (alpha-tested, not additive): the lit billboards 0x47c6f0 / 0x47c7e0 of creatures and beetles.
        public bool Keyed;
        // The frame is FxParticle.FramePos, stepped by the particle's own callback (the fireflies' 0x47c950).
        public bool ManualFrame;
        // Age expiry is left to the owner's hit pass (0x4c63a4 runs the hit callback +0x54 before the age check
        // +0x58): Update marks the particle Expired; the owner tests the hit, then removes it.
        public bool DeferExpiry;
        public float Lifetime = 256;
    }
}
