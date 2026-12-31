// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;

namespace Soulbringer.Fx
{
    // The blood of a hit (docs/mechanics/combat-melee.md A8): one big drop thrown back against the blow, with smaller ones
    // scattered around it. The Hex stake's burst (HexStakeParticles) is the large kind with its own art.
    public partial class ParticleSystem
    {
        public const int LargeBurstDrops = 10, SmallBurstDrops = 20;
        const uint DropAddress = 0x45ec3c, DropTrailAddress = 0x4f66c0;

        // By blood type (GameObj +0x39 = cinfo +0x2c): 1 red, 2 green, 3 black, 4 bone, 5 stone. Records 0x3557a40 (type 1)
        // and 0x3557a64 + 36 n (page 91, 32 apart); 0x3557a64 itself is type 1's when the option is off.
        // The original's records for bone and stone (0x685921, 0x685944) miss their splinters, which are painted at (129,225)
        // and (161,225): its skeletons and statues throw pieces of the two skulls that lie at these places. Kept.
        public static readonly BloodArt[] BloodOfType = {
            null, new BloodArt(88, 128, 64, 32), new BloodArt(91, 97, 193, 30), new BloodArt(91, 129, 193, 30),
            new BloodArt(91, 161, 193, 30), new BloodArt(91, 193, 193, 30) };
        public static readonly BloodArt PaleBlood = new BloodArt(91, 65, 193, 30);

        // was: the choice of burst and record in 0x45e1ac and 0x45ff3c
        public void Bleed(int type, bool off, float x, float y, float height, Blow blow)
        {
            if (type <= 0 || type >= BloodOfType.Length)
                return;
            if (type == 1 && off)
                SmallBurst(PaleBlood, x, y, height, blow);
            else if (type == 4)
                SmallBurst(BloodOfType[type], x, y, height, blow);
            else
                BloodBurst(BloodOfType[type].Drop, x, y, height, blow.X, blow.Y, blow.Height);
        }

        // Twenty smaller drops; they leave no trail in the air and no mark on the ground.
        // was: fx_pool10k_spawn_burst_small (0x45f3cc)
        void SmallBurst(BloodArt art, float x, float y, float height, Blow blow)
        {
            FxParticle first = FirstDrop(art.SmallDrop, x, y, height, blow.X, blow.Y, blow.Height);
            if (first == null)
                return;
            first.Size = Roll(10) + 5;
            ScatterDrops(first, SmallBurstDrops);
        }

        // was: the first entry of 0x45ec3c / 0x45f3cc: speed -movement + trunc(rand*5/32768) - 2 an axis, at most 32 long
        FxParticle FirstDrop(ParticleDefinition drop, float x, float y, float height, float dx, float dy, float dz)
        {
            FxParticle first = Spawn(drop, x, y, height);
            if (first == null)
                return null;
            first.Vx = Roll(5) - dx - 2;
            first.Vy = Roll(5) - dy - 2;
            first.Vz = Roll(5) - dz - 2;
            float length = (float)Math.Sqrt(first.Vx * first.Vx + first.Vy * first.Vy + first.Vz * first.Vz);
            if (length > 32)
            {
                first.Vx *= 32 / length;
                first.Vy *= 32 / length;
                first.Vz *= 32 / length;
            }
            return first;
        }

        // was: the loops of 0x45ec3c / 0x45f3cc
        void ScatterDrops(FxParticle first, int count)
        {
            for (int i = 0; i < count; i++)
            {
                FxParticle drop = Spawn(first.Definition, first.X + Roll(65) - 32, first.Y + Roll(65) - 32, first.Height + Roll(65) - 32);
                if (drop == null)
                    return;
                drop.Vx = Roll(9) - 4;
                drop.Vy = Roll(9) - 4;
                drop.Vz = Roll(9) - 4;
                drop.Size = Roll((int)Math.Max(5, first.Size));
            }
        }

        // The art of a drop or trail that marks the ground, null for any other particle.
        static BloodArt MarkingBlood(ParticleDefinition d)
        {
            if (d.Address != DropAddress && d.Address != DropTrailAddress)
                return null;
            if (d == StakeBlood || d == StakeBloodTrail)
                return StakeArt;
            for (int i = 1; i < BloodOfType.Length; i++)
                if (d == BloodOfType[i].Drop || d == BloodOfType[i].Trail)
                    return BloodOfType[i];
            return null;
        }
    }
}
