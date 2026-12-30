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
    // Bodies the level scripts author lying (docs/mechanics/deaths-recollection.md "Authored bodies"): every
    // `PlaceC person point mcap` of the shipped scripts (the SetMCap capture at its start frame: HORATH in barrowin,
    // the "7 Kings Barrow", DEAD_ADV_1..5 in tert1, DEAD_CREDO in efens, the not yet risen SB_SKEL_1..7 in stemple)
    // Each must lie after a fresh entry, after leaving and re-entering the level, and after a save and load. Zero hp
    // alone does not lay a person down (obj_spawn_npc_from_info 0x613ff0 only clears its ai tasks, renderer +0xb0):
    // altomb4's ALVARIS has a zero-hp profile and stands talking as a spirit.
    public class AuthoredCorpsePoseTests
    {
        readonly ITestOutputHelper output;
        public AuthoredCorpsePoseTests(ITestOutputHelper output) { this.output = output; }

        class Body { public string Level, Name; public bool Mcap; }

        static List<string> Words(string line)
        {
            int c = line.IndexOf("//", StringComparison.Ordinal);
            if (c >= 0) line = line.Substring(0, c);
            return new List<string>(line.Split(new char[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries));
        }

        // Every level script's PlaceC that authors a body. Script file = level directory for every one found.
        static List<Body> AuthoredBodies(GameFileSystem fs, CombatSystem combat)
        {
            List<Body> list = new List<Body>();
            string dir = fs.ResolveDirectory("data/script");
            string[] files = Directory.GetFiles(dir, "*.s");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                string level = Path.GetFileNameWithoutExtension(file);
                if (!fs.Exists("levels/" + level + "/" + level + ".map") && !Directory.Exists(Path.Combine(fs.ResolveDirectory("levels"), level)))
                    continue;
                foreach (string line in File.ReadAllLines(file))
                {
                    List<string> w = Words(line);
                    if (w.Count < 3 || !string.Equals(w[0], "PlaceC", StringComparison.OrdinalIgnoreCase) || w[1] == "P")
                        continue;
                    bool mcap = w.Count >= 4 && string.Equals(w[3], "mcap", StringComparison.OrdinalIgnoreCase);
                    if (mcap && !list.Exists(b => b.Name == w[1] && b.Level == level))
                        list.Add(new Body { Level = level, Name = w[1], Mcap = true });
                }
            }
            return list;
        }

        // Lying: the posed body (points 0..28) spans less than half a standing person's height.
        static float Height(PlaySession s, Fighter f)
        {
            f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, s.Ground);
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 29; i++)
            {
                lo = Math.Min(lo, f.Anim.World[i].Y);
                hi = Math.Max(hi, f.Anim.World[i].Y);
            }
            return hi - lo;
        }

        void AssertLying(PlaySession s, Body b, string when)
        {
            Fighter f = s.Combat.Find(b.Name);
            Assert.True(f != null, b.Name + " missing in " + b.Level + " (" + when + ")");
            float h = Height(s, f);
            output.WriteLine(b.Level + " " + b.Name + " " + when + ": hp " + f.Hp + ", clip " + f.Anim.Player.Current.Name
                + " frame " + (int)f.Anim.Player.Time + ", height " + (int)h + " at " + (int)f.Mover.X + " " + (int)f.Mover.Y + " " + (int)f.Mover.Z);
            Assert.True(h < 140, b.Name + " in " + b.Level + " stands (" + when + "): height " + h + ", clip " + f.Anim.Player.Current.Name);
        }

        // As the host's save and load: SaveService.Save over the install's saves, then TerrainViewer's load steps.
        static PlaySession SaveAndLoad(PlaySession s, string dir, out ScriptWorld scripts)
        {
            var service = new SaveService { SaveDir = dir, FallbackDir = s.Files.ResolveDirectory("data/save") };
            string error;
            Assert.True(service.Save(s, 8, "authored corpses", out error), error);
            GameFileSystem fs = (GameFileSystem)s.Files;
            WorldState w = service.Load(fs, s.Items, 8, out error);
            Assert.Null(error);
            PlaySession loaded = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(loaded);
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            loaded.LoadWorld(w);
            loaded.EnterLevel(LevelLoader.Load(fs, loaded.PendingLevel), LevelObjects.Load(fs, loaded.PendingLevel, null), loaded.PendingPoint);
            return loaded;
        }

        [GameDataFact]
        public void ShippedAuthoredBodiesAreFound()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("eriv", out scripts);
            List<Body> bodies = AuthoredBodies((GameFileSystem)s.Files, s.Combat);
            List<string> names = bodies.ConvertAll(b => b.Level + ":" + b.Name);
            foreach (string n in names) output.WriteLine(n);
            Assert.Equal(new[] { "barrowin:HORATH", "efens:DEAD_CREDO", "stemple:SB_SKEL_1", "stemple:SB_SKEL_2", "stemple:SB_SKEL_3",
                "stemple:SB_SKEL_4", "stemple:SB_SKEL_5", "stemple:SB_SKEL_6", "stemple:SB_SKEL_7", "tert1:DEAD_ADV_1", "tert1:DEAD_ADV_2",
                "tert1:DEAD_ADV_3", "tert1:DEAD_ADV_4", "tert1:DEAD_ADV_5" }, names.ToArray());
            foreach (Body b in bodies)
                Assert.True(s.Combat.Mcaps.ContainsKey(b.Name), b.Name + " has no SetMCap entry");
        }

        [GameDataTheory]
        [InlineData("barrowin")]
        [InlineData("tert1")]
        [InlineData("efens")]
        [InlineData("stemple")]
        public void AuthoredBodiesLieOnEntryReentryAndLoad(string level)
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter(level, out scripts);
            GameFileSystem fs = (GameFileSystem)s.Files;
            List<Body> bodies = AuthoredBodies(fs, s.Combat).FindAll(b => b.Level == level);
            Assert.NotEmpty(bodies);
            PersonControlTests.Settle(s, scripts);
            PersonControlTests.Play(s, scripts, 600);
            foreach (Body b in bodies) AssertLying(s, b, "fresh entry");

            // leave for another level and come back (the persons kept per level)
            s.EnterLevel(LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null), null);
            PersonControlTests.Play(s, scripts, 30);
            s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
            PersonControlTests.Settle(s, scripts);
            PersonControlTests.Play(s, scripts, 600);
            foreach (Body b in bodies) AssertLying(s, b, "re-entry");

            string dir = Path.Combine(Path.GetTempPath(), "sb-corpses-" + Guid.NewGuid().ToString("N"));
            try
            {
                ScriptWorld loadedScripts;
                PlaySession loaded = SaveAndLoad(s, dir, out loadedScripts);
                Assert.Equal(level, loaded.Level.Directory, StringComparer.OrdinalIgnoreCase);
                foreach (Body b in bodies) AssertLying(loaded, b, "loaded");
                PersonControlTests.Settle(loaded, loadedScripts);
                PersonControlTests.Play(loaded, loadedScripts, 600);
                foreach (Body b in bodies) AssertLying(loaded, b, "loaded + 10 s");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        static string UserSave(string name)
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Soulbringer.sln"))) d = d.Parent;
            if (d == null) return null;
            string p = Path.Combine(d.FullName, "build/saves", name);
            return File.Exists(Path.Combine(p, "s_main.sav")) ? p : null;
        }

        // Saves from playtests (local files, not in the repository): loaded as the host loads them, then every level of theirs with an
        // authored body entered from the save.
        [GameDataTheory]
        [InlineData("user-quicksave-119")]
        [InlineData("user-stemple-117")]
        [InlineData("user-mortan")]
        [InlineData("user-ravint1")]
        [InlineData("old-save5")]      // an imported original save
        [InlineData("old-save18")]
        [InlineData("old-save25")]
        [InlineData("old-save31")]
        [InlineData("old-save62")]
        public void UserSaveAuthoredBodiesLie(string save)
        {
            string dir = UserSave(save);
            if (dir == null) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), s.Items, w);
            SaveService.ReadControls(dir, w);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            foreach (string level in new[] { s.Level.Directory, "barrowin", "ravint1" })
            {
                if (!string.Equals(level, s.Level.Directory, StringComparison.OrdinalIgnoreCase))
                    s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
                PersonControlTests.Settle(s, scripts);
                PersonControlTests.Play(s, scripts, 1200);   // a first visit's Elsbeth capture (887 frames) plays out
                List<Body> special = AuthoredBodies(fs, s.Combat);
                special.Add(new Body { Level = "ravint1", Name = "ELSBETH_BODY" });
                foreach (Body b in special.FindAll(x => string.Equals(x.Level, level, StringComparison.OrdinalIgnoreCase)))
                {
                    Fighter f = s.Combat.Find(b.Name);
                    if (f == null) { output.WriteLine(level + " " + b.Name + ": not placed"); continue; }
                    // a stemple skeleton the player already raised (it fights or has fallen) is not an authored body any more
                    if (f.Mcap != null && f.Mcap.Run && !f.InMcap()) { output.WriteLine(level + " " + b.Name + ": risen, hp " + f.Hp + ", " + f.Anim.Player.Current.Name); continue; }
                    AssertLying(s, b, save);
                }
            }
        }
    }
}