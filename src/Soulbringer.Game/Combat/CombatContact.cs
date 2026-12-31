// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Animation;
using Soulbringer.Formats.Character;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // The blows of the playing attacks (docs/mechanics/combat-melee.md A1.3): once per tick, after everyone has moved.
    public partial class CombatSystem
    {
        public const float SweepRange = 900.0f;   // bodies farther than this from the attacker are not posed (a blade reaches ~500)
        const float PushPart = 0.01f;
        const int HumanoidShoulder = 5, HumanoidHand = 9, WeaponTipPoint = 29, WeaponGripPoint = 30;
        int contactTick;
        public Vec3 LastContact;   // the last contact's point, map x, map y, height, like 0x45c8cc's pos
        public Blow LastBlow;      // and how the blade moved there

        // For each attack that plays, while the integer frame is in its action window (Info.txt Start..End) and on the
        // first tick after it: the weapon, then the arm, then the line from the weapon's tip to the shoulder, each swept
        // from the last tick's pose to this one, against every body it may touch. The first body touched ends the blow's
        // testing (+0x158), so one swing never lands twice; the attack then plays back to its start (+0x154). An answered
        // attack (Parrier, Dodged) tests no body at all.
        // was: ai_obj_update_frame_sweep_hit (ai 0x10002490) for every actor after ai_update_all_actors moved and posed
        // them (ai 0x10002da0); the block branch is ai_entity_process_timed_events (ai 0x10053b90)
        void TickContacts()
        {
            contactTick++;
            foreach (Fighter a in All())
            {
                if (a.Current == null || a.CurrentHit || a.Frozen || !a.Alive() || a.Weapon == null || a.Anim.Player.Current == null)
                    continue;
                MotionInfoEntry e = a.Current.Entry;
                int frame = a.Anim.Player.Frame();
                if (a.Parrier != null)
                {
                    if (frame >= e.Hit)
                        Clash(a, a.Parrier);
                    continue;
                }
                if (a.Dodged)
                    continue;   // the swing plays out; FinishSwing logs it
                bool inWindow = frame >= e.Start && frame <= e.End;
                PoseForContact(a);
                if (a.Anim.World.Length <= WeaponGripPoint)
                    continue;
                List<Fighter> bodies = SweptBodies(a);
                if ((inWindow || a.InWindow) && Sweep(a, bodies))
                {
                    a.CurrentHit = true;
                    a.Anim.Recoil();
                }
                a.InWindow = inWindow;
            }
        }

        // The bodies a's swing may touch, nearest first, posed for this tick. Rebuild: the original visits them in the
        // order of the map cells under the sweep, which matters only when one tick's sweep crosses two of them.
        // was: the checks of ai_segment_hit_query_visit_obj (ai 0x100357b0)
        List<Fighter> SweptBodies(Fighter a)
        {
            List<Fighter> bodies = new List<Fighter>();
            foreach (Fighter t in All())
            {
                if (t == a || !t.Alive() || t.CannotBeHit || !BladeCanTouch(a, t) || t.Anim.Player.Current == null
                    || t.Anim.Library.Limbs() == null || Distance(a, t) > SweepRange)
                    continue;
                PoseForContact(t);
                int i = bodies.Count;
                while (i > 0 && Distance(a, bodies[i - 1]) > Distance(a, t))
                    i--;
                bodies.Insert(i, t);
            }
            return bodies;
        }

        // f's points now and one tick ago; a body not posed on the last tick counts as having stood still. An attacker is
        // posed without the transition from its clip before. In the original that clip leaves it in the stance the attack
        // starts from (it steps up with the set's MPF1 / MFT1 ..., and a NORM walk ends in the set's `norm` change), so
        // the offset is next to nothing; the rebuild walks up with the NORM gait, whose hanging weapon the transition
        // would carry into the swing (the spade's ALR1 cut passed 55 units under the ground at its hit frame).
        void PoseForContact(Fighter f)
        {
            if (f.PoseTick == contactTick)
                return;
            int n = f.Anim.World.Length;
            if (f.PoseNow == null || f.PoseNow.Length != n)
            {
                f.PoseNow = new Vec3[n];
                f.PoseBefore = new Vec3[n];
                f.PoseTick = 0;
            }
            Vec3[] last = f.PoseNow;
            f.PoseNow = f.PoseBefore;
            f.PoseBefore = last;
            f.PoseFrameBefore = f.PoseFrame;
            f.PoseFrame = f.Anim.Player.Time;
            bool transition = f.Anim.Player.Blend.Active;
            if (f.Current != null)
                f.Anim.Player.Blend.Active = false;
            f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, Play.Ground);
            f.Anim.Player.Blend.Active = transition;
            Array.Copy(f.Anim.World, f.PoseNow, n);
            if (f.PoseTick != contactTick - 1)
            {
                Array.Copy(f.PoseNow, f.PoseBefore, n);
                f.PoseFrameBefore = f.PoseFrame;
            }
            f.PoseTick = contactTick;
        }

        // True when the swing touched someone. The arm's touch ends the swing without a wound or a sound: the contact
        // callback (0x45c8cc) wants the weapon's part on one side.
        // was: ai_obj_test_path_blocked (ai 0x10035ac0)
        bool Sweep(Fighter a, List<Fighter> bodies)
        {
            BladeSweep s = new BladeSweep();
            s.A = a.PoseNow[WeaponTipPoint];
            s.B = a.PoseNow[WeaponGripPoint];
            s.LastA = a.PoseBefore[WeaponTipPoint];
            s.LastB = a.PoseBefore[WeaponGripPoint];
            Fighter t = FirstTouched(s, bodies);
            if (t == null)
            {
                if (!a.Anim.Library.IsHumanoid)
                    return false;
                s.A = a.PoseNow[HumanoidShoulder];
                s.B = a.PoseNow[HumanoidHand];
                s.LastA = a.PoseBefore[HumanoidShoulder];
                s.LastB = a.PoseBefore[HumanoidHand];
                t = FirstTouched(s, bodies);
                if (t != null)
                {
                    Log.Add(a.Name + " " + a.Current.Id + " touches " + t.Name + " with the arm only (part " + s.Part + ", " + (int)Distance(a, t) + " units)");
                    Push(t, BlowOf(a, s));
                    return true;
                }
                s.A = a.PoseNow[WeaponTipPoint];
                s.B = a.PoseNow[HumanoidShoulder];
                s.LastA = a.PoseBefore[WeaponTipPoint];
                s.LastB = a.PoseBefore[HumanoidShoulder];
                t = FirstTouched(s, bodies);
                if (t == null)
                    return false;
            }
            LastContact = new Vec3(s.Point.X, s.Point.Z, s.Point.Y);
            LastBlow = BlowOf(a, s);
            Strike(a, t, a.Current, s.Part);
            Push(t, LastBlow);
            return true;
        }

        // How the touching segment moved: the mean way of its two ends in this tick over the clip time that passed, in units
        // per second. Null when the clip stood still.
        // was: the ends of ai_obj_test_path_blocked (ai 0x10035ac0) and ai_obj_update_frame_sweep_hit (ai 0x10002490): / +0x144
        // frames * 1/120 (0x1007c480)
        static Blow BlowOf(Fighter a, BladeSweep s)
        {
            float seconds = (a.PoseFrame - a.PoseFrameBefore) / AnimationPlayer.FramesPerSecond;
            if (seconds <= 0)
                return null;
            float k = 0.5f / seconds;
            return new Blow((s.A.X + s.B.X - s.LastA.X - s.LastB.X) * k, (s.A.Z + s.B.Z - s.LastA.Z - s.LastB.Z) * k,
                (s.A.Y + s.B.Y - s.LastA.Y - s.LastB.Y) * k);
        }

        // Every touch, also of the arm and whatever became of the blow, shifts the struck person's upper body along the
        // sweep. A second blow's push replaces what is left of the first.
        // was: the end of ai_obj_update_frame_sweep_hit (ai 0x10002490): 0x1007c478 = 0.01
        static void Push(Fighter t, Blow blow)
        {
            if (blow != null && t.Anim.Library.IsHumanoid)
                t.Anim.Push = new Vec3(blow.X * PushPart, blow.Height * PushPart, blow.Y * PushPart);
        }

        static Fighter FirstTouched(BladeSweep s, List<Fighter> bodies)
        {
            foreach (Fighter t in bodies)
            {
                if (BodyContact.Touches(s, t.PoseNow, t.PoseBefore, t.Anim.Library.Limbs(), t.Anim.Library.IsHumanoid))
                    return t;
            }
            return null;
        }

        // The attack ended, played out or cut: what became of it when nothing was touched.
        void FinishSwing(Fighter a)
        {
            if (a.Current == null || a.CurrentHit)
                return;
            a.CurrentHit = true;
            if (a.Target == null)
                return;
            if (a.Dodged)
                Log.Add(a.Name + " " + a.Current.Id + " is dodged by " + a.Target.Name);
            else
                Log.Add(a.Name + " " + a.Current.Id + " misses " + a.Target.Name + " (" + (int)Distance(a, a.Target) + " units)");
        }
    }
}
