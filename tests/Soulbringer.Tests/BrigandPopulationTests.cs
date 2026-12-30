// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The brigands of the first night (eriv.s, southsq.s, nforest.s SETUP blocks) through a game started in the
    // rebuild: every one the scripts place is there, alive, on the ground and in its area over several minutes,
    // after level round trips, after a save and load, and gone where the scripts take them away (the Andrus night).
    // And the RestrictedWander* attack leash (game 0x5cafa0: DontGoFar(post, 350, 3920) over the attack half).
    public class BrigandPopulationTests
    {
        readonly ITestOutputHelper output;
        public BrigandPopulationTests(ITestOutputHelper output) { this.output = output; }

        // What each brigand's area is: a person standing at its post (captures, sequences, the eriv brigand waiting
        // to be hurt) stays near it; RestrictedWander* keeps within DontGoFar's 2800 + rand(1100); a plain Wander
        // (southsq SS_BRIG_3/4: `Wander` + SwitchOnSightOfPlayer) walks the pathfind graph with no leash in the
        // original (person-control.md D), so it only has to stay on the map.
        const float Standing = 600.0f, Restricted = 2800.0f + 1100.0f + 200.0f;

        class Expect
        {
            public string Level, Name;
            public float Area;   // 0: anywhere on the map
        }

        static readonly Expect[] FirstNight =
        {
            new Expect { Level = "eriv", Name = "ER_BRIG_2", Area = Standing },
            new Expect { Level = "southsq", Name = "SS_BRIG_1", Area = Standing },
            new Expect { Level = "southsq", Name = "SS_BRIG_2", Area = Standing },
            new Expect { Level = "southsq", Name = "SS_BRIG_3", Area = 0 },
            new Expect { Level = "southsq", Name = "SS_BRIG_4", Area = 0 },
            new Expect { Level = "nforest", Name = "NF_BRIG_1", Area = Standing },
            new Expect { Level = "nforest", Name = "NF_BRIG_2", Area = Standing },
            new Expect { Level = "nforest", Name = "NF_BRIG_3", Area = Standing },
        };

        static void Tick(PlaySession s, ScriptWorld scripts, float secs)
        {
            for (int i = 0; i < (int)(secs / PlaySession.TickSeconds); i++)
            {
                if (scripts.Dialogue.Choosing)
                    scripts.Dialogue.Pick(0);
                scripts.Dialogue.Update(PlaySession.TickSeconds, false, false);
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                s.World.Hp = s.World.HpMax;   // the hero stands by; a passing wanderer may pick a fight
            }
        }

        // Leaves through an exit once any cutscene of the level has played out (skipped, as the player can; the
        // player cannot walk off mid-cutscene, e.g. faith's MeetBartIntro on the first visit).
        static void Enter(GameFileSystem fs, PlaySession s, string level)
        {
            ScriptWorld scripts = s.Script;
            for (int i = 0; i < 400 && scripts.Engine.Busy(); i++)
            {
                scripts.Engine.Skip();
                Tick(s, scripts, 0.5f);
            }
            Assert.False(scripts.Engine.Busy(), "a vignette never ends: " + (scripts.Engine.RunningBlock() != null ? scripts.Engine.RunningBlock().Name : "(queued)") + " " + (scripts.Engine.CurrentWait() != null ? scripts.Engine.CurrentWait().Describe() : "-"));
            s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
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

        // Every expected brigand of the current level is there for `secs` of game time: alive, on the ground, on
        // the map, inside its area around where the script placed it.
        void CheckLevel(PlaySession s, ScriptWorld scripts, Dictionary<string, float[]> posts, float secs, string when)
        {
            string level = s.Level.Directory;
            List<Expect> here = new List<Expect>();
            foreach (Expect e in FirstNight)
                if (e.Level == level)
                    here.Add(e);
            for (float t = 0; t < secs; t += 10)
            {
                Tick(s, scripts, 10);
                foreach (Expect e in here)
                {
                    Fighter f = s.Combat.Find(e.Name);
                    Assert.True(f != null, when + ": " + e.Name + " missing on " + level + " after " + t + " s");
                    Assert.True(f.Alive(), when + ": " + e.Name + " dead");
                    float[] post;
                    if (!posts.TryGetValue(e.Name, out post))
                        posts[e.Name] = post = new[] { f.HomeX, f.HomeY };
                    float d = (float)Math.Sqrt((f.Mover.X - post[0]) * (f.Mover.X - post[0]) + (f.Mover.Y - post[1]) * (f.Mover.Y - post[1]));
                    if (e.Area > 0)
                        Assert.True(d <= e.Area, when + ": " + e.Name + " strayed " + (int)d + " from its post");
                    Assert.InRange(f.Mover.X, 0, s.Level.Map.Width * 256.0f);
                    Assert.InRange(f.Mover.Y, 0, s.Level.Map.Height * 256.0f);
                    Assert.True(Math.Abs(f.Mover.Z - s.Ground.GroundHeight(f.Mover.X, f.Mover.Y)) < 64.0f,
                        when + ": " + e.Name + " off the ground (z " + f.Mover.Z + ")");
                }
            }
            foreach (Expect e in here)
            {
                Fighter f = s.Combat.Find(e.Name);
                output.WriteLine(when + " " + e.Name + " at " + (int)f.Mover.X + "," + (int)f.Mover.Y);
            }
        }

        static string StartSave()
        {
            string lib = SampleSaves.Dir();
            string d = Path.Combine(lib, "start", "save");
            return Directory.Exists(d) ? d : null;
        }

        [GameDataFact]
        public void FirstNightBrigandsArePlacedAndStayInTheirAreas()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ScriptWorld scripts;
            PlaySession s = NewGame(fs, out scripts);
            Dictionary<string, float[]> posts = new Dictionary<string, float[]>();
            CheckLevel(s, scripts, posts, 180, "start");
            foreach (string lv in new[] { "southsq", "eriv", "southsq", "faith", "nforest", "faith", "nforest" })
            {
                Enter(fs, s, lv);
                CheckLevel(s, scripts, posts, lv == "faith" ? 10 : 180, "visit " + lv);
            }
        }

        // A save made in the rebuild over the pristine template (which has no records for the south square's and the
        // north forest's brigands): they used to be dropped on save, so the loaded game had none of them.
        [GameDataFact]
        public void FirstNightBrigandsComeBackFromASave()
        {
            string tpl = StartSave();
            if (tpl == null)
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ScriptWorld scripts;
            PlaySession s = NewGame(fs, out scripts);
            Dictionary<string, float[]> posts = new Dictionary<string, float[]>();
            Tick(s, scripts, 10);
            foreach (string lv in new[] { "southsq", "faith", "nforest", "faith", "southsq" })
            {
                Enter(fs, s, lv);
                Tick(s, scripts, 10);
            }
            foreach (Fighter f in s.Combat.Npcs)
                posts[f.Name] = new[] { f.HomeX, f.HomeY };
            SaveService svc = new SaveService();
            svc.SaveDir = Path.Combine(Path.GetTempPath(), "sb-brig-" + Guid.NewGuid().ToString("N"));
            svc.FallbackDir = tpl;
            try
            {
                string err;
                Assert.True(svc.Save(s, 1, "brigands", out err), err);
                PlaySession s2 = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
                ScriptWorld sc2 = new ScriptWorld(s2);
                sc2.Dialogue = new DialogueSystem();
                WorldState w = svc.Load(fs, s2.Items, 1, out err);
                Assert.Null(err);
                foreach (Expect e in FirstNight)
                {
                    SavedPerson p = w.Persons.Find(e.Level, e.Name);
                    Assert.True(p != null && p.HasPosition && !p.Dead, e.Name + " not in the save");
                }
                s2.LoadWorld(w);
                s2.EnterLevel(LevelLoader.Load(fs, s2.PendingLevel), LevelObjects.Load(fs, s2.PendingLevel, null), s2.PendingPoint);
                Assert.Equal("southsq", s2.Level.Directory);
                CheckLevel(s2, sc2, posts, 120, "loaded");
                foreach (string lv in new[] { "faith", "nforest", "faith", "eriv" })
                {
                    Enter(fs, s2, lv);
                    CheckLevel(s2, sc2, posts, lv == "faith" ? 10 : 120, "loaded, " + lv);
                }
            }
            finally
            {
                if (Directory.Exists(svc.SaveDir))
                    Directory.Delete(svc.SaveDir, true);
            }
        }

        // After the night at Andrus's the south square's brigands are taken away (KillC, southsq.s) and the north
        // forest's are not placed again; eriv's stays until Barthelago is beaten.
        [GameDataFact]
        public void AfterTheAndrusNightTheFirstNightBrigandsAreGone()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ScriptWorld scripts;
            PlaySession s = NewGame(fs, out scripts);
            Enter(fs, s, "southsq");
            Tick(s, scripts, 10);
            Assert.NotNull(s.Combat.Find("SS_BRIG_1"));
            s.World.Flags.Add("mj_SLEPT_AT_ANDRUS", 1);
            Enter(fs, s, "faith");
            Tick(s, scripts, 5);
            Enter(fs, s, "southsq");
            Tick(s, scripts, 10);
            for (int i = 1; i <= 4; i++)
                Assert.Null(s.Combat.Find("SS_BRIG_" + i));
            Enter(fs, s, "eriv");
            Tick(s, scripts, 10);
            Fighter b = s.Combat.Find("ER_BRIG_2");
            Assert.True(b != null && b.Alive());
        }

        // RestrictedWanderButAttackOnSight: the eriv brigand chases the hero, turns back once he is himself 3920
        // from his post, walks home without fighting until within 350, and the leash grows to 3920 + rand(1100).
        [GameDataFact]
        public void RestrictedWanderGivesUpBeyondItsLeashAndWalksHome()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ScriptWorld scripts;
            PlaySession s = NewGame(fs, out scripts);
            Tick(s, scripts, 2);
            Fighter b = s.Combat.Find("ER_BRIG_2");
            Assert.NotNull(b);
            Assert.True(b.Leashed);
            Assert.Equal(ScriptWorld.RestrictedAttackFar, b.LeashFar);
            Assert.Equal(ScriptWorld.RestrictedNear, b.LeashNear);
            float px = b.LeashX, py = b.LeashY;
            // the hero shows himself, then backs away along a clear line, always ~900 ahead of the brigand
            float ux = 0, uy = 0;
            float bestX = 0, bestY = 0, bestD = 0;
            for (int k = 0; k < 16; k++)
            {
                float a = k * (float)Math.PI / 8;
                float ex = px + (float)Math.Cos(a) * 6000, ey = py + (float)Math.Sin(a) * 6000;
                float d = 0;
                for (float t = 0; t <= 6000; t += 100)
                {
                    float x = px + (float)Math.Cos(a) * t, y = py + (float)Math.Sin(a) * t;
                    if (x < 0 || y < 0 || x > s.Level.Map.Width * 256 || y > s.Level.Map.Height * 256)
                        break;
                    if (!Soulbringer.Physics.PathPlanner.Clear(s.Collision, px, py, x, y, 60.0f))
                        break;
                    d = t;
                }
                if (d > bestD)
                {
                    bestD = d;
                    bestX = (float)Math.Cos(a);
                    bestY = (float)Math.Sin(a);
                }
            }
            output.WriteLine("clear run " + bestD);
            Assert.True(bestD > 4500, "no clear run from the post");
            ux = bestX;
            uy = bestY;
            s.Teleport(px + ux * 900, py + uy * 900, 0);
            bool attacked = false, turned = false;
            float farthest = 0;
            for (int i = 0; i < 4000 && !turned; i++)
            {
                Tick(s, scripts, PlaySession.TickSeconds);
                s.World.Hp = s.World.HpMax;
                if (b.Ai == FighterAi.Attack)
                    attacked = true;
                float bd = CombatSystem.LeashDistance(b);
                farthest = Math.Max(farthest, bd);
                if (b.Ai == FighterAi.Return)
                {
                    turned = true;
                    break;
                }
                // keep ~900 ahead of him along the run
                float along = (b.Mover.X - px) * ux + (b.Mover.Y - py) * uy;
                float want = Math.Min(along + 900, bestD);
                s.Teleport(px + ux * want, py + uy * want, 0);
            }
            output.WriteLine("attacked " + attacked + " turned " + turned + " farthest " + (int)farthest);
            Assert.True(attacked);
            Assert.True(turned);
            Assert.InRange(farthest, ScriptWorld.RestrictedAttackFar - 50, ScriptWorld.RestrictedAttackFar + 150);
            // the walk home is not broken off by the hero standing right there
            bool home = false;
            for (int i = 0; i < 4000; i++)
            {
                s.Teleport(b.Mover.X + ux * 300, b.Mover.Y + uy * 300, 0);
                Tick(s, scripts, PlaySession.TickSeconds);
                s.World.Hp = s.World.HpMax;
                if (b.Ai != FighterAi.Return)
                {
                    home = true;
                    break;
                }
            }
            Assert.True(home);
            Assert.True(CombatSystem.LeashDistance(b) < ScriptWorld.RestrictedNear);
            Assert.InRange(b.LeashThreshold, ScriptWorld.RestrictedAttackFar, ScriptWorld.RestrictedAttackFar + 1100);
            // hero still in sight: he fights again
            Assert.Equal(FighterAi.Attack, b.Ai);
        }

        // A brigand without a traced leash keeps the brain's old give-up (hero out of sight and beyond Leash).
        [Fact]
        public void LeashDistanceMeasuresFromTheLeashCentre()
        {
            Fighter f = new Fighter();
            f.Mover = new Soulbringer.Actors.PlayerMover();
            f.Mover.X = 300;
            f.Mover.Y = 400;
            f.LeashX = 0;
            f.LeashY = 0;
            Assert.Equal(500.0f, CombatSystem.LeashDistance(f), 3);
        }
    }
}
