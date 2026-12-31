// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // Storm spells whose release is a pool100 box emitter (handler table 0x68f430).
    // Frost 0x408e40 / Firestorm 0x4093d0: fx_pool100_spawn_type16 (0x4eeca0), update 0x4f1c60 picks a
    // random point of the box on the terrain. Stone Rain 0x4090f0: fx_spawn_particle (0x4eed60), update
    // 0x4f2490 picks a random point of a flat box 2048 above the target. The emitter timer +0x18 is
    // ticked by 0x4f3d40; emissions accumulate at the spawner scale (rate) per FX unit.
    public class WeatherEmitter
    {
        public Fighter Owner;
        public int Spell;
        public int X0, Y0, X1, Y1, Z;
        public float Rate, Fraction, Remaining;
    }

    public partial class CombatSystem
    {
        public List<WeatherEmitter> WeatherEmitters = new List<WeatherEmitter>();

        public static bool WeatherSpellSupported(int id)
        {
            return id == 0x13f || id == 0x127 || id == 0x114;
        }

        bool ReleaseWeatherSpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            if (!WeatherSpellSupported(id))
                return false;
            // fx_get_source_and_ground_target (0x405d6c): destination x/y and terrain + 100.
            int x = cast.Target != null ? (int)cast.Target.Mover.X : (int)cast.X;
            int y = cast.Target != null ? (int)cast.Target.Mover.Y : (int)cast.Y;
            float ground = MagicGroundAt(x, y) + 100;
            WeatherEmitter e = new WeatherEmitter { Owner = caster, Spell = id };
            if (id == 0x114) {
                // 0x4090f0: z = trunc(2048 + dst z), box +-512 (0x3676a04..14), rate 0.1 (0x3676a18), timer 99.
                e.Z = (int)(2048 + (double)ground);
                e.X0 = (int)(x - 512); e.Y0 = (int)(y - 512); e.X1 = (int)(x + 512); e.Y1 = (int)(y + 512);
                e.Rate = 0.1f; e.Remaining = 99;
            } else {
                // 0x408e40 / 0x4093d0: box +-1000 (0x36769e4..f0 / 0x3676a20..2c);
                // Frost rate 0.5 (0x36769f4) timer 495, Firestorm rate 0.1 (0x3676a30) timer 990.
                e.X0 = (int)(x - 1000); e.Y0 = (int)(y - 1000); e.X1 = (int)(x + 1000); e.Y1 = (int)(y + 1000);
                e.Rate = id == 0x13f ? 0.5f : 0.1f;
                e.Remaining = id == 0x13f ? 495 : 990;
            }
            if (WeatherEmitters.Count + Particles.Emitters.Count + Particles.ReleaseEmitters.Count < ParticleSystem.EmitterLimit)
                WeatherEmitters.Add(e);
            return true;
        }

        public bool ReleaseSharedSpellForTest(Fighter caster, SpellCast cast) { return ReleaseWeatherSpell(caster, cast); }
        public void TickWeatherForTest(float dt) { TickWeatherSpells(dt); }

        int WeatherRoll(int span) { return (int)((long)Play.Rand.Next() * span * (1.0 / 32768)); }

        void TickWeatherSpells(float dt)
        {
            for (int i = WeatherEmitters.Count - 1; i >= 0; i--) {
                WeatherEmitter e = WeatherEmitters[i];
                // 0x4f3d40: expires when the timer would drop below 0.
                if (e.Remaining - dt < 0) { WeatherEmitters.RemoveAt(i); continue; }
                e.Remaining -= dt;
                e.Fraction += dt * e.Rate;
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int k = 0; k < count; k++) EmitWeather(e);
            }
        }

        void EmitWeather(WeatherEmitter e)
        {
            float x = WeatherRoll(e.X1 - e.X0) + e.X0;
            float y = WeatherRoll(e.Y1 - e.Y0) + e.Y0;
            if (e.Spell == 0x114) {
                // 0x4f2490 rolls the zero-height z span too; 0x4e9a00: boulder size 50 + trunc(rand*100/32768),
                // accel z -2, the Boulder's 0x4f7ed0 hit and 0x4e9ae0 split.
                WeatherRoll(0);
                if (MagicProjectiles.Count >= 10000) return;
                MagicProjectile b = new MagicProjectile();
                b.Owner = e.Owner; b.ActionId = 0x11e;
                b.X = x; b.Y = y; b.Height = e.Z; b.Gravity = -2;
                b.Magnitude = 50 + WeatherRoll(100);
                MagicProjectiles.Add(b);
                return;
            }
            // 0x4f1c60: z = terrain height at the truncated point.
            float ground = MagicGroundAt((int)x, (int)y);
            if (e.Spell == 0x127) {
                // 0x4e4930: +2048 (0x3686b94), vz -64, size 40, page 65 (0,32): the scroll fireball's art,
                // trail 0x4f6890 and hit 0x4f8580 -> fx_explosion_area_damage_b.
                if (MagicProjectiles.Count >= 10000) return;
                MagicProjectile f = new MagicProjectile();
                f.Owner = e.Owner; f.ActionId = 0x121;
                f.X = x; f.Y = y; f.Height = ground + 2048; f.Vz = -64;
                MagicProjectiles.Add(f);
                return;
            }
            // Frost 0x4e45f0: z += trunc(rand*64/32768), size 15 + trunc(rand*10/32768), page 91 (0,0)
            // 16x16, 8 frames at 0.1; static. Its only hit test is the direct 0x4e4734 call at spawn.
            float height = ground + WeatherRoll(64);
            int size = WeatherRoll(10) + 15;
            FxParticle p = Particles.Spawn(ParticleSystem.FrostSpark, x, y, height);
            if (p != null) p.Size = size;
            FrostHit(e.Owner, x, y, height);
        }

        // was: fx_missile_hit_check_spell_burst (0x4e4734). Objects scanned by descending id (NPCs, then
        // the hero), owner excluded; an archetype refusal or no body falls to the ground test (no effect).
        void FrostHit(Fighter owner, float x, float y, float height)
        {
            MagicProjectile probe = new MagicProjectile { Owner = owner, X = x, Y = y, Height = height };
            Fighter hit = null;
            for (int k = Npcs.Count - 1; k >= 0 && hit == null; k--)
                if (probe.Hits(Npcs[k], MagicGroundAt(Npcs[k].Mover.X, Npcs[k].Mover.Y), 0)) hit = Npcs[k];
            if (hit == null && probe.Hits(Hero, MagicGroundAt(Hero.Mover.X, Hero.Mover.Y), 0)) hit = Hero;
            if (hit == null) return;
            ActionDef frost = SpellDef(0x13f);
            if (frost == null || !ScrollTargetAllowed(frost, hit)) return;
            // Nominal 50 Water; actor_apply_hit_feedback(15) (0x3686b90) is not ported.
            ElementalBurst(hit, SpellRules.Water, 50, new Vec3(x, y, height), x, y, owner, new Blow(0, 0, 0));   // it stands still
        }
    }
}
