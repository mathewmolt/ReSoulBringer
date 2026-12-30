// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Actors;
using Soulbringer.Physics;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        // was: ai_task_plan_path_to_goal_cell (0x10020a40), ai_nav_plan_path_to_goal (0x1001f670).
        // Combat approaches and walks home need the same obstacle routes as scripted walks.
        int navPlans;   // route plans made; staggers the re-plans

        MoveInput Navigate(Fighter f, float x, float y, bool run, float dt)
        {
            float sx = f.Mover.X, sy = f.Mover.Y, radius = f.Mover.Params.Radius;
            f.NavRefresh -= dt;
            if (Play.Collision == null || PathPlanner.Clear(Play.Collision, sx, sy, x, y, radius))
            {
                f.NavRoute = null;
                f.NavRefresh = 0;
                return Toward(x - sx, y - sy, run);
            }
            float gx = x - f.NavGoalX, gy = y - f.NavGoalY;
            if (f.NavRefresh <= 0 || gx * gx + gy * gy > 128 * 128)
            {
                f.NavRoute = PathPlanner.Plan(Play.Collision, sx, sy, x, y, radius);
                f.NavIndex = 0;
                f.NavGoalX = x; f.NavGoalY = y;
                // Re-plan about once a second, the fighters spread over eight slots so a group that started
                // together (hadesrim's spiders) does not re-plan in one tick (a ~15 ms stall each second).
                // A counter, not Play.Rand, so the game's random sequence is not consumed.
                f.NavRefresh = 1 + (navPlans++ % 8) * 0.125f;
            }
            if (f.NavRoute == null) return new MoveInput();
            while (f.NavIndex < f.NavRoute.Count)
            {
                float dx = f.NavRoute[f.NavIndex][0] - sx;
                float dy = f.NavRoute[f.NavIndex][1] - sy;
                if (dx * dx + dy * dy > 16 * 16)
                    return Toward(dx, dy, run);
                f.NavIndex++;
            }
            return new MoveInput();
        }
    }
}
