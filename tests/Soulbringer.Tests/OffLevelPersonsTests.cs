// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Persons of other levels in a save stay in the save but not on the current level. Saves from playtests
    // (gitignored) were written by the rebuild on stemple / ravint1 over an nforest save, so their PSTART still holds
    // nforest's NF_BRIG_1..3 and ANDRUS (SaveGameFiles.PersonsLevel). The original only has the current level's
    // persons in g_obj_table (save_load_pstart_section 0x59ce40) and restores a level's limbo slot on entry only
    // (obj_restore_saved_level_persons 0x545d40, level_finish_load_and_init 0x58f810).
    public class OffLevelPersonsTests
    {
        static readonly string[] Nforest = { "NF_BRIG_1", "NF_BRIG_2", "NF_BRIG_3", "ANDRUS" };

        static string UserSave(string name)
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Soulbringer.sln"))) d = d.Parent;
            if (d == null) return null;
            string p = Path.Combine(d.FullName, "build/saves", name);
            return File.Exists(Path.Combine(p, "s_main.sav")) ? p : null;
        }

        static PlaySession Load(string dir)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            return s;
        }

        static string Save(PlaySession s)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sb-offlevel-" + Guid.NewGuid().ToString("N"));
            WorldState w = s.World;
            s.SyncWorld();
            SaveGameFiles files = w.Base;
            OriginalSave.Apply(w, files, null);
            OriginalSave.SetCameraFocus(files.Main, w.X, w.Y);
            files.WriteDirectory(dir);
            SaveService.WriteControls(dir, w, OriginalSave.NotInFiles(w, files));
            return dir;
        }

        static void AssertOnlyOwnPersons(PlaySession s)
        {
            string script = File.ReadAllText(GameFileSystem.FromEnvironment().Resolve("data/script/" + s.World.Level + ".s"));
            Assert.NotEmpty(s.Combat.Npcs);
            foreach (Fighter f in s.Combat.Npcs)
            {
                Assert.DoesNotContain(f.Name, Nforest);
                // every active person is one the level's own script places or names
                Assert.True(script.IndexOf(f.Name, StringComparison.OrdinalIgnoreCase) >= 0, f.Name + " is not of " + s.World.Level);
            }
            foreach (string n in Nforest)
            {
                Assert.Null(s.Combat.Find(n));
                Assert.NotNull(s.World.Persons.Find("nforest", n));
                Assert.Null(s.World.Persons.Find(s.World.Level, n));
            }
            Assert.DoesNotContain(s.World.Persons.Persons, p => Array.IndexOf(Nforest, p.Name) >= 0
                && !string.Equals(p.Level, "nforest", StringComparison.OrdinalIgnoreCase));
        }

        [GameDataTheory]
        [InlineData("user-mortan", "stemple", new[] { "BISHOP", "SB_SKEL_1" })]
        [InlineData("user-ravint1", "ravint1", new[] { "ELSBETH", "ELSBETH_BODY", "RKI_SKEL_1", "RAV_SPIDER_1" })]
        public void UserSaveKeepsNorthernForestPersonsOffTheLevel(string name, string level, string[] expected)
        {
            string dir = UserSave(name);
            if (dir == null) return;
            PlaySession s = Load(dir);
            Assert.Equal(level, s.World.Level);
            Assert.Equal("nforest", s.World.Base.PersonsLevel);
            AssertOnlyOwnPersons(s);
            foreach (string n in expected)
                Assert.NotNull(s.Combat.Find(n));
            SavedPerson andrus = s.World.Persons.Find("nforest", "ANDRUS");
            Assert.NotNull(andrus.Control);

            // The next save upgrades it to the original's layout: nforest's PSTART goes to nforest's limbo slot, the
            // header level's slot becomes PSTART with the hero last; no "pstart" line any more.
            SaveMainFile before = SaveGameFiles.ReadDirectory(dir).Main;
            string saved = Save(s);
            try
            {
                Assert.Equal(File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.AiName)), File.ReadAllBytes(Path.Combine(saved, SaveGameFiles.AiName)));
                SaveMainFile after = SaveGameFiles.ReadDirectory(saved).Main;
                Assert.Equal("P", after.Persons[after.Persons.Count - 1].Name);
                foreach (PersonRecord r in after.Persons)
                    Assert.DoesNotContain(r.Name, Nforest);
                int nf = s.World.LevelSlots.FindIndex(l => l == "nforest");
                List<string> parked = after.LevelLimbo[nf].ConvertAll(b => new LimboPersonRecord(b).Name);
                foreach (string n in Nforest)
                    Assert.Contains(n, parked);
                Assert.Null(s.World.Base.PersonsLevel);
                string side = File.ReadAllText(Path.Combine(saved, ControlSaveFile.Name));
                Assert.DoesNotContain("pstart\t", side);
                Assert.Contains("aistale\n", side);
                // no copies of them on the levels saved on (the old saves' sidecars had one set per level)
                foreach (string line in side.Split('\n'))
                    foreach (string n in Nforest)
                        Assert.False(line.StartsWith("body\t") && line.Contains("\t" + n + "\t"), line);
                PlaySession again = Load(saved);
                AssertOnlyOwnPersons(again);
                foreach (string n in Nforest)
                {
                    SavedPerson a = s.World.Persons.Find("nforest", n), b = again.World.Persons.Find("nforest", n);
                    Assert.Equal(a.X, b.X);
                    Assert.Equal(a.Y, b.Y);
                    Assert.Equal(a.Hp, b.Hp);
                }
            }
            finally
            {
                Directory.Delete(saved, true);
            }
        }

        [GameDataFact]
        public void UserSaveBringsThemBackInTheNorthernForest()
        {
            string dir = UserSave("user-mortan");
            if (dir == null) return;
            PlaySession s = Load(dir);
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, "nforest"), LevelObjects.Load(fs, "nforest", null), null);
            Assert.Equal("nforest", s.Level.Directory);
            foreach (string n in Nforest)
            {
                SavedPerson p = s.World.Persons.Find("nforest", n);
                Fighter f = s.Combat.Find(n);
                Assert.NotNull(f);
                Assert.Equal(p.X, f.Mover.X);
                Assert.Equal(p.Y, f.Mover.Y);
            }
            Assert.DoesNotContain(s.Combat.Npcs, f => f.Name == "BISHOP");
        }
    
        // The writer side: saving on another level than the files' (an nforest save, then southsq) records the PSTART
        // level, and the reload keeps nforest's persons off southsq.
        [ForestSaveFact]
        public void SaveOnAnotherLevelRecordsThePstartLevel()
        {
            string dir = ForestPerformanceTests.SaveDirectory();
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Load(dir);
            Assert.Equal("nforest", s.Level.Directory);
            Assert.Null(s.World.Base.PersonsLevel);
            List<string> forest = s.Combat.Npcs.ConvertAll(f => f.Name);
            Assert.NotEmpty(forest);
            s.EnterLevel(LevelLoader.Load(fs, "southsq"), LevelObjects.Load(fs, "southsq", null), null);
            string saved = Save(s);
            try
            {
                Assert.Equal("southsq", s.World.Base.Main.LevelName());
                Assert.DoesNotContain("pstart\t", File.ReadAllText(Path.Combine(saved, ControlSaveFile.Name)));
                // field level: nforest's PSTART is in nforest's limbo slot as level_unload_objects_to_limbo writes it
                SaveMainFile orig = SaveGameFiles.ReadDirectory(dir).Main;
                SaveMainFile now = SaveGameFiles.ReadDirectory(saved).Main;
                int nf = s.World.LevelSlots.FindIndex(l => l == "nforest");
                int sq = s.World.LevelSlots.FindIndex(l => l == "southsq");
                List<byte[]> slot = now.LevelLimbo[nf];
                int start = orig.LevelLimbo[nf].Count;   // persons the save had no record for come after them
                Assert.True(slot.Count >= start + orig.Persons.Count - 1);
                int k = start;
                for (int i = orig.Persons.Count - 1; i >= 0; i--)
                {
                    PersonRecord o = orig.Persons[i];
                    if (o.IsPlayer())
                        continue;   // taken back out for southsq
                    LimboPersonRecord r = new LimboPersonRecord(slot[k++]);
                    Assert.Equal(o.Name, r.Name);
                    Assert.Equal(nf, r.LevelIndex);
                    Assert.Equal(o.SlotEnabled.Length / 4, r.SlotCount);
                    Assert.Equal(o.SlotEnabled, r.Raw.AsSpan(0x1d0, o.SlotEnabled.Length).ToArray());
                    Assert.Equal(o.RandSeed, r.RandSeed);
                    if (!s.World.Persons.Find("nforest", o.Name).Dead || o.Hp <= 0)
                        Assert.Equal(o.ActorExtra, r.ActorExtra);
                    Assert.Equal(0, SaveBytes.GetInt(r.Raw, 0x264));
                    SavedPerson sp = s.World.Persons.Find("nforest", o.Name);
                    Assert.Equal((int)sp.X, r.MapX);
                    Assert.Equal((int)sp.Y, r.MapY);
                    // GameObj bytes: the original's, except hp written by ApplyPersons
                    byte[] a = (byte[])o.Raw.Clone(), b = r.Raw.AsSpan(0, PersonRecord.Size).ToArray();
                    a[0x2c] = b[0x2c]; a[0x2d] = b[0x2d];
                    Assert.Equal(a, b);
                }
                // southsq's PSTART: its slot restored last to first, then the hero
                List<string> expect = orig.LevelLimbo[sq].ConvertAll(x => new LimboPersonRecord(x).Name);
                expect.Reverse();
                expect.Add("P");
                // (after the hero: persons the save had no record for)
                Assert.Equal(expect, now.Persons.ConvertAll(x => x.Name).GetRange(0, expect.Count));
                Assert.Empty(now.LevelLimbo[sq]);
                Assert.Equal(orig.Player().Raw.AsSpan(0, 0x18).ToArray(), now.Player().Raw.AsSpan(0, 0x18).ToArray());
                PlaySession again = Load(saved);
                Assert.Equal("southsq", again.Level.Directory);
                // southsq's PSTART persons keep their positions (s_ai.sav is stale: body lines carry them)
                foreach (PersonRecord r in now.Persons)
                {
                    if (r.IsPlayer())
                        continue;
                    SavedPerson a = s.World.Persons.Find("southsq", r.Name), b = again.World.Persons.Find("southsq", r.Name);
                    Assert.True(b.HasPosition, r.Name);
                    Assert.Equal(a.X, b.X);
                    Assert.Equal(a.Y, b.Y);
                    Assert.Equal(a.Hp, b.Hp);
                }
                Assert.Equal(s.Combat.Npcs.ConvertAll(f => f.Name).Count, again.Combat.Npcs.Count);
                foreach (string n in forest)
                {
                    Assert.Null(again.Combat.Find(n));
                    Assert.NotNull(again.World.Persons.Find("nforest", n));
                }
            }
            finally
            {
                Directory.Delete(saved, true);
            }
        }

        // GARGOS_DEMON is named by talen's script and not by barrowin's. Alone on barrowin he stays there; only a
        // sidecar from before the "pheader" line leaves his level to InferPersonsLevel.
        [GameDataFact]
        public void PersonTheLevelScriptDoesNotNameStaysWhereHeWasSaved()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "barrowin"), LevelObjects.Load(fs, "barrowin", null));
            new ScriptWorld(s);
            s.Combat.Npcs.Clear();
            Fighter body = s.Combat.Spawn("GARGOS_DEMON", s.Combat.ProfileOfPerson("GARGOS_DEMON"), 10000, 10000, 0);
            s.Combat.Damage(body, body.Hp + 10000, null);
            body.Frozen = true;   // a pose line, so that there is a sidecar
            string dir = Path.Combine(Path.GetTempPath(), "sb-offlevel-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService service = new SaveService { SaveDir = dir, FallbackDir = fs.ResolveDirectory("data/save") };
                string error;
                Assert.True(service.Save(s, 8, "one person", out error), error);
                WorldState w = service.Load(fs, s.Items, 8, out error);
                Assert.Null(error);
                Assert.NotNull(w.Persons.Find("barrowin", "GARGOS_DEMON"));
                Assert.Null(w.Persons.Find("talen", "GARGOS_DEMON"));

                string side = Path.Combine(dir, "save8", ControlSaveFile.Name);
                string text = File.ReadAllText(side);
                Assert.Contains("\npheader\n", text);
                File.WriteAllText(side, text.Replace("\npheader\n", "\n"));
                w = service.Load(fs, s.Items, 8, out error);
                Assert.NotNull(w.Persons.Find("talen", "GARGOS_DEMON"));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
