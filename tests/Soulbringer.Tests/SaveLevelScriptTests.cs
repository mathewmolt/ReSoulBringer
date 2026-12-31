// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Dialogue;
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
    // s_script.sav lists the script files the original loads with the save (docs/formats/savegame.md 4): the ten every game
    // has and the level's own. Until 2026-12-30 every save of the rebuild listed eriv.s as the level's. Seen in the original:
    // a save made in lilith ran none of her scenes; with lilith.s in the list MeetLilithAgain played.
    public class SaveLevelScriptTests : IDisposable
    {
        readonly string tmp = Path.Combine(Path.GetTempPath(), "sb-levelscript-" + Guid.NewGuid().ToString("N"));
        readonly ITestOutputHelper output;

        public SaveLevelScriptTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        public void Dispose()
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }

        [Fact]
        public void TheOriginalsOwnSavesNameTheirLevelsScript()
        {
            if (!Directory.Exists(SampleSaves.Dir())) return;
            int files = 0;
            foreach (string f in Directory.EnumerateFiles(SampleSaves.Dir(), SaveGameFiles.ScriptName, SearchOption.AllDirectories))
            {
                string main = Path.Combine(Path.GetDirectoryName(f), SaveGameFiles.MainName);
                if (!File.Exists(main)) continue;
                string level = SaveMainFile.Read(File.ReadAllBytes(main)).LevelName();
                byte[] bytes = File.ReadAllBytes(f);
                SaveScriptFile s = SaveScriptFile.Read(bytes);
                Assert.Equal(11, s.ScriptNames().Count);
                Assert.Contains(level.ToLowerInvariant() + ".s", s.ScriptNames());
                s.SetLevelScript(level);
                Assert.Equal(bytes, s.Write());
                files++;
            }
            output.WriteLine(files + " saves");
        }

        [GameDataFact]
        public void ASaveNamesTheScriptOfTheLevelItIsMadeIn()
        {
            string lib = Path.Combine(SampleSaves.Dir(), "start", "save");
            if (!Directory.Exists(lib)) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = lib };
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld w = new ScriptWorld(s);
            w.Dialogue = new DialogueSystem();
            w.EnterLevel();
            string err;
            WorldState world = svc.Load(fs, s.Items, 2, out err);
            Assert.True(world != null, err);
            s.LoadWorld(world);
            s.EnterPendingLevel(fs);
            List<string> before = null;
            int slot = 3;
            foreach (string level in new[] { "eriv", "faith", "lilith", "faith" })
            {
                if (!string.Equals(s.World.Level, level, StringComparison.OrdinalIgnoreCase))
                {
                    s.RequestLevel(level, null);
                    s.EnterPendingLevel(fs);
                }
                for (int i = 0; i < 30; i++) s.Tick(new MoveInput(), new CameraInput());
                Assert.True(svc.Save(s, slot, level, out err), err);
                List<string> names = SaveScriptFile.Read(File.ReadAllBytes(Path.Combine(tmp, "save" + slot, SaveGameFiles.ScriptName))).ScriptNames();
                output.WriteLine(level + ": " + string.Join(" ", names));
                Assert.Equal(11, names.Count);
                Assert.Contains(level + ".s", names);
                List<string> shared = names.Where(n => n != level + ".s").ToList();
                if (before != null)
                    Assert.Equal(before, shared);
                before = shared;
                Assert.NotNull(svc.Load(fs, s.Items, slot, out err));
                slot++;
            }
        }
    }
}
