// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;

namespace Soulbringer.Fx
{
    // The ball of a blade chain (obj.dat +0xec 8 or 9: bladechain, ebladechain), which is no part of the weapon's model: for
    // 50 units of 30 ms it flies out along the weapon limb and back, spinning, with links between it and the hand.
    // was: fx_pool10k_spawn_weapon_effect_8 (0x5661f4) / _9 (0x566304)
    public class BladeChain
    {
        public const float Duration = 50, HalfWay = 25;
        public const float LinkSpacing = 60;                  // one link for each 60 units begun (0x368d8d8 = 1/60)
        public const float LinkSize = 20;
        // Six pictures of the turning ball, 0x2142578 (yellow) and 0x2142650 (blue)
        public static readonly ParticleDefinition[] YellowBall = Ball(0x5661f4, 169), BlueBall = Ball(0x566304, 128);
        // 0x2094a78, an iron ring turned along the chain (0x47c7e0); the blue one has sparks of 0x20941bc (0x4f5a90)
        public static readonly ParticleDefinition Ring = new ParticleDefinition {
            Address = 0x569610, Page = 91, U = 184, V = 96, Width = 16, Height = 16, Frames = 1, FrameRate = 0, Size = LinkSize,
            Lifetime = 0, Oriented = true, Keyed = true };
        public static readonly ParticleDefinition[] Sparks = MakeSparks();

        public Fighter Owner;
        public FxParticle Head;
        public bool Blue;                                     // mode 9
        public float Timer = Duration;

        // Where the ball is between the weapon limb's base (0) and its tip (1).
        // was: fx_pool10k_place_on_obj_render_segment_above_ground (0x569880)
        public static float Reach(float timer)
        {
            return (timer > HalfWay ? Duration - timer : timer) * 0.04f;
        }

        static ParticleDefinition[] Ball(uint address, int v)
        {
            ParticleDefinition[] frames = new ParticleDefinition[6];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = new ParticleDefinition { Address = address, Page = 72, U = 1 + 41 * i, V = v, Width = 40, Height = 40,
                    Frames = 1, FrameRate = 0, Size = 30, Loop = true, Keyed = true };
            return frames;
        }

        static ParticleDefinition[] MakeSparks()
        {
            ParticleDefinition[] sparks = new ParticleDefinition[8];
            for (int i = 0; i < sparks.Length; i++)
                sparks[i] = new ParticleDefinition { Address = 0x569330, Page = 87, U = 26 * i, V = 234, Width = 25, Height = 25,
                    Frames = 1, FrameRate = 0, Size = LinkSize, Lifetime = 0, Oriented = true };
            return sparks;
        }
    }
}
