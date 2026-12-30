// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // A PlaceC point inside collision: the original tries the spot, then steps 10 units along the point's facing
    // until the person's body (radius 50) is free, then random cell centres once the walk leaves the map
    // (obj_create_render_object_at_free_pos 0x582a70, obj_move_render_object_to_free_pos 0x6139e0,
    // obj_place_at_map_pos 0x54bc80; docs/mechanics/person-control.md "Placement on free ground").
    // Expected spots are the vanilla original's (hook probe right after the level entry, 2026-12-11).
    public class PlacementFreeSpotTests
    {
        // ravint1's pBODY_2 (19448,36555, angle 0) is down in the sewer drain (floor 224, the walkway 736): the
        // original's RKI_BODY_2 stands on the south walkway at 19459,37183. pBODY_3 likewise: 24701,28479.
        // mires2's p06 / p09 lie in solid cells: 19754,15421 / 11262,15201 (MIRE_EVIL_09 had walked a little).
        [GameDataTheory]
        [InlineData("ravint1", "RKI_BODY_2", 19448, 36555, 19459, 37183, 736)]
        [InlineData("ravint1", "RKI_BODY_3", 24716, 26055, 24701, 28479, 736)]
        [InlineData("mires2", "MIRE_EVIL_06", 19740, 12257, 19754, 15421, -1)]
        [InlineData("mires2", "MIRE_EVIL_09", 11265, 10368, 11262, 15201, -1)]
        public void APersonPlacedInsideCollisionStepsAlongItsFacingToFreeGround(string level, string name, int pointX, int pointY,
            int originalX, int originalY, int floor)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter(level, out scripts);
            Assert.True(s.Collision.MovementOverlaps(pointX, pointY, CombatSystem.BodyRadius));
            Fighter f = s.Combat.Find(name);
            Assert.NotNull(f);
            Assert.False(s.Collision.MovementOverlaps(f.Mover.X, f.Mover.Y, CombatSystem.BodyRadius));
            // angle 0: straight down the map's y, in 10-unit steps, to the first free spot
            Assert.Equal(pointX, (int)f.Mover.X);
            Assert.Equal(0, ((int)f.Mover.Y - pointY) % 10);
            Assert.True(s.Collision.MovementOverlaps(f.Mover.X, f.Mover.Y - 10, CombatSystem.BodyRadius));
            Assert.InRange(f.Mover.X, originalX - 50, originalX + 50);
            Assert.InRange(f.Mover.Y, originalY - 50, originalY + 50);
            Assert.Equal(f.Mover.X, f.HomeX);
            Assert.Equal(f.Mover.Y, f.HomeY);
            if (floor >= 0)
                Assert.Equal(floor, (int)f.Mover.Z);
        }

        // RKI_BODY_2 (RestrictedWanderButAttackOnSight) then wanders the walkway as in the original (x 16256..19459,
        // y 37183..37556 over the first 30 s), instead of standing trapped in the drain.
        [GameDataFact]
        public void TheDrainZombieWandersTheWalkway()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            Fighter f = s.Combat.Find("RKI_BODY_2");
            float minX = f.Mover.X, maxX = f.Mover.X;
            for (int i = 0; i < 600; i++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                Assert.Equal(736, (int)f.Mover.Z);
                minX = Math.Min(minX, f.Mover.X);
                maxX = Math.Max(maxX, f.Mover.X);
            }
            Assert.True(maxX - minX > 500, "walked " + minX + ".." + maxX);
        }

        // The mine's pG_8 / pM_5..7 (angle 0) are inside solid rock with nothing free before the map's south edge:
        // the original put ASM_GUARD_8 and ASM_MINER_5 / 6 at random cell centres (14976,5248 / 10112,19840 /
        // 20608,16000 in that run). The rebuild draws them from its own rand stream: free cell centres.
        [GameDataFact]
        public void APersonWithNoFreeGroundAheadGetsAFreeRandomCellCentre()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("mine", out scripts);
            foreach (string name in new[] { "ASM_GUARD_8", "ASM_MINER_5", "ASM_MINER_6" })
            {
                Fighter f = s.Combat.Find(name);
                Assert.NotNull(f);
                Assert.Equal(128, (int)f.Mover.X % 256);
                Assert.Equal(128, (int)f.Mover.Y % 256);
                Assert.False(s.Collision.MovementOverlaps(f.Mover.X, f.Mover.Y, CombatSystem.BodyRadius), name);
            }
            // pG_1 is free: placed on the point itself
            Fighter g1 = s.Combat.Find("ASM_GUARD_1");
            Assert.Equal(4360, (int)g1.Mover.X);
            Assert.Equal(27918, (int)g1.Mover.Y);
        }

        // A free spot is kept as given; a blocked one moves along the heading (here east, pi/2).
        [GameDataFact]
        public void FreeSpotsStayAndBlockedOnesStepAlongTheHeading()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("ravint1", out scripts);
            float x = 19965.5f, y = 36861.5f;   // pRKI_SKEL_4 on the walkway
            s.FreePlacementSpot(ref x, ref y, 0);
            Assert.Equal(19965.5f, x);
            Assert.Equal(36861.5f, y);
            x = 19448; y = 36555;   // in the drain, facing east: out onto the bridge (x 19712..)
            s.FreePlacementSpot(ref x, ref y, (float)(Math.PI / 2));
            Assert.InRange(y, 36554.0f, 36556.0f);
            Assert.InRange(x, 19700, 19900);
            Assert.False(s.Collision.MovementOverlaps(x, y, CombatSystem.BodyRadius));
        }
    }
}
