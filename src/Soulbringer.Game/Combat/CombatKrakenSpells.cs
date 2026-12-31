// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Combat
{
    // The desert kraken's two spells (docs/mechanics/kraken.md): 0x148, the spit (lobbed, from the body's S_328 marker
    // and from every tentacle tip in the spit state), and 0x149, the ring (ground-hugging, from every tip outwards).
    // Both hit through fx_pool10k_cb54_missile_hit_check_burst_damage (0x57d4c0): the first living body in reach
    // (object ids descending, the caster excluded) takes the Earth burst of 50, otherwise the ground ends them.
    public partial class CombatSystem
    {
        public const int KrakenSpitSpell = 0x148, KrakenRingSpell = 0x149;
        public const int KrakenSpitSound = 0x2e9;     // at the source, 0x4097f0
        public const int KrakenRingSound = 0x2e8;     // at the source unless far from the camera, 0x409a90
        public const int KrakenSpellDamage = 0x32;    // 0x57d4c0 -> combat_apply_damage_with_burst_effect_b (0x45902c)
        public const float KrakenRingSpeed = 32.0f;   // float 0x3676a70 (math_vec3_set_length)
        public const float KrakenRingLift = 32.0f;    // 0x56ec50: map_get_height_at_b + 0x20
        public const int KrakenRingLight = 0x20;      // 0x575410: map_add_point_light_shade
        public const float KrakenSourceLift = 300.0f; // non-humanoid source (renderer +0x230 = ai 0x10058e90, float 0x1007de48)
        public const float KrakenTargetLift = 100.0f; // fx_get_source_and_ground_target (0x405d6c): ground + 100

        // Both spells' missiles. Spit: oriented page-88 sprite (art 0x20939b8, the spider goo's), size 50 (+0x44).
        // Ring: plain billboard 0x47c5f0, art 0x2b8d2dc = page 65 row v 224, 8 frames at rate 0.5, size 30.
        public List<MagicProjectile> KrakenMissiles = new List<MagicProjectile>();

        // The ring's flight frames and its trail copies: 0x575410 copies the missile in place each update with its
        // art and size, age 0, aged by fx_desc_age_tick_expired (0x4f6f60: gone after 8 frames at rate 0.5 = 16 units)
        // and the ground test 0x4f8610; no motion.
        public static readonly ParticleDefinition KrakenRingArt = new ParticleDefinition {
            Address = 0x575410, Page = 65, U = 0, V = 224, Width = 32, Height = 32, Frames = 8, FrameRate = 0.5f,
            Size = 30, Lifetime = 16, GroundKill = true };
        public const float KrakenSpitSize = 50.0f;

        // spell_cast_with_source_override (0x418790) / spell_cast_from_str (0x417fc0): spell_can_cast, which for a
        // person casting a spell record needs only hp != 0.
        bool KrakenCanCast(Fighter caster)
        {
            return caster != null && caster.Alive();
        }

        // The body's S_328 marker (claw1 frame 60, and 70 for the close form): spell_cast_from_str with the target
        // object (selector -1), so no source override: the source is the non-humanoid body's map position at
        // ground + 300; the event sound of 0x148 plays at the body first (snd_3d_request_event_sound_at_obj 0x41a878).
        // was: script_cb_run_action_tag (0x530b10) -> spell_cast_from_str (0x417fc0) -> 0x4097f0
        public void KrakenBodySpit(Fighter kraken, Fighter target)
        {
            if (!KrakenCanCast(kraken) || target == null)
                return;
            SpellSound(kraken, KrakenSpitSpell, false);
            float sx = (ushort)kraken.Mover.X, sy = (ushort)kraken.Mover.Y;
            float sz = MagicGroundAt((int)sx, (int)sy) + KrakenSourceLift;
            float tx = (ushort)target.Mover.X, ty = (ushort)target.Mover.Y;
            SpawnKrakenSpit(kraken, sx, sy, sz, tx, ty, false);
        }

        public const int KrakenMarkerFrame = 0x3c, KrakenCloseMarkerFrame = 70;

        // claw1's markers on the body (HeroAnimator's event frame): frame 60, then for the close form a second at 70.
        // was: gfx_obj_apply_spell_special_model's markers on the queued motion (ai 0x1002e190 slot 6)
        void KrakenBodyMarker(Fighter kraken)
        {
            KrakenBodySpit(kraken, Hero);
            if (kraken.Kraken.CastClose && kraken.Anim.ActionHit == KrakenMarkerFrame)
            {
                kraken.Anim.ActionHit = KrakenCloseMarkerFrame;
                kraken.Anim.ActionHitFired = false;
            }
        }

        // A tentacle's spit or ring cast: host +0x178 = spell_cast_with_source_stack_args (0x533d60) ->
        // spell_cast_with_source_override (0x418790), the tip as the source. `fresh`: spawned before this tick's
        // fx update (the AI tick runs first), so the first update is skipped (+0x35).
        public void KrakenTipCast(int spell, Fighter kraken, int tx, float ty, int sx, int sy, int sz)
        {
            if (!KrakenCanCast(kraken))
                return;
            int y = (int)ty;
            if (spell == KrakenSpitSpell)
                SpawnKrakenSpit(kraken, sx, sy, sz, tx, y, true);
            else
                SpawnKrakenRing(kraken, sx, sy, sz, tx, y, true);
        }

        // was: fx_pool10k_spawn_lobbed_projectile_n_cdecl (0x4097f0): sound 0x2e9 at the source, fx_calc_lob_velocity
        // (0x5be3a8) to the target's ground + 100, gravity -2 (+0x20), motion 0x4681c0, hit 0x57d4c0, death 0x4f5c60
        // (the goo splat decal, 1.5 x size).
        void SpawnKrakenSpit(Fighter kraken, float sx, float sy, float sz, float tx, float ty, bool fresh)
        {
            if (KrakenMissiles.Count + MagicProjectiles.Count >= 10000)
                return;
            SoundAt((int)sx, (int)sy, KrakenSpitSound);
            MagicProjectile p = new MagicProjectile();
            p.Owner = kraken;
            p.ActionId = KrakenSpitSpell;
            p.X = sx; p.Y = sy; p.Height = sz;
            p.SkipFirstStep = fresh;
            float tz = MagicGroundAt((int)tx, (int)ty) + KrakenTargetLift;
            if (p.AimLob(tx, ty, tz, Play.Rand.Next()))
                KrakenMissiles.Add(p);
        }

        // was: fx_pool10k_spawn_straight_projectile_ground_hug_burst_damage_cdecl (0x409a90): sound 0x2e8 at the source
        // unless gfx_pos_far_from_camera(8) (0x5a7aec), velocity = (target - source) set to length 32, no gravity.
        void SpawnKrakenRing(Fighter kraken, float sx, float sy, float sz, float tx, float ty, bool fresh)
        {
            if (KrakenMissiles.Count + MagicProjectiles.Count >= 10000)
                return;
            if (!FarFromCamera(sx, sy))
                SoundAt((int)sx, (int)sy, KrakenRingSound);
            MagicProjectile p = new MagicProjectile();
            p.Owner = kraken;
            p.ActionId = KrakenRingSpell;
            p.X = sx; p.Y = sy; p.Height = sz;
            p.SkipFirstStep = fresh;
            float tz = MagicGroundAt((int)tx, (int)ty) + KrakenTargetLift;
            float vx = tx - sx, vy = ty - sy, vz = tz - sz;
            double r = KrakenRingSpeed / Math.Sqrt((double)vz * vz + (double)vx * vx + (double)vy * vy);
            p.Vx = (float)(vx * r);
            p.Vy = (float)(vy * r);
            p.Vz = (float)(vz * r);
            KrakenMissiles.Add(p);
        }

        // gfx_pos_far_from_camera (0x5a7aec) at level 8: |dx| or |dy| from camera B beyond (0x6b8140 - 4) cells. The
        // detail-level gate (level 8 above 0x200d520 = never far) is taken as passed.
        bool FarFromCamera(float x, float y)
        {
            if (Play.Camera == null)
                return false;
            float range = (NumberRangeCells - 4) * 256;
            return Math.Abs(Play.Camera.Target.X - (int)x) > range || Math.Abs(Play.Camera.Target.Y - (int)y) > range;
        }

        // One fx update of the kraken missiles. was: fx_pool10k_entry_step (0x4c63a4) with the callbacks above
        void TickKrakenMissiles(float dt)
        {
            for (int i = 0; i < KrakenMissiles.Count; i++)
            {
                MagicProjectile p = KrakenMissiles[i];
                if (p.SkipFirstStep)
                {
                    p.SkipFirstStep = false;
                    continue;
                }
                bool spit = p.ActionId == KrakenSpitSpell;
                if (spit)
                    p.Step(dt);                 // 0x4681c0
                else
                    StepKrakenRing(p, dt);      // 0x56ec50
                if (OutOfMapBounds(p.X, p.Y))
                {
                    KrakenMissiles.RemoveAt(i--);   // map_is_pos_out_of_bounds (0x57dfa4): no death callback
                    continue;
                }
                if (KrakenMissileHit(p, dt))
                {
                    if (spit)
                        KrakenSpitSplat(p);
                    KrakenMissiles.RemoveAt(i--);
                    continue;
                }
                if (!spit)
                {
                    // +0x58 misc_accum_wrap_by_period (0x4f6ef0) is the frame clock (p.Age); +0x5c 0x575410 leaves
                    // the in-place copy (its light is added by LightEffects)
                    Particles.Spawn(KrakenRingArt, p.X, p.Y, p.Height);
                }
            }
        }

        // was: fx_pool10k_cb50_move_xy_with_accel_hug_ground_plus32 (0x56ec50): x/y by the velocity (the +0x18/+0x1c
        // accelerations are 0), the height pinned to the bare ground (map_get_height_at_b) + 32.
        void StepKrakenRing(MagicProjectile p, float dt)
        {
            p.X = (float)(dt * (double)p.Vx + p.X);
            p.Y = (float)((double)p.Vy * dt + p.Y);
            p.Height = BareGroundAt((int)p.X, (int)p.Y) + KrakenRingLift;
            p.Age += dt;   // in units: SpellFxTable.HeadFrame applies the rate 0.5 and the 8-frame wrap (0x4f6ef0)
        }

        int BareGroundAt(int x, int y)
        {
            if (Play.Level != null && Play.Level.Map != null)
                return TerrainHeight.HeightAt(Play.Level.Map, null, x, y);
            return (int)MagicGroundAt(x, y);
        }

        // map_is_pos_out_of_bounds (0x57dfa4): x/y outside [256, (size - 2) * 256].
        bool OutOfMapBounds(float x, float y)
        {
            if (Play.Level == null || Play.Level.Map == null)
                return false;
            float maxX = (Play.Level.Map.Width - 2) << 8, maxY = (Play.Level.Map.Height - 2) << 8;
            return x < 256 || !(maxX >= x) || y < 256 || !(maxY >= y);
        }

        // was: fx_pool10k_cb54_missile_hit_check_burst_damage (0x57d4c0): bodies by descending object id with hp != 0
        // within 150 (fx_missile_hits_obj 0x47cc98, the caster excluded); a hit picks the zone
        // (fx_missile_pick_hit_zone_by_height 0x47d258: a rand only 60..120 above the ground) and deals the Earth
        // burst of 50 at the missile; otherwise fx_missile_hit_check_ground (0x47d8c4) ends it below the ground,
        // stepped back by one update.
        bool KrakenMissileHit(MagicProjectile p, float dt)
        {
            Fighter hit = null;
            for (int k = Npcs.Count - 1; k >= 0 && hit == null; k--)
            {
                Fighter body = Npcs[k];
                if (p.Hits(body, MagicGroundAt(body.Mover.X, body.Mover.Y), dt))
                    hit = body;
            }
            if (hit == null && Hero != null && p.Hits(Hero, MagicGroundAt(Hero.Mover.X, Hero.Mover.Y), dt))
                hit = Hero;
            if (hit != null)
            {
                int above = (int)(p.Height - (int)MagicGroundAt((int)p.X, (int)p.Y));
                if (above >= 60 && above <= 120)
                    Play.Rand.Next();
                ElementalBurst(hit, SpellRules.Earth, KrakenSpellDamage, new Vec3(p.X, p.Y, p.Height), p.X, p.Y, p.Owner, new Blow(p.Vx, p.Vy, p.Vz));
                return true;
            }
            if ((int)(p.Height - (int)MagicGroundAt((int)p.X, (int)p.Y)) >= 0)
                return false;
            p.X = (float)(p.X - (double)dt * p.Vx);
            p.Y = (float)(p.Y - (double)dt * p.Vy);
            p.Height = (float)(p.Height - (double)dt * p.Vz);
            return true;
        }

        // The spit's death (0x4f5c60): the goo splat decal of its art at 1.5 x its size.
        void KrakenSpitSplat(MagicProjectile p)
        {
            SpiderEffect splat = new SpiderEffect();
            splat.Decal = true;
            splat.X = p.X;
            splat.Y = p.Y;
            splat.Damage = 0;   // SpiderEffect.Art: page 88 (96, 64) 32x32 = art 0x20939b8
            splat.Size = KrakenSpitSize * 1.5f;
            SpiderEffects.Add(splat);
        }
    }
}
