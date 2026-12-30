// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Physics;
using Soulbringer.Play;

namespace Soulbringer.Interaction
{
    // was: misc_update_mouse_move_command (0x556e60). See docs/mechanics/ground-click.md.
    public class GroundClick
    {
        public bool Active;
        public float X, Y;
        public bool Run;
        public List<float[]> Route;
        public int RouteIndex;
        // The last order ended by reaching its goal (within ArrivedTolerance), not by a cancel or block.
        public bool Arrived;
        public float ArrivedTolerance;
        bool held, nearLatch;
        bool havePress;
        double lastPress;
        bool pressRun;
        bool pressBlocked;
        bool pressOnTarget;

        // True while the held button belongs to a press the world must ignore: one that began over UI (or while
        // a menu/dialogue had the mouse), or one a UI screen consumed before closing. Cleared on release.
        public bool PressBlocked { get { return pressBlocked; } }

        // A UI element consumed the current press: ignore it until the button is released.
        public void BlockPress(bool down)
        {
            if (down) pressBlocked = true;
            held = held || down;
        }

        public void Cancel()
        {
            Active = false;
            Route = null;
        }

        // Called once per input frame, including release and UI frames. Other targets are handled by the
        // normal interaction dispatcher; a held button moving over one must never create a ground order.
        public bool Pointer(PlaySession s, bool down, bool allowed, InteractTarget target,
            double realSeconds, bool shift, bool caps)
        {
            bool first = down && !held;
            held = down;
            if (!down) { pressBlocked = false; return false; }
            if (first && !allowed) pressBlocked = true;
            if (s.Paused) pressBlocked = true;
            if (first)
            {
                // The original latches the cursor mode for the whole press: while the button is held,
                // ui_update_cursor_mode (0x554f10) runs 0x556e60 instead of the hover update
                // (ui_update_hover_cursor_and_tooltip 0x555140), and 0x556e60 moves only in normal mode (1).
                // A press that began on a person, item or object, or with a spell / missile armed, never walks;
                // otherwise a click that casts Death's Recollection on a corpse (which stops being pickable once
                // the spell has left the cursor) turned into a ground order on its next held frame and the walk
                // cancelled the cast.
                pressOnTarget = !target.IsNone() && (target.Kind != InteractKind.Ground || Interactor.CursorFor(s, target) != CursorMode.Normal);
                pressRun = havePress && realSeconds - lastPress < 1.0;
                lastPress = realSeconds;
                havePress = true;
                nearLatch = false;
            }
            if (shift || caps || s.Hero.Params.AlwaysRun) pressRun = true;
            if (pressBlocked || pressOnTarget || !allowed || target.Kind != InteractKind.Ground ||
                Interactor.CursorFor(s, target) != CursorMode.Normal ||
                s.Paused || (s.Script != null && s.Script.WorldClicksLocked()))
                return false;
            float dx = target.AimX - s.Hero.X, dy = target.AimY - s.Hero.Y;
            float d2 = dx * dx + dy * dy;
            if (first) nearLatch = d2 < 150 * 150;
            else if (nearLatch && d2 < 200 * 200) return false;
            else nearLatch = false;
            return Set(s, target.AimX, target.AimY, pressRun);
        }

        public bool Set(PlaySession s, float x, float y, bool run)
        {
            if (s.Paused || s.PendingLevel != null || (s.Script != null && s.Script.WorldClicksLocked()) ||
                (s.Combat != null && s.Combat.Hero != null && !s.Combat.Hero.Alive()))
                return false;
            if (s.Level == null || s.Level.Map == null || !float.IsFinite(x) || !float.IsFinite(y))
                return false;
            x = (int)x; y = (int)y;
            if (x < 256 || y < 256 || x > (s.Level.Map.Width - 2) * 256 || y > (s.Level.Map.Height - 2) * 256)
                return false;
            if (s.Level.Map.At((int)x / 256, (int)y / 256).FeatureMask != 0 && s.Ground != null &&
                Math.Abs(s.Ground.GroundHeight(x, y) - s.Ground.GroundHeight(s.Hero.X, s.Hero.Y)) >= 500)
                return false;
            if (s.Collision.Overlaps(x, y, s.Hero.Params.Radius))
                return false;
            // A stationary held cursor still emits a star but need not allocate the same route every frame.
            if (!Active || X != x || Y != y)
            {
                Route = PathPlanner.Plan(s.Collision, s.Hero.X, s.Hero.Y, x, y, s.Hero.Params.Radius);
                RouteIndex = 0;
            }
            X = x; Y = y; Run = run; Active = true; Arrived = false;
            s.WalkingTo = false;
            s.Pick = null;
            s.Sparkles.SpawnAt(x, y, (s.Ground == null ? 0 : s.Ground.GroundHeight(x, y)) + 16);
            return true;
        }

        public MoveInput Drive(PlaySession s, MoveInput keyboard, float dt)
        {
            if (keyboard.Forward != 0 || keyboard.Right != 0 ||
                (s.Script != null && s.Script.WorldClicksLocked()))
                Cancel();
            return Active ? Input(s, dt) : keyboard;
        }

        public MoveInput Input(PlaySession s, float dt)
        {
            MoveInput m = new MoveInput();
            if (!Active) return m;
            if (s.Hero.Blocked)
            {
                List<float[]> previous = Route;
                int previousIndex = RouteIndex;
                Route = PlanAroundBodies(s, X, Y);
                RouteIndex = 0;
                s.Hero.Blocked = false;
                // The mover steps along its heading while it turns, so a detour that leaves a body sideways is
                // rejected again until the hero faces it: the unchanged route only ends the order once he does
                // (aligned within 0.1745 rad, ai_target_close_and_aligned ai 0x1001cf40) and is still blocked.
                if (Route == null || (SameRemainingRoute(previous, previousIndex, Route) && FacesRoute(s)))
                { Stop(s); return m; }
            }
            float tx = X, ty = Y;
            // A goal covered by a body or a closed door: the planner ends the route at a free point nearby, and the
            // order ends there, as the original's go-to moves a blocked goal to a free point within its radius 150
            // (ai_task_plan_path_to_goal_cell ai 0x10020a40, task +0x70) and walks to that. Aiming past it at the
            // covered goal pushed against the body, replanned and came back for ever.
            if (Route != null && Route.Count > 0)
            {
                tx = Route[Route.Count - 1][0]; ty = Route[Route.Count - 1][1];
            }
            float tolerance = Math.Max(4, s.Hero.Speed * dt);
            while (Route != null && RouteIndex < Route.Count - 1)
            {
                float rx = Route[RouteIndex][0] - s.Hero.X, ry = Route[RouteIndex][1] - s.Hero.Y;
                if (rx * rx + ry * ry > tolerance * tolerance)
                {
                    tx = Route[RouteIndex][0]; ty = Route[RouteIndex][1]; break;
                }
                RouteIndex++;
            }
            float dx = tx - s.Hero.X, dy = ty - s.Hero.Y;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (length <= tolerance) { Stop(s); Arrived = true; ArrivedTolerance = tolerance; return m; }
            if (!PathPlanner.Clear(s.Collision, s.Hero.X, s.Hero.Y, tx, ty, s.Hero.Params.Radius))
            {
                Route = PathPlanner.Plan(s.Collision, s.Hero.X, s.Hero.Y, X, Y, s.Hero.Params.Radius);
                RouteIndex = 0;
                if (Route == null) Stop(s);
                return m;
            }
            float c = (float)Math.Cos(s.Camera.Yaw), sn = (float)Math.Sin(s.Camera.Yaw);
            m.Right = (dx * c - dy * sn) / length;
            m.Forward = -(dx * sn + dy * c) / length;
            // PlayerMover XORs AlwaysRun for keyboard controls; click run selection is an OR.
            m.Run = Run != s.Hero.Params.AlwaysRun;
            m.RejectCollision = true;
            m.GoalDistance = length;
            return m;
        }

        // Extra clearance round a body in the replan: the route's straight legs are sampled every Step / 3 units, so a
        // leg passing at exactly the contact distance could still clip the body between samples and be rejected again.
        public const float BodyClearance = 4.0f;

        // The route after a rejected step, round the living characters' bodies as well as the level's shapes. The
        // original's go-to revalidates its remaining path every step against a filter that includes the characters
        // (ai_task_step_revalidate_path 0x10020470 -> ai_nav_remaining_path_is_blocked_for_nav_obj 0x1001fe30), drops a
        // blocked path and rebuilds it (ai_nav_collect_target_rect_objs_for_nav_obj 0x1001ff50 -> ai_nav_plan_path_to_goal
        // 0x1001f670), and its path builder routes round each body the path crosses (ai_find_path_with_obstacle_list
        // 0x1005f0f0: up to 4 obstacles, then no path). The static planner alone (PathPlanner.Plan ignores bodies)
        // returned the blocked route again, so an order through a standing person ended at once. Bodies are the ones
        // PlaySession.SeparateActors blocks the hero with (CombatSystem.Think / AfterHero).
        static List<float[]> PlanAroundBodies(PlaySession s, float x, float y)
        {
            CollisionWorld bodies = new CollisionWorld();
            bodies.MinX = bodies.MinY = float.MinValue;   // the map edges come from s.Collision
            bodies.Extra = s.Collision;
            if (s.Combat != null && !s.Hero.Params.NoClip && !s.Hero.Params.IgnoreActors)
            {
                foreach (Fighter f in s.Combat.Npcs)
                {
                    if (f.Mover == null || f.Mover == s.Hero || !f.Alive() || f.Mover.Params.NoClip || f.Mover.Params.IgnoreActors)
                        continue;
                    bodies.AddCircle(f.Mover.X, f.Mover.Y, f.Mover.Params.Radius + BodyClearance);
                }
            }
            return PathPlanner.Plan(bodies, s.Hero.X, s.Hero.Y, x, y, s.Hero.Params.Radius);
        }

        public const float AlignedHeading = 0.1745f;

        // True when the hero's heading points at the route's next waypoint (within AlignedHeading).
        bool FacesRoute(PlaySession s)
        {
            for (int i = 0; i < Route.Count; i++)
            {
                float dx = Route[i][0] - s.Hero.X, dy = Route[i][1] - s.Hero.Y;
                if (dx * dx + dy * dy <= 4 * 4)
                    continue;
                float error = PlayerMover.AngleDiff(PlayerMover.HeadingOf(dx, dy), s.Hero.Heading);
                return Math.Abs(error) <= AlignedHeading;
            }
            return true;
        }

        // A body or height obstacle that the static planner cannot avoid must not leave the hero pushing
        // forever. A changed route is tried immediately; an unchanged blocked route ends this order.
        static bool SameRemainingRoute(List<float[]> previous, int index, List<float[]> next)
        {
            if (previous == null || previous.Count - index != next.Count) return false;
            for (int i = 0; i < next.Count; i++)
                if (previous[index + i][0] != next[i][0] || previous[index + i][1] != next[i][1])
                    return false;
            return true;
        }

        void Stop(PlaySession s)
        {
            Cancel();
            s.Hero.Speed = 0;
            s.Hero.State = MoveState.Idle;
        }
    }
}
