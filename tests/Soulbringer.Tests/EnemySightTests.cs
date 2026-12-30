// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Formats.Map;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // The persons' sight (person-control.md C): which terrain blocks the view (game 0x58f810, ai 0x1005a010) and
    // the fight that follows it.
    public class EnemySightTests
    {
        // A 12 x 12 map with one whole-cell block at cell (5, 5), world 1280..1536 on both axes.
        static SightMap OneBlock(short height, bool flagged, bool invisible)
        {
            MapFile map = new MapFile();
            map.Width = 12;
            map.Height = 12;
            map.Cells = new MapCell[144];
            int at = 12 * 5 + 5;
            for (int i = 0; i < map.Cells.Length; i++)
                map.Cells[i] = new MapCell();
            map.Cells[at].FeatureMask = 1;
            MapCellFeature f = new MapCellFeature();
            f.Shape = FeatureShape.WholeCellBlock;
            f.VertexHeight[0] = height;
            byte[] hcoll = new byte[144], invis = new byte[144 * 4];
            hcoll[0] = 1;                       // water: blocks walking only
            if (flagged) hcoll[at] = 1;
            if (invisible) invis[at * 4] = 1;
            return SightMap.Build(map, new[] { f }, hcoll, invis);
        }

        [Fact]
        public void OnlyHighTerrainBlocksTheView()
        {
            Assert.Equal(1, OneBlock(350, false, false).RectCount);
            Assert.Equal(0, OneBlock(349, false, false).RectCount);
            Assert.Equal(0, OneBlock(350, true, false).RectCount);    // hand-flagged: open
            Assert.Equal(0, OneBlock(350, false, true).RectCount);    // an invisible wall
        }

        [Fact]
        public void TheViewKeepsClearOfABlock()
        {
            SightMap s = OneBlock(400, false, false);
            Assert.False(s.Clear(800, 1400, 2000, 1400));             // through it
            Assert.False(s.Clear(2000, 1400, 800, 1400));
            Assert.False(s.Clear(800, 1280 - 60, 2000, 1280 - 60));   // within 67 of its edge
            Assert.True(s.Clear(800, 1280 - 70, 2000, 1280 - 70));    // 67 clear of its edge
            Assert.True(s.Clear(800, 1400, 1200, 1400));              // ends before it
            Assert.True(s.Clear(1280 - 33, 1300, 600, 1300));         // an end hugging the wall is still seen
            Assert.False(s.Clear(1280 - 33, 1400, 2000, 1400));       // but not through it
        }

        // A hostile brigand on open ground at (3000, 3000) facing +y, the hero far away.
        static Fighter Brigand(out PlaySession s, out ScriptWorld scripts)
        {
            s = PersonControlTests.Enter("eriv", out scripts);
            PersonControlTests.Settle(s, scripts);
            s.Combat.Npcs.Clear();
            s.Collision = new CollisionWorld();
            s.Sight = new SightMap();
            s.Ground = null;
            Fighter f = s.Combat.Spawn("TEST_BRIGAND", s.Combat.FindProfile("Mbrigand_Wuss"), 3000, 3000, 0);
            f.Ai = FighterAi.Wander;
            f.Hostile = true;
            Put(s, 3000, 9000);
            return f;
        }

        static void Put(PlaySession s, float x, float y)
        {
            s.Hero.X = x;
            s.Hero.Y = y;
        }

        static void Think(PlaySession s, ScriptWorld scripts, float seconds)
        {
            for (int i = 0; i < (int)(seconds * 60); i++)
            {
                s.Combat.Think(1.0f / 60);
                scripts.Tick(1.0f / 60, 1.0f / 60);
            }
        }

        [GameDataFact]
        public void AnEnemyNoticesTheHeroAheadOrClose()
        {
            PlaySession s;
            ScriptWorld scripts;
            Fighter f = Brigand(out s, out scripts);
            foreach (float y in new[] { 3000.0f + 2100, 3000.0f - 1100 })   // too far ahead; behind it
            {
                Put(s, 3000, y);
                Think(s, scripts, 0.1f);
                Assert.Equal(FighterAi.Wander, f.Ai);
            }
            Put(s, 3000, 3000 + 1900);
            Think(s, scripts, 0.1f);
            Assert.Equal(FighterAi.Attack, f.Ai);
            f = Brigand(out s, out scripts);
            Put(s, 3000, 3000 - 900);
            Think(s, scripts, 0.1f);
            Assert.Equal(FighterAi.Attack, f.Ai);
        }

        [GameDataFact]
        public void AnEnemyDoesNotNoticeTheHeroThroughATerrainBlock()
        {
            PlaySession s;
            ScriptWorld scripts;
            Fighter f = Brigand(out s, out scripts);
            s.Sight.Add(11, 13, new[] { 2816, 3328, 3071, 3583 });
            Put(s, 3000, 3900);
            Think(s, scripts, 0.5f);
            Assert.Equal(FighterAi.Wander, f.Ai);
            s.Sight = new SightMap();
            Think(s, scripts, 0.1f);
            Assert.Equal(FighterAi.Attack, f.Ai);
        }

        [GameDataFact]
        public void AnEnemyStopsFifteenSecondsAfterLosingTheHero()
        {
            PlaySession s;
            ScriptWorld scripts;
            Fighter f = Brigand(out s, out scripts);
            Put(s, 3000, 4000);
            Think(s, scripts, 0.1f);
            Assert.Equal(FighterAi.Attack, f.Ai);
            Put(s, 3000, 60000);
            Think(s, scripts, 14);
            Assert.Equal(FighterAi.Attack, f.Ai);
            Assert.True(f.Mover.Y > 3500, "it follows while it remembers");
            Think(s, scripts, 1.5f);
            Assert.Equal(FighterAi.Wander, f.Ai);
            float y = f.Mover.Y;
            Think(s, scripts, 3);
            Assert.InRange(f.Mover.Y, y - 100, y + 100);   // it stands where it lost him
            Assert.Equal(FighterAi.Wander, f.Ai);
        }

        [GameDataFact]
        public void AStruckPersonKnowsWhereTheHeroIs()
        {
            PlaySession s;
            ScriptWorld scripts;
            Fighter f = Brigand(out s, out scripts);
            Put(s, 3000, 3000 - 1500);   // behind it, a shot's range away
            Think(s, scripts, 0.1f);
            Assert.Equal(FighterAi.Wander, f.Ai);
            s.Combat.Damage(f, 1, s.Combat.Hero, new Soulbringer.Maths.Vec3());
            Think(s, scripts, 0.1f);
            Assert.Equal(FighterAi.Attack, f.Ai);
        }
    }
}
