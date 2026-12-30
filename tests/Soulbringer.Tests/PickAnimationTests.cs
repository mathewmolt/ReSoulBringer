// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // docs/mechanics/world-items.md A4: the pick clips (NORM Info.txt "pick" lines), the clip chosen by the target's
    // height, the hero placed so the hand meets the item at the event frame, the item taken at that frame.
    public class PickAnimationTests
    {
        readonly ITestOutputHelper output;
        public PickAnimationTests(ITestOutputHelper output) { this.output = output; }

        public const float HandTolerance = 4.0f;    // ground-plane distance hand -> item position at the event frame

        static PlaySession Eriv(GameFileSystem fs)
        {
            return PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
        }

        [GameDataFact]
        public void PickEntriesMatchInfoTxt()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            List<PickEntry> e = s.PickEntries;
            Assert.Equal(3, e.Count);
            Assert.Equal("pickl", e[0].Name); Assert.Equal(146, e[0].Frame);
            Assert.Equal("pickh", e[1].Name); Assert.Equal(148, e[1].Frame);
            Assert.Equal("pickm", e[2].Name); Assert.Equal(84, e[2].Frame);
            foreach (PickEntry p in e)
                output.WriteLine(p.Name + " frame " + p.Frame + " hand fwd " + p.Forward + " right " + p.Right + " height " + p.Height);
            // the keys: low near the ground, mid at the waist, high above the head
            Assert.InRange(e[0].Height, 0, 40);
            Assert.InRange(e[2].Height, 100, 180);
            Assert.InRange(e[1].Height, 260, 340);
            Assert.Same(e[0], PickMotion.Choose(e, 5));
            Assert.Same(e[2], PickMotion.Choose(e, 110));
            Assert.Same(e[1], PickMotion.Choose(e, 300));
        }

        // Runs a click pick-up of `it` and checks the hand at the event frame and the frame the item leaves.
        PickAction RunPick(PlaySession s, Item it, string expectClip)
        {
            WorldThingMesh mesh = null;
            foreach (WorldThingMesh m in s.ItemMeshes)
                if (m.Item == it) mesh = m;
            Assert.NotNull(mesh);
            float cx = it.X, cy = it.Y;
            s.Teleport(cx + 260, cy - 180, 0);
            InteractTarget t = new InteractTarget();
            t.Kind = InteractKind.Item;
            t.Thing = mesh;
            Interactor.Activate(s, t);
            PickAction a = s.Pick;
            Assert.NotNull(a);
            Assert.Equal(expectClip, a.Entry.Name);
            int ticks = 0;
            bool sawPlay = false;
            while (s.Pick != null && ticks++ < 2000)
            {
                bool before = s.World.MapItems.Contains(it);
                s.Tick(new MoveInput(), new CameraInput());
                if (a.State == PickAction.Phase.Play) sawPlay = true;
                // the item stays in the world until the event frame's tick, and leaves on it
                if (before && !s.World.MapItems.Contains(it))
                    Assert.True(a.Fired);
                if (!a.Fired)
                    Assert.Contains(it, s.World.MapItems);
            }
            Assert.True(sawPlay);
            Assert.True(a.Fired);
            Assert.Null(s.Pick);            // control is back after the clip
            Assert.False(s.HeroAnim.Busy());
            Assert.DoesNotContain(it, s.World.MapItems);
            Assert.InRange(a.FiredFrame, a.Entry.Frame, a.Entry.Frame + 3);
            float dx = a.HandAtFire.X - cx, dy = a.HandAtFire.Z - cy;
            float planar = (float)Math.Sqrt(dx * dx + dy * dy);
            float dz = a.HandAtFire.Y - it.Height;
            output.WriteLine(it.Def.Name + " " + a.Entry.Name + " fired at frame " + a.FiredFrame + " hand-item planar " + planar + " height diff " + dz
                + " item z " + mesh.MinZ + ".." + mesh.MaxZ + " ground " + s.Ground.GroundHeight(cx, cy)
                + $" stand {a.StandX},{a.StandY} H {a.Heading} hero {s.Hero.X},{s.Hero.Y} h {s.Hero.Heading} sway {s.HeroAnim.SwayOffset()} hand {a.HandAtFire.X},{a.HandAtFire.Z} target {a.TargetX},{a.TargetY}");
            Assert.True(planar <= HandTolerance, "hand " + planar + " from the item");
            return a;
        }

        [GameDataFact]
        public void GroundItemIsTakenByTheHandAtTheEventFrame()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            Item herb = null;
            foreach (Item it in s.LevelItems()) { herb = it; break; }
            PickAction a = RunPick(s, herb, "pickl");
            Assert.True(Math.Abs(a.HandAtFire.Y - s.Ground.GroundHeight(a.TargetX, a.TargetY)) < 40);
            Assert.True(s.World.Player.Contains(herb) || s.World.Player.Count(herb.Def.Name) > 0);
        }

        [GameDataFact]
        public void RaisedItemsUseTheMidAndHighClips()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            Item herb = null;
            foreach (Item it in s.LevelItems()) { herb = it; break; }
            float g = s.Ground.GroundHeight(herb.X, herb.Y);
            foreach (var (above, clip) in new[] { (120, "pickm"), (300, "pickh") })
            {
                Item k = Item.Create(s.Items.Find("knife"), "k" + above, 1);
                k.Level = "eriv";
                k.X = herb.X + 60;
                k.Y = herb.Y;
                k.Height = (int)(s.Ground.GroundHeight(k.X, k.Y)) + above;
                s.World.MapItems.Add(k);
                s.RebuildItems();
                PickAction a = RunPick(s, k, clip);
                Assert.True(Math.Abs(a.HandAtFire.Y - a.TargetZ) < 60, "hand height " + a.HandAtFire.Y + " target " + a.TargetZ);
            }
        }

        // The ales use a raised terrain feature (608), while the knife/bread use floor (448) + 155.
        // This is the shipped inn interior, market1; eriv itself only auto-places outdoor herbs/mushrooms.
        [GameDataFact]
        public void RealInnItemsReachFromTheFloorWithTheMidClip()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "market1"), LevelObjects.Load(fs, "market1", null));
            List<WorldThingMesh> meshes = new List<WorldThingMesh>(s.ItemMeshes);
            Assert.Equal(4, meshes.Count);
            foreach (WorldThingMesh mesh in meshes)
            {
                Item it = mesh.Item;
                bool ale = it.Label == "iale1" || it.Label == "iale2";
                Assert.True(ale || it.Label == "ibread" || it.Label == "iknife");
                Assert.Equal(ale ? 608 : 603, it.Height);
                Assert.Equal(ale ? 608 : 448, s.Ground.GroundHeight(it.X, it.Y));
                s.Teleport(it.X - 350, it.Y + 220, 0);
                Assert.Equal(448, s.Hero.Z);
                InteractTarget t = new InteractTarget();
                t.Kind = InteractKind.Item;
                t.Thing = mesh;
                Interactor.Activate(s, t);
                PickAction a = s.Pick;
                Assert.NotNull(a);
                Assert.Equal(it.X, a.TargetX);
                Assert.Equal(it.Y, a.TargetY);
                Assert.Equal(it.Height, a.TargetZ);
                Assert.Equal("pickm", a.Entry.Name);
                int ticks = 0;
                while (s.Pick != null && ticks++ < 2000)
                {
                    s.Tick(new MoveInput(), new CameraInput());
                    if (!a.Fired)
                        Assert.Contains(it, s.World.MapItems);
                }
                Assert.True(a.Fired);
                Assert.Null(s.Pick);
                Assert.Equal("pickm", a.Entry.Name); // including the choice made on arrival
                Assert.Equal(448, s.Ground.GroundHeight(a.StandX, a.StandY));
                Assert.False(s.Collision.Overlaps(a.StandX, a.StandY, s.Hero.Params.Radius));
                Assert.InRange(a.FiredFrame, a.Entry.Frame, a.Entry.Frame + 3);
                Assert.InRange(Math.Abs(a.HandAtFire.Y - a.TargetZ), 0, 35);
                Assert.DoesNotContain(it, s.World.MapItems);
                // Dropping from the floor beside the counter settles on that floor, not back on the counter.
                Item drop = Item.Create(it.Def, "inn-drop", 1);
                ItemActions.DropAtHero(s, drop);
                Assert.Equal((int)s.Ground.GroundHeight(drop.X, drop.Y), drop.Height);
                WorldThingMesh dropped = null;
                foreach (WorldThingMesh m in s.ItemMeshes)
                    if (m.Item == drop) dropped = m;
                PickAction low = PickAction.Begin(s, new InteractTarget { Kind = InteractKind.Item, Thing = dropped });
                Assert.NotNull(low);
                Assert.Equal("pickl", low.Entry.Name);
            }
        }

        // Items on tables/counters (nforest: Andrus's scroll; market: the fish stall): approached from four sides,
        // the hero must not keep pushing into the furniture until the walk timeout; the pick fires promptly.
        [GameDataFact]
        public void RaisedLevelItemsArePickedPromptlyFromEverySide()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int raised = 0;
            foreach (string level in new[] { "nforest", "market", "market1" })
            {
                PlaySession probe = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
                foreach (WorldThingMesh pm in probe.ItemMeshes)
                    output.WriteLine($"{level} {pm.Item.Label} h {pm.Item.Height} ground {probe.Ground.GroundHeight(pm.Item.X, pm.Item.Y)}");
                int count = probe.ItemMeshes.Count;
                for (int idx = 0; idx < count; idx++)
                foreach (var (ox, oy) in new[] { (250, 0), (-250, 0), (0, 250), (0, -250) })
                {
                    PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
                    WorldThingMesh m = new List<WorldThingMesh>(s.ItemMeshes)[idx];
                    Item it = m.Item;
                    // tables are often raised terrain: compare with the floor the hero stands on
                    s.Teleport(it.X + ox, it.Y + oy, 0);
                    if (it.Height - s.Ground.GroundHeight(s.Hero.X, s.Hero.Y) < 60)
                        continue;
                    raised++;
                    if (s.Collision != null && s.Collision.Overlaps(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius))
                        continue;
                    Interactor.Activate(s, new InteractTarget { Kind = InteractKind.Item, Thing = m });
                    PickAction a = s.Pick;
                    Assert.NotNull(a);
                    int ticks = 0;
                    while (!a.Fired && ticks++ < 4 * 60)
                        s.Tick(new MoveInput(), new CameraInput());
                    output.WriteLine($"{level} {it.Label} from {ox},{oy}: {a.State} after {ticks} ticks");
                    Assert.True(a.Fired, $"{level} {it.Label} from {ox},{oy}: still {a.State} after 4 s");
                }
            }
            Assert.True(raised > 0);
        }

        [GameDataFact]
        public void ClipIsReselectedAtArrivalRelativeToTheActorsNewFloor()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "market1"), LevelObjects.Load(fs, "market1", null));
            WorldThingMesh mesh = null;
            foreach (WorldThingMesh m in s.ItemMeshes)
                if (m.Item.Label == "iale1") mesh = m;
            Assert.NotNull(mesh);
            s.Teleport(mesh.Item.X - 350, mesh.Item.Y + 220, 0);
            s.Collision = null;
            PickAction a = PickAction.Begin(s, new InteractTarget { Kind = InteractKind.Item, Thing = mesh });
            Assert.Equal("pickm", a.Entry.Name);
            // Isolate arrival on another elevation: stand on the real raised feature, at the item's height.
            // A character standing on a platform reaches down to its own floor, not waist height.
            a.StandX = s.Hero.X = mesh.Item.X;
            a.StandY = s.Hero.Y = mesh.Item.Y;
            for (int i = 0; i < 30 && a.State != PickAction.Phase.Play; i++)
                a.Input(s, new MoveInput());
            Assert.Equal(PickAction.Phase.Play, a.State);
            Assert.Equal("pickl", a.Entry.Name);
        }

        [Fact]
        public void PickThresholdsAreMidpointsAndKeepFileOrderOnTies()
        {
            PickEntry low = new PickEntry { Name = "pickl", Height = 20 };
            PickEntry high = new PickEntry { Name = "pickh", Height = 312 };
            PickEntry mid = new PickEntry { Name = "pickm", Height = 140 };
            List<PickEntry> entries = new List<PickEntry> { low, high, mid };
            Assert.Same(low, PickMotion.Choose(entries, 80));
            Assert.Same(mid, PickMotion.Choose(entries, 80.01f));
            Assert.Same(mid, PickMotion.Choose(entries, 225.99f));
            Assert.Same(high, PickMotion.Choose(entries, 226));
        }

        // Searching a barrel and reading a sign go through the same reach: the barrel's nearest vertex is the target
        // (a low or mid reach by its height), the sign is raised to ground + 300 (the high reach); the search's
        // result comes at the event frame.
        [GameDataFact]
        public void SearchAndSignPlayTheReach()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Eriv(fs);
            foreach (string cmd in new[] { "r_er_knife", "x_sign01" })
            {
                WorldThingMesh obj = null;
                foreach (WorldThingMesh m in s.UsableObjects)
                    if (m.Command == cmd) obj = m;
                Assert.NotNull(obj);
                float vx, vy;
                Interactor.NearestVertex(obj, (obj.MinX + obj.MaxX) * 0.5f + 400, (obj.MinY + obj.MaxY) * 0.5f, out vx, out vy);
                s.Teleport(vx + 250, vy, 0);
                int items = s.World.MapItems.Count;
                InteractTarget t = new InteractTarget();
                t.Kind = InteractKind.Object;
                t.Thing = obj;
                Interactor.Activate(s, t);
                PickAction a = s.Pick;
                Assert.NotNull(a);
                if (cmd[0] == 'x')
                    Assert.Equal("pickh", a.Entry.Name);
                int ticks = 0;
                while (s.Pick != null && ticks++ < 2000)
                {
                    if (!a.Fired)
                        Assert.Equal(items, s.World.MapItems.Count);
                    s.Tick(new MoveInput(), new CameraInput());
                }
                Assert.True(a.Fired);
                float dx = a.HandAtFire.X - a.TargetX, dy = a.HandAtFire.Z - a.TargetY;
                output.WriteLine(cmd + " " + a.Entry.Name + " frame " + a.FiredFrame + " hand-target " + Math.Sqrt(dx * dx + dy * dy));
                if (cmd[0] == 'r')
                    Assert.Equal(items + 1, s.World.MapItems.Count);   // the knife appears at the event frame
            }
        }
    }
}
