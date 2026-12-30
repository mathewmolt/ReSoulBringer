// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Model;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class RoofVisibilityTests
    {
        [Theory]
        [InlineData(1000, 0, false)]
        [InlineData(1000, 1, false)] // radius truncates to 1000
        [InlineData(1001, 0, true)]
        [InlineData(800, 800, true)]
        public void OutdoorCandidatePassUsesUnscaledHorizontalRadius(int x, int z, bool visible)
        {
            ObModel model = new ObModel();
            model.Vertices = new[] { new ObVertex { X = x, Y = 5000, Z = z } };
            Assert.Equal(visible, ObjectMeshBuilder.PlacementVisible(0, 1, model));
            Assert.False(ObjectMeshBuilder.PlacementVisible(2, 1, model));
            Assert.True(ObjectMeshBuilder.PlacementVisible(1, 1, model));
            Assert.True(ObjectMeshBuilder.PlacementVisible(5, 1, model));
            Assert.True(ObjectMeshBuilder.PlacementVisible(2, 5, model));
        }

        static void EnterMarket(PlaySession s)
        {
            s.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files, "market"), LevelObjects.Load(s.Files, "market", null), "MM_FRONT");
            s.Teleport(18500, 16500, 0); // outside the hut next to the inn
            Assert.Equal(0, s.CurrentRegion);
        }

        static void AssertRoof(PlaySession s)
        {
            ObjectPlacement roof = s.Objects.Placements.Find(p => p.X == 18688 && p.Y == 14848);
            Assert.NotNull(roof);
            Assert.Equal("hutr1", s.Objects.ModelName(roof.ModelIndex));
            Assert.Equal(1, roof.Region); // intentionally unlike the outdoor hero
            Assert.False(s.Doors.IsDoorPart[s.Objects.Placements.IndexOf(roof)]);
            // The candidate pass adds precisely this hut to the otherwise region-filtered outdoor mesh.
            bool[] skip = (bool[])s.Doors.IsDoorPart.Clone();
            skip[s.Objects.Placements.IndexOf(roof)] = true;
            ObjectMesh withoutRoof = ObjectMeshBuilder.Build(s.Level, s.Objects, s.Models, 0, skip);
            ObjectMesh withRoof = s.BuildStaticObjects(0);
            Assert.Equal(withoutRoof.Placed + 1, withRoof.Placed);
            Assert.Equal(48, withRoof.OneSided.TriangleCount() + withRoof.TwoSided.TriangleCount()
                - withoutRoof.OneSided.TriangleCount() - withoutRoof.TwoSided.TriangleCount());
            Assert.True(ObjectMeshBuilder.PlacementVisible(s.CurrentRegion, (byte)roof.Region, s.Models.Get("hutr1")));
        }

        [LibraryDataFact]
        public void HutRoofIsPresentBeforeAndAfterPubIntroAndSaveLoad()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("market", out scripts);
            EnterMarket(s);
            AssertRoof(s);
            s.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files, "market1"), LevelObjects.Load(s.Files, "market1", null), "PB_FRONT");
            PersonControlTests.Play(s, scripts, 120);
            Assert.Contains("vig: PubIntro (market1.s)", scripts.Engine.Log);
            PersonControlTests.Play(s, scripts, 20000, 0, true);
            Assert.False(scripts.Engine.Busy());
            Assert.False(scripts.Widescreen);
            Assert.False(s.Hero.Params.NoClip);
            EnterMarket(s);
            AssertRoof(s);

            // Serialize through the actual original save format, then take the host's LoadWorld/EnterLevel path.
            s.SyncWorld();
            SaveGameFiles save = SaveGameFiles.ReadDirectory(SaveFormatTests.SampleDirs()[0]);
            OriginalSave.Apply(s.World, save, null);
            OriginalSave.SetCameraFocus(save.Main, s.World.X, s.World.Y);
            WorldState loaded = WorldState.NewGame(s.Files);
            OriginalSave.Load(SaveGameFiles.Read(save.Main.Write(), save.Script.Write(), save.Ai), s.Items, loaded);
            s.LoadWorld(loaded);
            s.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files, s.PendingLevel), LevelObjects.Load(s.Files, s.PendingLevel, null), s.PendingPoint);
            Assert.Equal(0, s.CurrentRegion);
            AssertRoof(s);
        }
    }
}
