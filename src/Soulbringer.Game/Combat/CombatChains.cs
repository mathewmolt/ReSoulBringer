// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // The blade chains' specials (actions.dat 410 and 411). See combat-melee.md A9.
    public partial class CombatSystem
    {
        const int HandPoint = 9;
        public List<ThrownChain> ThrownChains = new List<ThrownChain>();

        // was: fx_pool10k_spawn_type6_caster_to_target (0x5a92ac) and its blue twin (0x5a947c): from the hand, at rest,
        // towards the ground at the target + 100
        void ThrowChain(Fighter caster, SpellCast cast)
        {
            if (ThrownChains.Count + MagicProjectiles.Count >= 10000)
                return;
            int x = (int)(cast.Target != null ? cast.Target.Mover.X : cast.X);
            int y = (int)(cast.Target != null ? cast.Target.Mover.Y : cast.Y);
            Vec3 hand = SpellSource(caster, HandPoint);
            ThrownChain chain = new ThrownChain();
            chain.Ball = new MagicProjectile { Owner = caster, ActionId = cast.Action.Id, X = hand.X, Y = hand.Z, Height = hand.Y,
                TargetX = x, TargetY = y, TargetHeight = MagicGroundAt(x, y) + 100 };
            chain.Head = Particles.ChainBall(chain.Blue, hand);
            ThrownChains.Add(chain);
        }

        // Neither walls nor the ground stop the ball.
        // was: 0x5a9650 / 0x5aa0c0 (the way out), 0x5a9ec0 / 0x5aa930 (the way back)
        void TickThrownChains(float dt)
        {
            for (int i = ThrownChains.Count - 1; i >= 0; i--)
            {
                ThrownChain chain = ThrownChains[i];
                MagicProjectile ball = chain.Ball;
                ball.Step(dt);
                Vec3 hand = SpellSource(ball.Owner, HandPoint);
                chain.Timer -= dt;
                if (chain.Returning)
                {
                    if (chain.Timer < 0 || FirstBodyAt(ball, dt) == ball.Owner)
                    {
                        Particles.Particles.Remove(chain.Head);
                        ThrownChains.RemoveAt(i);
                        continue;
                    }
                }
                else if (chain.Timer < 0)
                {
                    chain.Returning = true;
                    chain.Timer = ThrownChain.FlightTime;
                }
                else
                    StrikeWithChain(chain, dt);
                if (chain.Returning)
                {
                    ball.TargetX = hand.X;
                    ball.TargetY = hand.Z;
                    ball.TargetHeight = hand.Y;
                }
                Particles.DrawChain(chain.Head, ball, chain.Blue, hand);
            }
        }

        // was: combat_apply_damage_with_burst_effect_c (0x45923c), Air
        void StrikeWithChain(ThrownChain chain, float dt)
        {
            MagicProjectile ball = chain.Ball;
            Fighter struck = null;
            for (int k = Npcs.Count - 1; k >= 0 && struck == null; k--)
                if (ball.Hits(Npcs[k], MagicGroundAt(Npcs[k].Mover.X, Npcs[k].Mover.Y), dt))
                    struck = Npcs[k];
            if (struck == null && ball.Hits(Hero, MagicGroundAt(Hero.Mover.X, Hero.Mover.Y), dt))
                struck = Hero;
            if (struck == null)
                return;
            ElementalBurst(struck, SpellRules.Air, chain.Damage, new Vec3(ball.X, ball.Y, ball.Height), ball.X, ball.Y, ball.Owner,
                new Blow(ball.Vx, ball.Vy, ball.Vz));
            chain.Returning = true;   // with what is left of its time
        }

        // The living person the ball is in, its thrower included; the hero is looked at last.
        Fighter FirstBodyAt(MagicProjectile ball, float dt)
        {
            for (int k = Npcs.Count - 1; k >= 0; k--)
                if (Npcs[k].Alive() && ball.InBody(Npcs[k], MagicGroundAt(Npcs[k].Mover.X, Npcs[k].Mover.Y), dt))
                    return Npcs[k];
            return Hero.Alive() && ball.InBody(Hero, MagicGroundAt(Hero.Mover.X, Hero.Mover.Y), dt) ? Hero : null;
        }
    }
}
