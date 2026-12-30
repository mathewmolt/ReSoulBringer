// SPDX-License-Identifier: GPL-3.0-or-later
using System.IO;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Text;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class OriginalBugFixTests
    {
        [Fact]
        public void OB006ApBoltGetsSiblingBoltSpriteOnlyAtRender()
        {
            MissileSpec ap = RangedMissiles.Find(227);
            // Fixes off: the original data stays unwritten (invisible head).
            Assert.Equal(0, ap.Head.Width);
            Soulbringer.Fx.ParticleDefinition head = OriginalBugFixes.MissileHead(ap);
            Assert.Equal(88, head.Page);
            Assert.Equal(0x30, head.U);
            Assert.Equal(0xa0, head.V);
            Assert.Equal(48, head.Width);
            Assert.True(head.Oriented);
            // Same u as ap_arrow on the arrow row; other bolts keep their own heads.
            Assert.Equal(RangedMissiles.Find(222).Head.U, head.U);
            Assert.Equal(RangedMissiles.Find(225).Head.V, head.V);
            foreach (MissileSpec s in RangedMissiles.All)
                if (s.Action != 227) Assert.Same(s.Head, OriginalBugFixes.MissileHead(s));
            Assert.Null(OriginalBugFixes.MissileHead(null));
        }

        [Theory]
        [InlineData("Rcitizen_ElsbethBody", "DR_ELSBTH_BODY", "DR_ELSBETH_BODY")]
        [InlineData("OtherProfile", "DR_ELSBTH_BODY", "DR_ELSBTH_BODY")]
        [InlineData("Rcitizen_ElsbethBody", "CUSTOM_REACTION", "CUSTOM_REACTION")]
        [InlineData("Rcitizen_ElsbethBody", null, null)]
        public void OB004ChangesOnlyTheShippedProfileReaction(string name, string reaction, string expected)
        {
            CharacterProfile profile = new CharacterProfile { Name = name, DeadReaction = reaction };
            OriginalBugFixes.CharacterReaction(profile);
            Assert.Equal(expected, profile.DeadReaction);
            OriginalBugFixes.CharacterReaction(profile);
            Assert.Equal(expected, profile.DeadReaction);
        }

        [GameDataFact]
        public void OB004RuntimeLoadLeavesShippedCinfoBytesAndRawReactionUnchanged()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            byte[] before = fs.ReadAllBytes("data/cinfo.dat");
            LevelTerrain level = LevelLoader.Load(fs, "ravint1");
            PlaySession session = PlaySession.Start(fs, level, LevelObjects.Load(fs, "ravint1", null));
            Assert.Equal("DR_ELSBETH_BODY", session.Combat.ProfileOfPerson("ELSBETH_BODY").DeadReaction);
            CharacterProfile raw = CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat"))
                .Find(p => p.Name == "Rcitizen_ElsbethBody");
            Assert.NotNull(raw);
            Assert.Equal("DR_ELSBTH_BODY", raw.DeadReaction);
            Assert.Equal(before, fs.ReadAllBytes("data/cinfo.dat"));
        }

        [GameDataFact]
        public void OB004LoadingRuntimeProfilesDoesNotChangeSaveBytes()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var samples = SaveFormatTests.SampleDirs();
            Assert.NotEmpty(samples);
            byte[] main = File.ReadAllBytes(Path.Combine(samples[0], SaveGameFiles.MainName));
            byte[] script = File.ReadAllBytes(Path.Combine(samples[0], SaveGameFiles.ScriptName));
            byte[] ai = File.ReadAllBytes(Path.Combine(samples[0], SaveGameFiles.AiName));
            var level = LevelLoader.Load(fs, "ravint1");
            PlaySession session = PlaySession.Start(fs, level, LevelObjects.Load(fs, "ravint1", null));
            WorldState world = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.Read(main, script, ai), session.Items, world);
            session.LoadWorld(world);
            // Reloading runtime profiles applies OB-004 without creating a saved override.
            session.Combat = CombatSystem.Create(session, fs);
            Assert.Equal("DR_ELSBETH_BODY", session.Combat.ProfileOfPerson("ELSBETH_BODY").DeadReaction);
            var output = SaveGameFiles.Read(main, script, ai);
            OriginalSave.Apply(world, output, null);
            Assert.Equal(main, output.Main.Write());
            Assert.Equal(script, output.Script.Write());
            Assert.Equal(ai, output.Ai);
        }

        [Fact]
        public void OB001ChangesExactlyEightRuntimeBytesWithoutChangingAssetSerialization()
        {
            LevelTerrain level = new LevelTerrain { Directory = "stemple",
                Map = new MapFile { Width = 256, Height = 128, Cells = new MapCell[256 * 128] } };
            for (int i = 0; i < level.Map.Cells.Length; i++) level.Map.Cells[i] = new MapCell();
            LevelObjects objects = new LevelObjects { Hcoll = new byte[65536] };
            for (int i = 0; i < objects.Hcoll.Length; i++) objects.Hcoll[i] = 1;
            string before = objects.ToJson();
            byte[] patched = OriginalBugFixes.CollisionHcoll(level, objects);
            for (int i = 0; i < patched.Length; i++)
            {
                int x = i % 256, y = i / 256;
                bool fixedCell = x == 43 && ((y >= 28 && y <= 31) || (y >= 40 && y <= 43));
                Assert.Equal(fixedCell ? (byte)0 : (byte)1, patched[i]);
            }
            Assert.Equal(before, objects.ToJson());
            Assert.Equal(patched, OriginalBugFixes.CollisionHcoll(level, objects));
            level.Map.At(43, 28).FeatureMask = 1;
            Assert.Equal(1, OriginalBugFixes.CollisionHcoll(level, objects)[28 * 256 + 43]);
            level.Directory = "market";
            Assert.Same(objects.Hcoll, OriginalBugFixes.CollisionHcoll(level, objects));
            Assert.Null(OriginalBugFixes.CollisionHcoll(level, null));
        }

        [GameDataFact]
        public void OB001HeroWalksThroughBothFloorStripsAfterEveryLevelEntry()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "stemple");
            LevelObjects objects = LevelObjects.Load(fs, "stemple", null);
            string before = objects.ToJson();
            PlaySession session = PlaySession.Start(fs, level, objects);
            for (int entry = 0; entry < 2; entry++)
            {
                if (entry != 0) session.EnterLevel(level, objects, null);
                foreach (int row in new[] { 28, 40 })
                {
                    PlayerMover hero = session.Hero;
                    hero.X = 11136; hero.Y = row * 256 + 64; hero.Z = 1024;
                    for (int step = 0; step < 56; step++)
                        hero.MoveBy(0, 16, session.Collision, session.Ground);
                    Assert.Equal(11136, hero.X);
                    Assert.Equal(row * 256 + 960, hero.Y);
                    Assert.Equal(1024, hero.Z);
                    // Walk into the visible pew, which must still stop the hero.
                    hero.MoveBy(512, 0, session.Collision, session.Ground);
                    Assert.True(hero.X < 11392);
                }
            }
            Assert.Equal(before, objects.ToJson());
        }
    }
}
