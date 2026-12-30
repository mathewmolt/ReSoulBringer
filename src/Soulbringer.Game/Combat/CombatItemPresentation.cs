// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Animation;
using Soulbringer.Scripting;

namespace Soulbringer.Combat
{
    // The consumables' effects on the hero's body and view (docs/mechanics/potions.md): ale / booze camera roll, the
    // SICKMAN special (booze roll, mshrm_sick, mshrm_bigmana) and the mshrm_trippy daze.
    public partial class CombatSystem
    {
        public const string SickmanClip = "SICKMAN";   // Special\SICKMAN (strings 0x367707c + 0x3677074)
        public const int SickmanEventFrame = 180;     // the clip's one event "V" (0xb4, string 0x3677088)
        public const int VomitDamage = 10;            // fx_spawn_owned_particle_b12 (0x51d974)
        public const int VomitSound = 0x2bd;
        public const int DazeSound = 0x2ff;

        public bool SickmanPending;   // the special starts on the next tick (after the item's drink clip began)
        ClipRef sickman;

        // gfx_camera_shake_add_and_maybe_apply_sickman (0x47e084): ale +1, ptn_booze +5; above 5 in total, a coin
        // toss (rand) makes the hero sick.
        public void ItemCameraShake(int amount)
        {
            if (Play.Camera.Shake.Add(amount, () => Play.Rand.Next()))
                ItemSickman(Hero);
        }

        // gfx_obj_apply_special_sickman_model (0x4158c4): the renderer's +0x1cc take / +0x154 install / +0x1d8 add back
        // puts Special\SICKMAN with the event "V" at 180 in the person's controller slot ahead of what it held (the
        // original runs this at the drink clip's S_ event; here the item applies at once, so the clip starts on the
        // next tick and replaces the drink clip). Only the hero uses items.
        public void ItemSickman(Fighter f)
        {
            if (f != null && f.IsHero)
                SickmanPending = true;
        }

        // Called after the hero's animator ticked (AfterHero): starts a pending SICKMAN clip; at its "V" event
        // script_cb_run_action_tag (0x530b10) -> fx_spawn_owned_particle_b12 (0x51d974): sound 0x2bd at "P", 10 damage
        // without resistance (combat_apply_damage_at_obj 0x45b3f8) to the clip's owner, then the vomit emitter
        // (behaviour 12, rate 0.2, timer 40, init 0x51d9d0; Fx/StatusParticles.cs).
        void TickSickman()
        {
            if (Hero == null || Hero.Anim == null)
                return;
            if (SickmanPending)
            {
                SickmanPending = false;
                ClipRef clip = Motion != null ? Motion.Special(SickmanClip) : null;
                if (clip != null && Hero.Alive())
                {
                    Hero.Current = null;
                    Hero.Casting = null;
                    Hero.Drawing = Hero.Undrawing = Hero.Reacting = false;
                    Hero.Anim.RootMotionClip = null;
                    Hero.Anim.ActionRate = 0;
                    Hero.Anim.PlayAction(clip, SickmanEventFrame, false);
                    sickman = clip;
                }
                return;
            }
            if (sickman == null)
                return;
            if (Hero.Anim.Action != sickman)
            {
                sickman = null;
                return;
            }
            if (Hero.Anim.HitThisTick)
            {
                Soulbringer.Play.SoundRequest s = new Soulbringer.Play.SoundRequest();
                s.Index = VomitSound;
                s.X = (int)Hero.Mover.X;
                s.Y = (int)Hero.Mover.Y;
                Play.Sounds.Add(s);
                Damage(Hero, VomitDamage, null);
                Particles.Vomit(Hero, Play.Skeleton);
            }
        }

        // fx_pool100_add_or_extend_actor_status_effect (0x47e998), mshrm_trippy duration 10: nothing for a friendly
        // NPC; the confusion sequence (ai +0x2b0, 1.5 * duration s, ConfusionSequence) in the priority slot, sound 0x2ff,
        // then the status sparks above the head (behaviour 1, rate 0.05, init 0x4e64e0, timer 0x4f3d40 = duration * 33
        // FX ticks, an existing one's timer raised to that; Fx/StatusParticles.cs).
        public void ItemDaze(Fighter target, float duration)
        {
            if (target == null || (!target.IsHero && target.Good))
                return;
            ScriptWorld w = Play.Script;
            ScriptActor a = w == null ? null : target.IsHero ? w.Actor("P") : ScriptWorld.ActorOf(target);
            if (a != null && target.Alive())
            {
                ScriptControl c = ConfusionSequence.Build(duration * ConfusionSequence.DurationScale, true);
                w.StartOverride(a, c);
                if (target.IsHero)
                    heroDaze = c;
            }
            Soulbringer.Play.SoundRequest s = new Soulbringer.Play.SoundRequest();
            s.Index = DazeSound;
            s.X = (int)target.Mover.X;
            s.Y = (int)target.Mover.Y;
            Play.Sounds.Add(s);
            Particles.Daze(target, duration * Soulbringer.Fx.ParticleSystem.DazeTicksPerSecond);
        }

        ScriptControl heroDaze;   // the hero's confusion sequence while it is the priority override

        // Seconds left of the hero's confusion sequence (0: none), for the save's sidecar.
        public float HeroDazeLeft()
        {
            ScriptWorld w = Play.Script;
            ScriptActor a = w == null ? null : w.Actor("P");
            FilterControl f = heroDaze as FilterControl;
            if (a == null || f == null || a.Override != heroDaze)
                return 0;
            return Math.Max(0, f.Seconds - f.Elapsed);
        }

        // A loaded save's daze: the sequence again with the time it had left (no sound; the sparks come from EMSTART).
        // Rebuild choice: the random wander / stagger step restarts (the original's s_ai.sav keeps the step's state).
        public void RestoreHeroDaze(float seconds)
        {
            ScriptWorld w = Play.Script;
            ScriptActor a = w == null ? null : w.Actor("P");
            if (a == null || seconds <= 0 || Hero == null || !Hero.Alive())
                return;
            ScriptControl c = ConfusionSequence.Build(seconds, true);
            w.StartOverride(a, c);
            heroDaze = c;
        }
    }
}
