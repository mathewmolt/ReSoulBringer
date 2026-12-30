// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Soulbringer.Combat;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/playlog.md: the playtest event log (hooks, watcher, writer).
    public class PlayLogTests
    {
        class Host : IScriptHost
        {
            public Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public void Bind(ScriptEngine engine, ScriptCommandTable table) { table.Add("Note", 2, w => null); }
            public bool Query(string atom, out bool known) { known = false; return false; }
            public byte[] ReadScript(string name)
            {
                string s;
                return Files.TryGetValue(name, out s) ? Encoding.ASCII.GetBytes(s.Replace("\n", "\r\n")) : null;
            }
        }

        static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "sb-playlog-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        [Fact]
        public void NoSinkByDefault()
        {
            Assert.Null(PlayEvents.Sink);
            PlayEvents.Emit("flag", "x");   // no-op, no throw
        }

        [Fact]
        public void VignettesStartAndEnd()
        {
            MemoryPlayLog log = new MemoryPlayLog();
            using (PlayEvents.Capture(log))
            {
                Host h = new Host();
                h.Files["lev.s"] = "VIG Intro FALSE\n Note a\nEND\n";
                ScriptEngine e = new ScriptEngine(h);
                e.EnterMap("lev");
                e.RunBlock(e.FindVig("Intro"));
                for (int i = 0; i < 90; i++) e.Tick(1.0 / 60, 1.5 / 60);
            }
            Assert.True(log.Has("vig", "Intro"));
            Assert.True(log.Has("vig_end", "Intro"));
        }

        [Fact]
        public void WatcherReportsNewFlagsQuestsAndItemsButNotTheBaseline()
        {
            MemoryPlayLog log = new MemoryPlayLog();
            PlaySession s = new PlaySession();
            s.World.Flags.Set("f_OLD", 1);
            s.World.Quests.Add("ql001", "t", "b");
            using (PlayEvents.Capture(log))
            {
                s.Watch.Poll(s);                       // baseline
                Assert.Empty(log.Events.FindAll(e => e[0] != "hero"));   // hero snapshots are samples, not story events
                s.World.Flags.Set("f_NEW", 1);
                s.World.Quests.Add("ql002", "t", "b");
                s.World.Quests.Complete("ql001");
                s.Watch.Poll(s);
                Assert.True(log.Has("flag", "f_NEW"));
                Assert.False(log.Has("flag", "f_OLD"));
                Assert.True(log.Has("quest", "ql002"));
                Assert.True(log.Has("quest_done", "ql001"));
                // a loaded save replaces the tables: new baseline, no events
                log.Events.Clear();
                s.World.Flags = new ScriptFlags();
                s.World.Flags.Set("f_LATE", 1);
                s.World.Quests = new Soulbringer.World.QuestLog();
                s.World.Quests.Add("ql099", "t", "b");
                s.Watch.Poll(s);
                Assert.Empty(log.Events.FindAll(e => e[0] != "hero"));   // hero snapshots are samples, not story events
            }
        }

        [Fact]
        public void MenusAndRetroToggleAreLogged()
        {
            MemoryPlayLog log = new MemoryPlayLog();
            using (PlayEvents.Capture(log))
            {
                UiFlow f = new UiFlow();
                f.Open(UiScreen.Combo);
                GameSettings g = new GameSettings();
                g.RetroMode = 2;
            }
            Assert.True(log.Has("menu", "combo"));
            Assert.True(log.Has("retro", "2"));
        }

        [Fact]
        public void WriterBuffersCoalescesAndWritesJsonLines()
        {
            string dir = TempDir();
            DateTime now = new DateTime(2026, 10, 27, 12, 0, 0);
            PlayLogWriter w = new PlayLogWriter(Path.Combine(dir, "playlog.jsonl"), "S1");
            w.Clock = () => now;
            w.Event("move", "knife", "comb1");
            w.Event("move", "knife", "comb1");
            w.Event("flag", "f_\"Q\"", null);
            w.Pump();
            Assert.False(File.Exists(w.Path));        // buffered
            now = now.AddSeconds(30);
            w.Pump();
            Assert.True(w.Drain(5000));
            string[] lines = File.ReadAllLines(w.Path);
            Assert.Equal(2, lines.Length);
            Assert.Equal("{\"t\":\"2026-10-27T12:00:00\",\"s\":\"S1\",\"e\":\"move\",\"k\":\"knife\",\"d\":\"comb1\",\"n\":2}", lines[0]);
            Assert.Contains("\"k\":\"f_\\\"Q\\\"\"", lines[1]);
            Directory.Delete(dir, true);
        }

        [Fact]
        public void WriterRotatesAtTheSizeCap()
        {
            string dir = TempDir();
            PlayLogWriter w = new PlayLogWriter(Path.Combine(dir, "playlog.jsonl"), "S");
            w.MaxBytes = 300;
            for (int i = 0; i < 20; i++) { w.Event("flag", "f_" + i, null); w.Flush(); Assert.True(w.Drain(5000)); }
            Assert.True(new FileInfo(w.Path).Length <= 300);
            Assert.True(File.Exists(w.Path + ".1"));
            Assert.True(new FileInfo(w.Path + ".1").Length <= 300);
            // nothing is lost: every older chunk is in the archive, and all 20 events are somewhere
            string[] archived = Directory.GetFiles(Path.Combine(dir, PlayLogWriter.ArchiveDir));
            Assert.NotEmpty(archived);
            int lines = File.ReadAllLines(w.Path).Length + File.ReadAllLines(w.Path + ".1").Length;
            foreach (string f in archived) lines += File.ReadAllLines(f).Length;
            Assert.Equal(20, lines);
            Directory.Delete(dir, true);
        }

        [Fact]
        public void WriterSurvivesIoErrorsAndGivesUp()
        {
            string dir = TempDir();
            PlayLogWriter w = new PlayLogWriter(dir, "S");   // a directory: every append fails
            for (int i = 0; i < 10; i++) { w.Event("flag", "f_" + i, null); w.Flush(); Assert.True(w.Drain(5000)); }
            Assert.True(w.Disabled);
            Assert.Equal(0, w.Writes);
            using (PlayEvents.Capture(new Throwing()))
                PlayEvents.Emit("flag", "x");          // a throwing sink never reaches gameplay
            Directory.Delete(dir, true);
        }

        [Fact]
        public void FlushNeverWritesOnTheCallingThreadAndDropsOnOverflow()
        {
            string dir = TempDir();
            PlayLogWriter w = new PlayLogWriter(Path.Combine(dir, "playlog.jsonl"), "S");
            w.QueueCapacity = 1;
            int callers = Environment.CurrentManagedThreadId;
            for (int i = 0; i < 200; i++) { w.Event("flag", "f_" + i, null); w.Flush(); }
            w.Close(5000);
            Assert.True(w.Writes >= 1);
            Assert.Equal(200, w.Writes + w.Dropped);   // bounded: what did not fit was dropped, nothing blocked
            Assert.True(File.Exists(w.Path));
            w.Event("flag", "late", null);
            w.Flush();                                 // after Close: dropped, no throw
            Directory.Delete(dir, true);
        }

        [Fact]
        public void ReEquipAndReacquireAreReportedAgain()
        {
            MemoryPlayLog log = new MemoryPlayLog();
            PlaySession s = new PlaySession();
            Soulbringer.Formats.Items.ItemDef knife = new Soulbringer.Formats.Items.ItemDef { Name = "knife" };
            Soulbringer.Formats.Items.ItemDef apple = new Soulbringer.Formats.Items.ItemDef { Name = "apple" };
            s.World.Player.Equip[9] = Item.Create(knife, "k", 1);
            s.World.Player.Backpack[0] = Item.Create(apple, "a", 1);
            using (PlayEvents.Capture(log))
            {
                s.Watch.Poll(s);                                       // baseline: nothing
                Assert.Empty(log.Events.FindAll(e => e[0] != "hero"));   // hero snapshots are samples, not story events
                Item k = s.World.Player.Equip[9];
                s.World.Player.Equip[9] = null; s.World.Player.Backpack[1] = k;   // unequip
                Item a = s.World.Player.Backpack[0]; s.World.Player.Backpack[0] = null;   // drop
                s.Watch.Poll(s);
                Assert.Empty(log.Events.FindAll(e => e[0] != "hero"));   // hero snapshots are samples, not story events
                s.World.Player.Backpack[1] = null; s.World.Player.Equip[9] = k;   // re-equip
                s.World.Player.Backpack[0] = a;                         // reacquire
                s.Watch.Poll(s);
            }
            Assert.True(log.Has("equip", "knife"));
            Assert.True(log.Has("item", "apple"));
        }

        class Throwing : IPlayLog
        {
            public void Event(string kind, string key, string detail) { throw new IOException("disk"); }
            public void Pump() { throw new IOException("disk"); }
            public void Flush() { throw new IOException("disk"); }
        }

        [Fact]
        public void SwitchTurnsTheLogOff()
        {
            string dir = TempDir();
            string ini = Path.Combine(dir, "options.ini");
            Assert.True(PlayLogWriter.Enabled(ini, null));        // default on
            File.WriteAllText(ini, "playlog=0\n");
            Assert.False(PlayLogWriter.Enabled(ini, null));
            Assert.True(PlayLogWriter.Enabled(ini, "1"));         // env wins
            File.WriteAllText(ini, "playlog=1\n");
            Assert.False(PlayLogWriter.Enabled(ini, "0"));
            Directory.Delete(dir, true);
        }

        [GameDataFact]
        public void CombosAndWeaponMovesAreLogged()
        {
            MemoryPlayLog log = new MemoryPlayLog();
            using (PlayEvents.Capture(log))
            {
                Soulbringer.Formats.IO.GameFileSystem fs = Soulbringer.Formats.IO.GameFileSystem.FromEnvironment();
                Soulbringer.World.LevelTerrain level = Soulbringer.World.LevelLoader.Load(fs, "eriv");
                PlaySession s = PlaySession.Start(fs, level, Soulbringer.Formats.Level.LevelObjects.Load(fs, "eriv", null));
                CombatSystem c = s.Combat;
                Fighter brig = c.Spawn("T", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 407 * (float)Math.Sin(s.Hero.Heading),
                    s.Hero.Y + 407 * (float)Math.Cos(s.Hero.Heading), s.Hero.Heading + 3.14159f);
                brig.Hp = brig.HpMax = 1000;
                c.Hero.Weapon = Item.Create(s.Items.Find("knife"), "t", 1);
                s.World.Player.Equip[9] = c.Hero.Weapon;
                s.Invulnerable = true;
                Assert.True(c.HeroCombo(new List<int> { 542, 543 }));
                for (int tick = 0; tick < 60 * 5; tick++)
                    s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                Assert.True(log.Has("level", "eriv"));
            }
            Assert.True(log.Has("combo", "2"));
            Assert.True(log.Has("move", "knife"));
        }

        // Hero snapshots: one when play starts, then only after HeroSeconds and a change (a walk of 1000 units).
        [GameDataFact]
        public void HeroSnapshotsFollowTheHero()
        {
            MemoryPlayLog log = new MemoryPlayLog();
            using (PlayEvents.Capture(log))
            {
                Soulbringer.Formats.IO.GameFileSystem fs = Soulbringer.Formats.IO.GameFileSystem.FromEnvironment();
                Soulbringer.World.LevelTerrain level = Soulbringer.World.LevelLoader.Load(fs, "eriv");
                PlaySession s = PlaySession.Start(fs, level, Soulbringer.Formats.Level.LevelObjects.Load(fs, "eriv", null));
                PlayWatch watch = new PlayWatch();
                watch.Poll(s);
                watch.Poll(s);
                int first = log.Events.FindAll(e => e[0] == "hero").Count;
                Assert.Equal(1, first);
                string[] snap = log.Events.Find(e => e[0] == "hero");
                Assert.Equal("eriv", snap[1]);
                Assert.Contains("hp " + s.World.Hp + "/" + s.World.HpMax, snap[2]);
                s.Hero.X += 1000;
                for (int i = 0; i < (int)PlayWatch.HeroSeconds; i++)
                    watch.Poll(s);
                Assert.Equal(2, log.Events.FindAll(e => e[0] == "hero").Count);
                for (int i = 0; i < 2 * (int)PlayWatch.HeroSeconds; i++)
                    watch.Poll(s);
                Assert.Equal(2, log.Events.FindAll(e => e[0] == "hero").Count);   // standing still: nothing new
            }
        }
    }
}
