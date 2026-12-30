// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Maths;
using Soulbringer.Play;

namespace Soulbringer.Interaction
{
    // A click on a map item, a searchable object (r_) or a sign (x_): the hero walks to where the chosen pick clip's
    // hand lands on the target, turns to face it, plays the clip once and the action runs at the clip's event frame
    // (the item leaves the world then). Control returns when the clip ends; a movement key only cancels the walk.
    // was: inv_trigger_item_pickup (0x540a68) / gfx_player_render_place_at_nearest_point (0x537518) / its _h twin
    //      (0x536bf8) -> ai 0x10008ad0 (walk-to + action record) -> ai_task_start_closest_anim_entry_once (ai
    //      0x100258d0) -> the callback ("pickupall", "pickupone", "z_<label>", "h_<key>") at the entry's frame
    public class PickAction
    {
        public enum Phase { Walk, Align, Play, Done }

        public const float AlignSeconds = 0.15f;     // rebuild: the last few units and the turn are eased in
        public const float ArriveDistance = 10.0f;
        // rebuild: no-progress cut-off for the walk (units per StallTimeout seconds)
        public const float StallProgress = 2.0f, StallTimeout = 0.3f;
        public const float SignHeight = 300.0f;      // 0x536bf8 raises a sign's target to at least ground + 300

        public Phase State;
        public PickEntry Entry;
        public Soulbringer.Items.Item Item;          // a map item, else null
        public bool One;                             // Shift: take one of the stack
        public string Command;                       // an object's command ("r_er_knife", "x_sign01"), else null
        public float TargetX, TargetY, TargetZ;      // the point the hand reaches for (Z = absolute height)
        public float StandX, StandY, Heading;
        public bool Fired;
        public int FiredFrame = -1;                  // the clip's integer frame when the action ran
        public Vec3 HandAtFire;                      // the posed hand (render order: x, height, y) at that tick
        float seconds, alignT, fromX, fromY, fromH;
        float bestD = float.MaxValue, stallSeconds;
        float corrX, corrY, corrDone;   // the transition correction's share of the way, eased in before the event
        List<float[]> route;
        int routeIndex;

        public bool Active { get { return State != Phase.Done; } }

        // Starts the action for a target, or returns null (no pick clips, not an item / search / sign, busy).
        public static PickAction Begin(PlaySession s, InteractTarget t)
        {
            if (s.PickEntries == null || s.PickEntries.Count == 0 || s.HeroAnim == null || t.Thing == null)
                return null;
            if (s.HeroAnim.Busy())
                return null;
            PickAction a = new PickAction();
            WorldThingMesh m = t.Thing;
            if (t.Kind == InteractKind.Item && m.Item != null)
            {
                a.Item = m.Item;
                a.One = s.PickUpOne;
                // 0x540a68 passes MapEntity +0/+4/+2, not the rendered model's bounds.
                a.TargetX = a.Item.X;
                a.TargetY = a.Item.Y;
                a.TargetZ = a.Item.Height;
            }
            else if (t.Kind == InteractKind.Object && m.Command != null && m.Command.Length > 2
                && (m.Command[0] == 'r' || m.Command[0] == 'x') && m.Command[1] == '_')
            {
                a.Command = m.Command;
                float vz;
                if (!Interactor.NearestVertex(m, s.Hero.X, s.Hero.Y, out a.TargetX, out a.TargetY, out vz))
                    return null;
                a.TargetZ = vz;
                if (m.Command[0] == 'x')
                    a.TargetZ = Math.Max(vz, s.Ground.GroundHeight(a.TargetX, a.TargetY) + SignHeight);
            }
            else
                return null;
            // ai 0x100258d0 -> host +0x24 (0x52f110): terrain at the actor, not the item.
            // A counter can itself be a raised terrain feature; subtracting it loses its entire height.
            float above = a.TargetZ - s.Ground.GroundHeight(s.Hero.X, s.Hero.Y);
            a.Entry = PickMotion.Choose(s.PickEntries, above);
            // ai 0x1003d900 / 0x10008ad0: walking uses the mean planar hand offset of the type's
            // entries, independently of the clip selected after arrival.
            PickEntry approach = new PickEntry();
            foreach (PickEntry e in s.PickEntries)
            {
                approach.Forward += e.Forward / s.PickEntries.Count;
                approach.Right += e.Right / s.PickEntries.Count;
            }
            a.Heading = PickMotion.FacingFor(approach, s.Hero.X, s.Hero.Y, a.TargetX, a.TargetY);
            PickMotion.StandPoint(approach, a.TargetX, a.TargetY, a.Heading, out a.StandX, out a.StandY);
            a.State = Phase.Walk;
            if (s.Collision != null)
                a.route = Soulbringer.Physics.PathPlanner.Plan(s.Collision, s.Hero.X, s.Hero.Y, a.StandX, a.StandY, s.Hero.Params.Radius);
            return a;
        }

        // Before the hero's move: the walk's input, or none while aligning and playing. `move` is the player's input.
        public MoveInput Input(PlaySession s, MoveInput move)
        {
            MoveInput none = new MoveInput();
            if (State == Phase.Walk)
            {
                if (move.Forward != 0 || move.Right != 0)
                {
                    State = Phase.Done;   // a movement key cancels the walk (as the click walk-to)
                    return move;
                }
                seconds += PlaySession.TickSeconds;
                float dx = StandX - s.Hero.X, dy = StandY - s.Hero.Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                // Blocked short of the stand point (a counter or table between hero and item):
                // stop pushing once the distance stops shrinking and reach from here.
                if (d < bestD - StallProgress)
                {
                    bestD = d;
                    stallSeconds = 0;
                }
                else
                    stallSeconds += PlaySession.TickSeconds;
                if (d <= ArriveDistance || stallSeconds > StallTimeout || seconds > PlaySession.WalkTimeout)
                {
                    StartAlign(s);
                    return none;
                }
                float tx = StandX, ty = StandY;
                while (route != null && routeIndex < route.Count - 1)
                {
                    float wx = route[routeIndex][0] - s.Hero.X, wy = route[routeIndex][1] - s.Hero.Y;
                    if (wx * wx + wy * wy > Soulbringer.Scripting.ScriptActor.ArriveDistance * Soulbringer.Scripting.ScriptActor.ArriveDistance)
                    {
                        tx = route[routeIndex][0];
                        ty = route[routeIndex][1];
                        break;
                    }
                    routeIndex++;
                }
                dx = tx - s.Hero.X;
                dy = ty - s.Hero.Y;
                float l = (float)Math.Sqrt(dx * dx + dy * dy);
                if (l < 1)
                {
                    StartAlign(s);
                    return none;
                }
                // slow down for the last steps so the hero does not overshoot the stand point
                float c = (float)Math.Cos(s.Camera.Yaw), sn = (float)Math.Sin(s.Camera.Yaw);
                MoveInput m = new MoveInput();
                m.Right = (dx * c - dy * sn) / l;
                m.Forward = -(dx * sn + dy * c) / l;
                m.Run = move.Run && d > 200;
                return m;
            }
            if (State == Phase.Align)
            {
                alignT += PlaySession.TickSeconds;
                float u = Math.Min(1.0f, alignT / AlignSeconds);
                s.Hero.X = fromX + (StandX - fromX) * u;
                s.Hero.Y = fromY + (StandY - fromY) * u;
                s.Hero.Heading = Soulbringer.Animation.AnimationPlayer.NormalizeAngle(fromH + PlayerMover.AngleDiff(Heading, fromH) * u);
                s.Hero.Speed = 0;
                if (u >= 1.0f)
                    StartClip(s);
                return none;
            }
            if (State == Phase.Play && !Fired)
            {
                // ease the correction in by the playhead's progress toward the event frame
                float u = Math.Min(1.0f, Math.Max(0.0f, (s.HeroAnim.Player.Time + PlaySession.TickSeconds * Soulbringer.Animation.AnimationPlayer.FramesPerSecond
                    * Soulbringer.Formats.Character.GaitMeasure.Rate(s.HeroAnim.SpeedStat, 1.0f)) / Entry.Frame));
                float k = u - corrDone;
                if (k > 0)
                {
                    s.Hero.X += corrX * k;
                    s.Hero.Y += corrY * k;
                    corrDone = u;
                }
            }
            return none;
        }

        // Where the hand will be drawn at the event frame with the hero at (x, y) now: the root step of the clip up
        // to the frame (by the fixed root heading) plus the blended pose's hand turned by the drawn heading and
        // the clip yaw (HeroAnimator.Pose).
        void PredictHand(HeroAnimator h, float x, float y, out float hx, out float hy)
        {
            PredictHand(h, Entry, x, y, out hx, out hy);
        }

        // ... for an entry just started with PlayAction (also used by sbtool anim's pick step).
        public static void PredictHand(HeroAnimator h, PickEntry Entry, float x, float y, out float hx, out float hy)
        {
            Soulbringer.Animation.AnimationPlayer p = h.Player;
            float saved = p.Time;
            float[] pts = new float[Soulbringer.Animation.MotionLibrary.HumanoidPoints * 3];
            float f0, y0, s0, f1, y1, s1;
            p.SampleRoot(saved, out f0, out y0, out s0);
            p.Time = Entry.Frame;
            p.SamplePose(pts);
            p.SampleRoot(Entry.Frame, out f1, out y1, out s1);
            p.Time = saved;
            float yaw00, dummyF, dummyS;
            p.SampleRoot(0, out dummyF, out yaw00, out dummyS);
            float rs = (float)Math.Sin(h.RootHeading), rc = (float)Math.Cos(h.RootHeading);
            float df = f1 - f0, ds = s1 - s0;
            float d = h.RootHeading + h.SwayOffset() + PlayerMover.AngleDiff(y1, yaw00);
            float sn = (float)Math.Sin(d), cs = (float)Math.Cos(d);
            float px = pts[PickMotion.HandPoint * 3], pz = pts[PickMotion.HandPoint * 3 + 2];
            hx = x + df * rs - ds * rc + px * sn - pz * cs;
            hy = y + df * rc + ds * rs + px * cs + pz * sn;
        }

        void StartAlign(PlaySession s)
        {
            float dx = StandX - s.Hero.X, dy = StandY - s.Hero.Y;
            float hit, nx, ny;
            bool blocked = s.Collision != null && s.Collision.Sweep(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius,
                dx, dy, out hit, out nx, out ny);
            if (blocked || dx * dx + dy * dy > PickMotion.ArriveTolerance * PickMotion.ArriveTolerance)
            {
                // could not get there (blocked): reach from where the hero stands, facing the target
                StandX = s.Hero.X;
                StandY = s.Hero.Y;
                Heading = PlayerMover.HeadingOf(TargetX - s.Hero.X, TargetY - s.Hero.Y);
            }
            State = Phase.Align;
            alignT = 0;
            fromX = s.Hero.X;
            fromY = s.Hero.Y;
            fromH = s.Hero.Heading;
            s.Hero.Speed = 0;
            s.Hero.State = MoveState.Idle;
        }

        void StartClip(PlaySession s)
        {
            HeroAnimator h = s.HeroAnim;
            if (h.Busy())
            {
                State = Phase.Done;
                return;
            }
            s.Hero.X = StandX;
            s.Hero.Y = StandY;
            s.Hero.State = MoveState.Idle;
            // The original chooses only after walking: the floor at the final stand point is the reference.
            Entry = PickMotion.Choose(s.PickEntries, TargetZ - s.Ground.GroundHeight(s.Hero.X, s.Hero.Y));
            h.ActionRate = 0;
            h.PlayAction(Entry.Clip, Entry.Frame, false);
            h.ActionYaw = true;
            h.RootMotionClip = Entry.Clip;
            h.RootFixedHeading = true;
            // the body is drawn at the heading plus the walk sway: start the root so the drawn body faces Heading
            h.RootHeading = Soulbringer.Animation.AnimationPlayer.NormalizeAngle(Heading - h.SwayOffset());
            s.Hero.Heading = h.RootHeading;
            // The clip starts with the transition offset from the pose it replaces (animation.md A6), which decays
            // over the whole clip: predict the drawn hand at the event frame with it and slide the hero by the rest
            // while the hand travels down (rebuild; the original arrives within 60 units and does not correct).
            float hx, hy;
            PredictHand(h, StandX, StandY, out hx, out hy);
            corrX = TargetX - hx;
            corrY = TargetY - hy;
            // The cosmetic hand correction must not pull the actor through the counter he stopped beside.
            float hit, nx, ny;
            if (s.Collision != null && s.Collision.Sweep(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius,
                corrX, corrY, out hit, out nx, out ny))
            {
                corrX = 0;
                corrY = 0;
            }
            corrDone = 0;
            State = Phase.Play;
        }

        // After the hero's animation tick: the action at the event frame, the end of the clip.
        public void AfterAnim(PlaySession s)
        {
            if (State != Phase.Play)
                return;
            HeroAnimator h = s.HeroAnim;
            if (!Fired && h.HitThisTick && h.Action == Entry.Clip)
            {
                Fired = true;
                FiredFrame = h.Player.Frame();
                h.Pose(s.Hero.X, s.Hero.Y, s.Hero.Heading, s.Ground);
                HandAtFire = h.World[PickMotion.HandPoint];
                Run(s);
            }
            if (h.Action != Entry.Clip)
            {
                if (h.RootMotionClip == Entry.Clip)
                    h.RootMotionClip = null;
                h.RootFixedHeading = false;
                State = Phase.Done;
            }
        }

        void Run(PlaySession s)
        {
            if (Item != null)
                ItemActions.PickUp(s, Item, One);
            else if (Command != null)
                Interactor.RunCommand(s, Command);
        }
    }
}
