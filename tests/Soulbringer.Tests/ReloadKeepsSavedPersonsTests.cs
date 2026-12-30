// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Playtest round 2 (2026-12-10): a new game saved by Allis's bell with the first brigand alive; he was killed, the
    // hero went down to msewer, died there and that save was loaded: the brigand was gone. The new game's files were
    // written over a broken template (an aistale rebuild save of eriv whose s_ai.sav is another level's), so the save
    // level's persons had their positions neither in s_ai.sav nor in the sidecar. A new game's template is now an
    // original save (SaveService.TemplateDir, docs/save-provenance.md "Templates"); broken slots are never used.
    //
    // No user save is needed: the broken slots are built here from the install's own (original, read-only) saves, the
    // eriv save's s_main / s_script with another level's s_ai.sav, as one broken slot was.
    public class ReloadKeepsSavedPersonsTests
    {
        const int Slot = 86;
        const int StaleSlot = 26, UnmarkedSlot = 27, CompleteSlot = 28;
        const float PostX = 11090, PostY = 10675;   // pER_BRIG_2

        // The install's data/save, when it holds an original save of eriv and one of another level.
        static string InstallSaves(GameFileSystem fs, out string eriv, out string other)
        {
            eriv = other = null;
            if (fs == null)
                return null;
            string dir = Path.Combine(fs.GameDir, "data", "save");
            SaveService svc = new SaveService { SaveDir = Path.Combine(Path.GetTempPath(), "sb-none"), FallbackDir = dir };
            foreach (string d in svc.OriginalSaveDirs())
            {
                string level = SaveGameFiles.ReadDirectory(d).Main.LevelName();
                if (string.Equals(level, "eriv", StringComparison.OrdinalIgnoreCase))
                {
                    if (eriv == null)
                        eriv = d;
                }
                else if (other == null)
                    other = d;
            }
            return eriv != null && other != null ? dir : null;
        }

        // A slot made of the eriv save's s_main / s_script and another level's s_ai.sav. `marked`: with the sidecar
        // aistale line and an NF-032 reason, as an aistale rebuild save from before 2026-12-30 has them.
        static void BrokenSlot(string saveDir, int slot, string eriv, string other, bool marked)
        {
            string to = Path.Combine(saveDir, SaveSlotIndex.SlotDirectory(slot));
            Directory.CreateDirectory(to);
            File.Copy(Path.Combine(eriv, SaveGameFiles.MainName), Path.Combine(to, SaveGameFiles.MainName));
            File.Copy(Path.Combine(eriv, SaveGameFiles.ScriptName), Path.Combine(to, SaveGameFiles.ScriptName));
            File.Copy(Path.Combine(other, SaveGameFiles.AiName), Path.Combine(to, SaveGameFiles.AiName));
            if (!marked)
                return;
            File.WriteAllText(Path.Combine(to, ControlSaveFile.Name), "SBCONTROL 1\naistale\n");
            SaveService.WriteEntry(to, new SaveEntry { Id = slot, Name = "eriv", Provenance = SaveProvenance.Rebuild,
                Incomplete = new System.Collections.Generic.List<string> { "level change: not yet loadable in the original" } });
        }

        // A save folder holding the two broken eriv slots, the install's saves as the read-only fallback.
        static SaveService BrokenSlotsService(string install, string eriv, string other)
        {
            SaveService svc = new SaveService();
            svc.SaveDir = Path.Combine(Path.GetTempPath(), "sb-reload-" + Guid.NewGuid().ToString("N"));
            svc.FallbackDir = install;
            BrokenSlot(svc.SaveDir, StaleSlot, eriv, other, true);
            BrokenSlot(svc.SaveDir, UnmarkedSlot, eriv, other, false);
            return svc;
        }

        static void Tick(PlaySession s, ScriptWorld scripts, float secs)
        {
            for (int i = 0; i < (int)(secs / PlaySession.TickSeconds); i++)
            {
                if (scripts.Dialogue.Choosing)
                    scripts.Dialogue.Pick(0);
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
        }

        // A new game at the eriv start, the ferry intro already played.
        static PlaySession NewGame(GameFileSystem fs, out ScriptWorld scripts)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.World.Flags.Add("gd_PLAYED_INTRO", 1);
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.EnterLevel();
            return s;
        }

        // As the host's load menu: the slot into the running session, then its level.
        static void Load(GameFileSystem fs, PlaySession s, SaveService svc, int slot)
        {
            string err;
            WorldState w = svc.Load(fs, s.Items, slot, out err);
            Assert.True(w != null, err);
            s.LoadWorld(w);
            s.EnterPendingLevel(fs);
            Assert.Equal("eriv", s.Level.Directory);
        }

        // The brigand at his post with SETUP's controllers, not yet met; Allis and the spider on the map too.
        static void AssertSaveLevelPersons(PlaySession s, string when)
        {
            Fighter b = s.Combat.Find("ER_BRIG_2");
            Assert.True(b != null, when + ": ER_BRIG_2 not on eriv");
            Assert.True(b.Alive(), when + ": ER_BRIG_2 dead");
            Assert.True(b.Actor != null && b.Actor.Control != null, when + ": ER_BRIG_2 without a controller");
            Assert.True(b.Leashed, when + ": ER_BRIG_2 lost RestrictedWanderButAttackOnSight");
            Assert.InRange(b.Mover.X, PostX - 1500, PostX + 1500);
            Assert.InRange(b.Mover.Y, PostY - 1500, PostY + 1500);
            Assert.False(s.World.Flags.Has("gt_PLAYED_ER_BRIGAND_2"), when);
            Assert.True(s.Combat.Find("ALLIS") != null, when + ": ALLIS not on eriv");
            Assert.True(s.Combat.Find("ER_SPIDER_2") != null, when + ": ER_SPIDER_2 not on eriv");
        }

        // A new game saved into the folder with the broken slots, as another broken slot was made.
        static void SaveNewGame(GameFileSystem fs, SaveService svc, out PlaySession s, out ScriptWorld scripts)
        {
            s = NewGame(fs, out scripts);
            Tick(s, scripts, 2);
            AssertSaveLevelPersons(s, "new game");
            string err;
            Assert.True(svc.Save(s, Slot, "eriv", out err), err);
        }

        // (c) The template is an original save of the level, never a broken slot: neither one marked incomplete (aistale,
        // level change) nor an unmarked one whose s_ai.sav is another level's. Without any original save only a
        // complete slot is taken.
        [GameDataFact]
        public void TemplateIsNeverABrokenSlot()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string eriv, other;
            string install = InstallSaves(fs, out eriv, out other);
            if (install == null)
                return;
            OriginalSave.UseFiles(fs);
            SaveService svc = BrokenSlotsService(install, eriv, other);
            try
            {
                string stale = Path.Combine(svc.SaveDir, SaveSlotIndex.SlotDirectory(StaleSlot));
                string unmarked = Path.Combine(svc.SaveDir, SaveSlotIndex.SlotDirectory(UnmarkedSlot));
                // the unmarked slot's files look whole, but s_ai.sav does not give eriv's persons back
                Assert.True(SaveGameFiles.ReadDirectory(unmarked).AiMatchesPersons());
                Assert.False(OriginalSave.AiHoldsPersons(SaveGameFiles.ReadDirectory(unmarked)));
                Assert.False(SaveService.TemplateComplete(stale));
                Assert.False(SaveService.TemplateComplete(unmarked));

                string tpl = svc.TemplateDir("eriv");
                Assert.NotNull(tpl);
                Assert.StartsWith(install, tpl);
                Assert.Equal("eriv", SaveGameFiles.ReadDirectory(tpl).Main.LevelName(), true);
                Assert.True(SaveService.TemplateComplete(tpl));
                // the least advanced eriv save (the install's new-game autosave save-1 when it is there)
                double t = SaveGameFiles.ReadDirectory(tpl).Main.GameTime();
                foreach (string d in svc.OriginalSaveDirs())
                {
                    SaveMainFile m = SaveGameFiles.ReadDirectory(d).Main;
                    if (string.Equals(m.LevelName(), "eriv", StringComparison.OrdinalIgnoreCase))
                        Assert.True(t <= m.GameTime(), d + " is less advanced than " + tpl);
                }

                // no original save at all: the broken slots are still not taken ...
                svc.FallbackDir = null;
                Assert.Null(svc.TemplateDir("eriv"));
                string err;
                PlaySession s;
                ScriptWorld scripts;
                s = NewGame(fs, out scripts);
                Assert.False(svc.Save(s, Slot, "eriv", out err));
                // ... a complete one is
                string complete = Path.Combine(svc.SaveDir, SaveSlotIndex.SlotDirectory(CompleteSlot));
                Directory.CreateDirectory(complete);
                string[] names = { SaveGameFiles.MainName, SaveGameFiles.ScriptName, SaveGameFiles.AiName };
                foreach (string n in names)
                    File.Copy(Path.Combine(eriv, n), Path.Combine(complete, n));
                Assert.Equal(complete, svc.TemplateDir("eriv"));
            }
            finally { Directory.Delete(svc.SaveDir, true); }
        }

        // (a) + (d) The new game's save is complete (loadable in the original as written: no reasons, no aistale) and,
        // loaded into a fresh session, has the brigand at his post with his controllers.
        [GameDataFact]
        public void FreshLoadHasTheSaveLevelsPersons()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string eriv, other;
            string install = InstallSaves(fs, out eriv, out other);
            if (install == null)
                return;
            SaveService svc = BrokenSlotsService(install, eriv, other);
            try
            {
                PlaySession s;
                ScriptWorld scripts;
                SaveNewGame(fs, svc, out s, out scripts);
                string dir = Path.Combine(svc.SaveDir, SaveSlotIndex.SlotDirectory(Slot));
                SaveEntry entry = SaveService.ReadEntry(dir);
                Assert.Equal(SaveProvenance.Rebuild, entry.Provenance);
                Assert.True(!entry.IsIncomplete, entry.IsIncomplete ? string.Join("; ", entry.Incomplete) : "");
                string side = Path.Combine(dir, ControlSaveFile.Name);
                Assert.False(File.Exists(side) && ControlSaveFile.ReadAiStale(File.ReadAllText(side)));
                Assert.True(OriginalSave.AiHoldsPersons(SaveGameFiles.ReadDirectory(dir)));

                ScriptWorld fresh;
                PlaySession t = NewGame(fs, out fresh);
                Load(fs, t, svc, Slot);
                AssertSaveLevelPersons(t, "fresh load");
                Tick(t, fresh, 2);
                AssertSaveLevelPersons(t, "fresh load + 2 s");
            }
            finally { Directory.Delete(svc.SaveDir, true); }
        }

        // (b) The same path in one session: save, kill the brigand, down to msewer, the hero dies there, load.
        [GameDataFact]
        public void ReloadAfterKillingHimHasTheBrigand()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string eriv, other;
            string install = InstallSaves(fs, out eriv, out other);
            if (install == null)
                return;
            SaveService svc = BrokenSlotsService(install, eriv, other);
            try
            {
                PlaySession s;
                ScriptWorld scripts;
                SaveNewGame(fs, svc, out s, out scripts);
                Fighter b = s.Combat.Find("ER_BRIG_2");
                s.Combat.Damage(b, 1000, s.Combat.Hero);
                Tick(s, scripts, 2);
                Assert.True(b.Dead);
                s.EnterLevel(LevelLoader.Load(fs, "msewer"), LevelObjects.Load(fs, "msewer", null), null);
                Tick(s, scripts, 2);
                s.Combat.Damage(s.Combat.Hero, 1000, null);
                Tick(s, scripts, 2);
                Load(fs, s, svc, Slot);
                AssertSaveLevelPersons(s, "reload");
                Tick(s, scripts, 2);
                AssertSaveLevelPersons(s, "reload + 2 s");
            }
            finally { Directory.Delete(svc.SaveDir, true); }
        }
    }
}
