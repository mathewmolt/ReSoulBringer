// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        public class LeechMissile
        {
            public MagicProjectile Body;
            public FxParticle Sprite;
            public bool Returning;
        }
        public List<LeechMissile> LeechMissiles = new List<LeechMissile>();
        static readonly ParticleDefinition LeechOut = new ParticleDefinition { Address = 0x4e0100, Page = 91,
            U = 176, V = 64, Width = 16, Height = 16, Frames = 1, FrameRate = 0, Size = 15, SizeRandom = 25, Lifetime = 330 };
        static readonly ParticleDefinition LeechBack = new ParticleDefinition { Address = 0x4e1530, Page = 91,
            U = 192, V = 64, Width = 16, Height = 16, Frames = 1, FrameRate = 0, Size = 15, Lifetime = 330 };

        // 0x4e0100: random initial velocity, target's current x/y, terrain AT SPAWN +150.
        void EmitLeech(UtilityEmitter e)
        {
            e.Owner.Anim.Pose(e.Owner.Mover.X, e.Owner.Mover.Y, e.Owner.Mover.Heading, Play.Ground);
            Vec3 hand = e.Owner.Anim.World[Play.Rand.Next() % 2 == 0 ? 9 : 10];
            MagicProjectile p = new MagicProjectile { Owner = e.Owner, ActionId = 0x145, X = hand.X, Y = hand.Z, Height = hand.Y,
                Vx = WeatherRoll(41) - 20, Vy = WeatherRoll(41) - 20, Vz = WeatherRoll(41) - 20,
                TargetX = e.Target.Mover.X, TargetY = e.Target.Mover.Y, TargetHeight = MagicGroundAt(hand.X, hand.Z) + 150, Lifetime = 330 };
            FxParticle sprite = Particles.Spawn(LeechOut, p.X, p.Y, p.Height);
            if (sprite != null) LeechMissiles.Add(new LeechMissile { Body = p, Sprite = sprite });
        }

        void HealUtility(Fighter f, int amount)
        {
            int heal = Math.Min(amount, f.HpMax - f.Hp);
            ShowNumber(f, heal, NumberPosition(f, 250), true);
            f.Hp += heal;
            if (f.IsHero) Play.World.Hp = f.Hp;
        }

        // 0x4e0ae0 / 0x4e1530: drain 25 Spirit, return toward PLAYER even for an NPC caster;
        // a returning spark restores 25 to the FIRST body it collides with, not necessarily the player.
        void TickLeech(float dt)
        {
            for (int i = LeechMissiles.Count - 1; i >= 0; i--) {
                LeechMissile m = LeechMissiles[i]; MagicProjectile p = m.Body;
                p.Step(dt);
                Fighter hit = null;
                for (int k = Npcs.Count - 1; k >= 0 && hit == null; k--)
                    if (p.Hits(Npcs[k], MagicGroundAt(Npcs[k].Mover.X, Npcs[k].Mover.Y), dt)) hit = Npcs[k];
                if (hit == null && p.Hits(Hero, MagicGroundAt(Hero.Mover.X, Hero.Mover.Y), dt)) hit = Hero;
                bool die = p.Age >= 330 || p.Height < MagicGroundAt(p.X, p.Y);
                if (hit != null && (m.Returning || ScrollTargetAllowed(SpellDef(0x145), hit))) {
                    if (m.Returning) {
                        Particles.Release(0x140, p.Owner, hit); HealUtility(hit, 25); die = true;
                    } else {
                        ElementalBurst(hit, SpellRules.Spirit, 25, new Vec3(p.X, p.Y, p.Height), p.X, p.Y, p.Owner, new Blow(p.Vx, p.Vy, p.Vz));
                        m.Returning = true; p.Owner = hit;
                        p.TargetX = Hero.Mover.X; p.TargetY = Hero.Mover.Y;
                        p.TargetHeight = MagicGroundAt(p.X, p.Y) + 150;
                        m.Sprite.Definition = LeechBack;
                    }
                }
                // 0x4f65f4 runs after collision and does not re-read the actor's moving destination.
                p.Vx = (p.Vx + (p.TargetX - p.X) * 0.01f) * 0.85f;
                p.Vy = (p.Vy + (p.TargetY - p.Y) * 0.01f) * 0.85f;
                p.Vz = (p.Vz + (p.TargetHeight - p.Height) * 0.01f) * 0.85f;
                m.Sprite.X = p.X; m.Sprite.Y = p.Y; m.Sprite.Height = p.Height;
                if (die) { Particles.Particles.Remove(m.Sprite); LeechMissiles.RemoveAt(i); }
            }
        }
    }
}
