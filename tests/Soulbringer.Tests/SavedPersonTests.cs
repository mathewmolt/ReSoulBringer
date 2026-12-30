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
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Persons in the original saves (docs/formats/savegame.md 3.3, 3.4, 5): PSTART / LSTART records, the actor
    // positions in s_ai.sav, and the rebuild's per-level person store loaded from and written back to them.
    public class SavedPersonTests
    {
        readonly ITestOutputHelper output;

        public SavedPersonTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static IEnumerable<string> DistinctSamples()
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (string d in SaveFormatTests.SampleDirs())
            {
                string ai = Path.Combine(d, SaveGameFiles.AiName);
                if (!File.Exists(ai))
                    continue;
                byte[] main = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName));
                if (seen.Add(Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(main))))
                    yield return d;
            }
        }

        static string Lib(string name)
        {
            string lib = SampleSaves.Dir();
            string d = Path.Combine(lib, name);
            return Directory.Exists(d) ? d : null;
        }

        // Every LSTART record sits in the group of its own level slot (+0x260) and the s_ai header decodes.
        [GameDataFact]
        public void LimboRecordsAndAiHeaderDecode()
        {
            int records = 0;
            foreach (string d in DistinctSamples())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                for (int g = 0; g < s.Main.LevelLimbo.Count; g++)
                {
                    for (int i = 0; i < s.Main.LevelLimbo[g].Count; i++)
                    {
                        LimboPersonRecord r = s.Main.Limbo(g, i);
                        Assert.Equal(g, r.LevelIndex);
                        Assert.False(string.IsNullOrEmpty(r.Name));
                        Assert.InRange(r.SlotCount, 1, LimboPersonRecord.MaxSlots);
                        Assert.InRange(r.MapX, 0, 65535);
                        Assert.InRange(r.MapY, 0, 65535);
                        records++;
                    }
                }
                SaveAiFile ai = SaveAiFile.Read(s.Ai);
                Assert.Equal(12, ai.Version);
                Assert.InRange(ai.HeaderEnd, 48, s.Ai.Length);
                foreach (AiMotionEntry e in ai.Motions)
                    Assert.StartsWith("special\\", e.Name.ToLowerInvariant());
            }
            output.WriteLine(records + " limbo records");
        }

        // Load (with the AI file) + write back changes no byte of any of the three files.
        [GameDataFact]
        public void LoadThenApplyKeepsAllThreeFiles()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            Soulbringer.Items.ItemCatalog items = Soulbringer.Items.ItemCatalog.Load(fs);
            int n = 0;
            foreach (string d in DistinctSamples())
            {
                byte[] main = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName));
                byte[] script = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.ScriptName));
                byte[] ai = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.AiName));
                WorldState w = WorldState.NewGame(fs);
                OriginalSave.Load(SaveGameFiles.Read(main, script, (byte[])ai.Clone()), items, w);
                SaveGameFiles t = SaveGameFiles.Read(main, script, (byte[])ai.Clone());
                OriginalSave.Apply(w, t, null);
                Assert.True(main.AsSpan().SequenceEqual(t.Main.Write()), "s_main " + d);
                Assert.True(script.AsSpan().SequenceEqual(t.Script.Write()), "s_script " + d);
                Assert.True(ai.AsSpan().SequenceEqual(t.Ai), "s_ai " + d);
                n++;
            }
            output.WriteLine(n + " saves");
        }

        // The current level's persons are located in s_ai.sav for (nearly) every sample, the hero at the camera focus.
        [GameDataFact]
        public void CurrentPersonPositionsAreLocated()
        {
            int ok = 0, all = 0;
            foreach (string d in DistinctSamples())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                List<AiActorPosition> at = OriginalSave.CurrentActorPositions(s);
                all++;
                if (at == null)
                {
                    output.WriteLine("not located: " + d + " (" + s.Main.Persons.Count + " persons)");
                    continue;
                }
                ok++;
                Assert.Equal(s.Main.Persons.Count, at.Count);
            }
            output.WriteLine(ok + " / " + all + " located");
            Assert.True(ok * 10 >= all * 9, ok + " / " + all);

            string cave = Lib("cave/save/save-1");
            if (cave == null)
                return;
            SaveGameFiles c = SaveGameFiles.ReadDirectory(cave);
            List<AiActorPosition> p = OriginalSave.CurrentActorPositions(c);
            Assert.NotNull(p);
            string[] names = { "P", "ALLIS", "ER_BRIG_2", "ER_SPIDER_2" };
            int[] xy = { 20102, 4464, 20097, 4185, 11090, 10675, 13720, 16090 };
            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(names[i], c.Main.Persons[i].Name);
                Assert.Equal(xy[i * 2], p[i].X);
                Assert.Equal(xy[i * 2 + 1], p[i].Y);
            }
        }

        // ---- the play session ----

        static PlaySession LoadSlot(GameFileSystem fs, string lib, int slot, out ScriptWorld scripts, out SaveService svc, out WorldState w)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
            scripts = new ScriptWorld(s);
            svc = new SaveService();
            svc.SaveDir = Path.Combine(Path.GetTempPath(), "sb-person-test-" + Guid.NewGuid().ToString("N"));
            svc.FallbackDir = lib;
            string err;
            w = svc.Load(fs, s.Items, slot, out err);
            Assert.Null(err);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            QuestTests.Run(s, scripts, 30);
            return s;
        }

        static void Cleanup(SaveService svc)
        {
            if (Directory.Exists(svc.SaveDir))
                Directory.Delete(svc.SaveDir, true);
        }

        static bool IsDead(ScriptWorld scripts, string name)
        {
            bool known;
            bool r = scripts.Query("ISDEAD-" + name, out known);
            Assert.True(known);
            return r;
        }

        // eriv autosave on entry (after SETUP placed him): ER_BRIG_2 is back alive where the save had him, and the
        // other levels' persons are in the store.
        [GameDataFact]
        public void LivingBrigandComesBackFromASave()
        {
            string lib = Lib("cave/save");
            if (lib == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ScriptWorld scripts;
            SaveService svc;
            WorldState w;
            PlaySession s = LoadSlot(fs, lib, -1, out scripts, out svc, out w);
            Assert.Equal("eriv", s.Level.Directory);
            Assert.True(s.World.Flags.Has("gd_PLACED_ER_BRIGAND_2"));
            Fighter f = s.Combat.Find("ER_BRIG_2");
            Assert.NotNull(f);
            Assert.True(f.Alive());
            Assert.Equal(15, f.Hp);
            Assert.InRange(f.HomeX, 11090 - 1, 11090 + 1);
            Assert.InRange(f.HomeY, 10675 - 1, 10675 + 1);
            Assert.False(IsDead(scripts, "ER_BRIG_2"));
            output.WriteLine("ER_BRIG_2 at " + f.Mover.X + " " + f.Mover.Y + " hp " + f.Hp + "; " + w.Persons.Persons.Count + " persons known");
            Cleanup(svc);
        }

        // A save made after the kill (at Hammer's smithy, eriv): the brigand lies dead and ISDEAD- is true.
        [GameDataFact]
        public void DeadBrigandStaysDeadFromASave()
        {
            string lib = Lib("at-hammers-smithy/save");
            if (lib == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ScriptWorld scripts;
            SaveService svc;
            WorldState w;
            PlaySession s = LoadSlot(fs, lib, 4, out scripts, out svc, out w);
            Assert.Equal("eriv", s.Level.Directory);
            SavedPerson p = w.Persons.Find("eriv", "ER_BRIG_2");
            Assert.NotNull(p);
            Assert.True(p.Dead);
            Fighter f = s.Combat.Find("ER_BRIG_2");
            Assert.True(f == null || f.Dead);
            Assert.True(IsDead(scripts, "ER_BRIG_2"));
            // a person of another level is known with its parked spot
            Assert.True(w.Persons.Persons.Count > 100);
            Cleanup(svc);
        }

        // Kill -> save -> load: still dead. The rebuild's files keep the original's structure (same records, the
        // AI file the same size with the actors where the rebuild had them).
        [GameDataFact]
        public void KillSaveLoadKeepsTheBrigandDead()
        {
            string lib = Lib("cave/save");
            if (lib == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ScriptWorld scripts;
            SaveService svc;
            WorldState w;
            PlaySession s = LoadSlot(fs, lib, -1, out scripts, out svc, out w);
            Fighter f = s.Combat.Find("ER_BRIG_2");
            Assert.NotNull(f);
            s.Combat.Damage(f, f.Hp + 100, null);
            Assert.True(f.Dead);
            Assert.True(IsDead(scripts, "ER_BRIG_2"));
            float fx = f.Mover.X, fy = f.Mover.Y;
            string err;
            Assert.True(svc.Save(s, 1, "kill test", out err), err);

            // Structure: the original's readers' view of the written files.
            SaveGameFiles orig = SaveGameFiles.ReadDirectory(Path.Combine(lib, "save-1"));
            SaveGameFiles back = SaveGameFiles.ReadDirectory(Path.Combine(svc.SaveDir, "save1"));
            Assert.Equal(orig.Main.Persons.Count, back.Main.Persons.Count);
            Assert.Equal(orig.Main.LevelLimbo.Count, back.Main.LevelLimbo.Count);
            int bi = back.Main.Persons.FindIndex(r => r.Name == "ER_BRIG_2");
            // NF-032: the killed brigand's record is an original dead body (another size); without the writer the file
            // keeps its size
            if (OriginalSave.AiWriter)
            {
                Soulbringer.Formats.Save.Ai.AiSaveFile parsed = Soulbringer.Formats.Save.Ai.AiSaveReader.Read(back.Ai,
                    Soulbringer.Formats.Save.Ai.AiSaveLayout.FromGameData(fs, back.Main));
                Assert.True(Soulbringer.Formats.Save.Ai.AiActorForm.IsDeadBody(parsed.Actors[bi]));
            }
            else
                Assert.Equal(orig.Ai.Length, back.Ai.Length);
            Assert.Equal(0, back.Main.Persons[bi].Hp);
            Assert.Equal(1, back.Main.Persons[bi].ActorExtra);
            SaveAiFile ai = SaveAiFile.Read(back.Ai);
            Assert.Equal(12, ai.Version);
            List<AiActorPosition> at = OriginalSave.CurrentActorPositions(back);
            Assert.NotNull(at);
            Assert.InRange(at[bi].X, fx - 1, fx + 1);
            Assert.InRange(at[bi].Y, fy - 1, fy + 1);

            // Load it again: still dead.
            ScriptWorld scripts2;
            SaveService svc2;
            WorldState w2;
            PlaySession s2 = LoadSlot(fs, svc.SaveDir, 1, out scripts2, out svc2, out w2);
            Assert.True(w2.Persons.Find("eriv", "ER_BRIG_2").Dead);
            Fighter g = s2.Combat.Find("ER_BRIG_2");
            Assert.True(g == null || g.Dead);
            Assert.True(IsDead(scripts2, "ER_BRIG_2"));
            Assert.False(IsDead(scripts2, "ER_SPIDER_2"));
            Cleanup(svc);
            Cleanup(svc2);
        }
    }
}
