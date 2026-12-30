// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        // ai_cond_key50_entry_within_450_or_400_else_refresh_slot (0x10068940).
        public const float SpiderRange = 450, SpiderContinueRange = 400;
        public const int SpiderEventFrame = 20; // ai_trigger_fire_once_on_global_agent (0x10068ce0)

        // ai_action_step_start_state5_with_stat_scaled_speed_or_forward_child_slot18 (0x10068a30).
        public static float SpiderAttackRate(int speed)
        {
            return Math.Min(0.8f, Math.Max(30, speed - 30) * 0.004f) + 0.3f;
        }

        public bool SpiderBite(Fighter f, bool once)
        {
            if (f == null || !f.Alive() || !f.Anim.Library.IsSpider || f.Busy())
                return false;
            f.Target = Hero;
            f.Anim.ActionRate = once ? Soulbringer.Formats.Character.GaitMeasure.Rate(f.Speed, 1) : SpiderAttackRate(f.Speed);
            f.Anim.PlayAction(f.Anim.Library.Resolve("norm", "bite", false), SpiderEventFrame, false);
            return true;
        }

        MoveInput SpiderBrain(Fighter f, float dt)
        {
            MoveInput input = new MoveInput();
            if (!Sees(f, Hero))
            {
                f.SpiderNear = false;   // ai 0x10068940: no target, no attack
                return input;
            }
            f.Target = Hero;
            float dx = Hero.Mover.X - f.Mover.X, dy = Hero.Mover.Y - f.Mover.Y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (f.Busy()) f.Mover.Heading = PlayerMover.HeadingOf(dx, dy); // ai 0x10068bc0: face P during the attack
            if (!f.Busy())
            {
                float range = f.SpiderNear ? SpiderContinueRange : SpiderRange;
                if (d < range)
                {
                    f.Mover.Heading = PlayerMover.HeadingOf(dx, dy);
                    f.SpiderNear = true;
                    SpiderBite(f, false);
                }
                else
                {
                    f.SpiderNear = false;
                    // Out of range the original re-arms its go-to-P child (ai 0x10068940 ->
                    // ai_com_slot_query_replace), a route rather than pushing into obstacles. The shared Navigate
                    // walks straight when clear and re-plans at most once a second: a full plan every tick for each
                    // spider made hadesrim's eight cost ~9 ms and ~7 MB per tick (playtest 2026-11-04 lag).
                    input = Navigate(f, Hero.Mover.X, Hero.Mover.Y, false, dt);
                    if (input.Forward == 0 && input.Right == 0)
                        input = Toward(dx, dy, false);   // no route: straight at P, as before
                }
            }
            return input;
        }

        // combat_actor_event_state4_damage50_state2_lobbed_projectile (game 0x530dc0): type 2
        // launches a missile; it does not use a held weapon or apply a poison timer.
        void SpiderProjectile(Fighter f)
        {
            if (f.Target == null || !f.Target.Alive() || MagicProjectiles.Count >= 10000) return;
            MagicProjectile p = new MagicProjectile();
            p.Owner = f;
            p.NaturalDamage = f.Name.StartsWith("HR", StringComparison.Ordinal) ? 50 : f.Name.StartsWith("EF", StringComparison.Ordinal) ? 25 : 10;
            p.X = f.Mover.X; p.Y = f.Mover.Y;
            p.Height = MagicGroundAt(p.X, p.Y) + 300; // non-humanoid source, ai 0x10058e90
            if (p.AimLob(f.Target.Mover.X, f.Target.Mover.Y, MagicGroundAt(f.Target.Mover.X, f.Target.Mover.Y) + 100, Play.Rand.Next()))
                MagicProjectiles.Add(p);
            Sound(f, 0x27f); // 639WAV_BITE0, spd-bit2.wav
        }
    }
}
