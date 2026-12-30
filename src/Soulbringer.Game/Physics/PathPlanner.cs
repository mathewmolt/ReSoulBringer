// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Physics
{
    // Route planning for go-to tasks (scripted MoveC/MoveCDir/MoveC_1tel walks): a list of waypoints from the start
    // to the goal around the collision shapes, so characters follow the road instead of walking through houses.
    //
    // The original plans on ai.dll's per-level path data (pathfind.tyy/.tyz, loaded or built from the map's obstacle
    // polygons on level load): a graph whose vertices are obstacle points and whose edges are the vertex pairs whose
    // segment no obstacle edge crosses, searched for the shortest route. The rebuild does not read pathfind.tyy yet
    // (format unspecified); it gets an equivalent route (shortest, around the same collision shapes) from an A* over a
    // grid of free circle positions, then pulls the string (drops every waypoint the straight segment can skip).
    // Like the original, a blocked start or goal is moved to a free point nearby, and two-point paths are just the
    // straight line. was: ai_task_plan_path_to_goal_cell (0x10020a40), ai_nav_plan_path_to_goal (0x1001f670),
    // ai_pathfind_load_or_build_for_map (0x10003d30), ai_pathfind_build_vertex_edges (0x10033680),
    // ai_path_segment_blocked (0x10032e60)
    public static class PathPlanner
    {
        public const float Step = 48.0f;          // grid spacing (units)
        public const float Margin = 1536.0f;      // search window around the start/goal box
        public const int MaxNodes = 60000;        // search budget

        // Waypoints after the start, ending at (gx, gy); null when no route was found (walk straight).
        public static List<float[]> Plan(CollisionWorld world, float sx, float sy, float gx, float gy, float radius)
        {
            if (world == null)
                return null;
            if (Clear(world, sx, sy, gx, gy, radius))
                return new List<float[]> { new[] { gx, gy } };
            float ox = Math.Min(sx, gx) - Margin, oy = Math.Min(sy, gy) - Margin;
            int w = (int)((Math.Abs(gx - sx) + 2 * Margin) / Step) + 1;
            int h = (int)((Math.Abs(gy - sy) + 2 * Margin) / Step) + 1;
            if ((long)w * h > 4 * MaxNodes)
                return null;
            int start = Nearest(world, ox, oy, w, h, sx, sy, radius);
            int goal = Nearest(world, ox, oy, w, h, gx, gy, radius);
            if (start < 0 || goal < 0)
                return null;
            sbyte[] free = new sbyte[w * h];    // 0 unknown, 1 free, -1 blocked
            float[] g = new float[w * h];
            int[] from = new int[w * h];
            for (int i = 0; i < g.Length; i++) { g[i] = float.MaxValue; from[i] = -1; }
            PriorityQueue<int, float> open = new PriorityQueue<int, float>();
            g[start] = 0;
            open.Enqueue(start, 0);
            int expanded = 0;
            bool found = false;
            while (open.Count > 0 && expanded < MaxNodes)
            {
                int cur = open.Dequeue();
                if (cur == goal) { found = true; break; }
                expanded++;
                int cx = cur % w, cy = cur / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = cx + dx, ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int n = ny * w + nx;
                        if (free[n] == 0)
                            free[n] = (sbyte)(n == goal || !world.MovementOverlaps(ox + nx * Step, oy + ny * Step, radius) ? 1 : -1);
                        if (free[n] < 0) continue;
                        if (dx != 0 && dy != 0)
                        {
                            // No corner cutting between two blocked neighbours.
                            int a = cy * w + nx, b = ny * w + cx;
                            if (free[a] == 0) free[a] = (sbyte)(world.MovementOverlaps(ox + nx * Step, oy + cy * Step, radius) ? -1 : 1);
                            if (free[b] == 0) free[b] = (sbyte)(world.MovementOverlaps(ox + cx * Step, oy + ny * Step, radius) ? -1 : 1);
                            if (free[a] < 0 || free[b] < 0) continue;
                        }
                        float cost = g[cur] + (dx != 0 && dy != 0 ? 1.41421356f : 1.0f);
                        if (cost >= g[n]) continue;
                        g[n] = cost;
                        from[n] = cur;
                        float hx = (goal % w) - nx, hy = (goal / w) - ny;
                        open.Enqueue(n, cost + (float)Math.Sqrt(hx * hx + hy * hy));
                    }
            }
            if (!found)
                return null;
            List<float[]> cells = new List<float[]>();
            for (int c = goal; c >= 0; c = from[c])
                cells.Add(new[] { ox + (c % w) * Step, oy + (c / w) * Step });
            cells.Reverse();
            // A closed door can cover the requested goal. Keep the free point selected by Nearest
            // unless its final approach is clear, rather than appending a waypoint inside the door.
            float[] last = cells[cells.Count - 1];
            if (Clear(world, last[0], last[1], gx, gy, radius))
                cells[cells.Count - 1] = new[] { gx, gy };
            // String pulling: from each kept point jump to the farthest point still in straight sight.
            List<float[]> route = new List<float[]>();
            float px = sx, py = sy;
            int k = 0;
            while (k < cells.Count)
            {
                int far = k;
                for (int j = cells.Count - 1; j > k; j--)
                    if (Clear(world, px, py, cells[j][0], cells[j][1], radius)) { far = j; break; }
                route.Add(cells[far]);
                px = cells[far][0];
                py = cells[far][1];
                k = far + 1;
            }
            return route;
        }

        // A long go-to the grid search cannot cover (its window/budget gives up, e.g. emoors' trade route from the
        // road midpoint to the High Rock Pass exit, ~31000 units): the route over the level's pathfind vertex graph,
        // as the original plans every go-to (ai_nav_plan_path_to_goal 0x1001f670 over pathfind.tyy: the start and
        // goal join the graph at the vertices they see on a clear line, shortest path over the vertex edges). Each
        // leg the rebuild's collision does not see clear is refined by the grid search (legs are short). Null when
        // no graph, no vertex in sight of the start or goal, or no connection.
        public static List<float[]> PlanOnGraph(CollisionWorld world, Soulbringer.Formats.Level.PathfindGraph graph,
            float sx, float sy, float gx, float gy, float radius)
        {
            if (world == null || graph == null)
                return null;
            int n = graph.VertexCount;
            float[] dist = new float[n];
            int[] from = new int[n];
            bool[] done = new bool[n];
            bool[] seesGoal = new bool[n];
            for (int i = 0; i < n; i++) { dist[i] = float.MaxValue; from[i] = -1; }
            PriorityQueue<int, float> open = new PriorityQueue<int, float>();
            bool any = false;
            for (int v = 2; v < n; v++)
            {
                if (!graph.Has(v))
                    continue;
                if (Clear(world, graph.X[v], graph.Y[v], gx, gy, radius))
                {
                    seesGoal[v] = true;
                    any = true;
                }
            }
            if (!any)
                return null;
            for (int v = 2; v < n; v++)
            {
                if (!graph.Has(v) || !Clear(world, sx, sy, graph.X[v], graph.Y[v], radius))
                    continue;
                float d = Len(graph.X[v] - sx, graph.Y[v] - sy);
                dist[v] = d;
                open.Enqueue(v, d + Len(gx - graph.X[v], gy - graph.Y[v]));
            }
            int best = -1;
            float bestCost = float.MaxValue;
            while (open.Count > 0)
            {
                int cur = open.Dequeue();
                if (done[cur])
                    continue;
                done[cur] = true;
                if (dist[cur] + Len(gx - graph.X[cur], gy - graph.Y[cur]) >= bestCost)
                    break;
                if (seesGoal[cur])
                {
                    float c = dist[cur] + Len(gx - graph.X[cur], gy - graph.Y[cur]);
                    if (c < bestCost) { bestCost = c; best = cur; }
                }
                foreach (int u in graph.Neighbours[cur])
                {
                    if (!graph.Has(u) || done[u])
                        continue;
                    float c = dist[cur] + Len(graph.X[u] - graph.X[cur], graph.Y[u] - graph.Y[cur]);
                    if (c >= dist[u])
                        continue;
                    dist[u] = c;
                    from[u] = cur;
                    open.Enqueue(u, c + Len(gx - graph.X[u], gy - graph.Y[u]));
                }
            }
            if (best < 0)
                return null;
            List<float[]> verts = new List<float[]>();
            for (int v = best; v >= 0; v = from[v])
                verts.Add(new[] { graph.X[v], graph.Y[v] });
            verts.Reverse();
            verts.Add(new[] { gx, gy });
            List<float[]> route = new List<float[]>();
            float px = sx, py = sy;
            for (int i = 0; i < verts.Count; i++)
                if (!AppendLeg(world, route, ref px, ref py, verts[i], radius, i == verts.Count - 1))
                    return null;   // a leg the grid cannot refine: no route (the caller walks straight, as before)
            return route;
        }

        // One graph leg onto `route`: straight when clear, else the grid route. False when the grid finds none, or
        // (for an intermediate vertex) stops short of a blocked vertex: the obstructed point is never appended.
        // The final goal may end at the grid's safe point near a blocked goal, like Plan.
        public static bool AppendLeg(CollisionWorld world, List<float[]> route, ref float px, ref float py, float[] p,
            float radius, bool isGoal)
        {
            if (Clear(world, px, py, p[0], p[1], radius))
            {
                route.Add(p);
                px = p[0];
                py = p[1];
                return true;
            }
            List<float[]> leg = Plan(world, px, py, p[0], p[1], radius);
            if (leg == null || leg.Count == 0)
                return false;
            float[] end = leg[leg.Count - 1];
            if (!isGoal && (end[0] != p[0] || end[1] != p[1]))
                return false;
            route.AddRange(leg);
            px = end[0];
            py = end[1];
            return true;
        }

        static float Len(float dx, float dy) { return (float)Math.Sqrt(dx * dx + dy * dy); }

        // True if a circle can move straight from (x0, y0) to (x1, y1) without touching a shape.
        public static bool Clear(CollisionWorld world, float x0, float y0, float x1, float y1, float radius)
        {
            float dx = x1 - x0, dy = y1 - y0;
            int n = Math.Max(1, (int)(Math.Sqrt(dx * dx + dy * dy) / (Step / 3)));
            for (int i = 1; i <= n; i++)
            {
                float t = (float)i / n;
                if (world.MovementOverlaps(x0 + dx * t, y0 + dy * t, radius))
                    return false;
            }
            return true;
        }

        // The grid node nearest (x, y) that is free, within a few cells (a blocked start/goal moves to a free point).
        static int Nearest(CollisionWorld world, float ox, float oy, int w, int h, float x, float y, float radius)
        {
            int cx = (int)Math.Round((x - ox) / Step), cy = (int)Math.Round((y - oy) / Step);
            for (int r = 0; r <= 4; r++)
            {
                int best = -1;
                float bd = float.MaxValue;
                for (int j = cy - r; j <= cy + r; j++)
                    for (int i = cx - r; i <= cx + r; i++)
                    {
                        if (Math.Max(Math.Abs(i - cx), Math.Abs(j - cy)) != r || i < 0 || j < 0 || i >= w || j >= h) continue;
                        float px = ox + i * Step, py = oy + j * Step;
                        if (world.MovementOverlaps(px, py, radius)) continue;
                        float d = (px - x) * (px - x) + (py - y) * (py - y);
                        if (d < bd) { bd = d; best = j * w + i; }
                    }
                if (best >= 0)
                    return best;
            }
            return -1;
        }
    }
}
