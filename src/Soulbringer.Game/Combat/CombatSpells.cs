// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Items;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // Book spells whose handlers are either shared with a scroll or are pool10k missiles
    // (spawners 0x5bb5bc, 0x5b62bc, 0x5b60ec, 0x5b00bc, 0x5b04cc). See spell-fx.md.
    public partial class CombatSystem
    {
        // Ids handled here; the rest of ReleaseSpell is skipped for them.
        public static bool IsSharedSpell(int id)
        {
            switch (id) {
                case 0x121: case 0x107: case 0x128: case 0x101: case 0x144: case 0x124:
                case 0x110: case 0x13e: case 0x117: case 0x11e: case 0x131:
                    return true;
            }
            return UtilitySpellSupported(id) || AreaSpellSupported(id) || GlyphSpellSupported(id) || WeatherSpellSupported(id) ||
                GroundSpellSupported(id) || ControlSpellSupported(id) || SwarmSpellSupported(id);
        }

        // Spell ids whose missiles fly through TickMagic with the generic body scan.
        static bool IsBoltSpell(int id)
        {
            return id == 0x110 || id == 0x13e || id == 0x117 || id == 0x11e || id == 0x131 || id == 0x14b || id == 0x14c;
        }

        // Shipped handler table 0x68f430: the spell handler calls the same routine as the scroll,
        // without the scroll's read sparks and item consumption.
        bool ReleaseSharedSpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            if (ReleaseUtilitySpell(caster, cast) || ReleaseAreaSpell(caster, cast) || ReleaseGlyphSpell(caster, cast) || ReleaseWeatherSpell(caster, cast) ||
                ReleaseGroundSpell(caster, cast) || ReleaseControlSpell(caster, cast) || ReleaseSwarmSpell(caster, cast) ||
                ReleaseScriptSpell(caster, cast))
                return true;
            switch (id) {
                case 0x121: // 0x405000 -> 0x5b696c, as scroll 46
                case 0x110: case 0x13e: case 0x117: case 0x11e: case 0x131:
                    LaunchBolts(caster, cast);
                    return true;
                case 0x107: // 0x407a20 -> 0x5bbcfc, as scroll 49
                    ScrollLightning(caster, cast);
                    return true;
                case 0x128: // 0x4096f0: sixteen 0x402540 seekers, placed around the player
                    if (Play.Level != null)
                        Particles.Fireflies(Hero, Play.Ground, Play.Level.Map.Width, Play.Level.Map.Height);
                    return true;
                case 0x101: // 0x409710 -> 0x40971c, the Passage scroll's utility seekers
                    Particles.Passage(caster, Play.Objects, Play.Level);
                    return true;
                case 0x144: // 0x4073f0 -> 0x4073fc, as the Banish scroll
                    if (cast.Target != null && cast.Target.Alive() && ScrollBanishEmitters.Count < 100)
                        ScrollBanishEmitters.Add(new ScrollBanishEmitter { Owner = caster, Target = cast.Target });
                    return true;
                case ItemSpecials.BlueChain: case ItemSpecials.YellowChain:
                    ThrowChain(caster, cast);
                    return true;
                case 0x124: // 0x406f60 -> 0x406f6c: four 0x5b48dc spirals, as the Repel Undead scroll
                    Particles.RepelUndead(caster);
                    return true;
            }
            return false;
        }

        void LaunchBolts(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            float x = cast.Target != null ? cast.Target.Mover.X : cast.X;
            float y = cast.Target != null ? cast.Target.Mover.Y : cast.Y;
            // fx_get_source_and_ground_target (0x405d6c): point 33 source, terrain +100 destination.
            float height = MagicGroundAt((int)x, (int)y) + 100;
            Vec3 source = SpellSource(caster, 33);
            int count = id == 0x110 ? 8 : 1;
            for (int n = 0; n < count && MagicProjectiles.Count < 10000; n++) {
                MagicProjectile p = new MagicProjectile();
                p.Owner = caster; p.ActionId = id;
                p.X = source.X; p.Y = source.Z; p.Height = source.Y;
                if (id == 0x11e) {
                    // 0x5b00bc: drops at the destination from 2048 above it; +0x44 = 50 + trunc(rand*100/32768).
                    p.X = (int)x; p.Y = (int)y; p.Height = height + 2048;
                    p.Gravity = -2;
                    p.Magnitude = 50 + (int)((long)Play.Rand.Next() * 100 / 32768);
                } else if (!p.Aim((int)x, (int)y, height, BoltSpeed(id)))
                    continue;
                if (id == 0x110) {
                    // 0x5bb5bc: per-axis jitter trunc(rand*15/32768) - 7 after normalisation to 32.
                    p.Vx += (int)((long)Play.Rand.Next() * 15 / 32768) - 7;
                    p.Vy += (int)((long)Play.Rand.Next() * 15 / 32768) - 7;
                    p.Vz += (int)((long)Play.Rand.Next() * 15 / 32768) - 7;
                }
                MagicProjectiles.Add(p);
            }
        }

        // Speeds: 0x369306c area constants 0x3693068 (Shards 32), 0x3692b68 (Poison 64),
        // 0x3692b44 (Pneumatic 32), 0x36924b0 (Fear Bolt 64); Fireball/Fire Bolt 64;
        // DoAction 331 / 332 16 (0x3676ad8 / 0x3676b04).
        public static float BoltSpeed(int id)
        {
            if (id == 0x14b || id == 0x14c)
                return 16;
            return id == 0x110 || id == 0x117 ? 32 : 64;
        }

        // The +0x54 callbacks only accept a body that passes npc_archetype_allows_spell for these ids.
        bool BoltAccepts(MagicProjectile p, Fighter body)
        {
            if (p.ActionId != 0x13e && p.ActionId != 0x11e && p.ActionId != 0x131)
                return true;
            ActionDef action = SpellDef(p.ActionId);
            return action != null && ScrollTargetAllowed(action, body);
        }

        // 0x57ca60 / 0x57abc0 / 0x57a9c0 / 0x4f7ed0 / 0x57b800.
        void BoltHit(MagicProjectile p, Fighter target)
        {
            Vec3 at = new Vec3(p.X, p.Y, p.Height);
            switch (p.ActionId) {
                case 0x110: // Earth wrapper 0x45902c, amount 20, random 0x304..0x307
                    ProjectileSound(p);
                    ElementalBurst(target, SpellRules.Earth, 20, at, p.X, p.Y, p.Owner, new Blow(p.Vx, p.Vy, p.Vz));
                    break;
                case 0x13e: // object effect a=5 for 330 units, then Air wrapper 0x45923c amount 100
                    QueueObjectEffect(target, 5, 330, 0);
                    ElementalBurst(target, SpellRules.Air, 100, at, p.X, p.Y, p.Owner, new Blow(p.Vx, p.Vy, p.Vz));
                    break;
                case 0x117: // Air wrapper 0x45923c, amount 35, random 0x304..0x307
                    ProjectileSound(p);
                    ElementalBurst(target, SpellRules.Air, 35, at, p.X, p.Y, p.Owner, new Blow(p.Vx, p.Vy, p.Vz));
                    break;
                case 0x11e: // Earth wrapper 0x45902c, amount 150, no sound
                    ElementalBurst(target, SpellRules.Earth, 150, at, p.X, p.Y, p.Owner, new Blow(p.Vx, p.Vy, p.Vz));
                    break;
                case 0x131: // fx_apply_hostile_actor_effect (0x4f4408), intensity 20
                    HostileEffect(target, 20);
                    break;
                case 0x14b: case 0x14c: // 0x56a3e0
                    ScriptBoltHit(p, target);
                    break;
            }
        }

        // 0x4f4408: friendly actors ignore it; others hear 0x2fe and flee for intensity*1.5 AI seconds.
        // The persistent fear-marker particle (0x4e6220) is not ported.
        void HostileEffect(Fighter target, float intensity)
        {
            if (target.IsHero || target.Good)
                return;
            target.ScrollFearSeconds = Math.Max(target.ScrollFearSeconds, intensity * 1.5f);
            Sound(target, 0x2fe);
        }
    }
}
