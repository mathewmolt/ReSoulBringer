// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Formats.Character;

namespace Soulbringer.Combat
{
    // Blocks and dodges (docs/mechanics/combat-melee.md A4). Nobody asks for them: a person in its attack order, the
    // hero like anyone else, tries one between its own blows, against the person it fights while that one fights it.
    public partial class CombatSystem
    {
        // A finished order: the tick a move ends gives one try before the next move of the list starts, and once the
        // list is done (the hero's clicked move, a combo without a loop) every tick gives one, until another order
        // replaces it (HeroComboStop). Never while attacking, walking or before the order's first move has ended.
        // Rebuild: the original tries once per AI sub-step, one per drawn frame, so its chance to have answered by a
        // given moment grows with the frame rate; here it is one per 60 Hz tick.
        // was: the order's slot +0x20 (ai 0x1002ac10) with +0x3c set by the move list player ai 0x1004ecf0
        bool DefendBetweenMoves(Fighter f, bool ended)
        {
            if (ended)
                f.OrderDone = !f.IsHero || HeroComboOn || f.Queue.Count == 0;   // a new click has replaced the hero's order
            if (!f.OrderDone)
                return false;
            if (!f.IsHero || f.Queue.Count > 0 || (HeroComboOn && HeroLoopMoves != null))
                f.OrderDone = false;
            if (!ended && !InFightingPlace(f))
                return false;
            return TryDefend(f);
        }

        // Standing within the combat distance of its opponent, facing it (the order's state 4).
        // was: ai_target_close_and_aligned (ai 0x1001cf40) in ai_action55_update (ai 0x10029940)
        bool InFightingPlace(Fighter f)
        {
            Fighter t = f.OrderTarget;
            if (t == null || Distance(f, t) > CombatDistance + CombatHysteresis)
                return false;
            float want = PlayerMover.HeadingOf(t.Mover.X - f.Mover.X, t.Mover.Y - f.Mover.Y) + StanceAngle(f);
            return Math.Abs(PlayerMover.AngleDiff(want, f.Mover.Heading)) < AlignedAngle;
        }

        public const float AlignedAngle = 0.17451444f;   // ai 0x1007d6e8

        // One try of f to answer the blow its opponent is swinging: a chance of combat / 70, then one of the stance
        // set's block and dodge clips that answer the attack's word (KEYWORDS.TXT) and can still reach their own
        // active frame by the blow's hit frame, at random. The clip waits so that the two frames meet.
        // The attacker's swing then touches nobody: a block meets it at the hit frame, a dodge lets it play out.
        // was: ai_task_try_start_synced_response_anim (ai 0x10028970)
        bool TryDefend(Fighter f)
        {
            float chance = Math.Min(1.0f, f.Combat / 70.0f);
            if (1.0f - chance > Random01())
                return false;
            Fighter a = f.OrderTarget;
            if (!f.Drawn || f.Weapon == null || f.Busy() || f.Mover.State != MoveState.Idle || f.Anim.Stance != f.Set)
                return false;
            if (a == null || !a.Alive() || a.OrderTarget != f || a.Current == null || a.Anim.Action == null || a.Anim.Player.Reverse)
                return false;
            float remain = a.Current.Entry.Hit - a.Anim.Player.Time;
            if (remain <= 0)
                return false;
            float speed = 0.9f + 0.25f * (Ramp(f.Combat) + Ramp(f.Speed));
            List<MotionInfoEntry> answers = new List<MotionInfoEntry>();
            foreach (MotionInfoEntry e in Moves.Info[f.Set].Entries)
            {
                // the share of the time left that the clip needs at rate 1
                if (Moves.Keywords.Answer(a.Current.Entry.Action, e.Action) && e.Start > 0 && e.Start / (remain / a.AttackRate) <= speed)
                    answers.Add(e);
            }
            if (answers.Count == 0)
                return false;
            MotionInfoEntry pick = answers[(int)((long)Play.Rand.Next() * answers.Count / 32768)];
            float score = pick.Start / (remain / a.AttackRate);
            f.Defending = true;
            PlayCombatClip(f, Motion.Resolve(f.Set, pick.Clip, false), -1, speed, a);
            f.Anim.Player.Delay = (int)(pick.Start * (speed / score - 1));
            bool dodge = pick.Action.StartsWith("dodge", StringComparison.OrdinalIgnoreCase);
            if (a.Parrier == null && !a.Dodged)
            {
                if (dodge)
                    a.Dodged = true;
                else
                    a.Parrier = f;
            }
            Log.Add(f.Name + (dodge ? " dodges " : " blocks ") + a.Name + " " + a.Current.Id + " (" + pick.Clip + ")");
            return true;
        }

        // The blocked blow at its hit frame: steel on steel, sparks at the weapon's tip, and the attacker recoils. No
        // damage, no wear.
        // was: ai_entity_process_timed_events (ai 0x10053b90) -> combat_handle_weapon_contact (0x45c8cc), clash branch
        void Clash(Fighter a, Fighter parrier)
        {
            a.CurrentHit = true;
            Log.Add(a.Name + " " + a.Current.Id + " is parried by " + parrier.Name);
            PoseForContact(a);
            Soulbringer.Maths.Vec3 tip = a.PoseNow[WeaponTipPoint];
            Particles.ClashSparks((int)tip.X, (int)tip.Z, (int)tip.Y);
            ClashSound(a, parrier);
            a.Anim.Recoil();
        }

        // Blades and axes (held classes 0..2) against blunt and long weapons (3..5).
        // was: snd_3d_play_weapon_clash_at_obj (0x4645a8)
        void ClashSound(Fighter a, Fighter b)
        {
            int ca = HeldClass(a.Weapon), cb = HeldClass(b.Weapon);
            if (ca < 0 || cb < 0)
                return;
            int first = 0x26e, count = 5;
            if (ca <= 2 && cb <= 2)
            {
                first = 0x265;
                count = 9;
            }
            else if (ca > 2 && cb > 2)
            {
                first = 0x277;
                count = 8;
            }
            Sound(a, first + (int)((long)Play.Rand.Next() * count / 32768));
        }

        float Random01()
        {
            return Play.Rand.Next() / 32768.0f;
        }

        // ---- attack and defence clips ----

        public const float FilterOffset = 30.0f;     // ctype.txt maxfilteroffset: a clip's place is corrected by at most this
        public const float FilterTurn = 0.62825197f; // ai actor +0x3c: ... and its heading by this (rad)

        // An attack or defence clip from its first frame: its root track carries the fighter, and what it would leave it
        // off its place (CombatDistance from the opponent, in the stance's heading to it) is taken back evenly over the
        // clip, up to the two limits. rate: the clip rate before the Speed < 10 slowdown.
        // was: ai_obj_select_next_motion (ai 0x10055440) with the order's slot +0x24 (ai 0x1002ac30)
        void PlayCombatClip(Fighter f, ClipRef clip, int hit, float rate, Fighter opponent)
        {
            f.Anim.ActionRate = GaitMeasure.Rate(f.Speed, rate);
            f.Anim.PlayCombat(clip, hit);
            f.Anim.RootMotionClip = clip;
            f.Anim.RootFixedHeading = true;
            f.Anim.RootHeading = f.Mover.Heading;
            float forward, side, turn;
            WeaponReach.Root(clip, clip.FrameCount - 1, out forward, out side, out turn);
            float sn = (float)Math.Sin(f.Mover.Heading), cs = (float)Math.Cos(f.Mover.Heading);
            float x = -(forward * sn - side * cs), y = -(forward * cs + side * sn);
            float turnBack = -turn;
            if (opponent != null && opponent.Alive())
            {
                float dx = opponent.Mover.X - f.Mover.X, dy = opponent.Mover.Y - f.Mover.Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (d > 1)
                {
                    x += dx * (d - CombatDistance) / d;
                    y += dy * (d - CombatDistance) / d;
                    float want = PlayerMover.HeadingOf(dx, dy) + StanceAngle(f);
                    turnBack = PlayerMover.AngleDiff(want, f.Mover.Heading + turn);
                }
            }
            float length = (float)Math.Sqrt(x * x + y * y);
            float part = length > FilterOffset ? FilterOffset / length : 1;
            f.Anim.RootOffsetX = x * part;
            f.Anim.RootOffsetY = y * part;
            f.Anim.Player.Turn = Math.Max(-FilterTurn, Math.Min(FilterTurn, turnBack));
        }
    }
}
