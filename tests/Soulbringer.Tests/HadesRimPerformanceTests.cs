// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.IO;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // Playtest 2026-11-04: heavy lag on arriving in the Garden of Lost Souls (hadesrim) by its hex stone. The eight
    // aggressive spiders planned a full route to the hero every tick (~9 ms and ~7 MB per tick). The save
    // (build/saves/hadesrim-lag-save48, a rebuild save in the mine just before the hex travel; not committed) is
    // read from SB_HADESRIM_LAG_SAVE when set.
    public class HadesRimPerformanceTests
    {
        readonly ITestOutputHelper output;
        public HadesRimPerformanceTests(ITestOutputHelper output) { this.output = output; }

        public static string SaveDirectory()
        {
            string dir = Environment.GetEnvironmentVariable("SB_HADESRIM_LAG_SAVE");
            if (dir != null) return dir;
            string root = AppContext.BaseDirectory;
            while (root != null && !File.Exists(Path.Combine(root, "Soulbringer.sln")))
                root = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar));
            return root == null ? null : Path.Combine(root, "build/saves/hadesrim-lag-save48");
        }

        public class HadesRimSaveFactAttribute : GameDataFactAttribute
        {
            public HadesRimSaveFactAttribute()
            {
                if (Skip == null && !Directory.Exists(SaveDirectory()))
                    Skip = "Hades Rim lag save unavailable; set SB_HADESRIM_LAG_SAVE";
            }
        }

        [HadesRimSaveFact]
        public void ArrivingAmongTheSpidersStaysWithinBudget()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "mine"), LevelObjects.Load(fs, "mine", null));
            Soulbringer.Scripting.ScriptWorld scripts = new Soulbringer.Scripting.ScriptWorld(s);
            scripts.Weather = new Soulbringer.Atmosphere.Weather();
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            scripts.EnterLevel();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(SaveDirectory()), s.Items, w);
            SaveService.ReadControls(SaveDirectory(), w);
            s.LoadWorld(w);
            s.EnterPendingLevel(fs);
            s.EnterLevel(LevelLoader.Load(fs, "hadesrim"), LevelObjects.Load(fs, "hadesrim", null), "RH_HEXSTONE");
            Assert.True(s.Combat.Npcs.FindAll(f => f.Anim.Library.IsSpider && f.Alive()).Count >= 8);
            s.Profile = new TickProfile();
            const int count = 300;
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < count; i++)
                s.Update(PlaySession.TickSeconds, new MoveInput(), new CameraInput());
            watch.Stop();
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            output.WriteLine($"{count} ticks: {watch.Elapsed.TotalMilliseconds / count:F3} ms/tick; {allocated / count / 1024} KB/tick");
            foreach (var e in s.Profile.Milliseconds) output.WriteLine($"{e.Key}: {e.Value / count:F3} ms/tick");
            // Allocation is the check: this thread's own bytes (6.8 MB/tick before the fix, ~0.25 MB after); wall time
            // depends on what else runs (1.3 ms alone, 15 ms beside the parallel suite, 25 ms alone before the fix).
            Assert.True(allocated / count < 1024 * 1024, "hadesrim ticks allocated more than 1 MB per tick");
        }
    }
}
