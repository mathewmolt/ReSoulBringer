// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Render;

namespace Soulbringer.Interaction
{
    // Finding and using the things the player can interact with (docs/mechanics/interaction.md):
    // the cursor picks the nearest door part / character along the view ray (the original's hover test,
    // ui_update_hover_cursor_and_tooltip 0x555140); E takes the nearest one within reach of the hero, preferring
    // what is in front; using a door out of reach walks the hero to it first (the original's click on a door
    // walks to 103 units, script_door_cmd_issue_if_flagged 0x48b928).
    public static class Interactor
    {
        public const float ApproachDistance = 103.0f;   // 0x42ce0000 passed to the renderer's walk-to-and-run-command
        public const float CharacterRadius = 48.0f;     // pick cylinder of a character (approximates its screen quad)
        public const float CharacterHeight = 200.0f;
        public const float BehindPenalty = 2.0f;        // E: things behind the hero count as this many times farther

        // The hero's reach: the approach distance from the hero's edge.
        public static float Reach(PlaySession s)
        {
            return ApproachDistance + s.Hero.Params.Radius;
        }

        // The nearest thing along the ray (origin, unit direction), or Kind None.
        public static InteractTarget Pick(PlaySession s, Vec3 o, Vec3 d)
        {
            InteractTarget best = new InteractTarget();
            best.Distance = float.MaxValue;
            foreach (DoorPartMesh m in s.DoorMeshes)
            {
                float t = RayMesh(o, d, m.Mesh.OneSided);
                t = Math.Min(t, RayMesh(o, d, m.Mesh.TwoSided));
                if (t < best.Distance)
                    best = DoorTarget(m, t);
            }
            if (s.Combat != null)
            {
                foreach (Soulbringer.Combat.Fighter f in s.Combat.Npcs)
                {
                    if (!f.Alive() && (s.Combat.PendingSpell == null || s.Combat.PendingSpell.Id != 0x12d))
                        continue;
                    float t = Picking.RayCylinder(o, d, f.Mover.X, f.Mover.Y, CharacterRadius, f.Mover.Z, f.Mover.Z + CharacterHeight);
                    t = Math.Min(t, RayPose(s, f, o, d));
                    if (t < best.Distance)
                        best = PersonTarget(s, f, t);
                }
                // The player's own figure counts only while a spell waits for its target (flag 0x2a98750), so a healing
                // spell can be put on oneself without an enemy selected.
                // was: ui_hover_test_character (0x508c68)
                if (s.Combat.HeroTakesPendingSpell() && (s.Script == null || !s.Script.HeroInvisible))
                {
                    float t = RayLimbs(s, s.Combat.Hero, o, d);
                    if (t < best.Distance)
                        best = PersonTarget(s, s.Combat.Hero, t);
                }
            }
            // An armed spell or missile aims at persons or the ground (spell_pending_action_on_object 0x417354):
            // an item lying on a corpse (Mortan's dropped kit) must not swallow the click.
            bool aiming = s.Combat != null && (s.Combat.PendingSpell != null || s.Combat.PendingRanged != null);
            // Items by their box grown a little (the original tests the item's screen rect + 2 px), objects by
            // their triangles; only those of the drawn region.
            foreach (WorldThingMesh m in s.ItemMeshes)
            {
                if (aiming || !Visible(s, m))
                    continue;
                float t = Picking.RayBox(o, d, m.MinX - ItemPad, m.MinY - ItemPad, m.MinZ - ItemPad,
                    m.MaxX + ItemPad, m.MaxY + ItemPad, m.MaxZ + ItemPad);
                if (t < best.Distance)
                    best = ThingTarget(s, m, t);
            }
            foreach (WorldThingMesh m in s.UsableObjects)
            {
                if (aiming || !Visible(s, m) || s.Occluders.IsPlacementFaded(m.Placement))
                    continue;   // NF-036: a faded occluder lets the click through
                float t = Math.Min(RayMesh(o, d, m.Mesh.OneSided), RayMesh(o, d, m.Mesh.TwoSided));
                if (t < best.Distance)
                    best = ThingTarget(s, m, t);
            }
            if (d.Z < 0)
            {
                // Terrain aim ray, sampled then bisected at the first crossing (rebuild picking policy).
                float previous = 0;
                for (float t = 16; t < Math.Min(best.Distance, 20000); t += 16)
                {
                    float x = o.X + d.X * t, y = o.Y + d.Y * t;
                    float height = AimHeight(s, x, y);
                    if (o.Z + d.Z * t <= height)
                    {
                        float lo = previous, hi = t;
                        for (int k = 0; k < 10; k++)
                        {
                            float mid = (lo + hi) * 0.5f;
                            x = o.X + d.X * mid;
                            y = o.Y + d.Y * mid;
                            height = AimHeight(s, x, y);
                            if (o.Z + d.Z * mid <= height) hi = mid;
                            else lo = mid;
                        }
                        if (!best.IsNone() && (s.Combat == null || (s.Combat.PendingRanged == null && s.Combat.PendingSpell == null)))
                            break; // hover interactions retain precedence over terrain
                        best.Kind = InteractKind.Ground;
                        best.HasAimPoint = true;
                        best.AimX = o.X + d.X * hi;
                        best.AimY = o.Y + d.Y * hi;
                        best.Distance = hi;
                        break;
                    }
                    previous = t;
                }
            }
            if (best.Distance == float.MaxValue)
                return new InteractTarget();
            if (s.Combat != null && (s.Combat.PendingRanged != null || s.Combat.PendingSpell != null))
            {
                best.HasAimPoint = true;
                best.AimX = o.X + d.X * best.Distance;
                best.AimY = o.Y + d.Y * best.Distance;
            }
            return best;
        }

        // The ray against the box of the person's posed body points (0..28, weapon excluded), grown by PosePad. The
        // fixed cylinder stands on the person's origin; a lying body (a corpse's fall pose, Elsbeth's capture)
        // reaches up to two metres from it, so clicks on its head or legs missed. The original picks the drawn
        // model's screen rect (ui_update_hover_cursor_and_tooltip 0x555140); this is the rebuild's 3D stand-in.
        public const float PosePad = 16.0f;
        static float RayPose(PlaySession s, Soulbringer.Combat.Fighter f, Vec3 o, Vec3 d)
        {
            Soulbringer.Actors.HeroAnimator a = f.Anim;
            if (a == null || a.Player == null || a.Player.Current == null || a.World == null || a.World.Length < 29)
                return float.MaxValue;
            a.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, s.Ground);
            float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue;
            float x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
            for (int i = 0; i < 29; i++)
            {
                Vec3 p = a.World[i];   // (x, height, y)
                x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X);
                y0 = Math.Min(y0, p.Z); y1 = Math.Max(y1, p.Z);
                z0 = Math.Min(z0, p.Y); z1 = Math.Max(z1, p.Y);
            }
            return Picking.RayBox(o, d, x0 - PosePad, y0 - PosePad, z0 - PosePad, x1 + PosePad, y1 + PosePad, z1 + PosePad);
        }

        // The ray against the hero's drawn limbs. The original tests every drawn limb's quad; the box and cylinder of the
        // other persons are too wide here, because the hero stands between the camera and most of what is clicked.
        // was: gfx_ty_draw_segment_impostor_oriented (0x410bb0) -> ui_hover_test_character (0x508c68)
        public const float LimbRadius = 24.0f;   // rebuild: stands for the limb's quad, half the width of the chest
        static float RayLimbs(PlaySession s, Soulbringer.Combat.Fighter f, Vec3 o, Vec3 d)
        {
            Soulbringer.Actors.HeroAnimator a = f.Anim;
            if (s.Skeleton == null || a == null || a.Player == null || a.Player.Current == null || a.World == null)
                return float.MaxValue;
            a.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, s.Ground);
            float best = float.MaxValue;
            foreach (Soulbringer.Formats.Character.Limb limb in s.Skeleton.Limbs)
            {
                // points from 29 on are the weapon's (sword1, sword2): left out, as in RayPose
                if (Math.Max(limb.EndA, limb.EndB) >= Math.Min(29, a.World.Length))
                    continue;
                Vec3 p = a.World[limb.EndA], q = a.World[limb.EndB];   // (x, height, y)
                best = Math.Min(best, Picking.RayCapsule(o, d, new Vec3(p.X, p.Z, p.Y), new Vec3(q.X, q.Z, q.Y), LimbRadius));
            }
            return best;
        }

        // The nearest thing within reach of the hero (E), or Kind None.
        public static InteractTarget Nearest(PlaySession s)
        {
            InteractTarget best = new InteractTarget();
            float bestScore = float.MaxValue;
            float reach = Reach(s);
            float fx = (float)Math.Sin(s.Hero.Heading), fy = (float)Math.Cos(s.Hero.Heading);
            foreach (DoorPartMesh m in s.DoorMeshes)
            {
                float dist = Picking.DistanceToBox(s.Hero.X, s.Hero.Y, m.MinX, m.MinY, m.MaxX, m.MaxY);
                if (dist > reach)
                    continue;
                float cx = (m.MinX + m.MaxX) * 0.5f - s.Hero.X, cy = (m.MinY + m.MaxY) * 0.5f - s.Hero.Y;
                float score = Score(dist, cx, cy, fx, fy);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = DoorTarget(m, dist);
                }
            }
            if (s.Combat != null)
            {
                // E talks to the good persons in reach (the bad ones are fought: their click targets them)
                foreach (Soulbringer.Combat.Fighter f in s.Combat.Npcs)
                {
                    if (!f.Alive() || !f.Good)
                        continue;
                    float dx = f.Mover.X - s.Hero.X, dy = f.Mover.Y - s.Hero.Y;
                    float dist = Math.Max(0, (float)Math.Sqrt(dx * dx + dy * dy) - CharacterRadius);
                    if (dist > reach)
                        continue;
                    float score = Score(dist, dx, dy, fx, fy);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = PersonTarget(s, f, dist);
                    }
                }
            }
            foreach (List<WorldThingMesh> list in new List<WorldThingMesh>[] { s.ItemMeshes, s.UsableObjects })
            {
                foreach (WorldThingMesh m in list)
                {
                    if (!Visible(s, m))
                        continue;
                    float dist = Picking.DistanceToBox(s.Hero.X, s.Hero.Y, m.MinX, m.MinY, m.MaxX, m.MaxY);
                    if (dist > reach)
                        continue;
                    float cx = (m.MinX + m.MaxX) * 0.5f - s.Hero.X, cy = (m.MinY + m.MaxY) * 0.5f - s.Hero.Y;
                    float score = Score(dist, cx, cy, fx, fy);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = ThingTarget(s, m, dist);
                    }
                }
            }
            return best;
        }

        static float Score(float dist, float dx, float dy, float fx, float fy)
        {
            return dx * fx + dy * fy < 0 ? (dist + 1) * BehindPenalty : dist;
        }

        // Ground distance from the hero to the target's footprint.
        public static float DistanceTo(PlaySession s, InteractTarget t)
        {
            if (t.Kind == InteractKind.Character && t.Fighter != null)
            {
                float dx = t.Fighter.Mover.X - s.Hero.X, dy = t.Fighter.Mover.Y - s.Hero.Y;
                return Math.Max(0, (float)Math.Sqrt(dx * dx + dy * dy) - CharacterRadius);
            }
            if (t.Thing != null && t.Kind == InteractKind.Object)
            {
                float vx, vy;
                if (NearestVertex(t.Thing, s.Hero.X, s.Hero.Y, out vx, out vy))
                    return (float)Math.Sqrt((vx - s.Hero.X) * (vx - s.Hero.X) + (vy - s.Hero.Y) * (vy - s.Hero.Y));
            }
            if (t.Thing != null)
                return Picking.DistanceToBox(s.Hero.X, s.Hero.Y, t.Thing.MinX, t.Thing.MinY, t.Thing.MaxX, t.Thing.MaxY);
            float best = float.MaxValue;
            foreach (DoorPartMesh m in s.DoorMeshes)
            {
                if (m.Door == t.Door)
                    best = Math.Min(best, Picking.DistanceToBox(s.Hero.X, s.Hero.Y, m.MinX, m.MinY, m.MaxX, m.MaxY));
            }
            return best;
        }

        // The vertex of a usable object's posed model nearest to (x, y) on the ground plane: the original's walk
        // target for barrels, crates and signs (gfx_player_render_place_at_nearest_point 0x537518: every model point
        // scaled and turned by the placement, 2D hypot to the hero, the strictly smaller distance kept).
        public static bool NearestVertex(WorldThingMesh m, float x, float y, out float vx, out float vy)
        {
            float vz;
            return NearestVertex(m, x, y, out vx, out vy, out vz);
        }

        // ... and its height (the target height of the search's reach, ai 0x10008ad0's height argument).
        public static bool NearestVertex(WorldThingMesh m, float x, float y, out float vx, out float vy, out float vz)
        {
            vx = x;
            vy = y;
            vz = 0;
            float best = float.MaxValue;
            for (int side = 0; side < 2; side++)
            {
                Soulbringer.Render.TerrainMesh mesh = side == 0 ? m.Mesh.OneSided : m.Mesh.TwoSided;
                for (int p = 0; p < Soulbringer.Render.TerrainMesh.PageCount; p++)
                {
                    foreach (Soulbringer.Render.TerrainVertex v in mesh.Triangles[p])
                    {
                        float dx = v.Position.X - x, dy = v.Position.Y - y;
                        float d = dx * dx + dy * dy;
                        if (d < best)
                        {
                            best = d;
                            vx = v.Position.X;
                            vy = v.Position.Y;
                            vz = v.Position.Z;
                        }
                    }
                }
            }
            return best < float.MaxValue;
        }

        public const float DoorGoalSearchRadius = 210.0f;   // ai_two_interface_owner_ctor_at_pos: go-to +0x70 = 210.0f
        public const float DoorGoalSearchStep = 4.0f;

        // The goal of a click's walk to a door: the clicked part's position, moved to the nearest free point within
        // 210 when the door's own body (or a wall at its hinge) covers it. The original's click on a door
        // (script_door_cmd_issue_if_flagged 0x48b928 -> renderer vtable +0x170, ai_actor_install_two_record_list_at_
        // object_pos_child_130 ai 0x10008ca0) takes the part object's position (its vtable +0x28 -> +0x5c) and
        // installs a go-to there (ai_two_interface_owner_ctor_at_pos 0x1002c630: ai_obj_ctor_clamped_pos with blocked-
        // goal radius +0x70 = 210), which ai_task_plan_path_to_goal_cell (0x10020a40) moves to the nearest free point
        // (ai_query_area_around_actor_radius 0x10062030: a square of half-size 210, the free point nearest its centre)
        // and path-finds to. The rebuild aims first at the door box's point nearest the hero (ApproachPoint); from behind
        // the door's wall that point lies inside the wall: no route, and the hero pushed at the wall until the walk
        // timed out (autoplay walk_frozen:42,58, newshad door dpowder). Activate falls back to this goal only then:
        // used as the only goal it put the Inn door dcurt's free point inside the Inn (no route from the street), so
        // the original's part position / free-point search is not fully modelled here (the +0x5c position of a door
        // part and ai_nav_find_nearest_boundary_point_in_rect's choice are not established). False when the target
        // is not a door part.
        public static bool DoorWalkGoal(PlaySession s, InteractTarget t, out float x, out float y)
        {
            x = s.Hero.X;
            y = s.Hero.Y;
            if (t.Kind != InteractKind.Door || t.Door == null || s.Objects == null || t.Door.Placements == null ||
                Array.IndexOf(t.Door.Placements, t.Placement) < 0)
                return false;
            Soulbringer.Formats.Level.ObjectPlacement p = s.Objects.Placements[t.Placement];
            float radius = s.Hero.Params.Radius;
            float best = float.MaxValue;
            int n = (int)(DoorGoalSearchRadius / DoorGoalSearchStep);
            for (int j = -n; j <= n; j++)
            {
                for (int i = -n; i <= n; i++)
                {
                    float dx = i * DoorGoalSearchStep, dy = j * DoorGoalSearchStep;
                    float d2 = dx * dx + dy * dy;
                    if (d2 >= best)
                        continue;
                    if (s.Collision.MovementOverlaps(p.X + dx, p.Y + dy, radius))
                        continue;
                    best = d2;
                    x = p.X + dx;
                    y = p.Y + dy;
                }
            }
            return best < float.MaxValue;
        }

        // A point of the target to walk toward: the nearest point of the door's box, or the character.
        public static void ApproachPoint(PlaySession s, InteractTarget t, out float x, out float y)
        {
            x = s.Hero.X;
            y = s.Hero.Y;
            if (t.Kind == InteractKind.Character && t.Fighter != null)
            {
                x = t.Fighter.Mover.X;
                y = t.Fighter.Mover.Y;
                return;
            }
            if (t.Thing != null && t.Kind == InteractKind.Object && NearestVertex(t.Thing, s.Hero.X, s.Hero.Y, out x, out y))
                return;
            if (t.Thing != null)
            {
                x = Math.Clamp(s.Hero.X, t.Thing.MinX, t.Thing.MaxX);
                y = Math.Clamp(s.Hero.Y, t.Thing.MinY, t.Thing.MaxY);
                return;
            }
            float best = float.MaxValue;
            foreach (DoorPartMesh m in s.DoorMeshes)
            {
                if (m.Door != t.Door)
                    continue;
                float d = Picking.DistanceToBox(s.Hero.X, s.Hero.Y, m.MinX, m.MinY, m.MaxX, m.MaxY);
                if (d < best)
                {
                    best = d;
                    x = Math.Clamp(s.Hero.X, m.MinX, m.MaxX);
                    y = Math.Clamp(s.Hero.Y, m.MinY, m.MaxY);
                }
            }
        }

        // Click / E on a target: in reach it is used now, else the hero walks to it and uses it on arrival.
        public static void Activate(PlaySession s, InteractTarget t)
        {
            if (t.IsNone() || (s.Script != null && s.Script.InputLocked()))
                return;
            s.GroundClick.Cancel();
            if (t.Kind == InteractKind.Ground && CursorFor(s, t) == CursorMode.Normal)
            {
                s.GroundClick.Set(s, t.AimX, t.AimY, false);
                return;
            }
            if (s.Combat != null && s.Combat.PendingSpell != null)
            {
                s.Combat.HeroAimSpell(t.Fighter, t.AimX, t.AimY);
                return;
            }
            if (s.Combat != null && s.Combat.PendingRanged != null && t.HasAimPoint && t.Kind != InteractKind.Fighter)
            {
                s.Combat.HeroAimRanged(null, t.AimX, t.AimY);
                return;
            }
            if (t.Kind == InteractKind.Fighter && s.Combat != null)
            {
                if (s.Combat.PendingRanged != null)
                {
                    s.Combat.HeroAimRanged(t.Fighter, 0, 0);
                    return;
                }
                s.Combat.SelectTarget(t.Fighter);   // ui_handle_world_mouse_click (0x58a820): a click selects
                return;
            }
            // an armed key (HUD "Unlock") only targets doors; using anything else cancels it (rebuild decision)
            if (s.ArmedAction != null && t.Kind != InteractKind.Door)
                s.ArmedAction = null;
            // A person to talk to: the click only queues its name (ui_handle_world_mouse_click 0x58a820, cursor mode 5
            // -> misc_strtab_add_unique; no walk and no range); the talk vignette walks the hero itself
            // (EngageAndFace / MoveCDir P pP_TALK_WILL ...), so a counter in between does not matter.
            // Items, searches and signs: walk to where the pick clip's hand meets the target and play it (PickAction).
            Soulbringer.Interaction.PickAction pick = PickAction.Begin(s, t);
            if (pick != null)
            {
                s.WalkingTo = false;
                s.Pick = pick;
                return;
            }
            if (DistanceTo(s, t) <= Reach(s) || t.Kind == InteractKind.Character)
            {
                s.WalkingTo = false;
                Use(s, t);
                return;
            }
            s.WalkTarget = t;
            s.WalkingTo = true;
            s.WalkSeconds = 0;
            s.WalkHasGoal = false;
            float ax, ay;
            ApproachPoint(s, t, out ax, out ay);
            s.WalkRoute = Soulbringer.Physics.PathPlanner.Plan(s.Collision, s.Hero.X, s.Hero.Y, ax, ay, s.Hero.Params.Radius);
            s.WalkRouteIndex = 0;
            // The door box's point nearest the hero has no route (it lies inside the wall the hero stands behind):
            // walk to the clicked part's free point as the original's go-to does instead of pushing at the wall.
            float gx, gy;
            if (s.WalkRoute == null && DoorWalkGoal(s, t, out gx, out gy))
            {
                List<float[]> route = Soulbringer.Physics.PathPlanner.Plan(s.Collision, s.Hero.X, s.Hero.Y, gx, gy, s.Hero.Params.Radius);
                if (route != null)
                {
                    s.WalkRoute = route;
                    s.WalkHasGoal = true;
                    s.WalkGoalX = gx;
                    s.WalkGoalY = gy;
                }
            }
        }

        // Uses a target the hero has reached. Doors: DoorSet.Activate; characters: a placeholder line until dialogue.
        public static void Use(PlaySession s, InteractTarget t)
        {
            if (t.Kind == InteractKind.Door && t.Door != null && s.ArmedAction != null)
            {
                Soulbringer.Formats.Items.ActionDef key = s.ArmedAction;
                s.ArmedAction = null;
                KeyUse.Apply(s, key, t.Door);
                s.PlayHeroSpecial(key.Anim);
                return;
            }
            if (t.Kind == InteractKind.Door && t.Door != null)
            {
                DoorResult r = DoorSet.Activate(s, t.Door, ClosedPoseBlocked(s, t.Door));
                if (r == DoorResult.Locked)
                    s.Post("It's locked.");
                else if (r == DoorResult.Blocked)
                    s.Post("Something is in the way.");
                return;
            }
            if (t.Kind == InteractKind.Item && t.Thing != null)
            {
                ItemActions.PickUp(s, t.Thing.Item, s.PickUpOne);
                return;
            }
            if (t.Kind == InteractKind.Object && t.Thing != null)
            {
                RunCommand(s, t.Thing.Command);
                return;
            }
            if (t.Kind == InteractKind.Character)
            {
                // Talking: the level script gets "i<NAME>" (MSG-iALLIS -> TalkToAllis). was: the character use
                // handler posting into g_misc_strtab
                if (s.Script != null)
                {
                    if (!s.Script.InputLocked())
                        s.Script.Engine.Messages.Post("i" + t.Fighter.Name.ToUpperInvariant());
                }
                else
                    s.Post(t.Name + ": \"...\"");
            }
        }

        // An object's click command once the hero has reached it (script_zone_cmd_dispatch 0x544d28): r_ searches,
        // x_ shows a sign's text, i_ hands the name to the level scripts (c_i_ALLISBELL -> MSG-ALLISBELL).
        public static void RunCommand(PlaySession s, string cmd)
        {
            if (cmd == null || cmd.Length < 2 || cmd[1] != '_')
                return;
            string arg = cmd.Substring(2);
            switch (cmd[0])
            {
                case 'r':
                    ItemActions.Search(s, arg);
                    break;
                case 'x':
                    ItemActions.ReadSign(s, arg);
                    break;
                case 'i':
                    if (s.Script != null)
                        s.Script.Engine.Messages.Post(arg);
                    break;
                case 'f':
                    s.Post(s.PanelString(arg), true);
                    break;
            }
        }

        static bool Visible(PlaySession s, WorldThingMesh m)
        {
            return Soulbringer.Formats.Map.RomFile.RegionVisible(s.CurrentRegion, (byte)m.Region);
        }

        static InteractTarget ThingTarget(PlaySession s, WorldThingMesh m, float distance)
        {
            InteractTarget t = new InteractTarget();
            t.Thing = m;
            t.Distance = distance;
            if (m.Item != null)
            {
                t.Kind = InteractKind.Item;
                t.Name = s.Items != null ? s.Items.DisplayName(m.Item) : m.Item.Def.Name;
            }
            else
                t.Kind = InteractKind.Object;   // no hover label for objects (ui_update_hover_cursor_and_tooltip)
            return t;
        }

        public const float ItemPad = 8.0f;

        // True if the hero overlaps the door's collision shapes in its closed pose (the original asks the
        // renderer whether a part is free, door_trigger_state_by_name 0x48b0e4).
        static bool ClosedPoseBlocked(PlaySession s, Door d)
        {
            if (s.Objects == null || s.Files == null)
                return false;
            Soulbringer.Physics.CollisionWorld w = new Soulbringer.Physics.CollisionWorld();
            float saved = d.Progress;
            d.Progress = 1.0f;
            for (int k = 0; k < d.Parts.Length; k++)
            {
                Soulbringer.Formats.Level.ObjectPlacement p = d.PosedPart(s.Objects.Placements[d.Placements[k]], k);
                w.AddStatic(s.ColOf(s.Objects.ModelName(p.ModelIndex)), p);
            }
            d.Progress = saved;
            return w.Overlaps(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius);
        }

        // The cursor mode for what is under the cursor. was: ui_update_hover_cursor_and_tooltip (0x555140):
        // a door -> 6, a character with dialogue -> 5 (the rebuild treats every non-hostile character as talkable),
        // a living person: alignment bad -> 2 (attack: a click targets it), good -> 5. The red rings (10) only show
        // while a spell or action waits for its target (0x2a98750).
        // With an action armed (a key waiting for its door) the targeting cursor (mode 10, the red rings) shows.
        public static CursorMode CursorFor(PlaySession s, InteractTarget t)
        {
            if (s != null && s.Combat != null && (s.Combat.PendingRanged != null || s.Combat.PendingSpell != null))
                return CursorMode.Spell;
            if (s != null && s.ArmedAction != null)
                return CursorMode.Spell;
            return CursorFor(t);
        }

        public static CursorMode CursorFor(InteractTarget t)
        {
            if (t.Kind == InteractKind.Door || t.Kind == InteractKind.Object)
                return CursorMode.Use;
            if (t.Kind == InteractKind.Character)
                return CursorMode.Talk;
            if (t.Kind == InteractKind.Fighter)
                return t.Fighter != null && t.Fighter.Good ? CursorMode.Talk : CursorMode.Attack;   // 0x555140: bad -> 2 (sword), good -> 5
            if (t.Kind == InteractKind.Item)
                return CursorMode.Item;
            return CursorMode.Normal;
        }

        static InteractTarget DoorTarget(DoorPartMesh m, float distance)
        {
            InteractTarget t = new InteractTarget();
            t.Kind = InteractKind.Door;
            t.Door = m.Door;
            t.Placement = m.Placement;
            t.Name = m.Door.State == DoorState.Locked ? "Door (locked)" : "Door";
            t.Distance = distance;
            return t;
        }

        // A placed person: a good one is talked to (Character: the click posts i<NAME>), a bad one is a combat
        // target (Fighter). was: ui_handle_world_mouse_click (0x58a820) cursor modes 5 (talk) / attack
        public static InteractTarget PersonTarget(PlaySession s, Soulbringer.Combat.Fighter f, float distance)
        {
            InteractTarget t = new InteractTarget();
            t.Kind = f.Good ? InteractKind.Character : InteractKind.Fighter;
            t.Fighter = f;
            t.Name = Soulbringer.Dialogue.DialogueText.PersonName(f, s.Script != null && s.Script.Dialogue != null ? s.Script.Dialogue.Text : null);
            t.Distance = distance;
            return t;
        }

        // The terrain the aim ray meets: the ground and feature tops, except a feature cell that is faded now
        // (NF-036), whose plain ground is used so a click on a see-through wall lands behind it.
        static float AimHeight(PlaySession s, float x, float y)
        {
            if (s.Ground == null)
                return 0;
            if (s.Level != null && s.Occluders.Any)
            {
                Soulbringer.Formats.Map.MapFile map = s.Level.Map;
                int cx = (int)x / Soulbringer.Formats.Map.MapFile.UnitsPerCell, cy = (int)y / Soulbringer.Formats.Map.MapFile.UnitsPerCell;
                if (x >= 0 && y >= 0 && cx < map.Width && cy < map.Height &&
                    s.Occluders.IsFaded(Soulbringer.Camera.OccluderFade.FeatureId(cy * map.Width + cx)))
                    return Soulbringer.World.TerrainHeight.HeightAt(map, null, x, y);
            }
            return s.Ground.GroundHeight(x, y);
        }

        static float RayMesh(Vec3 o, Vec3 d, TerrainMesh mesh)
        {
            float best = float.MaxValue;
            foreach (List<TerrainVertex> l in mesh.Triangles)
            {
                if (l == null)
                    continue;
                for (int i = 0; i + 2 < l.Count; i += 3)
                {
                    float t = Picking.RayTriangle(o, d, l[i].Position, l[i + 1].Position, l[i + 2].Position);
                    if (t < best)
                        best = t;
                }
            }
            return best;
        }
    }
}
