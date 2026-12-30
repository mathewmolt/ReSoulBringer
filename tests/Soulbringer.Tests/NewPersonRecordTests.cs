// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Items;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The records the rebuild makes for persons it placed itself (NewPersons, docs/formats/savegame.md 5.9), against the
    // records the original made for the same persons in its own saves.
    public class NewPersonRecordTests
    {
        // Random or a pointer in the original: the two phases, the points' key.
        static readonly string[] AnyValue = { "+0xc", "+0x10", "+0xe4", "+0xec" };

        class Person
        {
            public string Save, Name, Level;
            public bool Current;
            public byte[] Raw;
            public byte[] Shown;
            public int Extra;
            public AiSaveFile File;
            public AiActorEntry Actor;
            public SavedPerson Saved;
            public NewPersons Maker;
        }

        static IEnumerable<Person> Persons(GameFileSystem fs, ItemCatalog items, OriginalSaveFixtureTests.OriginalSave_ o)
        {
            if (o.Name.EndsWith("save-1"))
                yield break;   // the autosave the game came with: made with other data (the spider's step, some skills)
            SaveGameFiles s = SaveGameFiles.ReadDirectory(o.Dir);
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(s, items, w);
            string error;
            AiSaveFile f;
            f = AiSaveReader.TryRead(s.Ai, AiSaveLayout.FromGameData(fs, s.Main), out error);
            if (f == null || f.Actors.Count != AiSaveLayout.ActorsOf(s.Main))
                yield break;
            NewPersons maker = new NewPersons(w, s);
            int k = 0;
            foreach (PersonRecord r in s.Main.Persons)
            {
                AiActorEntry a = f.Actors[k++];
                if (!r.IsPlayer())
                    yield return Describe(new Person { Save = o.Name, Name = r.Name, Level = s.Main.LevelName(), Current = true, Raw = r.Raw, Shown = r.SlotEnabled, Extra = r.ActorExtra, File = f, Actor = a, Maker = maker }, w);
            }
            for (int g = 0; g < s.Main.LevelLimbo.Count; g++)
                for (int i = 0; i < s.Main.LevelLimbo[g].Count; i++)
                {
                    LimboPersonRecord r = s.Main.Limbo(g, i);
                    PersonRecord p = SaveLimbo.Restore(r);
                    if (r.Name != "P")
                        yield return Describe(new Person { Save = o.Name, Name = r.Name, Level = g < w.LevelSlots.Count ? w.LevelSlots[g] : "#" + g, Raw = p.Raw, Shown = p.SlotEnabled, Extra = r.ActorExtra, File = f, Actor = f.Actors[k], Maker = maker }, w);
                    k++;
                }
        }

        // The person as the rebuild would remember it, from what the original's files say of it.
        static Person Describe(Person p, WorldState w)
        {
            SavedPerson was = w.Persons.Find(p.Level, p.Name);
            SavedPerson s = new SavedPerson { Name = p.Name, Level = p.Level, HasPosition = true };
            AiRecord a = p.Actor.Actor, at = p.Actor.Position;
            bool placed = a.U32("+0xe0") != 0 && SaveBytes.GetShort(p.Raw, 0x2c) <= 0;   // a body's place
            s.X = placed ? a.U32("+0xe0") : at.U32("+0x28");
            s.Y = placed ? a.U32("+0xe2") : at.U32("+0x2a");
            s.Heading = at.F32("+0x24");
            s.Hp = SaveBytes.GetShort(p.Raw, 0x2c);
            s.HpMax = SaveBytes.GetShort(p.Raw, 0x2e);
            s.ExperienceValue = SaveBytes.GetInt(p.Raw, 0x34);
            s.HasExperienceValue = true;
            s.Weapon = was != null ? was.Weapon : null;
            s.Frozen = (a.U32("+0x30") & 1) != 0;
            s.Fall = s.Dead ? NewPersons.FallOf(p.File, p.Actor) : 0;
            if (a.U32("+0x14") != 0) s.Control = new Soulbringer.Scripting.ControlRecord { Done = true };
            string motion = MotionName(p.File, p.Actor);
            if (motion != null && a.U32("+0x50") == 5)
                s.HeldMotion = motion.Substring(motion.IndexOf('\\') + 1);
            else if (motion != null)
                s.McapTime = a.U32("+0x168");
            p.Saved = s;
            return p;
        }

        static string MotionName(AiSaveFile f, AiActorEntry a)
        {
            AiRef r = a.Actor.Ref("+0xa4");
            while (r.Target.Body.Ref("source") != null)
                r = r.Target.Body.Ref("source");
            uint key = r.Target.Body.U32("source");
            AiMotionCacheEntry m = f.Motions.Find(x => (uint)x.Field08 == key);
            return m == null ? null : m.Name;
        }

        // Never moved since it was made (its points were never sampled), and with no order to follow.
        static bool Untouched(AiActorEntry a)
        {
            uint state = a.Actor.U32("+0x50");   // 0 stands, 2 fell, 5 in a capture; else it is walking, turning or fighting
            return ((uint[])a.Actor.Find("array+0xe4").Data).All(v => v == 0) && !AiActorForm.HasTask(a) && (state == 0 || state == 2 || state == 5);
        }

        // Every value of a record by its path, the shared motion wrappers' and the snapshots' included.
        static SortedDictionary<string, string> Flat(AiSaveFile f, AiRecord r, string at = "", SortedDictionary<string, string> into = null)
        {
            into = into ?? new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (AiField x in r.Fields)
            {
                string key = at + x.Name;
                if (x.Data is AiRef e)
                {
                    into[key] = e.Target == null ? "none" : e.Target.Family + " " + e.Target.ClassId;
                    if (e.Target != null)
                        Flat(f, e.Target.Body, key + ">", into);
                }
                else if (x.Data is AiRecord d)
                    Flat(f, d, key + ".", into);
                else
                    into[key] = x.Kind + " " + (at == "" && AnyValue.Contains(x.Name) ? "*" : Value(f, x));
            }
            return into;
        }

        static string Value(AiSaveFile f, AiField x)
        {
            if (x.Data is uint[] u)
                return u.Length + " or " + u.Aggregate(0u, (h, v) => h | v);
            if (x.Name == "source" || x.Name == "+0xa0")
            {
                int pair = f.PathfindPairs.FindIndex(p => p.A == (uint)x.Value || p.B == (uint)x.Value);
                AiMotionCacheEntry m = f.Motions.Find(c => (uint)c.Field08 == (uint)x.Value || (uint)c.Field0c == (uint)x.Value);
                return pair >= 0 ? "pair" + pair : m != null ? m.Name : "?" + x.Value;
            }
            if (x.Data is string str)
                return "'" + str + "'";
            return x.Data != null ? x.Data.GetType().Name : Number((uint)x.Value);
        }

        static bool Same(string a, string b)
        {
            if (a == b) return true;
            string[] x = a.Split(' '), y = b.Split(' ');
            return x.Length == 2 && y.Length == 2 && float.TryParse(x[1], out float u) && float.TryParse(y[1], out float v) && Math.Abs(Math.IEEERemainder(u - v, 2 * Math.PI)) < 0.0025 && Math.Abs(u) < 20;
        }

        static string Number(uint v)
        {
            float f = BitConverter.UInt32BitsToSingle(v);
            return v != 0 && Math.Abs(f) > 1e-5 && Math.Abs(f) < 1e7 ? f.ToString("0.000") : "0x" + v.ToString("x");
        }

        // Never set by the original for such a person, or left over: bytes of the heap (+0x100, +0x1b8..), the hit counter
        // of a fall (+0x124), the fraction of the frame (+0x58).
        static readonly string[] Leftover = { "+0x58", "+0x84", "+0xf4", "+0x100", "+0x124", "+0x150", "+0x1b8", "+0x1c0", "+0x1c4", "array+0xe8" };

        // Record bytes that come from the archetype and stay: skills, max health and mana, level, armour, elements, the
        // backpack's own item, its size.
        static readonly int[][] Fixed = { new[] { 0x18, 0x22 }, new[] { 0x2e, 0x30 }, new[] { 0x32, 0x34 }, new[] { 0x38, 0x3c },
            new[] { 0x40, 0x4e }, new[] { 0x50, 0x5e }, new[] { 0x60, 0x6e }, new[] { 0x70, 0x90 }, new[] { 0xc4, 0xc5 }, new[] { 0xc6, 0xc8 }, new[] { 0x164, 0x165 } };

        [LibraryDataFact]
        public void RecordsEqualTheOriginalsForEveryPersonOfItsSaves()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog items = ItemCatalog.Load(fs);
            List<string> wrong = new List<string>();
            int n = 0;
            Parallel.ForEach(OriginalSaveFixtureTests.OriginalSaves(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, o =>
            {
                foreach (Person p in Persons(fs, items, o))
                {
                    string why;
                    PersonRecord r = p.Maker.Record(p.Saved, SaveBytes.GetInt(p.Raw, 0x1cc), out why);
                    List<string> d = new List<string>();
                    if (r == null)
                        d.Add(why);
                    else
                    {
                        foreach (int[] range in Fixed)
                            for (int i = range[0]; i < range[1]; i++)
                                if (r.Raw[i] != p.Raw[i])
                                    d.Add("+0x" + i.ToString("x"));
                        if (r.SlotEnabled.Length != p.Shown.Length)
                            d.Add("parts");
                        if (r.ActorExtra != p.Extra)
                            d.Add("fallen mark");
                    }
                    lock (wrong)
                    {
                        n++;
                        if (d.Count > 0)
                            wrong.Add(p.Save + " " + p.Name + ": " + string.Join(" ", d));
                    }
                }
            });
            Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(20)));
            Assert.True(n > 100, n + " persons");
        }

        // Standing, fallen, on a bier (Horath, SB_SKEL) or at the end of a capture (Elsbeth): the motion and its wrappers,
        // the frame, the heading with and without the motion's turn, the flags and marks.
        [LibraryDataFact]
        public void ActorsEqualTheOriginalsOfPersonsThatNeverMoved()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog items = ItemCatalog.Load(fs);
            List<string> wrong = new List<string>();
            int n = 0;
            Parallel.ForEach(OriginalSaveFixtureTests.OriginalSaves(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, o =>
            {
                foreach (Person p in Persons(fs, items, o))
                {
                    if (!Untouched(p.Actor))
                        continue;
                    string why;
                    AiNewActor m = p.Maker.Actor(p.Saved, out why);
                    Assert.True(m != null, p.Name + ": " + why);
                    AiKeyPool pool = new AiKeyPool(p.File);
                    AiActorEntry e = m.Build(p.File, pool);
                    if (!p.Current)
                        AiActorForm.Limbo(e, m.Dead, LevelLimboSlot(p));
                    else if (m.Dead)
                        AiActorForm.Body(e, pool);
                    else
                        AiActorForm.Link(e, pool);
                    List<string> d = new List<string>();
                    SortedDictionary<string, string> x = Flat(p.File, p.Actor.Actor), y = Flat(p.File, e.Actor);
                    // Horath and his like as first placed: the original adds the point's angle twice, until he is brought back
                    bool twice = m.Pose == AiNewPose.Placed && Math.Abs(Math.IEEERemainder(p.Saved.Heading - 2 * p.Actor.Actor.F32("+0x16c") - m.Turn, 2 * Math.PI)) < 0.01 && p.Saved.Heading > 0.01;
                    foreach (string k in x.Keys.Union(y.Keys))
                    {
                        if (!p.Current && (k.EndsWith(".+0x28") || k.EndsWith(".+0x2a")))
                            continue;   // away: the place is the limbo record's, this one often 100,100
                        if (Leftover.Contains(k) || (!m.Dead && (k == "+0xe0" || k == "+0xe2")) || (twice && k.StartsWith("+0x17") || twice && k == "+0x16c"))
                            continue;
                        string u = x.TryGetValue(k, out string t0) ? t0 : "-", v = y.TryGetValue(k, out string t1) ? t1 : "-";
                        if (!Same(u, v))
                            d.Add(k + " " + u + " / " + v);
                    }
                    lock (wrong)
                    {
                        n++;
                        if (d.Count > 0)
                            wrong.Add(p.Save + " " + p.Name + " " + m.Pose + ": " + string.Join(", ", d));
                    }
                }
            });
            Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(20)));
            Assert.True(n > 5, n + " persons");
        }

        static int LevelLimboSlot(Person p)
        {
            return p.Level[0] == '#' ? -1 : LevelSlotTable.Load(GameFileSystem.FromEnvironment()).FindIndex(l => string.Equals(l, p.Level, StringComparison.OrdinalIgnoreCase));
        }
    }
}
