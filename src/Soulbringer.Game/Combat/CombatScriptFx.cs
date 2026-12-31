// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // The script effects' touches of persons (docs/mechanics/script-fx.md): the Well of Souls sparks end on a person,
    // the rain beetles bite, the hive's bees sting; FX_BombExplodes' blast. Run after the particle pool's update.
    public partial class CombatSystem
    {
        public const int BombRadius = 256;          // double 0x36896f8
        public const int BombDamage = 50;           // Fire, 0x480ce8
        public const int BeetleBite = 10;           // combat_apply_damage_to_obj nominal
        public const int BeeSting = 25;             // Air, combat_apply_damage_with_burst_effect_c (0x45923c)
        public const int SpiritTrailLight = 0x20;   // the lit trails 0x572c24.. (map_add_point_light_shade, 0x20)

        // The creatures' view of the world, before the pool's update.
        void ScriptFxContext()
        {
            if (Hero != null && Hero.Mover != null)
                Particles.PlayerPosition = new Vec3((int)Hero.Mover.X, (int)Hero.Mover.Y, Hero.Mover.Z);
            Particles.CameraEye = Play.Camera.Eye;
            Particles.CameraTarget = Play.Camera.Target;
            if (Play.Level != null && Play.Level.Map != null) {
                Particles.MapWidth = Play.Level.Map.Width;
                Particles.MapHeight = Play.Level.Map.Height;
            }
        }

        void TickScriptFx(float dt)
        {
            List<FxParticle> list = Particles.Particles;
            for (int i = list.Count - 1; i >= 0; i--) {
                if (i >= list.Count) continue;
                FxParticle p = list[i];
                if (p.SkipFirstUpdate) continue;
                ParticleDefinition d = p.Definition;
                if (d.Address == 0x524130) {
                    // fx_pool10k_cb54_missile_hit_check_any_obj_clear_cb60 (0x524400): a living person -> gone
                    if (ScriptFxTouched(p, dt) != null) list.RemoveAt(i);
                } else if (d == ParticleSystem.BeetleLanded) {
                    BeetleBites(p, dt);
                } else if (d == ParticleSystem.HiveBee) {
                    // fx_pool10k_cb54_missile_hit_damage25_burst_effect_c (0x474700)
                    Fighter hit = ScriptFxTouched(p, dt);
                    if (hit == null) continue;
                    ElementalBurst(hit, SpellRules.Air, BeeSting, new Vec3(p.X, p.Y, p.Height), p.X, p.Y, null, new Blow(p.Vx, p.Vy, p.Vz));
                    list.RemoveAt(i);
                    Particles.BeeDied(p);
                }
            }
            foreach (Soulbringer.Play.SoundRequest r in Particles.Sounds)
                Play.Sounds.Add(r);
            Particles.Sounds.Clear();
        }

        // The first living person, by descending id, within 150 on each axis that fx_missile_hits_obj (0x47cc98) accepts.
        Fighter ScriptFxTouched(FxParticle p, float dt)
        {
            MagicProjectile probe = new MagicProjectile { X = p.X, Y = p.Y, Height = p.Height, Vx = p.Vx, Vy = p.Vy, Vz = p.Vz };
            for (int k = Npcs.Count - 1; k >= 0; k--)
                if (GasTouches(probe, Npcs[k], dt)) return Npcs[k];
            if (GasTouches(probe, Hero, dt)) return Hero;
            return null;
        }

        // fx_missile_hit_check_damage_splash (0x521200), tested at the box's near corner: combat_apply_damage_to_obj
        // (0x41b4e0) of 10 with fractions 0.45 / 0.45 / 0.1 on the zone fx_missile_pick_hit_zone_by_height gives (on
        // the ground: 3, legs), a blood mark (record 0x3557a88, page 91 (97, 193)) of half size 25 + rand 10 at the box
        // centre +/- rand 20, and the squash.
        void BeetleBites(FxParticle p, float dt)
        {
            Fighter hit = ScriptFxTouched(p, dt);
            if (hit == null) return;
            // fx_missile_pick_hit_zone_by_height (0x47d258): rand only in the 60..120 band
            float g = (int)MagicGroundAt((int)p.X, (int)p.Y);
            int relative = (int)(p.Height - g);
            int zone = Projectile.Zone(p.Height, g, relative >= 60 && relative <= 120 ? Play.Rand.Next() : 0);
            int kind = CombatMath.KindOfPart(zone);
            int level, afterSpeed;
            float r0, r1, r2;
            ArmourOf(hit, kind, out level, out r0, out r1, out r2);
            int loss = CombatMath.RangedLoss(Play.Rand, BeetleBite, hit.Speed, level, r0, r1, r2, 0.45f, 0.45f, 0.1f, out afterSpeed, BypassArmour);
            if (hit.IsHero)
                WearArmour(kind, System.Math.Abs(afterSpeed) - System.Math.Abs(loss));
            Damage(hit, loss, null, new Vec3(p.X, p.Y, p.Height), false, new Blow(p.Vx, p.Vy, p.Vz));
            int size = (int)((long)Play.Rand.Next() * 10 / 32768) + 0x19;
            int cx = (int)((p.HomeX + p.X) * 0.5f), cy = (int)((p.HomeY + p.Y) * 0.5f);
            int jx = cx + (int)((long)Play.Rand.Next() * 20 / 32768) - 10;
            int jy = cy + (int)((long)Play.Rand.Next() * 20 / 32768) - 10;
            if (Particles.GroundSprites.Count + Particles.Particles.Count < ParticleSystem.ParticleLimit)
                Particles.GroundSprites.Add(new GroundSprite { MinX = jx - size, MinY = jy - size, MaxX = jx + size, MaxY = jy + size, U = 97 });
            Particles.BeetleSquash(p, Play.Ground);
        }

        // FX_BombExplodes RECT: every living person within 256 of the rect centre takes the Fire at-object burst of 50
        // (credited to the hero, 0x3557b1c), then 32 sparks. was: fx_rect_record_burst_by_name (0x527254)
        public void BombExplodes(double cx, double cy)
        {
            int ground = (int)MagicGroundAt((int)cx, (int)cy);
            List<double> distances;
            List<Fighter> hits = InBlast((float)cx, (float)cy, BombRadius, out distances);
            foreach (Fighter f in hits)
                AtObjectBurst(f, SpellRules.Fire, BombDamage, Hero);
            Particles.BombBurst(cx, cy, ground + 0x10);
        }

        // The script effects' terrain light, after each light-grid pass: the spirits' lit trails (0x20 at the spirit)
        // and the hex stone's pulse on its cells.
        void ScriptFxLights()
        {
            foreach (FxParticle p in Particles.Particles)
                if (p.Definition == ParticleSystem.SpiritOrb && p.Variant >= 0)
                    Play.Lights.Add((int)p.X, (int)p.Y, (int)p.Height, SpiritTrailLight);
            Soulbringer.World.LightGrid g = Play.Lights;
            foreach (ParticleSystem.HexStonePulse e in Particles.HexStonePulses) {
                int cx = (int)(e.X * (1.0f / 256)), cy = (int)(e.Y * (1.0f / 256));
                if (cx < 0 || cy < 0 || cx >= g.Width || cy >= g.Height) continue;
                int idx = g.Width * cy + cx;
                g.Shade[idx] = (sbyte)ParticleSystem.PulseShade(g.Shade[idx], e.Level);
            }
        }
    }
}
