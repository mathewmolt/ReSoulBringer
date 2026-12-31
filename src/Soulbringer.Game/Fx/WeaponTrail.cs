// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Maths;

namespace Soulbringer.Fx
{
    // The streak behind a swung weapon (docs/mechanics/combat-melee.md A9): where a stretch of the blade was in the last
    // 0.125 s, one strip of the weapon's picture laid over it with the bright end at the blade.
    // was: a record of the table at 0x2094a9c (0x244 bytes)
    public class WeaponTrail
    {
        public const int Limit = 50, SampleLimit = 20;
        public const double Life = 0.125;                 // game seconds (0x3686848)
        public const int Page = 72, Width = 127, Height = 31;
        public const int NoTrail = -1, FirstChain = 8;    // obj.dat +0xec: none; 8 and 9 throw a ball on a chain (BladeChain)
        public const int BareHands = 5;                   // without a weapon: the whole limb, in red

        public Fighter Owner;
        public MeleeMove Move;       // the attack it belongs to
        public Soulbringer.Magic.SpellCast Cast;   // or the weapon's special
        public int Art;              // 0..7, obj.dat +0xec
        public float Near, Far;      // the stretch, as shares of the weapon limb from its base to its tip, +0xf0 / +0xf4

        // Sample 0 is the newest. Points are (x, height, y), as HeroAnimator.World.
        public Vec3[] FarPoints = new Vec3[SampleLimit], NearPoints = new Vec3[SampleLimit];
        public double[] Times = new double[SampleLimit];
        public int Count;

        // A new sample whenever the blade has moved. was: fx_weapon_trail_update_all (0x4df360)
        public void Sample(Vec3 tip, Vec3 basePoint, double now)
        {
            Vec3 far = Along(basePoint, tip, Far), near = Along(basePoint, tip, Near);
            if (Count > 0 && Same(far, FarPoints[0]) && Same(near, NearPoints[0]))
                return;
            for (int i = SampleLimit - 1; i > 0; i--)
            {
                FarPoints[i] = FarPoints[i - 1];
                NearPoints[i] = NearPoints[i - 1];
                Times[i] = Times[i - 1];
            }
            FarPoints[0] = far;
            NearPoints[0] = near;
            Times[0] = now;
            if (Count < SampleLimit)
                Count++;
        }

        // How many pieces are drawn, piece k between the samples k and k + 1: one fewer than there are young samples, the
        // oldest sample not counted. was: the trail loop of 0x4def90 / 0x4df5f4
        public int Pieces(double now)
        {
            int pieces = -1;
            for (int i = 0; i < Count - 1; i++)
                if (now - Times[i] < Life)
                    pieces++;
            return Math.Max(0, pieces);
        }

        // Piece k's part of the picture: the strip is shared out over the pieces that are drawn, in whole texels.
        // was: fx_weapon_trail_draw_segment (0x4df69c)
        public void PieceArt(int k, int pieces, out int u, out int v, out int width)
        {
            double step = (double)Width / pieces;
            u = (int)Math.Min(255, (Art & 1) * 128 + k * step);
            v = Art / 2 * 32;
            width = (int)step;
        }

        static Vec3 Along(Vec3 a, Vec3 b, float share)
        {
            return new Vec3(a.X + (b.X - a.X) * share, a.Y + (b.Y - a.Y) * share, a.Z + (b.Z - a.Z) * share);
        }

        static bool Same(Vec3 a, Vec3 b)
        {
            return a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        }
    }
}
