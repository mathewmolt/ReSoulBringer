// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Original: map_get_height_at 0x692460 returns flat feature tops; ai 0x1001a0b0 / 0x10019640
    // accept displacement by 2D collision, without a hero step-height test. Jake's stairs need that rule.
    public class CellarStairTests
    {
        static PlaySession Fresh()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            return PlaySession.Start(fs, LevelLoader.Load(fs, "jake"), LevelObjects.Load(fs, "jake", null));
        }

        static void Walk(PlaySession s, float forward, int ticks)
        {
            for (int i = 0; i < ticks; i++)
                s.Tick(new MoveInput { Forward = forward }, new CameraInput());
            Assert.False(s.Hero.Params.NoClip);
            Assert.Equal(s.Ground.GroundHeight(s.Hero.X, s.Hero.Y), s.Hero.Z);
        }

        static void RoundTrip(PlaySession s)
        {
            // Approach to JF_CELLAR_OUT (512,3968): north leads up to the house, terrain feature steps, not a placed object.
            s.Teleport(512, 3500, (float)Math.PI, 0);
            Walk(s, 1, 240); // four seconds at walking speed, through the actual session input path
            Assert.InRange(s.Hero.X, 511, 513);
            Assert.InRange(s.Hero.Y, 1800, 2200);
            Assert.InRange(s.Hero.Z, 618, 629);
            Walk(s, -1, 240);
            Assert.InRange(s.Hero.Y, 3300, 3600);
            Assert.InRange(s.Hero.Z, 116, 235);
            // Walk back up after descending, with no teleport or reset of movement state.
            Walk(s, 1, 240);
            Assert.InRange(s.Hero.Y, 1800, 2200);
        }

        [GameDataFact]
        public void FreshSessionWalksUpAndDownCellarStairs()
        {
            PlaySession s = Fresh();
            // Pin the discontinuity that defeated the old cap; these are open terrain, not an object stair.
            Assert.Equal(116, s.Ground.GroundHeight(512, 3584));
            Assert.Equal(235, s.Ground.GroundHeight(512, 3583));
            Assert.Equal(9, s.Collision.CellShapes[13 * s.Collision.CellsWide + 2]);
            RoundTrip(s);
        }

        [GameDataFact]
        public void CellarSaveLoadsThroughHostPathAndWalksBothWays()
        {
            string dir = Environment.GetEnvironmentVariable("SB_JAKE_CELLAR_SAVE");
            if (string.IsNullOrEmpty(dir))
            {
                string root = AppContext.BaseDirectory;
                for (int i = 0; i < 8 && root != null; i++, root = Path.GetDirectoryName(root))
                {
                    string candidate = Path.Combine(root, "build", "saves", "jake-cellar-save83");
                    if (File.Exists(Path.Combine(candidate, "s_main.sav"))) { dir = candidate; break; }
                }
            }
            if (dir == null) return; // user-owned original save, excluded from version control
            PlaySession s = Fresh();
            GameFileSystem fs = (GameFileSystem)s.Files;
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            Assert.Equal("jake", s.PendingLevel);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            Assert.InRange(s.Hero.X, 2657, 2659); // this supplied save restores in the house, beside the cellar approach
            Assert.InRange(s.Hero.Y, 3864, 3866);
            RoundTrip(s);
        }

        [GameDataFact]
        public void OldCapReproducesStairTrapButCollisionStillBlocksWalls()
        {
            PlaySession s = Fresh();
            s.Hero.Params.StepUp = 64;
            s.Teleport(512, 3500, (float)Math.PI, 0);
            Walk(s, 1, 240);
            Assert.InRange(s.Hero.Y, 3328, 3330);
            Assert.Equal(235, s.Hero.Z);
            s.Hero.Params.StepUp = int.MaxValue;
            Walk(s, 1, 240);
            Assert.True(s.Hero.Y < 2200);
            // North wall remains solid, even with unrestricted height changes.
            Walk(s, 1, 240);
            Assert.True(s.Hero.Y > 1184);
            Assert.False(s.Collision.Overlaps(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius));
        }

        [GameDataFact]
        public void OtherLevelsKeepTheirAuthoredRampHeightsInBothDirections()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string[] levels = { "eriv", "market", "southsq", "rockpass" };
            int[] xs = { 8256, 14400, 10304, 9280 };
            int[] ys = { 640, 11904, 1408, 1408 };
            int[] drops = { 94, 128, 448, 144 };
            for (int i = 0; i < levels.Length; i++)
            {
                PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, levels[i]), LevelObjects.Load(fs, levels[i], null));
                float x = xs[i], y = ys[i];
                float high = s.Ground.GroundHeight(x, y);
                Assert.Equal(drops[i], high - s.Ground.GroundHeight(x + 128, y));
                s.Teleport(x, y, (float)Math.PI / 2, 0);
                // Same displacement path as keys, click/script movement, and animation root motion.
                s.Hero.MoveBy(128, 0, s.Collision, s.Ground);
                Assert.InRange(s.Hero.X, x + 127.9f, x + 128.1f);
                Assert.Equal(high - drops[i], s.Hero.Z);
                s.Hero.MoveBy(-128, 0, s.Collision, s.Ground);
                Assert.InRange(s.Hero.X, x - 0.1f, x + 0.1f);
                Assert.Equal(high, s.Hero.Z);
            }
        }

        [Fact]
        public void HeroHeightRuleDoesNotChangeNpcStepPolicy()
        {
            Assert.Equal(int.MaxValue, new PlaySession().Hero.Params.StepUp);
            Assert.Equal(64, new PlayerMover().Params.StepUp);
        }
    }
}
