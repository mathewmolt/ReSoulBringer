// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class CompassTests
    {
        static readonly Vec3 Look = new Vec3(512, 512, 0);
        static readonly Vec3 Eye = new Vec3(512, 768, 100);

        static LevelTerrain Level()
        {
            LevelTerrain l = new LevelTerrain();
            l.Map = new MapFile();
            l.Map.Width = l.Map.Height = 8;
            l.Map.Cells = new MapCell[64];
            for (int i = 0; i < 64; i++) l.Map.Cells[i] = new MapCell();
            l.Rom = new RomFile();
            return l;
        }

        static PointRecord Point(string name, int x, int y, int w = 32, int h = 32)
        {
            PointRecord p = new PointRecord();
            p.Name = name; p.X = x; p.Y = y; p.W = w; p.H = h;
            return p;
        }

        [Fact]
        public void TerrainReaderKeepsAuthoredCompassNorthAndDropsRuntimeBits()
        {
            byte[] bytes = new byte[MapFile.CellSize];
            SaveBytes.SetInt(bytes, 0x34, unchecked((int)0xfffffffe));
            HedFile hed = new HedFile(); hed.Version = 2; hed.Width = 1; hed.Height = 1;
            MapFile map = MapFile.Read(bytes, hed);
            Assert.Equal(6u, map.At(0, 0).RegionFlags);
        }

        [Fact]
        public void HudCompassDiscPlaysTheOriginalClickSound()
        {
            UiFlow flow = new UiFlow(); flow.Hud.Compass = new Compass();
            int sound = -1;
            flow.InventorySound = delegate(int id) { sound = id; };
            UiInput input = new UiInput(); input.PointerX = 53; input.PointerY = 442; input.Click = true;
            flow.Update(input);
            Assert.Equal(HudCommand.Compass, flow.LastHudCommand);
            Assert.Equal(0x1cd, sound);
        }

        [Fact]
        public void ScriptCommandsBindAndDestructionRebuildsMarkers()
        {
            Soulbringer.Play.PlaySession play = new Soulbringer.Play.PlaySession(); play.Level = Level();
            play.Level.Points.Add(Point("EXIT", 100, 200));
            Soulbringer.Scripting.ScriptWorld scripts = new Soulbringer.Scripting.ScriptWorld(play);
            scripts.Engine.ExecuteNow("HexCompass EXIT");
            Assert.Single(play.World.Compass.Names);
            play.World.Compass.EnterLevel(play.Level);
            Assert.Single(play.World.Compass.Markers);
            scripts.Engine.ExecuteNow("DestroyHexCompass EXIT");
            Assert.Empty(play.World.Compass.Names); Assert.Empty(play.World.Compass.Markers);
            Assert.Null(scripts.Engine.Commands.Find("HexCompass", 3));
        }

        [Fact]
        public void VisualCadenceDoesNotDependOnRenderFrameRate()
        {
            Compass a = new Compass(), b = new Compass();
            a.Flags = b.Flags = 0x84;
            a.Angle = b.Angle = 1;
            a.HexAngle = b.HexAngle = 0.5f;
            LevelTerrain l = Level();
            for (int i = 0; i < 60; i++) a.Update(1.0f / 60, l, Look, Eye, Look);
            for (int i = 0; i < 20; i++) b.Update(1.0f / 20, l, Look, Eye, Look);
            Assert.Equal(a.Angle, b.Angle); Assert.Equal(a.Velocity, b.Velocity);
            Assert.Equal(a.HexAngle, b.HexAngle);
        }

        [Fact]
        public void HeadingUsesCameraAndCellNorth()
        {
            Assert.Equal(0, Compass.Heading(Eye, Look, 0), 6);
            Assert.Equal(Compass.Turn - Math.PI / 2, Compass.Heading(new Vec3(768, 512, 0), Look, 0), 6);
            Assert.Equal(Compass.Turn - Math.PI, Compass.Heading(new Vec3(512, 256, 0), Look, 0), 6);
            Assert.Equal(Math.PI / 2, Compass.Heading(new Vec3(256, 512, 0), Look, 0), 6);
            for (int north = 1; north < 4; north++)
                Assert.Equal(Compass.Turn - north * Compass.Pi / 2, Compass.Heading(Eye, Look, north), 6);
            Assert.Equal(-0.2, Compass.Error(Compass.Turn - 0.2), 6);
            Assert.Equal(0.2, Compass.Error(-Compass.Turn + 0.2), 6);
        }

        [Fact]
        public void HexBearingUsesLookAtPointAndCameraDirection()
        {
            Assert.Equal(Compass.Pi, Compass.Bearing(Eye, Look, 512, 1024), 6);
            Assert.Equal(Compass.Pi + Math.PI / 2, Compass.Bearing(Eye, Look, 1024, 512), 6);
            Vec3 eastEye = new Vec3(768, 512, 0);
            Assert.Equal(Compass.Pi, Compass.Bearing(eastEye, Look, 1024, 512), 6);
        }

        [Fact]
        public void SelectionUsesRegionIntegerCornerDistanceAndFirstTie()
        {
            LevelTerrain l = Level();
            PointRecord nearest = Point("hex_stone_a", 600, 512, 800, 32);
            PointRecord smallerCentreDistance = Point("HEX_STONEb", 700, 512);
            PointRecord wrongRegion = Point("HEX_STONEc", 511, 511);
            l.Rom.Region[2 * 8 + 2] = 1;  // excludes wrongRegion, whose centre falls here
            // Large candidate's centre is in col 3, whereas its corner is closest to camera B.
            List<PointRecord> list = new List<PointRecord>();
            list.Add(wrongRegion); list.Add(nearest); list.Add(smallerCentreDistance);
            // The smaller candidate's centre is in region 1 too; region 0 selects the large one.
            Assert.Same(nearest, Compass.SelectTarget(list, l, Look, 0));
            l.Rom.Region[2 * 8 + 2] = 0;
            list.Clear();
            PointRecord a = Point("HEX_STONEa", 600, 512);
            PointRecord b = Point("HEX_STONEb", 600, 513); // distances truncate to 88
            list.Add(b); list.Add(a);
            Assert.Same(b, Compass.SelectTarget(list, l, Look, 0));
            Assert.Null(Compass.SelectTarget(list, l, Look, 2));
            list.Insert(0, Point("ordinary_quest_target", 512, 512));
            Assert.Same(b, Compass.SelectTarget(list, l, Look, 0));
        }

        [Fact]
        public void RegistrationIsUniqueAndMarkersAppearOnEntryWithOriginalOffset()
        {
            LevelTerrain l = Level();
            l.Points.Add(Point("EXIT", 100, 200, 65, 97));
            l.Points.Add(Point("HEX_STONE_native", 1500, 1500));
            Compass c = new Compass();
            Assert.True(c.Add("EXIT")); Assert.False(c.Add("exit"));
            Assert.Empty(c.Markers);
            c.EnterLevel(l);
            Assert.Equal(2, c.Markers.Count);
            PointRecord m = c.Markers[1];
            Assert.Equal(132, m.X); Assert.Equal(248, m.Y);
            Assert.Equal(32, m.W); Assert.Equal(32, m.H);
            c.Step(0, 0, 23600, l, 0, Eye, Look);
            Assert.Equal(148, c.TargetX); Assert.Equal(264, c.TargetY);
            c.Remove("exit", l);
            Assert.Empty(c.Markers); // destruction also deletes the native HEX_STONE records
        }

        [Fact]
        public void GeneratedMarkersUseRemainingRectangleCapacityAndStartAtA()
        {
            LevelTerrain l = Level();
            for (int i = 0; i < 254; i++) l.Points.Add(Point("point" + i, 100, 200));
            l.Points.Add(Point("HEX_STONE", 600, 600));
            Compass c = new Compass(); c.Add("point0"); c.Add("point1"); c.EnterLevel(l);
            Assert.Equal(2, c.Markers.Count);  // one native, one generated: total table now 256
            Assert.Equal("HEX_STONEa", c.Markers[1].Name);
            c.Remove("point1", l);
            Assert.Single(c.Markers);
            Assert.Equal("HEX_STONEa", c.Markers[0].Name);
        }

        [Theory]
        [InlineData(1, 0.01, 0.0099)]
        [InlineData(2, 0.01, 0.0097)]
        [InlineData(4, 0.392657475, 0.0392657475)]
        public void OriginalSpringGainClampAndDamping(int flags, double angle, double velocity)
        {
            Compass c = new Compass(); c.Flags = flags;
            c.Step(1, 0, 0, Level(), 0, Eye, Look);
            Assert.Equal(angle, c.Angle, 6); Assert.Equal(velocity, c.Velocity, 6);
            c.Jammed = true;
            c.Step(2, 0, 0, Level(), 0, Eye, Look);
            Assert.Equal(angle, c.Angle, 6); Assert.Equal(0, c.Velocity);
            c.Click(32767); Assert.False(c.Jammed);
            c.Click(0); Assert.False(c.Jammed);
        }

        [Fact]
        public void NoTargetSpinsDisabledResetsAndTrackingRetainsVelocity()
        {
            Compass c = new Compass(); c.Flags = 0x80;
            c.Step(0, 0, 0, Level(), 0, Eye, Look);
            Assert.Equal(0.01, c.HexAngle, 6);
            c.HexVelocity = 0.123f; c.Flags = 0;
            c.Step(0, 0, 0, Level(), 0, Eye, Look);
            Assert.Equal(0, c.HexAngle); Assert.Equal(0.123f, c.HexVelocity);
            c.Flags = 0x80; c.TargetRegion = 0; c.TargetX = 512; c.TargetY = 1024;
            c.Step(0, 0, 0, Level(), 0, Eye, Look);
            Assert.Equal(0.123 + 0.01 * Compass.Pi, c.HexAngle, 6);
        }

        [Fact]
        public void BestCarriedCompassWinsIncludingInsideBags()
        {
            Inventory inv = new Inventory();
            Item bag = new Item(); bag.Def = new ItemDef(); bag.Def.Name = "bag";
            bag.Contents = new List<Item>(); inv.Backpack[0] = bag;
            foreach (string name in new string[] { "cpass", "hcpass", "cpassgood", "cpassexcel" })
            {
                Item it = new Item(); it.Def = new ItemDef(); it.Def.Name = name;
                bag.Contents.Add(it);
            }
            Compass c = new Compass(); c.Refresh(inv);
            Assert.Equal(0x84, c.Flags);
            bag.Contents.RemoveAt(3); c.Refresh(inv); Assert.Equal(0x82, c.Flags);
            bag.Contents.RemoveAt(2); c.Refresh(inv); Assert.Equal(0x81, c.Flags);
            bag.Contents.Clear(); c.Refresh(inv); Assert.Equal(0, c.Flags);
        }

        [Fact]
        public void BothNeedlesUseOriginalAtlasAndScreenRotation()
        {
            Compass c = new Compass(); c.Flags = 0x84; c.Angle = 1; c.HexAngle = 2;
            UiDrawList list = new UiDrawList(); c.Build(list);
            Assert.Equal(2, list.Cmds.Count);
            Assert.Equal("map/tpage89", list.Cmds[0].Image);
            Assert.Equal(12, list.Cmds[0].U); Assert.Equal(77, list.Cmds[1].U);
            Assert.Equal(-1, list.Cmds[0].Angle); Assert.Equal(-2, list.Cmds[1].Angle);
        }

        [Fact]
        public void CompassSaveListRoundTripsAndPreservesSurroundingBytes()
        {
            SaveWriter w = new SaveWriter();
            w.Tag("prefix\\0"); w.Tag("HEXCOMPLIST_START\0"); w.Int32(0); w.Tag("HEXCOMPLIST_END\0"); w.Tag("suffix\\0");
            SaveScriptFile f = new SaveScriptFile(); f.Tail = w.ToArray();
            byte[] empty = f.Tail;
            f.SetCompassNames(new List<string> { "EXIT", "a_quest_point" });
            Assert.Equal(new string[] { "EXIT", "a_quest_point" }, f.CompassNames());
            f.SetCompassNames(new List<string>());
            Assert.Equal(empty, f.Tail);
        }
    }
}
