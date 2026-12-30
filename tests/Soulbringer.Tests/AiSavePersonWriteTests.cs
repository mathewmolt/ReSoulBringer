// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Items;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-031: same-level s_ai.sav person moves written through the parsed model (docs/formats/savegame.md 5.6).
    // Flips OriginalSave.AiWriter, which every concurrent save would read: runs alone.
    [Collection(SerialCollection.Name)]
    public class AiSavePersonWriteTests
    {
        // A spot with no grid obstacle or placed collider under a's box.
        static bool Free(AiSaveFile f, AiActorEntry a, float x, float y)
        {
            if (!AiActorPlacement.HasBox(a)) return true;
            int h = AiActorPlacement.HalfSide(a);
            return !AiActorPlacement.HitsObstacle(f, (int)x, (int)y, h) && !AiActorPlacement.HitsPlaced(AiActorPlacement.PlacedColliders(f), (int)x, (int)y, h);
        }

        static AiSaveFile Parse(GameFileSystem fs, SaveGameFiles s)
        {
            return AiSaveReader.Read(s.Ai, AiSaveLayout.FromGameData(fs, s.Main));
        }

        // Byte ranges Move may change in the actor's record (offsets from the parse of the unchanged file).
        static void Allow(AiActorEntry a, HashSet<int> allowed)
        {
            if (AiActorPlacement.HasBox(a))
                Mark(a.Link.Object.Find("pos"), 8, allowed);
            else
            {
                Mark(a.Actor.Find("+0xe0"), 2, allowed);
                Mark(a.Actor.Find("+0xe2"), 2, allowed);
            }
            Mark(a.Actor.Find("+0x16c"), 4, allowed);
            foreach (AiRecord s in new[] { a.Position, a.Goal })
            {
                Mark(s.Find("+0x24"), 4, allowed);
                Mark(s.Find("+0x28"), 2, allowed);
                Mark(s.Find("+0x2a"), 2, allowed);
            }
            foreach (string n in new[] { "array+0xe4", "array+0xe8" })
            {
                AiField f = a.Actor.Find(n);
                Mark(f, ((uint[])f.Data).Length * 4, allowed);
            }
        }

        static void Mark(AiField f, int len, HashSet<int> allowed)
        {
            Assert.True(f != null && f.Offset >= 0);
            for (int i = 0; i < len; i++)
                allowed.Add(f.Offset + i);
        }

        [GameDataFact]
        public void MovedPersonsReadBackAndNothingElseChanges()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int n = 0;
            foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(o.Dir);
                AiSaveFile before = Parse(fs, s);
                AiSaveFile f = Parse(fs, s);
                Dictionary<int, float[]> want = new Dictionary<int, float[]>();
                HashSet<int> allowed = new HashSet<int>();
                for (int i = 0; i < s.Main.Persons.Count; i++)
                {
                    if (!AiActorPlacement.CanMove(f.Actors[i]))
                        continue;
                    // the same shift for everyone keeps the boxes apart; persons it would put into a wall stay
                    float wx = AiActorPlacement.MapX(f.Actors[i]) + 37f, wy = AiActorPlacement.MapY(f.Actors[i]) - 23f;
                    if (!Free(f, f.Actors[i], wx, wy))
                        continue;
                    want[i] = new[] { wx, wy, f.Actors[i].Position.F32("+0x24") + 0.5f };
                    Allow(before.Actors[i], allowed);
                }
                Dictionary<int, float[]> done = AiActorPlacement.Place(f, want, -1);
                Assert.Equal(want.Count, done.Count);
                byte[] back = AiSaveWriter.Write(f);
                Assert.Equal(s.Ai.Length, back.Length);
                for (int b = 0; b < back.Length; b++)
                    if (back[b] != s.Ai[b])
                        Assert.True(allowed.Contains(b), o.Name + ": byte 0x" + b.ToString("x") + " changed outside the moved fields");
                AiSaveFile g = AiSaveReader.Read(back, AiSaveLayout.FromGameData(fs, s.Main));
                foreach (KeyValuePair<int, float[]> kv in want)
                {
                    AiActorEntry a = g.Actors[kv.Key], was = before.Actors[kv.Key];
                    Assert.Equal((int)kv.Value[0], AiActorPlacement.MapX(a));
                    Assert.Equal((int)kv.Value[1], AiActorPlacement.MapY(a));
                    Assert.Equal((int)kv.Value[0], (int)a.Position.U32("+0x28"));
                    Assert.Equal((int)kv.Value[1], (int)a.Goal.U32("+0x2a"));
                    float h = AiActorPlacement.Wrap(kv.Value[2]);
                    Assert.Equal(h, a.Position.F32("+0x24"), 4);
                    // the loader's heading: the motion term (unchanged) + +0x16c
                    float term = was.Position.F32("+0x24") - was.Actor.F32("+0x16c");
                    float got = AiActorPlacement.Wrap(term + a.Actor.F32("+0x16c"));
                    Assert.True(Math.Abs(got - h) < 1e-3 || Math.Abs(Math.Abs(got - h) - 2 * Math.PI) < 1e-3, o.Name + " heading");
                    n++;
                }
                // nothing moved: byte-identical
                Assert.True(s.Ai.AsSpan().SequenceEqual(AiSaveWriter.Write(Parse(fs, s))));
            }
            Assert.True(n > 0 || OriginalSaveFixtureTests.OriginalSaves().Count == 0);
        }

        [GameDataFact]
        public void AMoveOntoAnotherPersonIsPlacedBesideIt()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(o.Dir);
                AiSaveFile f = Parse(fs, s);
                List<int> boxed = new List<int>();
                for (int i = 0; i < s.Main.Persons.Count; i++)
                    if (AiActorPlacement.HasBox(f.Actors[i])) boxed.Add(i);
                if (boxed.Count < 2)
                    continue;
                int a = boxed[0], b = boxed[1];
                float bx = AiActorPlacement.MapX(f.Actors[b]), by = AiActorPlacement.MapY(f.Actors[b]);
                Dictionary<int, float[]> done = AiActorPlacement.Place(f, new Dictionary<int, float[]> { { a, new[] { bx + 10, by, 0f } } }, -1);
                Assert.True(done.ContainsKey(a), o.Name);
                for (int i = 0; i < f.Actors.Count; i++)
                    for (int j = 0; j < f.Actors.Count; j++)
                        if (i != j)
                            Assert.False(AiActorPlacement.Overlaps(f.Actors[i], AiActorPlacement.MapX(f.Actors[i]), AiActorPlacement.MapY(f.Actors[i]), f.Actors[j]), o.Name);
                float dx = AiActorPlacement.MapX(f.Actors[a]) - bx - 10, dy = AiActorPlacement.MapY(f.Actors[a]) - by;
                Assert.True(Math.Sqrt(dx * dx + dy * dy) < 250, o.Name + " placed too far");
                return;
            }
        }


        // The grid-obstacle model (section 1c) agrees with every sample: no saved person's box overlaps one, although
        // some stand in partly blocked cells.
        [GameDataFact]
        public void NoSavedPersonOverlapsAGridObstacle()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int n = 0;
            foreach (string d in SaveFormatTests.SampleDirs())
            {
                if (!System.IO.File.Exists(System.IO.Path.Combine(d, SaveGameFiles.AiName))) continue;
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                AiSaveFile f = AiSaveReader.TryRead(s.Ai, AiSaveLayout.FromGameData(fs, s.Main), out string err);
                if (f == null) continue;
                for (int i = 0; i < s.Main.Persons.Count; i++)
                {
                    AiActorEntry a = f.Actors[i];
                    if (!AiActorPlacement.HasBox(a)) continue;
                    Assert.False(AiActorPlacement.HitsObstacle(f, AiActorPlacement.MapX(a), AiActorPlacement.MapY(a), AiActorPlacement.HalfSide(a)), d + " " + s.Main.Persons[i].Name);
                    n++;
                }
            }
            Assert.True(n > 0 || SaveFormatTests.SampleDirs().Count == 0);
        }

        // A move into a blocked cell lands beside it or nowhere (the file's place), never in an obstacle or a placed
        // collider.
        [GameDataFact]
        public void AMoveIntoAnObstacleIsNeverWritten()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(o.Dir);
                AiSaveFile f = Parse(fs, s);
                int a = -1;
                for (int i = 0; i < s.Main.Persons.Count && a < 0; i++)
                    if (AiActorPlacement.HasBox(f.Actors[i])) a = i;
                if (a < 0) continue;
                int bx = AiActorPlacement.MapX(f.Actors[a]), by = AiActorPlacement.MapY(f.Actors[a]);
                // the nearest full (type 9) cell to the person
                int best = -1; long bd = long.MaxValue;
                for (int k = 0; k < f.MapArray60.Length; k++)
                {
                    if (f.MapArray60[k] != 9) continue;
                    long dx = (k % f.MapWidth) * 256 + 128 - bx, dy = (k / f.MapWidth) * 256 + 128 - by;
                    if (dx * dx + dy * dy < bd) { bd = dx * dx + dy * dy; best = k; }
                }
                Assert.True(best >= 0);
                float tx = (best % f.MapWidth) * 256 + 128, ty = (best / f.MapWidth) * 256 + 128;
                AiActorPlacement.Place(f, new Dictionary<int, float[]> { { a, new[] { tx, ty, 0f } } }, a);
                int x = AiActorPlacement.MapX(f.Actors[a]), y = AiActorPlacement.MapY(f.Actors[a]);
                Assert.False(x == (int)tx && y == (int)ty, o.Name + " moved into an obstacle");
                if (x != bx || y != by)
                {
                    Assert.False(AiActorPlacement.HitsObstacle(f, x, y, AiActorPlacement.HalfSide(f.Actors[a])), o.Name);
                    Assert.False(AiActorPlacement.HitsPlaced(AiActorPlacement.PlacedColliders(f), x, y, AiActorPlacement.HalfSide(f.Actors[a])), o.Name);
                }
            }
        }

        // The hero sent into a wall: the camera focus the save writes is where his link was written.
        [GameDataFact]
        public void HeroPlacementAndCameraFocusAgree()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog catalog = ItemCatalog.Load(fs);
            OriginalSave.EnableAiParser(fs);
            lock (SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = true;
                try
                {
                    foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
                    {
                        SaveGameFiles s = SaveGameFiles.ReadDirectory(o.Dir);
                        WorldState w = WorldState.NewGame(fs);
                        OriginalSave.Load(s, catalog, w);
                        if (!w.HasPosition) continue;
                        AiSaveFile f0 = Parse(fs, s);
                        int hero = s.Main.Persons.IndexOf(s.Main.Player());
                        int best = -1; long bd = long.MaxValue;
                        for (int k = 0; k < f0.MapArray60.Length; k++)
                        {
                            if (f0.MapArray60[k] != 9) continue;
                            long dx = (k % f0.MapWidth) * 256 + 128 - (long)w.X, dy = (k / f0.MapWidth) * 256 + 128 - (long)w.Y;
                            if (dx * dx + dy * dy < bd) { bd = dx * dx + dy * dy; best = k; }
                        }
                        w.X = (best % f0.MapWidth) * 256 + 128;
                        w.Y = (best / f0.MapWidth) * 256 + 128;
                        OriginalSave.Apply(w, s, null);
                        Assert.NotNull(s.HeroPlaced);
                        AiSaveFile g = Parse(fs, s);
                        Assert.Equal((int)s.HeroPlaced[0], AiActorPlacement.MapX(g.Actors[hero]));
                        Assert.Equal((int)s.HeroPlaced[1], AiActorPlacement.MapY(g.Actors[hero]));
                        Assert.False((int)s.HeroPlaced[0] == (int)w.X && (int)s.HeroPlaced[1] == (int)w.Y, o.Name);
                        return;
                    }
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                }
            }
        }

        internal static readonly object SwitchLock = new object();

        // Through the game: a moved person is written into the collision link with the switch on (NF-031), only into
        // the snapshots with it off (the old in-place patch), and an unchanged save stays byte-identical either way.
        [GameDataFact]
        public void ApplyWritesTheLinkAndTheSwitchKeepsTheOldPatch()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog catalog = ItemCatalog.Load(fs);
            OriginalSave.EnableAiParser(fs);
            lock (SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                try
                {
                    int tested = 0;
                    foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
                    {
                        foreach (bool on in new[] { true, false })
                        {
                            OriginalSave.AiWriter = on;
                            SaveGameFiles s = SaveGameFiles.ReadDirectory(o.Dir);
                            byte[] orig = (byte[])s.Ai.Clone();
                            WorldState w = WorldState.NewGame(fs);
                            OriginalSave.Load(s, catalog, w);
                            OriginalSave.Apply(w, s, null);
                            Assert.True(orig.AsSpan().SequenceEqual(s.Ai), o.Name + " unchanged save, switch " + on);

                            s = SaveGameFiles.ReadDirectory(o.Dir);
                            w = WorldState.NewGame(fs);
                            OriginalSave.Load(s, catalog, w);
                            AiSaveFile f0 = Parse(fs, s);
                            int idx = -1;
                            SavedPerson p = null;
                            for (int i = 0; i < s.Main.Persons.Count && idx < 0; i++)
                            {
                                if (s.Main.Persons[i].IsPlayer() || !AiActorPlacement.HasBox(f0.Actors[i]))
                                    continue;
                                p = w.Persons.Find(s.PersonsLevelName(), s.Main.Persons[i].Name);
                                if (p != null && p.HasPosition && !p.Dead && Free(f0, f0.Actors[i], p.X + (p.X < 16000 ? 60 : -60), p.Y))
                                    idx = i;
                            }
                            if (idx < 0)
                                continue;
                            // a small step towards the map centre: stays clear of the other persons in these samples
                            float nx = p.X + (p.X < 16000 ? 60 : -60), ny = p.Y;
                            p.X = nx;
                            byte[] old = (byte[])s.Ai.Clone();
                            List<AiActorPosition> at = OriginalSave.CurrentActorPositions(s);
                            SaveAiFile patched = SaveAiFile.Read(old);
                            patched.SetPosition(at[idx], nx, ny, p.Heading);   // the pre-NF-031 output
                            OriginalSave.Apply(w, s, null);
                            AiSaveFile g = Parse(fs, s);
                            if (on)
                            {
                                Assert.Equal((int)nx, AiActorPlacement.MapX(g.Actors[idx]));
                                Assert.Equal((int)ny, AiActorPlacement.MapY(g.Actors[idx]));
                                // and the rebuild reads it back there
                                WorldState w2 = WorldState.NewGame(fs);
                                OriginalSave.Load(SaveGameFiles.Read(s.Main.Write(), s.Script.Write(), s.Ai), catalog, w2);
                                SavedPerson q = w2.Persons.Find(s.PersonsLevelName(), p.Name);
                                Assert.Equal((int)nx, (int)q.X);
                            }
                            else
                            {
                                Assert.True(patched.Raw.AsSpan().SequenceEqual(s.Ai), o.Name + " switch off = old patch");
                                Assert.Equal(AiActorPlacement.MapX(f0.Actors[idx]), AiActorPlacement.MapX(g.Actors[idx]));
                            }
                            tested++;
                        }
                    }
                    Assert.True(tested > 0 || OriginalSaveFixtureTests.OriginalSaves().Count == 0);
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                }
            }
        }
    }
}
