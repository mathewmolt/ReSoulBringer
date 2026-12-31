// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    public partial class ParticleSystem
    {
        const int HandPoint = 9, WeaponTip = 29, WeaponBase = 30;
        public List<BladeChain> BladeChains = new List<BladeChain>();

        // was: fx_pool10k_spawn_weapon_effect_8 (0x5661f4) / _9 (0x566304): the ball starts at the hand
        public void ThrowBladeChain(Fighter owner, bool blue)
        {
            if (owner.Anim.World.Length <= WeaponBase)
                return;
            Vec3 hand = owner.Anim.World[HandPoint];
            FxParticle head = Spawn((blue ? BladeChain.BlueBall : BladeChain.YellowBall)[0], hand.X, hand.Z, hand.Y);
            if (head != null)
                BladeChains.Add(new BladeChain { Owner = owner, Head = head, Blue = blue });
        }

        // The ball's place, then its links: they last one tick and are laid anew each time.
        // was: 0x569880, 0x47c920, and the draw callbacks 0x569610 / 0x569330 which spawn the links
        void UpdateBladeChains(float dt, IGroundHeight ground)
        {
            for (int i = BladeChains.Count - 1; i >= 0; i--)
            {
                BladeChain c = BladeChains[i];
                Fighter o = c.Owner;
                o.Anim.Pose(o.Mover.X, o.Mover.Y, o.Mover.Heading, ground);
                Vec3 tip = o.Anim.World[WeaponTip], start = o.Anim.World[WeaponBase], hand = o.Anim.World[HandPoint];
                float reach = BladeChain.Reach(c.Timer);
                FxParticle head = c.Head;
                head.X = start.X + (tip.X - start.X) * reach;
                head.Y = start.Z + (tip.Z - start.Z) * reach;
                head.Height = start.Y + (tip.Y - start.Y) * reach;
                if (ground != null)
                    head.Height = Math.Max(head.Height, (int)ground.GroundHeight((int)head.X, (int)head.Y) + 1);
                head.Definition = (c.Blue ? BladeChain.BlueBall : BladeChain.YellowBall)[(int)head.Age % 6];
                c.Timer -= dt;
                if (c.Timer < 0)
                {
                    Particles.Remove(head);
                    BladeChains.RemoveAt(i);
                    continue;
                }
                LayChain(head, c.Blue, new Vec3(hand.X, hand.Z, hand.Y));
            }
        }

        // The ball of a chain's special (Combat.ThrownChain), which its flight moves.
        public FxParticle ChainBall(bool blue, Vec3 at)
        {
            return Spawn((blue ? BladeChain.BlueBall : BladeChain.YellowBall)[0], at.X, at.Z, at.Y);
        }

        public void DrawChain(FxParticle head, Soulbringer.Magic.MagicProjectile ball, bool blue, Vec3 hand)
        {
            if (head == null)
                return;
            head.X = ball.X;
            head.Y = ball.Y;
            head.Height = ball.Height;
            head.Definition = (blue ? BladeChain.BlueBall : BladeChain.YellowBall)[(int)head.Age % 6];
            LayChain(head, blue, new Vec3(hand.X, hand.Z, hand.Y));
        }

        void LayChain(FxParticle head, bool blue, Vec3 hand)
        {
            float dx = hand.X - head.X, dy = hand.Y - head.Y, dz = hand.Z - head.Height;
            float length = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (length < 1e-3f)
                return;
            float step = BladeChain.LinkSpacing / length;
            for (int k = 0; k <= length / BladeChain.LinkSpacing; k++)
            {
                FxParticle link = Spawn(blue ? BladeChain.Sparks[Roll(8)] : BladeChain.Ring,
                    head.X + dx * step * k, head.Y + dy * step * k, head.Height + dz * step * k);
                if (link == null)
                    return;
                link.Vx = dx * 0.01f;
                link.Vy = dy * 0.01f;
                link.Vz = dz * 0.01f;
            }
        }
    }
}
