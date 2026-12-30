// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;
using static Soulbringer.Tests.AiLevelChangeTests;

namespace Soulbringer.Tests
{
    // NF-032: s_ai.sav rebuilt for a level change, persons killed in the rebuild written as dead bodies, and the
    // incomplete tag (docs/formats/savegame.md 5.7, docs/save-provenance.md).
    public class AiLevelChangeTests
    {
        readonly ITestOutputHelper output;

        public AiLevelChangeTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        internal static List<string> Dirs()
        {
            List<string> list = new List<string>();
            foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
                list.Add(o.Dir);
            return list;
        }

        internal static AiSaveFile Parse(GameFileSystem fs, SaveGameFiles s)
        {
            return AiSaveReader.Read(s.Ai, AiSaveLayout.FromGameData(fs, s.Main));
        }

        static ItemCatalog catalog;

        internal static WorldState Load(GameFileSystem fs, SaveGameFiles s)
        {
            if (catalog == null) catalog = ItemCatalog.Load(fs);
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(s, catalog, w);
            return w;
        }

        // (name, level) -> character type of every person record of a parsed file
        static Dictionary<string, int> Types(SaveGameFiles s, AiSaveFile f, List<string> slots)
        {
            Dictionary<string, int> d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int k = 0;
            foreach (PersonRecord r in s.Main.Persons)
                d[s.Main.LevelName() + "/" + r.Name] = f.Actors[k++].CharacterType;
            for (int g = 0; g < s.Main.LevelLimbo.Count; g++)
                for (int i = 0; i < s.Main.LevelLimbo[g].Count; i++)
                    d[(g < slots.Count ? slots[g] : "#" + g) + "/" + s.Main.Limbo(g, i).Name] = f.Actors[k++].CharacterType;
            return d;
        }

        // The hero's spot in an original save of `level` (a place the original had him standing on).
        static float[] HeroSpot(GameFileSystem fs, string level)
        {
            foreach (string d in Dirs())
            {
                SaveGameFiles b = SaveGameFiles.ReadDirectory(d);
                if (!string.Equals(b.Main.LevelName(), level, StringComparison.OrdinalIgnoreCase)) continue;
                AiSaveFile f = Parse(fs, b);
                AiActorEntry h = f.Actors[b.Main.Persons.IndexOf(b.Main.Player())];
                return new float[] { AiActorPlacement.MapX(h), AiActorPlacement.MapY(h) };
            }
            return null;
        }

        // Every original save saved on every other level an original save exists for: the file is rebuilt from the
        // source's own records over the target level's sections, parses, round-trips, has one actor per person in
        // the s_main order, in the form the person's place needs, and the persons stand where the rebuild had them.
        [GameDataFact]
        public void LevelChangeSaveIsAssembledFromOriginalSaves()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            OriginalSave.EnableAiParser(fs);
            List<string> dirs = Dirs();
            HashSet<string> levels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string d in dirs) levels.Add(SaveGameFiles.ReadDirectory(d).Main.LevelName());
            int tested = 0;
            lock (AiSavePersonWriteTests.SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = true;
                try
                {
                    foreach (string dir in dirs)
                    {
                        foreach (string to in levels)
                        {
                            SaveGameFiles s = SaveGameFiles.ReadDirectory(dir);
                            string from = s.Main.LevelName();
                            if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) continue;
                            AiSaveFile c = Parse(fs, s);
                            WorldState w = Load(fs, s);
                            Dictionary<string, int> types = Types(s, c, w.LevelSlots);
                            float[] spot = HeroSpot(fs, to);
                            w.Level = to;
                            w.X = spot[0];
                            w.Y = spot[1];
                            w.HasPosition = true;
                            OriginalSave.Apply(w, s, null, dirs);
                            string name = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(dir))) + " -> " + to;
                            Assert.True(s.Incomplete.TrueForAll(x => !x.StartsWith("s_ai.sav", StringComparison.Ordinal)), name + ": " + string.Join("; ", s.Incomplete));
                            Assert.True(s.AiMatchesPersons(), name);
                            AiSaveFile g = Parse(fs, s);
                            Assert.Equal(AiSaveLayout.ActorsOf(s.Main), g.Actors.Count);
                            Assert.True(s.Ai.AsSpan().SequenceEqual(AiSaveWriter.Write(g)), name + " round trip");
                            int k = 0, hero = -1;
                            foreach (PersonRecord r in s.Main.Persons)
                            {
                                AiActorEntry a = g.Actors[k];
                                Assert.Equal(types.ContainsKey(to + "/" + r.Name) ? types[to + "/" + r.Name] : types[from + "/" + r.Name], a.CharacterType);
                                if (r.Hp > 0)
                                    Assert.True(AiActorPlacement.HasBox(a), name + " " + r.Name + " linked");
                                else
                                    Assert.True(AiActorForm.IsDeadBody(a), name + " " + r.Name + " dead body");
                                if (r.IsPlayer())
                                    hero = k;
                                else
                                {
                                    SavedPerson p = w.Persons.Find(to, r.Name);
                                    if (p != null && p.HasPosition && r.Hp > 0)
                                    {
                                        double dx = AiActorPlacement.MapX(a) - p.X, dy = AiActorPlacement.MapY(a) - p.Y;
                                        Assert.True(Math.Sqrt(dx * dx + dy * dy) < 420 || s.Incomplete.Exists(x => x.Contains(r.Name + ": no free spot")),
                                            name + " " + r.Name + " placed at " + AiActorPlacement.MapX(a) + "," + AiActorPlacement.MapY(a) + " wanted " + p.X + "," + p.Y);
                                    }
                                }
                                k++;
                            }
                            Assert.True(hero >= 0);
                            Assert.Equal((int)s.HeroPlaced[0], AiActorPlacement.MapX(g.Actors[hero]));
                            Assert.Equal(hero, s.Main.CameraTarget());
                            for (int gi = 0; gi < s.Main.LevelLimbo.Count; gi++)
                                for (int i = 0; i < s.Main.LevelLimbo[gi].Count; i++, k++)
                                {
                                    AiActorEntry a = g.Actors[k];
                                    Assert.True(a.Link.Key == 0 && a.ListNode == 0, name + " limbo form");
                                    Assert.Equal(types[(gi < w.LevelSlots.Count ? w.LevelSlots[gi] : "#" + gi) + "/" + s.Main.Limbo(gi, i).Name], a.CharacterType);
                                }
                            // the level sections are the target level's
                            Assert.Equal(AiSaveLayout.FromGameData(fs, s.Main).TransformCount, g.Transforms.Count);
                            Assert.True(g.Time >= c.Time, name + " clock");
                            // and the rebuild reads the persons back where it had them
                            WorldState w2 = Load(fs, SaveGameFiles.Read(s.Main.Write(), s.Script.Write(), s.Ai));
                            k = 0;
                            foreach (PersonRecord r in s.Main.Persons)
                            {
                                AiActorEntry a = g.Actors[k++];
                                if (r.IsPlayer()) continue;
                                SavedPerson q = w2.Persons.Find(to, r.Name);
                                Assert.True(q != null && q.HasPosition, name + " " + r.Name + " reloaded");
                                Assert.Equal((int)a.Position.U32("+0x28"), (int)q.X);
                                Assert.Equal(r.Hp <= 0, q.Dead);
                            }
                            output.WriteLine(name + ": " + g.Actors.Count + " actors, incomplete: " + string.Join("; ", s.Incomplete));
                            tested++;
                        }
                    }
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                }
            }
            Assert.True(tested > 0 || dirs.Count < 2);
        }

        // A person killed in the rebuild on the file's level becomes a dead body: no link, a list
        // node, +0xe0/+0xe2 = its place, no task, the last frame of the fall it died in; the rebuild reloads it dead there.
        [GameDataFact]
        public void KilledPersonIsWrittenAsADeadBody()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            OriginalSave.EnableAiParser(fs);
            List<string> dirs = Dirs();
            int tested = 0;
            lock (AiSavePersonWriteTests.SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = true;
                try
                {
                    foreach (string dir in dirs)
                    {
                        SaveGameFiles s0 = SaveGameFiles.ReadDirectory(dir);
                        AiSaveFile f0 = Parse(fs, s0);
                        for (int i = 0; i < s0.Main.Persons.Count; i++)
                        {
                            PersonRecord r0 = s0.Main.Persons[i];
                            if (r0.IsPlayer() || r0.Hp <= 0 || !AiActorPlacement.HasBox(f0.Actors[i])) continue;
                            SaveGameFiles s = SaveGameFiles.ReadDirectory(dir);
                            WorldState w = Load(fs, s);
                            SavedPerson p = w.Persons.Find(s.Main.LevelName(), r0.Name);
                            p.Hp = 0;
                            OriginalSave.Apply(w, s, null, dirs);
                            AiSaveFile g = Parse(fs, s);
                            Assert.True(s.Ai.AsSpan().SequenceEqual(AiSaveWriter.Write(g)));
                            AiActorEntry a = g.Actors[i];
                            Assert.True(AiActorForm.IsDeadBody(a), r0.Name);
                            Assert.False(AiActorForm.HasTask(a));
                            Assert.Equal(f0.Actors[i].CharacterType, a.CharacterType);
                            Assert.Equal(p.Fall = 1, NewPersons.FallOf(g, a));
                            Assert.Equal((int)p.X, (int)a.Actor.U32("+0xe0"));
                            Assert.Equal((int)p.Y, (int)a.Actor.U32("+0xe2"));
                            Assert.Equal(0, s.Main.Persons[i].Hp);
                            Assert.DoesNotContain(s.Incomplete, x => x.Contains(r0.Name));
                            // the other actors are untouched
                            for (int j = 0; j < g.Actors.Count; j++)
                                if (j != i) Assert.Equal(AiActorPlacement.MapX(f0.Actors[j]), AiActorPlacement.MapX(g.Actors[j]));
                            WorldState w2 = Load(fs, SaveGameFiles.Read(s.Main.Write(), s.Script.Write(), s.Ai));
                            SavedPerson q = w2.Persons.Find(s.Main.LevelName(), r0.Name);
                            Assert.True(q.Dead);
                            Assert.Equal((int)p.X, (int)q.X);
                            Assert.Equal((int)p.Y, (int)q.Y);
                            Assert.Equal(1, q.Fall);
                            tested++;
                        }
                    }
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                }
            }
            Assert.True(tested > 0 || dirs.Count == 0);
        }

        // Through the game: kill a person in a live session, save, load the save into a new session: the person lies
        // dead where it fell, and the s_ai.sav record is the dead form.
        [GameDataFact]
        public void KilledInSessionReloadsDead()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string src = Dirs().Find(d => SaveGameFiles.ReadDirectory(d).Main.LevelName() == "voc1");
            if (src == null) return;
            string tmp = Path.Combine(Path.GetTempPath(), "sb-ailevel-" + Guid.NewGuid().ToString("N"));
            lock (AiSavePersonWriteTests.SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = true;
                try
                {
                    SaveService svc = Service(tmp, src);
                    PlaySession s = Start(fs, svc, 5);
                    Soulbringer.Combat.Fighter f = s.Combat.Find("V1_SKEL_2");
                    Assert.NotNull(f);
                    s.Combat.Damage(f, f.Hp + 1000, s.Combat.Hero);
                    Assert.True(f.Dead);
                    string err;
                    Assert.True(svc.Save(s, 6, "killed", out err), err);
                    SaveGameFiles saved = SaveGameFiles.ReadDirectory(Path.Combine(tmp, "save6"));
                    AiSaveFile g = Parse(fs, saved);
                    int idx = saved.Main.Persons.FindIndex(r => r.Name == "V1_SKEL_2");
                    Assert.True(AiActorForm.IsDeadBody(g.Actors[idx]));
                    PlaySession t = Start(fs, svc, 6);
                    Soulbringer.Combat.Fighter f2 = t.Combat.Find("V1_SKEL_2");
                    Assert.True(f2 == null || f2.Dead);
                    SavedPerson q = t.World.Persons.Find("voc1", "V1_SKEL_2");
                    Assert.True(q.Dead);
                    Assert.Equal((int)g.Actors[idx].Actor.U32("+0xe0"), (int)q.X);
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                }
            }
        }

        // No original save has a dead woman to copy: MEL's body is made from the data files, in this save and the next,
        // and she is still dead after a reload.
        [GameDataFact]
        public void KilledWomanIsADeadBodyInEverySave()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string src = Dirs().Find(d => SaveGameFiles.ReadDirectory(d).Main.LevelName() == "southsq");
            if (src == null) return;
            string tmp = Path.Combine(Path.GetTempPath(), "sb-ailevel-" + Guid.NewGuid().ToString("N"));
            lock (AiSavePersonWriteTests.SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = true;
                try
                {
                    SaveService svc = Service(tmp, src);
                    PlaySession s = Start(fs, svc, 5);
                    Soulbringer.Combat.Fighter f = s.Combat.Find("MEL");
                    Assert.NotNull(f);
                    s.Combat.Damage(f, f.Hp + 1000, s.Combat.Hero);
                    string err;
                    foreach (int slot in new[] { 6, 7 })
                    {
                        Assert.True(svc.Save(s, slot, "mel", out err), err);
                        Assert.DoesNotContain(SaveService.ReadEntry(Path.Combine(tmp, "save" + slot)).Incomplete ?? new List<string>(), x => x.Contains("MEL"));
                    }
                    PlaySession t = Start(fs, svc, 7);
                    Assert.True(svc.Save(t, 8, "mel reloaded", out err), err);
                    Assert.DoesNotContain(SaveService.ReadEntry(Path.Combine(tmp, "save8")).Incomplete ?? new List<string>(), x => x.Contains("MEL"));
                    Assert.True(t.Combat.Find("MEL").Dead);
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                }
            }
        }

        // A save dir with the source save in slot 5 and every original save as an original-provenance slot 20+.
        static SaveService Service(string tmp, string src)
        {
            Copy(src, Path.Combine(tmp, "save5"));
            int n = 20;
            foreach (string d in Dirs())
            {
                string slot = Path.Combine(tmp, "save" + n++);
                Copy(d, slot);
                SaveService.WriteEntry(slot, new SaveEntry { Id = n - 1, Name = "orig", Provenance = SaveProvenance.Original, Time = 1, PlayerLevel = 1 });
            }
            return new SaveService { SaveDir = tmp };
        }

        static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from))
                File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        }

        static PlaySession Start(GameFileSystem fs, SaveService svc, int slot)
        {
            if (catalog == null) catalog = ItemCatalog.Load(fs);
            string err;
            WorldState w = svc.Load(fs, catalog, slot, out err);
            Assert.True(w != null, err);
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, w.Level), LevelObjects.Load(fs, w.Level, null));
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            s.PendingLevel = null;
            return s;
        }

        // The tag: absent on a complete save and on one of another level, original save of it or not; set with the
        // reason when the persons' records are lost, cleared again by a later save the writer completes.
        [GameDataFact]
        public void IncompleteTagIsSetAndCleared()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string src = Dirs().Find(d => SaveGameFiles.ReadDirectory(d).Main.LevelName() == "southsq");
            if (src == null || !Dirs().Exists(d => SaveGameFiles.ReadDirectory(d).Main.LevelName() == "voc1")) return;
            string tmp = Path.Combine(Path.GetTempPath(), "sb-ailevel-" + Guid.NewGuid().ToString("N"));
            lock (AiSavePersonWriteTests.SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = true;
                try
                {
                    SaveService svc = Service(tmp, src);
                    PlaySession s = Start(fs, svc, 5);
                    string err;
                    // unchanged: complete, byte-identical, no tag in entry.json
                    Assert.True(svc.Save(s, 6, "same", out err), err);
                    Assert.True(File.ReadAllBytes(Path.Combine(src, SaveGameFiles.AiName)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(tmp, "save6", SaveGameFiles.AiName))));
                    Assert.DoesNotContain("Incomplete", File.ReadAllText(Path.Combine(tmp, "save6", "entry.json")));
                    Assert.False(SaveService.ReadEntry(Path.Combine(tmp, "save6")).IsIncomplete);

                    // a level no original save exists for: s_ai.sav is built for it
                    s.EnterLevel(LevelLoader.Load(fs, "ravcar"), LevelObjects.Load(fs, "ravcar", null), null);
                    Assert.True(svc.Save(s, 7, "ravcar", out err), err);
                    SaveEntry e7 = SaveService.ReadEntry(Path.Combine(tmp, "save7"));
                    Assert.True(e7.Incomplete == null || e7.Incomplete.TrueForAll(x => !x.StartsWith("s_ai.sav", StringComparison.Ordinal)));
                    Assert.Equal(SaveProvenance.Rebuild, e7.Provenance);
                    SaveGameFiles ravcar = SaveGameFiles.ReadDirectory(Path.Combine(tmp, "save7"));
                    Assert.Equal(AiSaveLayout.ActorsOf(ravcar.Main), Parse(fs, ravcar).Actors.Count);

                    // the records lost (a stale slot from an older build): tagged, s_ai.sav left as it is
                    s.World.Base.MarkAiStale();
                    s.World.Base.AiSource = null;
                    Assert.True(svc.Save(s, 7, "ravcar", out err), err);
                    e7 = SaveService.ReadEntry(Path.Combine(tmp, "save7"));
                    Assert.True(e7.IsIncomplete);
                    Assert.Contains(e7.Incomplete, x => x.Contains("records are not known"));
                    Assert.True(ravcar.Ai.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(tmp, "save7", SaveGameFiles.AiName))));
                    Assert.Contains("aistale", File.ReadAllText(Path.Combine(tmp, "save7", Soulbringer.Scripting.ControlSaveFile.Name)));
                    Assert.Contains(svc.ReadEntries(), x => x.Id == 7 && x.IsIncomplete);
                    Assert.True(svc.Save(Start(fs, svc, 5), 6, "same", out err), err);
                    s = Start(fs, svc, 6);

                    // from a good save to another level: rebuilt, no s_ai.sav reason
                    s.EnterLevel(LevelLoader.Load(fs, "voc1"), LevelObjects.Load(fs, "voc1", null), null);
                    Assert.True(svc.Save(s, 7, "voc1", out err), err);
                    SaveEntry e8 = SaveService.ReadEntry(Path.Combine(tmp, "save7"));
                    Assert.True(e8.Incomplete == null || e8.Incomplete.TrueForAll(x => !x.StartsWith("s_ai.sav", StringComparison.Ordinal)),
                        e8.Incomplete == null ? "" : string.Join("; ", e8.Incomplete));
                    string side = Path.Combine(tmp, "save7", Soulbringer.Scripting.ControlSaveFile.Name);
                    Assert.True(!File.Exists(side) || !File.ReadAllText(side).Contains("aistale"));
                    SaveGameFiles saved = SaveGameFiles.ReadDirectory(Path.Combine(tmp, "save7"));
                    Assert.Equal(AiSaveLayout.ActorsOf(saved.Main), Parse(fs, saved).Actors.Count);
                    LevelObjects lo = LevelObjects.Load(fs, "voc1", null);
                    Assert.Equal(lo.Width * lo.Height * 4, saved.Main.CellHeads.Length);   // IMID of the header level
                    // a second (quick)save in the same session is as good, and so is a save after reloading the slot
                    Assert.True(svc.Save(s, 8, "again", out err), err);
                    Assert.Equal(e8.Incomplete, SaveService.ReadEntry(Path.Combine(tmp, "save8")).Incomplete);
                    output.WriteLine("voc1 save: " + (e8.Incomplete == null ? "complete" : string.Join("; ", e8.Incomplete)));
                    // and it loads back on voc1 with the hero where he was saved
                    PlaySession t = Start(fs, svc, 7);
                    Assert.Equal("voc1", t.World.Level, StringComparer.OrdinalIgnoreCase);
                    Assert.True(t.World.HasPosition);
                    Assert.True(svc.Save(t, 9, "reloaded", out err), err);
                    SaveGameFiles nine = SaveGameFiles.ReadDirectory(Path.Combine(tmp, "save9"));
                    Assert.Equal(AiSaveLayout.ActorsOf(nine.Main), Parse(fs, nine).Actors.Count);
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                }
            }
        }

        // An aistale save keeps the template's camera, which follows another g_obj_table index than the hero's: the
        // hero's spot goes into s_rebuild.sav and a reload puts him there, not at the level's start point (playtest
        // 2026-11-03: saves 36-39 all reloaded at the start point).
        [GameDataFact]
        public void AiStaleSaveReloadsWhereTheHeroStood()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string src = Dirs().Find(d => SaveGameFiles.ReadDirectory(d).Main.LevelName() == "southsq");
            if (src == null) return;
            string tmp = Path.Combine(Path.GetTempPath(), "sb-ailevel-" + Guid.NewGuid().ToString("N"));
            lock (AiSavePersonWriteTests.SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = true;
                try
                {
                    SaveService svc = Service(tmp, src);
                    PlaySession s = Start(fs, svc, 5);
                    s.EnterLevel(LevelLoader.Load(fs, "ravcar"), LevelObjects.Load(fs, "ravcar", null), null);
                    float x = s.Hero.X + 300, y = s.Hero.Y - 200;
                    s.Teleport(x, y, 1.0f);
                    string err;
                    s.World.Base.MarkAiStale();
                    s.World.Base.AiSource = null;
                    Assert.True(svc.Save(s, 7, "ravcar", out err), err);
                    Assert.Contains("aistale", File.ReadAllText(Path.Combine(tmp, "save7", Soulbringer.Scripting.ControlSaveFile.Name)));
                    PlaySession t = Start(fs, svc, 7);
                    Assert.Equal("ravcar", t.World.Level, StringComparer.OrdinalIgnoreCase);
                    Assert.True(Math.Abs(t.Hero.X - x) < 1 && Math.Abs(t.Hero.Y - y) < 1,
                        "reloaded at " + t.Hero.X + "," + t.Hero.Y + ", saved at " + x + "," + y);
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                }
            }
        }

        // s_main's IMID has one dword per map cell of the header level (<map>.hed width x height) in every sample:
        // the original reads exactly that many (save_load_world_sections), so a level change must resize it.
        [GameDataFact]
        public void ImidMatchesTheHeaderLevelInEverySample()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<string> dirs = Dirs();
            dirs.AddRange(SaveFormatTests.SampleDirs());
            int n = 0;
            foreach (string d in dirs)
            {
                if (!File.Exists(Path.Combine(d, SaveGameFiles.MainName))) continue;
                SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName)));
                LevelObjects lo = LevelObjects.Load(fs, m.LevelName(), null);
                Assert.True(lo.Width * lo.Height * 4 == m.CellHeads.Length, d + ": " + m.LevelName());
                n++;
            }
            Assert.True(n > 0 || dirs.Count == 0);
        }

        // The person order mapping survives duplicate names and moves between PSTART and LSTART.
        [Fact]
        public void MatchOrderFollowsPersons()
        {
            List<string> was = new List<string> { "A", "P", "B", "1:C", "1:A", "2:D" };
            List<string> now = new List<string> { "C", "P", "1:A", "2:D", "0:B", "0:A" };
            List<int> m = OriginalSave.MatchOrder(was, now);
            Assert.Equal(new List<int> { 3, 1, 4, 5, 2, 0 }, m);
        }

        [Fact]
        public void CompleteEntryHasNoTag()
        {
            string json = System.Text.Json.JsonSerializer.Serialize(new SaveEntry { Name = "x", Provenance = SaveProvenance.Rebuild },
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
            Assert.DoesNotContain("Incomplete", json);
            json = System.Text.Json.JsonSerializer.Serialize(new SaveEntry { Name = "x", Incomplete = new List<string> { "why" } },
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
            Assert.Contains("\"Incomplete\":[\"why\"]", json);
        }
    }

    // Flips OriginalSave.AiWriter, which every concurrent save would read: runs alone.
    [Collection(SerialCollection.Name)]
    public class AiWriterSwitchTests
    {
        // Switch off (SB_AI_WRITER=0): a level change and a kill write what they wrote before (s_ai.sav unchanged, no tag).
        [GameDataFact]
        public void SwitchOffKeepsTodaysOutput()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            OriginalSave.EnableAiParser(fs);
            List<string> dirs = Dirs();
            string src = dirs.Find(d => SaveGameFiles.ReadDirectory(d).Main.LevelName() == "southsq");
            if (src == null) return;
            lock (AiSavePersonWriteTests.SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = false;
                try
                {
                    SaveGameFiles s = SaveGameFiles.ReadDirectory(src);
                    byte[] ai = (byte[])s.Ai.Clone();
                    WorldState w = Load(fs, s);
                    w.Level = "voc1";
                    OriginalSave.Apply(w, s, null, dirs);
                    Assert.True(ai.AsSpan().SequenceEqual(s.Ai));
                    Assert.Null(s.Incomplete);
                    Assert.Null(s.AiSource);
                    Assert.False(s.AiMatchesPersons());

                    s = SaveGameFiles.ReadDirectory(src);
                    w = Load(fs, s);
                    AiSaveFile f0 = Parse(fs, s);
                    int i = s.Main.Persons.FindIndex(r => !r.IsPlayer() && r.Hp > 0);
                    SavedPerson p = w.Persons.Find(s.Main.LevelName(), s.Main.Persons[i].Name);
                    p.Hp = 0;
                    OriginalSave.Apply(w, s, null, dirs);
                    Assert.True(ai.AsSpan().SequenceEqual(s.Ai));
                    Assert.Null(s.Incomplete);
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                }
            }
        }
    }
}
