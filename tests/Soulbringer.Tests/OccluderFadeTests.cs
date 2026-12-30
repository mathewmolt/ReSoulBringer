// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Camera;
using Soulbringer.Formats.Map;
using Soulbringer.Interaction;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-036 occluder fade (docs/mechanics/camera.md B6).
    public class OccluderFadeTests
    {
        static OccluderFade.Box B(int id, float x0, float y0, float z0, float x1, float y1, float z1)
        {
            return new OccluderFade.Box { Id = id, MinX = x0, MinY = y0, MinZ = z0, MaxX = x1, MaxY = y1, MaxZ = z1 };
        }

        // Eye 2048 south of the hero and 1000 up (yaw 0); the hero at (5000, 5000, 0).
        static readonly Vec3 Eye = new Vec3(5000, 7048, 1000);
        static readonly Vec3 Hero = new Vec3(5000, 5000, 0);

        [Fact]
        public void SegmentHitSelection()
        {
            OccluderFade f = new OccluderFade();
            f.SetBoxes(new[]
            {
                B(1, 4900, 5900, 0, 5100, 6000, 600),     // a wall straddling the line of sight
                B(2, 5060, 5700, 0, 5300, 5800, 600),     // 60 off the line, within the 96 radius
                B(3, 5300, 5900, 0, 5400, 6000, 600),     // 300 off the line: not hit
                B(4, 4900, 5900, 400, 5100, 6000, 900),   // overhead (an arch span above the hero's head) across the line: hit
                B(5, 4800, 4800, -50, 5200, 5200, 30),    // the floor the hero stands on: not faded
                B(-7, 4900, 5300, 0, 5100, 5400, 300),    // a feature cell between: hit
            });
            List<int> hits = new List<int>();
            f.SegmentHits(Eye, new Vec3(Hero.X, Hero.Y, 120), OccluderFade.Radius, Hero.Z, hits);
            hits.Sort();
            Assert.Equal(new[] { -7, 1, 2, 4 }, hits.ToArray());
        }

        [Fact]
        public void BoundsComeFromTaggedVerticesOnlyAndLowFeaturesAreDropped()
        {
            TerrainMesh m = new TerrainMesh();
            void V(int id, float x, float y, float z) { m.Triangles[3].Add(new TerrainVertex { Position = new Vec3(x, y, z), Occluder = id }); }
            V(0, 0, 0, 0); V(0, 1, 1, 1); V(0, 2, 2, 2);                       // ground: never an occluder
            V(5, 10, 20, 0); V(5, 30, 40, 500); V(5, 15, 25, 100);            // placement 4
            V(-2, 0, 0, 0); V(-2, 256, 0, 60); V(-2, 0, 256, 60);             // a kerb 60 high: dropped
            OccluderFade f = new OccluderFade();
            f.SetGeometry(m);
            Assert.Single(f.Boxes);
            Assert.Equal(OccluderFade.PlacementId(4), f.Boxes[0].Id);
            Assert.Equal(10, f.Boxes[0].MinX); Assert.Equal(40, f.Boxes[0].MaxY); Assert.Equal(500, f.Boxes[0].MaxZ);
        }

        [Fact]
        public void FadeEasesOutQuicklyAndBackSlowly()
        {
            // one TauOut towards 0.25: 1 - 0.75 (1 - 1/e)
            Assert.Equal(1 - 0.75f * (1 - 0.36787944f), OccluderFade.Ease(1, OccluderFade.OccluderAlpha, OccluderFade.TauOut), 4);
            Assert.Equal(0.25f + 0.75f * (1 - 0.36787944f), OccluderFade.Ease(0.25f, 1, OccluderFade.TauIn), 4);

            OccluderFade f = new OccluderFade();
            f.SetBoxes(new[] { B(1, 4900, 5900, 0, 5100, 6000, 600) });
            float dt = 1 / 60f;
            f.Tick(dt, Eye, Hero);
            Assert.True(f.Alpha(1) < 1);
            Assert.True(f.IsFaded(1));
            for (int i = 0; i < 60; i++) f.Tick(dt, Eye, Hero);
            Assert.Equal(OccluderFade.OccluderAlpha, f.Alpha(1), 3);
            // the camera swings away: back to opaque, slower than it faded
            Vec3 side = new Vec3(7048, 5000, 1000);
            for (int i = 0; i < 9; i++) f.Tick(dt, side, Hero);
            Assert.True(f.Alpha(1) > OccluderFade.OccluderAlpha && f.Alpha(1) < 0.9f);
            for (int i = 0; i < 120; i++) f.Tick(dt, side, Hero);
            Assert.Equal(1, f.Alpha(1));
            Assert.False(f.Any);
        }

        // A model in pieces (efens' stone ring: standing stones round a low slab, one model): the model is hit as a
        // whole, its tall pieces fade together - also one off the line - and its low piece stays opaque.
        [Fact]
        public void LowPieceOfAHitModelStaysOpaque()
        {
            int model = OccluderFade.PlacementId(7);
            int slab = OccluderFade.PieceId(model, 0), stone = OccluderFade.PieceId(model, 1), farStone = OccluderFade.PieceId(model, 2);
            OccluderFade f = new OccluderFade();
            f.SetBoxes(new[] {
                B(slab, 4900, 5500, 0, 5100, 5700, 195),          // in front of the hero, low
                B(stone, 4900, 5900, 0, 5100, 6000, 700),         // on the eye -> hero line
                B(farStone, 6500, 5900, 0, 6600, 6000, 700) });   // off the line, same model
            for (int i = 0; i < 60; i++) f.Tick(1 / 60f, Eye, Hero);
            Assert.True(f.Alpha(stone) < 0.5f);
            Assert.True(f.Alpha(farStone) < 0.5f);
            Assert.Equal(1, f.Alpha(slab));
            Assert.True(f.IsPlacementFaded(7));
        }

        // The real one: efens' "hinges" (a ring of trilithons round a stone slab, one model). Seen through the ring,
        // its stones fade together and the slab, shorter than the hero, stays even from below the mound (2026-11-03).
        [GameDataFact]
        public void EfensStoneRingFadesButNotItsSlab()
        {
            Soulbringer.Formats.IO.GameFileSystem fs = Soulbringer.Formats.IO.GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "efens"), Soulbringer.Formats.Level.LevelObjects.Load(fs, "efens", null));
            int ring = s.Objects.Placements.FindIndex(p => s.Objects.ModelName(p.ModelIndex) == "hinges");
            Assert.True(ring >= 0);
            Soulbringer.Formats.Level.ObjectPlacement rp = s.Objects.Placements[ring];
            ObjectMesh mesh = ObjectMeshBuilder.Build(s.Level, s.Objects, s.Models, 0);
            OccluderFade f = new OccluderFade();
            f.SetGeometry(mesh.OneSided, mesh.TwoSided);
            int model = OccluderFade.PlacementId(ring);
            List<OccluderFade.Box> pieces = new List<OccluderFade.Box>();
            foreach (OccluderFade.Box b in f.Boxes)
                if (b.Id > 0 && b.Id % OccluderFade.PieceStride == model) pieces.Add(b);
            Assert.Equal(16, pieces.Count);
            OccluderFade.Box slab = pieces.Find(b => b.Id == model);   // piece 0: the slab in the middle
            Assert.True(slab.MaxZ - slab.MinZ < 250);
            float maxY = float.MinValue;
            foreach (OccluderFade.Box b in pieces) maxY = System.Math.Max(maxY, b.MaxY);
            Vec3 hero = new Vec3(rp.X, maxY + 400, s.Ground.GroundHeight(rp.X, maxY + 400));
            Vec3 eye = new Vec3(rp.X, maxY + 400 - 3600, hero.Z + 1000);
            for (int i = 0; i < 60; i++) f.Tick(1 / 60f, eye, hero);
            Assert.True(slab.MaxZ > hero.Z + OccluderFade.HeroHeight);   // on the ring's mound, above the hero's head
            Assert.Equal(1, f.Alpha(slab.Id));
            int faded = 0;
            foreach (OccluderFade.Box b in pieces)
                if (b.Id != slab.Id && f.Alpha(b.Id) < 0.5f) faded++;
            Assert.Equal(15, faded);
        }

        [Fact]
        public void DisabledNeverFades()
        {
            bool was = OccluderFade.Enabled;
            try
            {
                OccluderFade.Enabled = false;
                OccluderFade f = new OccluderFade();
                f.SetBoxes(new[] { B(1, 4900, 5900, 0, 5100, 6000, 600) });
                for (int i = 0; i < 10; i++) f.Tick(1 / 60f, Eye, Hero);
                Assert.Equal(1, f.Alpha(1));
                Assert.False(f.IsFaded(1));
            }
            finally { OccluderFade.Enabled = was; }
        }

        [Fact]
        public void RegionRebuildKeepsTheAlphaOfOccludersStillDrawn()
        {
            OccluderFade f = new OccluderFade();
            f.SetBoxes(new[] { B(1, 4900, 5900, 0, 5100, 6000, 600), B(2, 4900, 5500, 0, 5100, 5600, 600) });
            for (int i = 0; i < 30; i++) f.Tick(1 / 60f, Eye, Hero);
            f.SetBoxes(new[] { B(1, 4900, 5900, 0, 5100, 6000, 600) });
            Assert.True(f.Alpha(1) < 0.5f);
            Assert.Equal(1, f.Alpha(2));
        }

        // A 24x24 flat map with a 600-high whole-cell block at cell (5, 4) between the eye and the hero.
        static PlaySession Session()
        {
            PlaySession s = new PlaySession();
            s.Level = new LevelTerrain();
            s.Level.Map = new MapFile();
            s.Level.Map.Width = 24; s.Level.Map.Height = 24;
            s.Level.Map.Cells = new MapCell[24 * 24];
            for (int i = 0; i < s.Level.Map.Cells.Length; i++) s.Level.Map.Cells[i] = new MapCell();
            MapCellFeature block = new MapCellFeature();
            block.Shape = FeatureShape.WholeCellBlock;
            for (int k = 0; k < block.VertexHeight.Length; k++) block.VertexHeight[k] = 600;
            s.Level.Features = new[] { block };
            MapCell c = s.Level.Map.Cells[4 * 24 + 5];
            c.FeatureMask = 0x1f; c.FeatureIndex = 0;
            s.Ground = new LevelGround(s.Level);
            s.Hero.X = 1408; s.Hero.Y = 512;
            return s;
        }

        [Fact]
        public void PickingGoesThroughAFadedWall()
        {
            PlaySession s = Session();
            int cell = 4 * 24 + 5;
            // the ray from the eye (south, above) down to a ground point just north of the block
            Vec3 o = new Vec3(1408, 2000, 1200);
            Vec3 aim = new Vec3(1408, 900, 0);
            Vec3 d = new Vec3(aim.X - o.X, aim.Y - o.Y, aim.Z - o.Z);
            float len = (float)System.Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
            d = new Vec3(d.X / len, d.Y / len, d.Z / len);

            InteractTarget before = Interactor.Pick(s, o, d);
            Assert.Equal(InteractKind.Ground, before.Kind);
            Assert.True(before.AimY >= 1024, "the opaque block's top takes the click");

            s.Occluders.SetBoxes(new[] { B(OccluderFade.FeatureId(cell), 1280, 1024, 0, 1536, 1280, 600) });
            s.Occluders.Tick(1 / 60f, new Vec3(1408, 2000, 1200), new Vec3(s.Hero.X, s.Hero.Y, 0));
            Assert.True(s.Occluders.IsFaded(OccluderFade.FeatureId(cell)));
            InteractTarget after = Interactor.Pick(s, o, d);
            Assert.Equal(InteractKind.Ground, after.Kind);
            Assert.Equal(900, after.AimY, 0);
        }

        [Fact]
        public void PickingSkipsAFadedUsableObject()
        {
            PlaySession s = Session();
            s.Level.Features = new MapCellFeature[0];
            s.Level.Map.Cells[4 * 24 + 5].FeatureMask = 0;
            WorldThingMesh m = new WorldThingMesh();
            m.Placement = 3;
            m.Command = "x_sign01";
            m.Mesh = new ObjectMesh();
            // a vertical quad across the ray at y = 1100
            var t = m.Mesh.TwoSided.Triangles[0];
            Vec3 a = new Vec3(1200, 1100, 0), b = new Vec3(1600, 1100, 0), c = new Vec3(1600, 1100, 800), e = new Vec3(1200, 1100, 800);
            foreach (Vec3 p in new[] { a, b, c, a, c, e }) t.Add(new TerrainVertex { Position = p });
            m.UpdateBounds();
            s.UsableObjects.Add(m);
            Vec3 o = new Vec3(1408, 2000, 1200);
            Vec3 d = new Vec3(0, -1100, -1200);
            float len = (float)System.Math.Sqrt(d.Y * d.Y + d.Z * d.Z);
            d = new Vec3(0, d.Y / len, d.Z / len);
            Assert.Equal(InteractKind.Object, Interactor.Pick(s, o, d).Kind);

            s.Occluders.SetBoxes(new[] { B(OccluderFade.PlacementId(3), 1200, 1100, 0, 1600, 1100, 800) });
            s.Occluders.Tick(1 / 60f, o, new Vec3(s.Hero.X, s.Hero.Y, 0));
            Assert.True(s.Occluders.IsFaded(OccluderFade.PlacementId(3)));
            Assert.Equal(InteractKind.Ground, Interactor.Pick(s, o, d).Kind);
        }

        // The arch report: a span entirely above the hero's head, between the eye and the hero, fades; a bridge deck
        // the hero stands on (bottom below his feet, top below his head) does not, even with the eye beyond its edge.
        [Fact]
        public void OverheadSpanFadesButTheDeckUnderTheHeroDoesNot()
        {
            OccluderFade f = new OccluderFade();
            f.SetBoxes(new[]
            {
                B(1, 4800, 5700, 350, 5200, 5960, 700),   // a bridge over the road, 350..700 above the ground
            });
            List<int> hits = new List<int>();
            Vec3 aim = new Vec3(Hero.X, Hero.Y, 120);
            f.SegmentHits(new Vec3(5000, 7048, 1100), aim, OccluderFade.Radius, 0, hits);
            Assert.Equal(new[] { 1 }, hits.ToArray());
            // walking under it: the hero is inside the footprint, still faded when the line crosses it
            f.SetBoxes(new[] { B(1, 4800, 5500, 350, 5200, 6400, 700) });
            f.SegmentHits(new Vec3(5000, 7648, 1100), new Vec3(5000, 5600, 120), OccluderFade.Radius, 0, hits);
            Assert.Equal(new[] { 1 }, hits.ToArray());
            // standing on the deck (feet at 700): never faded
            f.SetBoxes(new[] { B(2, 4800, 4800, 0, 5200, 5200, 780) });
            f.SegmentHits(new Vec3(5000, 7048, 1800), new Vec3(5000, 5000, 820), OccluderFade.Radius, 700, hits);
            Assert.Empty(hits);
        }

        // The arch report in Western Moors: the stone bridge over the road near the level start (placement box
        // 31261..31518 x 45568..46581, 1375..1727 over ground 1024) between the eye (west, default camera) and the
        // hero just past it. It was skipped as "lowest point >= 200 above the hero".
        [GameDataFact]
        public void EmoorsBridgeOverTheRoadFades()
        {
            Soulbringer.Scripting.ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("emoors", out scripts);
            byte r = s.Level.RegionAt((int)s.Hero.X, (int)s.Hero.Y);
            ObjectMesh ob = s.BuildStaticObjects(r);
            OccluderFade f = new OccluderFade();
            f.SetGeometry(TerrainMeshBuilder.Build(s.Level, r), ob.OneSided, ob.TwoSided);
            OccluderFade.Box bridge = default(OccluderFade.Box);
            foreach (OccluderFade.Box b in f.Boxes)
                if (b.MinX < 31400 && b.MaxX > 31400 && b.MinY < 46075 && b.MaxY > 46075 && b.MinZ > 1300)
                    bridge = b;
            Assert.True(bridge.Id > 0, "the bridge placement is an occluder");
            float g = s.Ground.GroundHeight(32018, 46075);
            List<int> hits = new List<int>();
            f.SegmentHits(new Vec3(32018 - 2048, 46075, g + 1100), new Vec3(32018, 46075, g + 120), OccluderFade.Radius, g, hits);
            Assert.Contains(bridge.Id, hits);
        }

        // The black wall report: the ground under a whole-cell block goes to the mesh's underlay, tagged with the block,
        // drawn only while the block is faded; the opaque mesh is exactly the original's.
        [Fact]
        public void BlockGroundIsAnUnderlayOnly()
        {
            PlaySession s = Session();
            s.Level.Rom = new RomFile();
            s.Level.FaceUvs = new FaceUv[] { new FaceUv() };
            TerrainMesh with = TerrainMeshBuilder.Build(s.Level, 0);
            TerrainMeshBuilder.KeepGroundUnderBlocks = false;
            TerrainMesh original;
            try { original = TerrainMeshBuilder.Build(s.Level, 0); }
            finally { TerrainMeshBuilder.KeepGroundUnderBlocks = true; }
            for (int p = 0; p < TerrainMesh.PageCount; p++)
            {
                Assert.Equal(original.Triangles[p].Count, with.Triangles[p].Count);
                for (int k = 0; k < original.Triangles[p].Count; k++)
                    Assert.Equal(original.Triangles[p][k].Position, with.Triangles[p][k].Position);
                Assert.Empty(original.Underlay[p]);
            }
            List<TerrainVertex> u = new List<TerrainVertex>();
            foreach (List<TerrainVertex> l in with.Underlay) u.AddRange(l);
            Assert.Equal(6, u.Count);
            Assert.All(u, v => Assert.Equal(OccluderFade.FeatureId(4 * 24 + 5), v.Occluder));
            Assert.Equal(original.GroundQuads, with.GroundQuads);
        }

        // User rule: what stands right next to the hero (the house wall he leans on) stays opaque; the same wall
        // further along the line, towards the camera, fades.
        [Fact]
        public void WallNextToTheHeroStaysOpaque()
        {
            OccluderFade f = new OccluderFade();
            List<int> hits = new List<int>();
            Vec3 aim = new Vec3(Hero.X, Hero.Y, 120);
            f.SetBoxes(new[] { B(1, 4700, 5060, 0, 5300, 5316, 500) });   // a feature-cell wall 60 south of the hero, 256 deep
            f.SegmentHits(Eye, aim, OccluderFade.Radius, 0, hits);
            Assert.Empty(hits);
            f.SetBoxes(new[] { B(1, 4700, 5400, 0, 5300, 5640, 500) });   // 400 towards the camera
            f.SegmentHits(Eye, aim, OccluderFade.Radius, 0, hits);
            Assert.Equal(new[] { 1 }, hits.ToArray());
        }

        // Anything lower than the hero (a table, a crate) never fades, even mid-line.
        [Fact]
        public void LowerThanTheHeroNeverFades()
        {
            OccluderFade f = new OccluderFade();
            List<int> hits = new List<int>();
            Vec3 aim = new Vec3(Hero.X, Hero.Y, 120);
            f.SetBoxes(new[] { B(1, 4900, 5400, 0, 5100, 5600, 90) });   // a table 400 towards the camera
            f.SegmentHits(Eye, aim, OccluderFade.Radius, 0, hits);
            Assert.Empty(hits);
            f.SetBoxes(new[] { B(1, 4900, 5400, 0, 5100, 5600, 500) });  // the same footprint, tall
            f.SegmentHits(Eye, aim, OccluderFade.Radius, 0, hits);
            Assert.Equal(new[] { 1 }, hits.ToArray());
        }

        // Trees are tall things too: a tree on the line fades, also when its canopy box reaches over the hero
        // (the line enters it far out towards the camera); a trunk right beside the hero does not.
        [Fact]
        public void TreeOnTheLineFades()
        {
            OccluderFade f = new OccluderFade();
            List<int> hits = new List<int>();
            Vec3 aim = new Vec3(Hero.X, Hero.Y, 120);
            f.SetBoxes(new[] { B(1, 4750, 5050, 0, 5250, 5550, 700) });   // trunk 300 south, canopy 250 round, 50 off the hero
            f.SegmentHits(Eye, aim, OccluderFade.Radius, 0, hits);
            Assert.Equal(new[] { 1 }, hits.ToArray());
            f.SetBoxes(new[] { B(1, 4950, 5060, 0, 5050, 5160, 400) });   // a slim tree 60 beside him
            f.SegmentHits(Eye, aim, OccluderFade.Radius, 0, hits);
            Assert.Empty(hits);
            f.SetBoxes(new[] { B(1, 4750, 5700, 0, 5250, 6200, 700) });   // a tree in the middle of the line
            f.SegmentHits(Eye, aim, OccluderFade.Radius, 0, hits);
            Assert.Equal(new[] { 1 }, hits.ToArray());
        }

        // A vignette camera (CamCut/CamPan) is an authored shot of the original, which never fades: nothing fades
        // while it holds the view, and what was faded is back at once.
        [Fact]
        public void ScriptedShotNeverFades()
        {
            OccluderFade f = new OccluderFade();
            f.SetBoxes(new[] { B(1, 4900, 5900, 0, 5100, 6000, 600) });
            for (int i = 0; i < 10; i++) f.Tick(1 / 60f, Eye, Hero, true);
            Assert.Equal(1, f.Alpha(1));
            Assert.False(f.IsFaded(1));
            for (int i = 0; i < 30; i++) f.Tick(1 / 60f, Eye, Hero, false);
            Assert.True(f.Alpha(1) < 0.5f);
            f.Tick(1 / 60f, Eye, Hero, true);
            Assert.Equal(1, f.Alpha(1));
            Assert.False(f.IsFaded(1));
        }

        // Playtests 2026-12-10 and 2026-12-13: Allis's ship went see-through under the hero in the new-game vignette (eriv.s
        // ErivFerryVig) and on arriving at the Shadowguard steps (constep.s ArriveAtStage2, under the follow camera).
        // Decided: the ship never fades. It is drawn, but without an occluder id; other models keep theirs.
        [GameDataTheory]
        [InlineData("eriv", "gg_PLAY_INTRO")]
        [InlineData("constep", "gd_USED_FERRY")]
        public void AllisShipNeverFades(string level, string flag)
        {
            Soulbringer.Scripting.ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter(level, out scripts, flag);
            int boat = s.Objects.Placements.FindIndex(p => OccluderFade.NeverFades(s.Objects.ModelName(p.ModelIndex)));
            Assert.True(boat >= 0);
            Soulbringer.Formats.Level.ObjectPlacement at = s.Objects.Placements[boat];
            if (level == "constep")
                s.Teleport(at.X, at.Y, 0);
            byte r = s.Level.RegionAt((int)s.Hero.X, (int)s.Hero.Y);
            ObjectMesh ob = s.BuildStaticObjects(r);
            int shipVertices = 0, tagged = 0;
            foreach (TerrainMesh m in new[] { ob.OneSided, ob.TwoSided })
                foreach (List<TerrainVertex> list in m.Triangles)
                {
                    if (list == null)
                        continue;
                    foreach (TerrainVertex v in list)
                    {
                        if (v.Occluder != 0)
                            tagged++;
                        else if (System.Math.Abs(v.Position.X - at.X) < 1500 && System.Math.Abs(v.Position.Y - at.Y) < 1500)
                            shipVertices++;
                    }
                }
            Assert.True(shipVertices > 100, "the ship is drawn");
            Assert.True(tagged > 0, "other models can still fade");
            s.Occluders.SetGeometry(TerrainMeshBuilder.Build(s.Level, r), ob.OneSided, ob.TwoSided);   // as the renderer does
            int id = OccluderFade.PlacementId(boat);
            for (int i = 0; i < 60 * 20; i++)
            {
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new CameraInput());
                Assert.Equal(1, s.Occluders.Alpha(id));
            }
        }
    }
}
