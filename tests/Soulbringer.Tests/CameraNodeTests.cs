// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class CameraNodeTests
    {
        [Fact]
        public void ParsesCamDatLines()
        {
            List<CameraNode> nodes = CameraNode.Parse("17631,4857,591,19864,4473,340,jetty\r\nbad line\n16347,5576,1990,19773,4244,340,far\n");
            Assert.Equal(2, nodes.Count);
            CameraNode jetty = CameraNode.Find(nodes, "JETTY");
            Assert.NotNull(jetty);
            Assert.Equal(17631, jetty.EyeX);
            Assert.Equal(340, jetty.TargetZ);
            Assert.Equal("far", nodes[1].Name);
            Assert.Null(CameraNode.Find(nodes, "missing"));
        }

        [GameDataFact]
        public void EasternRiverHasTheJettyShot()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "eriv", null);
            Assert.Equal(19, level.CameraNodes.Count);
            CameraNode jetty = CameraNode.Find(level.CameraNodes, "jetty");
            Assert.Equal(19864, jetty.TargetX);
        }
    }
}
