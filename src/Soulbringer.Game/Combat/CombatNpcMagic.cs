// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Character;
using Soulbringer.Magic;
using Soulbringer.Maths;
using Soulbringer.Progress;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        public List<SpellEmitter> SpellEmitters = new List<SpellEmitter>();

        // Always sample the current animation: World is refreshed for rendering, possibly zero/stale in a headless tick.
        Vec3 SpellSource(Fighter caster, int point)
        {
            caster.Anim.Pose(caster.Mover.X, caster.Mover.Y, caster.Mover.Heading, Play.Ground);
            return caster.Anim.World[point];
        }

        // was: Spirit Knives 0x407ae0 and Secubolt 0x404f90 -> 0x5b6b2c.
        void ReleaseProjectileSpell(Fighter caster, SpellCast cast)
        {
            float x = cast.Target != null ? cast.Target.Mover.X : cast.X;
            float y = cast.Target != null ? cast.Target.Mover.Y : cast.Y;
            float height = MagicGroundAt(x, y) + 100;
            if (cast.Action.Id == 0x113)
            {
                if (SpellEmitters.Count >= 100) return;
                SpellEmitter emitter = new SpellEmitter();
                emitter.Owner = caster; emitter.X = x; emitter.Y = y; emitter.Height = height;
                SpellEmitters.Add(emitter);
                return;
            }
            // The streams use effective affinity in Fire, Air, Earth, Spirit, Water order.
            int[] elements = { SpellRules.Fire, SpellRules.Air, SpellRules.Earth, SpellRules.Spirit, SpellRules.Water };
            // ai interface +0x230 -> 0x10058e90: humanoid source is cached joint 33 (+0x18c).
            Vec3 source = SpellSource(caster, 33);
            foreach (int element in elements)
            {
                double value = Resistance(caster, element);
                while (value > 0.15)
                {
                    if (MagicProjectiles.Count >= 10000) return;
                    MagicProjectile p = new MagicProjectile();
                    p.Owner = caster; p.ActionId = 0x104; p.Element = element;
                    p.X = source.X; p.Y = source.Z; p.Height = source.Y;
                    p.TargetX = x; p.TargetY = y; p.TargetHeight = height;
                    p.Vx = (int)((long)Play.Rand.Next() * 128 / 32768) - 64;
                    p.Vy = (int)((long)Play.Rand.Next() * 128 / 32768) - 64;
                    p.Vz = (int)((long)Play.Rand.Next() * 65 / 32768);
                    int magnitude = (int)Math.Min(100, Math.Max(0, value * 100));
                    // Original clamps sprite magnitude to 0..100 (0x5b6b2c). Its separate +0x48 life
                    // is left uninitialised there; use a bounded 100-unit life pending capture validation.
                    p.Lifetime = 100;
                    int magic = caster.IsHero ? Play.World.Player.Stats.Effective(HeroStats.Magic, Play.World.Player) :
                        caster.Profile != null ? caster.Profile.Skills[4] : 0;
                    p.Magnitude = magnitude;
                    // 0x5bacb0 and siblings keep the product extended until the final store.
                    // Multiply the integer inputs before .01: double (.58 * 50) otherwise
                    // truncates 28.999999999999996 to 28 instead of the original's 29.
                    p.Damage = (int)(2.0 * magnitude * magic * 0.01);
                    MagicProjectiles.Add(p);
                    value -= 0.15;
                }
            }
        }

        void TickSpellEmitters(float dt)
        {
            for (int i = SpellEmitters.Count - 1; i >= 0; i--)
            {
                SpellEmitter emitter = SpellEmitters[i];
                emitter.Accumulator += dt * 0.1f;
                // game:0x4dfc10 emits before ticking the 99-unit lifetime, even if the owner dies.
                while (emitter.Accumulator >= 1)
                {
                    emitter.Accumulator -= 1;
                    Vec3 source = SpellSource(emitter.Owner, Play.Rand.Next() < 16384 ? 9 : 10);
                    MagicProjectile p = new MagicProjectile();
                    p.Owner = emitter.Owner; p.ActionId = 0x113;
                    p.X = source.X; p.Y = source.Z; p.Height = source.Y;
                    if (p.Aim(emitter.X, emitter.Y, emitter.Height) && MagicProjectiles.Count < 10000)
                    {
                        float speed = 30 + (int)((long)Play.Rand.Next() * 40 / 32768);
                        p.Vx *= speed / 64; p.Vy *= speed / 64; p.Vz *= speed / 64;
                        MagicProjectiles.Add(p);
                    }
                }
                emitter.Age += dt;
                if (emitter.Age > 99) SpellEmitters.RemoveAt(i);
            }
        }

    }
}
