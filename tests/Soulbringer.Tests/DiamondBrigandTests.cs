// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class DiamondBrigandTests
    {
        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            return PlaySession.Start(fs, LevelLoader.Load(fs, "diamond"), LevelObjects.Load(fs, "diamond", null));
        }

        static string PersonAt(string point)
        {
            string name = point.Substring(1).Replace("_START", "");
            if (name.EndsWith("A", StringComparison.Ordinal) || name.EndsWith("B", StringComparison.Ordinal))
                name = name.Substring(0, name.Length - 1);
            return name == "DI_BRIG_20" ? "DI_BRIG_00" : name;
        }

        // Shipped spos.dat / diamond.s: original PlaceC uses integer rectangle centres,
        // not a stored Z. Original 0x692460 chooses the feature shape or ground triangle.
        [GameDataFact]
        public void EveryDiamondBrigandPointIsOnTheOriginalFloorInRawAndImportedTerrain()
        {
            PlaySession s = Session();
            LevelTerrain raw = LevelTerrain.Load((GameFileSystem)s.Files, "diamond", null);
            int count = 0;
            foreach (PointRecord p in raw.Points)
            {
                if (!p.Name.StartsWith("pDI_BRIG", StringComparison.Ordinal)) continue;
                int x = p.X + p.W / 2, y = p.Y + p.H / 2;
                int expected = 592;
                switch (p.Name)
                {
                    case "pDI_BRIG_02_START": expected = 628; break;
                    case "pDI_BRIG_03_START": expected = 569; break;
                    case "pDI_BRIGB_8": expected = 595; break;
                    case "pDI_BRIGB_10B": expected = 615; break;
                }
                Assert.Equal(expected, TerrainHeight.HeightAt(raw.Map, raw.Features, x, y));
                Assert.Equal(expected, s.Ground.GroundHeight(x, y));
                Assert.False(s.Collision.MovementOverlaps(x, y, 50));
                Fighter f = s.PlacePerson(PersonAt(p.Name), x, y, p.Angle);
                Assert.NotNull(f);
                Assert.Equal(expected, f.Mover.Z);
                count++;
            }
            Assert.Equal(37, count);
        }

        [GameDataFact]
        public void EveryDiamondBrigandCanApproachTheHeroFromItsStart()
        {
            PlaySession s = Session();
            int count = 0;
            foreach (PointRecord p in s.Level.Points)
            {
                if (!p.Name.StartsWith("pDI_BRIG", StringComparison.Ordinal)) continue;
                float x = p.X + p.W / 2, y = p.Y + p.H / 2;
                s.Combat.Npcs.Clear();
                Fighter f = s.PlacePerson(PersonAt(p.Name), x, y, p.Angle);
                // A nearby reachable hero position; some starts require going around mine walls.
                bool found = false;
                for (int a = 0; a < 16 && !found; a++)
                {
                    float gx = x + 1200 * (float)Math.Sin(a * Math.PI / 8);
                    float gy = y + 1200 * (float)Math.Cos(a * Math.PI / 8);
                    if (s.Collision.MovementOverlaps(gx, gy, 50)) continue;
                    var path = PathPlanner.Plan(s.Collision, x, y, gx, gy, f.Mover.Params.Radius);
                    if (path == null) continue;
                    s.Hero.X = gx; s.Hero.Y = gy; s.Hero.Z = s.Ground.GroundHeight(gx, gy);
                    found = true;
                }
                Assert.True(found, p.Name);
                f.Ai = FighterAi.Attack;
                f.Hostile = true;
                Soulbringer.Scripting.ScriptWorld.ActorOf(f).SightGiven = Soulbringer.Scripting.ScriptWorld.GivenSightSeconds;
                for (int i = 0; i < 600 && CombatSystem.Distance(f, s.Combat.Hero) > 700; i++)
                    s.Combat.Think(1f / 60);
                Assert.True(CombatSystem.Distance(f, s.Combat.Hero) < 700, p.Name);
                Assert.Equal(s.Ground.GroundHeight(f.Mover.X, f.Mover.Y), f.Mover.Z);
                Assert.False(s.Collision.MovementOverlaps(f.Mover.X, f.Mover.Y, f.Mover.Params.Radius - 1));
                count++;
            }
            Assert.Equal(37, count);
        }

        [GameDataFact]
        public void HumanoidPursuitGoesAroundAWallInsteadOfPushingIntoIt()
        {
            PlaySession s = Session();
            s.Collision = new CollisionWorld();
            s.Collision.AddPolygon(new float[] { 1500, 500, 1600, 500, 1600, 1500, 1500, 1500 });
            s.Ground = null;
            s.Hero.X = 2200; s.Hero.Y = 1000;
            Fighter f = s.PlacePerson("DI_BRIG_01", 1000, 1000, (float)Math.PI / 2);
            f.Ai = FighterAi.Attack;
            f.Hostile = true;
            for (int i = 0; i < 900 && CombatSystem.Distance(f, s.Combat.Hero) > 600; i++)
                s.Combat.Think(1f / 60);
            Assert.True(f.Mover.X > 1600);
            Assert.True(CombatSystem.Distance(f, s.Combat.Hero) < 600);
        }

        [GameDataFact]
        public void NpcCanCrossAnOpenRaisedPlatformWithoutARebuildHeightCap()
        {
            PlaySession s = Session();
            MapFile map = new MapFile { Width = 10, Height = 10, Cells = new MapCell[100] };
            byte[] hcoll = new byte[100];
            for (int i = 0; i < map.Cells.Length; i++)
            {
                map.Cells[i] = new MapCell { FeatureMask = (byte)(i % 10 == 4 ? 1 : 0) };
                // hcoll deliberately opens the feature, even though shape 0 normally blocks.
                if (i % 10 == 4) hcoll[i] = 1;
            }
            MapCellFeature feature = new MapCellFeature { Shape = FeatureShape.WholeCellBlock };
            feature.VertexHeight[0] = 600;
            LevelTerrain level = new LevelTerrain { Map = map, Features = new[] { feature } };
            s.Ground = new LevelGround(level);
            s.Collision = new CollisionWorld();
            s.Collision.AddTerrainCells(map, level.Features, hcoll, null);
            Fighter f = s.PlacePerson("DI_BRIG_01", 1000, 1000, 0);
            f.Mover.MoveBy(100, 0, s.Collision, s.Ground);
            Assert.Equal(1100, f.Mover.X);
            Assert.Equal(600, f.Mover.Z);
            f.Mover.MoveBy(-100, 0, s.Collision, s.Ground);
            Assert.Equal(0, f.Mover.Z);
        }
    }
}
