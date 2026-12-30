// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // NF-013: F6 quicksave / F9 quickload (docs/formats/ui.md, docs/formats/savegame.md).
    public class QuickSaveTests
    {
        static string Lib()
        {
            return Path.Combine(SampleSaves.Dir(), "at-hammers-smithy", "save");
        }

        static PlaySession Loaded(GameFileSystem fs, SaveService svc)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
            string err;
            WorldState w = svc.Load(fs, s.Items, 4, out err);
            Assert.Null(err);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            return s;
        }

        static string Snapshot(string dir)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                b.Append(f).Append(Convert.ToBase64String(File.ReadAllBytes(f)));
            return b.ToString();
        }

        [GameDataFact]
        public void F6CreatesAndOverwritesQuickSlotOnlyAndF9RestoresIt()
        {
            if (!Directory.Exists(Path.Combine(Lib(), "save4"))) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string tmp = Path.Combine(Path.GetTempPath(), "sb-quick-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = Lib() };
                PlaySession s = Loaded(fs, svc);
                UiFlow flow = new UiFlow();
                string err;
                Assert.True(svc.Save(s, 7, "Normal", out err), err);
                string normal = Snapshot(Path.Combine(tmp, "save7"));

                Assert.Equal(-1, svc.QuickSlot());
                s.World.Player.Gold = 111;
                Assert.Equal(QuickSave.Saved, QuickSave.Save(svc, s, flow));
                int quick = svc.QuickSlot();
                Assert.True(quick >= 5 && quick != 7);
                s.World.Player.Gold = 222;
                Assert.Equal(QuickSave.Saved, QuickSave.Save(svc, s, flow));
                Assert.Equal(quick, svc.QuickSlot());
                Assert.Equal(normal, Snapshot(Path.Combine(tmp, "save7")));
                // original-format files, flag only in the sidecar
                SaveGameFiles.ReadDirectory(Path.Combine(tmp, SaveSlotIndex.SlotDirectory(quick)));

                // list: quicksave first in both screens
                var entries = svc.ReadEntries();
                Assert.True(entries[0].Quick);
                Assert.Equal(SaveProvenance.Rebuild, entries[0].Provenance);
                Assert.Equal("Quicksave", entries[0].Name);
                SaveLoadMenu load = new SaveLoadMenu(false, svc.ReadIndex(), entries, svc.NextSlot());
                Assert.Equal("Quicksave", load.Items[0].Label);
                SaveLoadMenu save = new SaveLoadMenu(true, svc.ReadIndex(), entries, svc.NextSlot());
                Assert.Equal("Quicksave", save.Items[0].Label);

                // saving over it from the save screen keeps it the quicksave
                Assert.True(svc.Save(s, quick, "Named", out err), err);
                Assert.Equal(quick, svc.QuickSlot());
                Assert.Equal("Quicksave: Named", new SaveLoadMenu(false, svc.ReadIndex(), svc.ReadEntries(), 99).Items[0].Label);
                Assert.Equal(QuickSave.Saved, QuickSave.Save(svc, s, flow));

                s.World.Player.Gold = 5;
                string msg;
                WorldState w = QuickSave.Load(svc, s, flow, out msg);
                Assert.Null(msg);
                Assert.Equal(222, w.Player.Gold);
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        [GameDataFact]
        public void F9WithoutQuicksaveReportsAndChangesNothing()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string tmp = Path.Combine(Path.GetTempPath(), "sb-quick-" + Guid.NewGuid().ToString("N"));
            try
            {
                PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
                SaveService svc = new SaveService { SaveDir = tmp };
                WorldState before = s.World;
                string msg;
                Assert.Null(QuickSave.Load(svc, s, new UiFlow(), out msg));
                Assert.Equal(QuickSave.Missing, msg);
                Assert.Same(before, s.World);
                Assert.False(Directory.Exists(tmp));
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        // A save taken after LoadWorld but before the host enters the pending level used to copy the old level's hero
        // position into the loaded world, so the hero arrived at the old coordinates.
        [GameDataFact]
        public void SaveBeforeEnteringLoadedLevelKeepsTheLoadedPosition()
        {
            if (!Directory.Exists(Path.Combine(Lib(), "save4"))) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string tmp = Path.Combine(Path.GetTempPath(), "sb-quick-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = Lib() };
                PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
                s.Script = null;
                string err;
                WorldState w = svc.Load(fs, s.Items, 4, out err);
                Assert.Null(err);
                float x = w.X, y = w.Y;
                s.Hero.X = x + 5000;
                s.Hero.Y = y - 5000;
                s.LoadWorld(w);
                Assert.NotNull(s.PendingLevel);
                Assert.False(QuickSave.Allowed(s, new UiFlow()));
                Assert.True(svc.Save(s, 7, "Pending", out err), err);
                Assert.Equal(x, s.World.X);
                Assert.Equal(y, s.World.Y);
                s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
                Assert.True(Math.Abs(s.Hero.X - x) < 1 && Math.Abs(s.Hero.Y - y) < 1);
                Assert.True(QuickSave.Allowed(s, new UiFlow()));
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        [GameDataFact]
        public void BlockedDuringCutsceneMenusAndNameEntry()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string tmp = Path.Combine(Path.GetTempPath(), "sb-quick-" + Guid.NewGuid().ToString("N"));
            try
            {
                PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
                ScriptWorld scripts = new ScriptWorld(s);
                scripts.EnterLevel();
                for (int i = 0; i < 600 && !scripts.Engine.Busy(); i++)
                    s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                Assert.True(scripts.Engine.Busy());   // the ferry arrival vignette
                SaveService svc = new SaveService { SaveDir = tmp };
                UiFlow flow = new UiFlow();
                string msg;
                Assert.Null(QuickSave.Save(svc, s, flow));
                Assert.Null(QuickSave.Load(svc, s, flow, out msg));
                Assert.Null(msg);
                Assert.False(Directory.Exists(tmp));

                s.Script = null;
                Assert.True(QuickSave.Allowed(s, flow));
                flow.Open(UiScreen.Save);
                Assert.False(QuickSave.Allowed(s, flow));
                flow.Update(new UiInput { Enter = true });
                Assert.True(flow.IsEditingSaveName());
                Assert.False(QuickSave.Allowed(s, flow));
                Assert.Null(QuickSave.Save(svc, s, flow));
                Assert.False(Directory.Exists(tmp));
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        [Fact]
        public void QuickEntrySortsFirst()
        {
            var list = new System.Collections.Generic.List<SaveEntry>
            {
                new SaveEntry { Id = 0, Name = "A" }, new SaveEntry { Id = 9, Name = "Quicksave", Quick = true }, new SaveEntry { Id = 6, Name = "B" },
            };
            list.Sort();
            Assert.Equal(9, list[0].Id);
            Assert.Equal(0, list[1].Id);
            SaveLoadMenu m = new SaveLoadMenu(true, new SaveSlotIndex(), list, 10);
            Assert.Equal("Quicksave", m.Items[0].Label);
        }
    }
}
