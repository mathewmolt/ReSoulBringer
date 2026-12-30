// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // A click on a door out of reach walks the hero to it (docs/mechanics/interaction.md, Interactor.DoorWalkGoal).
    public class DoorWalkToTests
    {
        // Autoplay walk_frozen:42,58 (shadowguard, c1-sg-10): clicking the powder house door dpowder in newshad from the
        // north-east. The door box's point nearest the hero is inside the wall above the door, so the old walk-to had
        // no route and pushed at the wall at (21779,29920) until its 8 s timeout, the door still closed. The original
        // walks to the clicked part's position moved to the nearest free point (ai 0x10008ca0 / 0x1002c630 /
        // 0x10020a40): round the wall to the door's west face, where the click opens it.
        [GameDataFact]
        public void ClickOnPowderHouseDoorFromBehindItsWallWalksRoundAndOpensIt()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "newshad"), LevelObjects.Load(fs, "newshad", null));
            Door dpowder = null;
            foreach (Door d in s.Doors.Doors)
                if (d.Name == "dpowder") dpowder = d;
            Assert.NotNull(dpowder);
            Assert.Equal(DoorState.Closed, dpowder.State);
            s.Hero.X = 22631; s.Hero.Y = 29602; s.Hero.Z = s.Ground.GroundHeight(s.Hero.X, s.Hero.Y);
            InteractTarget t = new InteractTarget();
            t.Kind = InteractKind.Door; t.Door = dpowder; t.Placement = dpowder.Placements[0]; t.Name = "Door";
            Interactor.Activate(s, t);
            Assert.True(s.WalkingTo);
            int ticks = 0;
            while (!dpowder.IsOpen() && ticks < (int)(PlaySession.WalkTimeout / PlaySession.TickSeconds))
            {
                s.Tick(new MoveInput(), new CameraInput());
                ticks++;
            }
            Assert.True(dpowder.IsOpen(), $"door {dpowder.State}, hero stuck at ({s.Hero.X:F0},{s.Hero.Y:F0})");
            Assert.True(s.Hero.X < 21738, "the door is used from its west (outer) face");
        }
    }
}
