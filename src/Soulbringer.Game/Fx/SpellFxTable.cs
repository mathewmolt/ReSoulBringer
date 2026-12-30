// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Magic;
namespace Soulbringer.Fx
{
    // was: 0x4180c0, 0x4ed260..0x4ed5e8, 0x683ed0. Colour ramps are authored frames, not tints.
    public static class SpellFxTable
    {
        public static readonly ParticleDefinition[] Casting = {
            Hand(0x4ed5e0, 32), Hand(0x4ed420, 64), Hand(0x4ed340, 48),
            Hand(0x4ed500, 0), Hand(0x4ed260, 16)
        };
        public static readonly ParticleDefinition FireballHead = new ParticleDefinition {
            Address = 0x5b696c, Page = 65, V = 32, Frames = 1, FrameRate = 0, Size = 40, Oriented = true };
        public static readonly ParticleDefinition FireHead = new ParticleDefinition {
            Address = 0x5bbb3c, Page = 88, U = 64, V = 64, Frames = 1, FrameRate = 0, Oriented = true };
        public static readonly ParticleDefinition SecuHead = new ParticleDefinition {
            Address = 0x5b6b2c, Page = 68, U = 224, V = 192, Frames = 1, FrameRate = 0, MagnitudeSize = true };
        public static readonly ParticleDefinition KnifeHead = new ParticleDefinition {
            Address = 0x407ae0, Page = 91, U = 128, V = 0, Width = 16, Height = 16 };
        public static readonly ParticleDefinition FlareHead = new ParticleDefinition {
            Address = 0x5b647c, Page = 87, V = 160, Frames = 1, FrameRate = 0, Size = 20 };
        public static readonly ParticleDefinition FireTail = new ParticleDefinition {
            Address = 0x574d40, Page = 66, V = 128, FrameRate = 0.4f, Lifetime = 20, EmissionRate = 2 };
        // Element order: Air, Earth, Spirit, Water, Fire. The old renderer's Air/Water rows were reversed.
        public static readonly ParticleDefinition[] ElementTail = {
            Tail(0x572124, 87, 128, true), Tail(0x5726a4, 87, 64, true),
            Tail(0x5711f4, 87, 0, true), Tail(0x571ba4, 87, 96, true), Tail(0x572c24, 66, 128, false)
        };
        public static readonly ParticleDefinition FireImpact = new ParticleDefinition {
            Address = 0x57cc60, Page = 65, V = 32, FrameRate = 0.25f, Lifetime = 32,
            Size = 10, SizeRandom = 30, BurstCount = 16, Gravity = -2, GroundKill = true, Moving = true };
        public static readonly ParticleDefinition Sprinkle = new ParticleDefinition {
            Address = 0x4f3ce0, Page = 65, U = 224, V = 128, Frames = 1, FrameRate = 0,
            Size = 25, EmissionRate = 1, Gravity = -2, GroundKill = true, Moving = true, Loop = true };

        // 0x4ee160: two fixed frames from the Spirit page, steered back to a caster hand.
        public static readonly ParticleDefinition[] Recollection = {
            RecollectionSpark(0), RecollectionSpark(32)
        };
        static ParticleDefinition RecollectionSpark(int u)
        {
            return new ParticleDefinition { Address = 0x4ee160, Page = 69, U = u, V = 32,
                Frames = 1, FrameRate = 0, Size = 15, SizeRandom = 25,
                Moving = true, GroundKill = true, Lifetime = 200 };
        }

        static ParticleDefinition Hand(uint address, int row)
        {
            return new ParticleDefinition { Address = address, Page = 91, V = row, Width = 16, Height = 16,
                FrameRate = 1, Lifetime = 8, Gravity = -2, Moving = true, GroundKill = true,
                Size = 5, SizeRandom = 10, EmissionRate = 2, VelocityRandom = 11, VelocityBias = -5 };
        }
        static ParticleDefinition Tail(uint address, int page, int row, bool oriented)
        {
            return new ParticleDefinition { Address = address, Page = page, V = row, Oriented = oriented,
                Size = oriented ? 40 : 30, EmissionRate = 2, FrameRate = 0.5f, Lifetime = 16 };
        }
        public static ParticleDefinition Head(int id)
        {
            switch (id) {
                case 0x104: return SecuHead;
                case 0x113: return KnifeHead;
                case 0x121: return FireballHead;
                case 0x122: return FireHead;
                case 0x10b: return FlareHead;
            }
            return ParticleSystem.BoltHead(id);
        }
        // A missile head's frame at its age: wrapped (0x4f6ef0), or bounced 0 -> last -> 0 for a PingPong head
        // (misc_frame_pos_bounce_update 0x47cad4).
        public static int HeadFrame(ParticleDefinition head, float age)
        {
            if (head.PingPong && head.Frames > 1)
            {
                int last = head.Frames - 1;
                float t = (age * head.FrameRate) % (2 * last);
                return (int)(t <= last ? t : 2 * last - t);
            }
            return (int)(age * head.FrameRate) % head.Frames;
        }
        public static bool HasCasting(int id, uint schoolMask)
        {
            return id >= 0x100 && id < 0x148 && (schoolMask & 31) != 0;
        }
    }
}
