// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Scripted-walk routes (docs/mechanics/scripting.md "Scripted walks").
    public class PathPlannerTests
    {
        // A circle centred exactly on a shape's outline overlaps it (the seam between two blocked terrain cells).
        [Fact]
        public void CentreOnSharedEdgeOverlaps()
        {
            CollisionWorld w = new CollisionWorld();
            w.AddPolygon(new float[] { 0, 0, 256, 0, 256, 256, 0, 256 });
            w.AddPolygon(new float[] { 256, 0, 512, 0, 512, 256, 256, 256 });
            Assert.True(w.Overlaps(256, 128, 32));
            Assert.True(w.Overlaps(256, 128, 1));
            float x = 0, y = 128;
            Assert.True(w.PushOut(ref x, ref y, 32));
            Assert.True(x <= -32 + 0.01f);
        }

        // A planner grid that lands on cell seams must not walk along them through a solid block.
        [Fact]
        public void RouteDoesNotFollowSeamsThroughABlock()
        {
            CollisionWorld w = new CollisionWorld();
            for (int cy = 0; cy < 4; cy++)
                for (int cx = 0; cx < 4; cx++)
                    w.AddPolygon(new float[] { cx * 256, cy * 256, cx * 256 + 256, cy * 256, cx * 256 + 256, cy * 256 + 256, cx * 256, cy * 256 + 256 });
            List<float[]> r = PathPlanner.Plan(w, 512, -200, 512, 1224, 32);
            Assert.NotNull(r);
            AssertOutside(w, 512, -200, r, 1);
        }

        static void AssertOutside(CollisionWorld w, float sx, float sy, List<float[]> route, float radius)
        {
            float px = sx, py = sy;
            foreach (float[] p in route)
            {
                Assert.True(PathPlanner.Clear(w, px, py, p[0], p[1], radius),
                    string.Format("segment ({0},{1})-({2},{3}) crosses a shape", px, py, p[0], p[1]));
                px = p[0];
                py = p[1];
            }
        }

        // eriv, end of the ferry scene: `MoveC_1tel ALLIS ER_ALLIS_HUT_OUT pALLIS_IN_HUT` from pALLIS_TALK. Allis's
        // house is a ring of blocked terrain cells (60..64, 11..14) with the door gap on the west side at cell
        // (60, 13) = ER_ALLIS_HUT_OUT; the route goes round the outside of the walls to it.
        [GameDataFact]
        public void AllisWalksAroundHisHouseToTheDoor()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            PointRecord a = s.FindPoint("pALLIS_TALK"), b = s.FindPoint("ER_ALLIS_HUT_OUT");
            float sx = a.X + a.W * 0.5f, sy = a.Y + a.H * 0.5f, gx = b.X + b.W * 0.5f, gy = b.Y + b.H * 0.5f;
            float radius = s.Hero.Params.Radius;
            List<float[]> r = PathPlanner.Plan(s.Collision, sx, sy, gx, gy, radius);
            Assert.NotNull(r);
            Assert.True(r.Count >= 2);
            AssertOutside(s.Collision, sx, sy, r, radius);
            // Never inside the house's bounding box except at the door cell on its west wall.
            float px = sx, py = sy;
            foreach (float[] p in r)
            {
                for (int i = 1; i <= 40; i++)
                {
                    float x = px + (p[0] - px) * i / 40, y = py + (p[1] - py) * i / 40;
                    bool inHouse = x > 61 * 256 && x < 65 * 256 && y > 11 * 256 && y < 15 * 256;
                    Assert.False(inHouse, string.Format("route point ({0:F0},{1:F0}) inside Allis's house", x, y));
                }
                px = p[0];
                py = p[1];
            }
        }
    }
}
