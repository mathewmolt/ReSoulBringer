// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;
using static Soulbringer.Tests.PlacedPersonsSaveTests;

namespace Soulbringer.Tests
{
    // What a person has been told to do (attack, patrol, wander) is in s_ai.sav as the original writes it
    // (docs/formats/savegame.md 5.10), and is written anew when it changes.
    public class PersonOrdersSaveTests
    {
        readonly ITestOutputHelper output;
        public PersonOrdersSaveTests(ITestOutputHelper output) { this.output = output; }

        static AiShared Orders(AiActorEntry a)
        {
            AiRef r = a.Actor.Ref("obj+0x130");
            return r == null ? null : r.Target;
        }

        static string Library()
        {
            return SampleSaves.Dir();
        }

        static string Smithy() { return Path.Combine(Library(), "at-hammers-smithy", "save", "save4"); }

        // The library's saves by the original game, with or without the study's hook, each s_ai.sav once.
        static List<string> Saves()
        {
            HashSet<string> seen = new HashSet<string>();
            List<string> l = new List<string>();
            foreach (string f in Directory.GetFiles(Library(), SaveGameFiles.AiName, SearchOption.AllDirectories))
                if (!File.Exists(Path.Combine(Path.GetDirectoryName(f), "s_rebuild.sav"))
                    && seen.Add(Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(f)))))
                    l.Add(Path.GetDirectoryName(f));
            return l;
        }

        // An original save as slot 6 of dir, with no file of ours.
        static void Copy(string from, string dir)
        {
            Directory.CreateDirectory(Path.Combine(dir, "save6"));
            foreach (string f in new[] { SaveGameFiles.MainName, SaveGameFiles.ScriptName, SaveGameFiles.AiName })
                File.Copy(Path.Combine(from, f), Path.Combine(dir, "save6", f));
        }

        // Each named person of a new game has the very orders it has in at least one of the original's own saves.
        [LibraryDataFact]
        public void OrdersAreTheOriginals()
        {
            string[] names = { "HAMMER", "CAMP_REV_3", "CAMP_REV_4", "CAMP_REV_12", "WM_BRIG_HUNT_1" };
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ConcurrentBag<Tuple<string, AiShared>> theirs = new ConcurrentBag<Tuple<string, AiShared>>();
            Parallel.ForEach(Saves(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, o =>
            {
                SaveGameFiles files = SaveGameFiles.ReadDirectory(o);
                string error;
                AiSaveFile ai = AiSaveReader.TryRead(files.Ai, AiSaveLayout.FromGameData(fs, files.Main), out error);
                if (ai == null)
                    return;
                int i = 0;
                foreach (PersonRecord r in files.Main.Persons)
                    theirs.Add(Tuple.Create(r.Name, Orders(ai.Actors[i++])));
                foreach (List<byte[]> g in files.Main.LevelLimbo)
                    foreach (byte[] b in g)
                        theirs.Add(Tuple.Create(new LimboPersonRecord(b).Name, Orders(ai.Actors[i++])));
            });
            InTemp(dir =>
            {
                Saved v = Save(fs, Journey(fs, "eriv", "revcamp", "emoors", "eriv"), dir, 6);
                int same = 0, known = 0;
                List<string> wrong = new List<string>();
                int i = 0;
                List<string> all = new List<string>();
                foreach (PersonRecord r in v.Files.Main.Persons)
                    all.Add(r.IsPlayer() ? null : r.Name);
                foreach (List<byte[]> g in v.Files.Main.LevelLimbo)
                    foreach (byte[] b in g)
                        all.Add(new LimboPersonRecord(b).Name);
                foreach (string name in all)
                {
                    AiShared ours = Orders(v.Ai.Actors[i++]);
                    bool any = false, equal = false;
                    foreach (Tuple<string, AiShared> t in theirs)
                        if (name != null && t.Item1 == name && t.Item2 != null)
                        {
                            any = true;
                            equal |= AiOrderCompare.Same(ours, t.Item2);
                        }
                    known += any ? 1 : 0;
                    same += equal ? 1 : 0;
                    if (any && !equal)
                        output.WriteLine("differs: " + name);
                    if (Array.IndexOf(names, name) >= 0 && !equal)
                        wrong.Add(name + (any ? "" : " (not in any original save)"));
                }
                output.WriteLine(same + " of " + known);
                Assert.Empty(wrong);
                Assert.True(same >= known * 3 / 4, same + " of " + known);
            });
        }

        // Nothing happened: the file stays as the original wrote it, also when our own save is loaded and saved again.
        [LibraryDataFact]
        public void OrdersNobodyChangedStayAsTheyAre()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                Copy(Smithy(), dir);
                byte[] ai = File.ReadAllBytes(Path.Combine(dir, "save6", SaveGameFiles.AiName));
                PlaySession s = Load(fs, Session(fs), dir, 6);
                Assert.Equal("Sequence(random, 2)", s.Combat.Find("HAMMER").Actor.Control.Describe());   // the anvil and the forge
                Assert.Equal(ai, Save(fs, s, dir, 7).Files.Ai);
                s = Load(fs, s, dir, 7);
                Assert.Equal(ai, Save(fs, s, dir, 8).Files.Ai);
            });
        }

        // A script gives someone of an original save other orders, or takes them away: that one record changes and no other.
        [LibraryDataFact]
        public void ChangedOrdersAreWritten()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                Copy(Smithy(), dir);
                PlaySession s = Load(fs, Session(fs), dir, 6);
                Saved before = Save(fs, s, dir, 7);
                s.Script.Engine.ExecuteNow("Wander HAMMER");
                Saved wander = Save(fs, s, dir, 8);
                Only("HAMMER", before, wander);
                byte[] r;
                string where;
                Assert.Equal(0x2a, Inner(Orders(wander.Find("HAMMER", out r, out where))).ClassId);

                // the same after a load of ours, and on the level he is left on
                s = Load(fs, s, dir, 8);
                Assert.Equal(wander.Files.Ai, Save(fs, s, dir, 9).Files.Ai);
                s.EnterLevel(LevelLoader.Load(fs, "nforest"), LevelObjects.Load(fs, "nforest", null), null);
                AiShared away = Orders(Save(fs, s, dir, 10).Find("HAMMER", out r, out where));
                Assert.NotNull(where);
                Assert.True(AiOrderCompare.Same(Orders(wander.Find("HAMMER", out r, out where)), away));

                s = Load(fs, s, dir, 8);
                s.Script.Engine.ExecuteNow("StopC HAMMER");
                Saved stopped = Save(fs, s, dir, 11);
                Only("HAMMER", wander, stopped);
                Assert.Null(Orders(stopped.Find("HAMMER", out r, out where)));
                s = Load(fs, s, dir, 11);
                Assert.Null(Orders(Save(fs, s, dir, 12).Find("HAMMER", out r, out where)));
            });
        }

        // Barthelago and Laen walk after the hero: ai.dll's follow object, for ever. was: ai 0x10008090
        [LibraryDataFact]
        public void FollowIsWritten()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                Copy(Smithy(), dir);
                PlaySession s = Load(fs, Session(fs), dir, 6);
                Saved before = Save(fs, s, dir, 7);
                s.Script.Engine.ExecuteNow("Follow HAMMER P");
                Saved v = Save(fs, s, dir, 8);
                Assert.True(v.Entry.Incomplete == null || !v.Entry.Incomplete.Exists(x => x.Contains("orders")));
                Only("HAMMER", before, v);
                byte[] r;
                string where;
                AiShared a = Orders(v.Find("HAMMER", out r, out where));
                Assert.Equal(9, a.ClassId);
                Assert.Equal(0x2e, Inner(a).ClassId);
                Assert.Equal("P", (string)Inner(a).Body.Ref("+0x40").Target.Body.Find("+0x8").Data);
                s = Load(fs, s, dir, 8);
                Assert.Equal("Follow(P)", s.Combat.Find("HAMMER").Actor.Control.Describe());
                Assert.Equal(v.Files.Ai, Save(fs, s, dir, 9).Files.Ai);
            });
        }

        // Orders that differ in a detail only are other orders: here the flag a capture sets at the same frame.
        [LibraryDataFact]
        public void ADetailOfTheOrdersIsWrittenToo()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                Copy(Smithy(), dir);
                PlaySession s = Load(fs, Session(fs), dir, 6);
                string[] orders =
                {
                    "AddControl HAMMER Capture cM_DIG notify 180 First",
                    "AddControl HAMMER Capture cM_DIG notify 180 Second",
                    "AddControl HAMMER Capture cM_DIG notify 181 Second",
                };
                Saved last = Save(fs, s, dir, 7);
                for (int i = 0; i < orders.Length; i++)
                {
                    s.Script.Engine.ExecuteNow("StopC HAMMER");
                    s.Script.Engine.ExecuteNow(orders[i]);
                    Saved now = Save(fs, s, dir, 8 + i);
                    Assert.True(now.Entry.Incomplete == null, now.Entry.Incomplete == null ? "" : string.Join("; ", now.Entry.Incomplete));
                    Assert.False(last.Files.Ai.AsSpan().SequenceEqual(now.Files.Ai), orders[i]);
                    Only("HAMMER", last, now);
                    last = now;
                }
            });
        }

        // And the way to face on the same spot, where it matters.
        [Fact]
        public void TheWayToFaceIsPartOfTheOrders()
        {
            AiOrders o = new AiOrders(new AiKeyPool(), 1);
            Func<float?, AiShared> keep = angle => o.KeepPosition(o.Wander(), 100, 200, angle);
            Assert.True(AiOrderCompare.Same(keep(1.5f), keep(1.5f)));
            Assert.False(AiOrderCompare.Same(keep(1.5f), keep(3)));
            Assert.False(AiOrderCompare.Same(keep(1.5f), keep(null)));
            AiShared any = keep(null);   // the angle of one that may face anywhere is not used
            any.Body.Find("+0x14").Value = BitConverter.SingleToUInt32Bits(2);
            Assert.True(AiOrderCompare.Same(any, keep(null)));
        }

        // Every kind of order, each of its settings changed alone: no two of them count as the same.
        [Fact]
        public void NoTwoDifferentOrdersCountAsTheSame()
        {
            AiOrders o = new AiOrders(new AiKeyPool(), 1);
            Func<int, string, List<KeyValuePair<int, string>>> flag = (f, n) => new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(f, n) };
            Func<int, int, int, List<AiAttackRow>> row = (g, n, m) => new List<AiAttackRow> { new AiAttackRow { Group = (uint)g, Number = (uint)n, Action = "a", Move = (uint)m } };
            List<AiSpellRow> none = new List<AiSpellRow>();
            Func<AiShared>[] all =
            {
                () => o.Goto(1, 2, null, 0), () => o.Goto(9, 2, null, 0), () => o.Goto(1, 9, null, 0), () => o.Goto(1, 2, 1, 0),
                () => o.Goto(1, 2, 2, 0), () => o.Goto(1, 2, null, 1), () => o.Goto(1, 2, null, 2), () => o.GotoStand(1, 2, 1),
                () => o.Approach(1, 2, 50), () => o.Approach(1, 2, 60),
                () => o.Wander(), () => o.WanderIn(1, 2, 3, 4), () => o.WanderIn(9, 2, 3, 4), () => o.WanderIn(1, 9, 3, 4),
                () => o.WanderIn(1, 2, 9, 4), () => o.WanderIn(1, 2, 3, 9),
                () => o.FleeFrom("A", 0, 0), () => o.FleeFrom("B", 0, 0), () => o.FleeFrom(null, 1, 2), () => o.FleeFrom(null, 9, 2), () => o.FleeFrom(null, 1, 9),
                () => o.Capture("m", flag(1, "a")), () => o.Capture("n", flag(1, "a")), () => o.Capture("m", flag(2, "a")), () => o.Capture("m", flag(1, "b")),
                () => o.Capture("m", new List<KeyValuePair<int, string>>()),
                () => o.Sequence(new List<AiShared> { o.Wander(), o.SetFlag("a") }, 0, 0), () => o.Sequence(new List<AiShared> { o.SetFlag("a"), o.Wander() }, 0, 0),
                () => o.Sequence(new List<AiShared> { o.Wander() }, 0, 0), () => o.Sequence(new List<AiShared> { o.Wander() }, 1, 0),
                () => o.Sequence(new List<AiShared> { o.Wander() }, 2, 0), () => o.Sequence(new List<AiShared> { o.Wander(), o.SetFlag("a") }, 0, 1),
                () => o.Switch(o.Wander(), o.SetFlag("a"), null), () => o.Switch(o.SetFlag("a"), o.Wander(), null), () => o.Switch(o.Wander(), o.Wander(), null),
                () => o.Switch(o.Wander(), o.SetFlag("a"), "a"), () => o.Switch(o.Wander(), o.SetFlag("a"), "b"),
                () => o.OnSight(o.SetFlag("a")), () => o.FailCompletes(o.SetFlag("a")), () => o.UntilSuccess(o.SetFlag("a")),
                () => o.FilterToStart(o.SetFlag("a")), () => o.OnDamaged(o.SetFlag("a")), () => o.Forever(o.SetFlag("a")),
                () => o.Timeout(o.SetFlag("a"), 1, 0), () => o.Timeout(o.SetFlag("a"), 2, 0),
                () => o.Leash(o.SetFlag("a"), 1, 2, 3, 4), () => o.Leash(o.SetFlag("a"), 9, 2, 3, 4), () => o.Leash(o.SetFlag("a"), 1, 9, 3, 4),
                () => o.Leash(o.SetFlag("a"), 1, 2, 9, 4), () => o.Leash(o.SetFlag("a"), 1, 2, 3, 9),
                () => o.KeepPosition(o.SetFlag("a"), 1, 2, 1), () => o.KeepPosition(o.SetFlag("a"), 1, 2, 2), () => o.KeepPosition(o.SetFlag("a"), 1, 2, null),
                () => o.KeepPosition(o.SetFlag("a"), 9, 2, null), () => o.KeepPosition(o.SetFlag("a"), 1, 9, null),
                () => o.Look(o.Person("A"), true), () => o.Look(o.Person("B"), true), () => o.Look(o.Person("A"), false), () => o.Look(o.Point(1, 2), false),
                () => o.Look(o.Point(9, 2), false), () => o.Look(o.Point(1, 9), false), () => o.Look(o.Point(1, 9), true),
                () => o.Delay(1, 2, 0), () => o.Delay(9, 2, 0), () => o.Delay(1, 9, 0), () => o.SetFlag("a"), () => o.SetFlag("b"),
                () => o.WaitUntilDamaged(), () => o.SpiderAttack(), () => o.Follow("A"), () => o.Follow("B"),
                () => o.Attack(row(1, 2, 3), 0, none, 0, false), () => o.Attack(row(9, 2, 3), 0, none, 0, false), () => o.Attack(row(1, 9, 3), 0, none, 0, false),
                () => o.Attack(row(1, 2, 9), 0, none, 0, false), () => o.Attack(row(1, 2, 3), 1, none, 0, false), () => o.Attack(row(1, 2, 3), 0, none, 5, false),
                () => o.Attack(row(1, 2, 3), 0, none, 8, false), () => o.Attack(row(1, 2, 3), 0, none, 0, true),
                () => o.Attack(row(1, 2, 3), 0, new List<AiSpellRow> { new AiSpellRow { Action = "s", Kind = "", Condition = "" } }, 0, false),
            };
            List<string> wrong = new List<string>();
            for (int i = 0; i < all.Length; i++)
                for (int j = 0; j < all.Length; j++)
                    if (AiOrderCompare.Same(all[i](), all[j]()) != (i == j))
                        wrong.Add(i + " and " + j + ": " + all[i]().Body.Type + ", " + all[j]().Body.Type);
            Assert.Empty(wrong);
        }

        static AiShared Inner(AiShared s)
        {
            while (s.ClassId == 9)
                s = s.Body.Ref("+0x8").Target;
            return s;
        }

        static void Only(string name, Saved a, Saved b)
        {
            List<string> changed = new List<string>();
            Assert.Equal(a.Ai.Actors.Count, b.Ai.Actors.Count);
            for (int i = 0; i < a.Ai.Actors.Count; i++)
                if (!AiOrderCompare.Same(Orders(a.Ai.Actors[i]), Orders(b.Ai.Actors[i])))
                    changed.Add(i < a.Files.Main.Persons.Count ? a.Files.Main.Persons[i].Name : "#" + i);
            Assert.Equal(new[] { name }, changed);
        }

        // PushControl keeps the brigand's attack for PopControl: he goes for the hero he sees, also after a load. It was
        // lost, and he only wandered.
        [GameDataFact]
        public void PushedOrdersSurviveASave()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                PlaySession s = Journey(fs, "emoors");
                string told = s.Combat.Find("WM_BRIG_HUNT_3").Actor.Control.Describe();
                Assert.Contains("sight: ", told);
                Assert.DoesNotContain("- / ", told);
                Saved v = Save(fs, s, dir, 6);
                Assert.True(v.Entry.Incomplete == null || !v.Entry.Incomplete.Exists(x => x.Contains("orders")));
                s = Load(fs, s, dir, 6);
                Assert.Equal(told, s.Combat.Find("WM_BRIG_HUNT_3").Actor.Control.Describe());
                byte[] r;
                string where;
                AiShared first = Orders(v.Find("WM_BRIG_HUNT_3", out r, out where));
                Assert.Equal(0x12, first.ClassId);
                Assert.True(AiOrderCompare.Same(first, Orders(Save(fs, s, dir, 7).Find("WM_BRIG_HUNT_3", out r, out where))));
            });
        }

        // NF-044: Skorn's full health in the well is his health in the record, and nothing else there.
        [GameDataFact]
        public void SkornsHealingIsOnlyHisHealth()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            InTemp(dir =>
            {
                byte[][] record = new byte[2][];
                AiActorEntry[] actor = new AiActorEntry[2];
                for (int off = 0; off < 2; off++)
                {
                    PlaySession s = Session(fs);
                    s.OriginalSkornWellHealth = off == 1;
                    s.EnterLevel(LevelLoader.Load(fs, "wsoul1"), LevelObjects.Load(fs, "wsoul1", null), null);
                    s.Script.Engine.Flags.Set("gt_PURSUE_SKORN_TO_UPPERWELL", 1);
                    s.Script.EnterLevel();
                    s.Combat.Find("SKORN").Hp = 700;
                    s.Script.Engine.Flags.Set("gt_PURSUE_SKORN_TO_WSOUL", 1);
                    s.RequestLevel("wsoul", null);
                    s.EnterPendingLevel(fs);
                    Ticks(s, 5);
                    Assert.Equal(off == 1 ? 700 : 3750, s.Combat.Find("SKORN").Hp);
                    Saved v = Save(fs, s, dir, 6 + off);
                    string where;
                    actor[off] = v.Find("SKORN", out record[off], out where);
                }
                List<int> differs = new List<int>();
                for (int i = 0; i < record[0].Length; i++)
                    if (record[0][i] != record[1][i])
                        differs.Add(i);
                Assert.Equal(new[] { 0x2c, 0x2d }, differs);
                Assert.Equal(Fields(actor[1]), Fields(actor[0]));
                Assert.True(AiOrderCompare.Same(Orders(actor[1]), Orders(actor[0])));
            });
        }
    }
}
