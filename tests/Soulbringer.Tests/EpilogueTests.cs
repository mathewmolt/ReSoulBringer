// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Audio;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Soulbringer.Camera;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The Well of Souls epilogue and the other formerly deferred commands (docs/mechanics/epilogue.md).
    public class EpilogueTests
    {
        readonly ITestOutputHelper output;

        public EpilogueTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        static void Run(ScriptWorld scripts, params string[] words)
        {
            ScriptCommand c = scripts.Engine.Commands.Find(words[0], words.Length);
            Assert.NotNull(c);
            c.Handler(words);
        }

        // ---- the model, no game data ----

        [Fact]
        public void CreditsRollFromTheBottomAndPauseWhenTheLastRowLeaves()
        {
            Epilogue e = new Epilogue();
            e.CreditsData = "team00\t*\r\n*\t\t*\r\npr0001\tpr0002\r\nbink01\t*\r\n";
            e.ResetCredits();
            Assert.Equal(4, e.Credits.Count);
            Assert.Null(e.Credits[1].Left);
            Assert.Equal("pr0002", e.Credits[2].Right);
            Assert.True(e.CreditsPaused);        // a fresh roll waits for CreditsUnpause (+0x28 = 1)
            e.NowMs = 100000;
            e.UnpauseCredits(e.NowMs);           // start = 0 + (now - 0): the roll starts now
            Assert.False(e.CreditsPaused);
            Assert.Equal(480, e.CreditRowY(0, e.NowMs, 480));
            Assert.Equal(e.CreditRowPitch() * 3 + 480, e.CreditRowY(3, e.NowMs, 480));
            Assert.Equal(43, e.CreditRowPitch());   // 36 + (int)(36 * 0.2)
            // 50 pixels per second
            Assert.Equal(480 - 50, e.CreditRowY(0, e.NowMs + 1000, 480));
            int ticks = 0;
            while (!e.CreditsPaused && ticks < 100000)
            {
                e.Update(0.01, 480);
                ticks++;
            }
            Assert.True(e.CreditsPaused);
            // the last row (index 3) leaves at y <= -36: 3 * 43 + 480 + 36 = 645 pixels = 12.9 s
            Assert.InRange(ticks / 100.0, 12.8, 13.0);
            Assert.Equal(0, e.CreditsStartMs);
            Assert.Equal(0, e.CreditsPausedAtMs);
        }

        [Fact]
        public void CreditAlphaFadesInTheEdgeBands()
        {
            Assert.Equal(0, Epilogue.CreditAlpha(-1, 480, 36));
            Assert.Equal(0, Epilogue.CreditAlpha(445, 480, 36));     // below the last full line
            Assert.Equal(255, Epilogue.CreditAlpha(200, 480, 36));
            Assert.Equal(0, Epilogue.CreditAlpha(0, 480, 36));
            Assert.InRange(Epilogue.CreditAlpha(12, 480, 36), 126, 128);   // halfway through the 24-pixel top band
            Assert.InRange(Epilogue.CreditAlpha(432, 480, 36), 126, 128);
        }

        [Fact]
        public void CaptionFadesAndClearsItself()
        {
            Epilogue e = new Epilogue();
            e.ShowCaption(Epilogue.CaptionPositionOf("centre"), 4000, 1000, "theend", null, null);
            Assert.Single(e.CaptionIds);
            Assert.Equal(0, e.CaptionAlpha(1000));
            Assert.InRange(e.CaptionAlpha(1250), 126, 128);
            Assert.Equal(255, e.CaptionAlpha(3000));
            Assert.InRange(e.CaptionAlpha(4750), 126, 128);
            e.UpdateCaption(5000);
            Assert.Single(e.CaptionIds);
            e.UpdateCaption(5001);
            Assert.Empty(e.CaptionIds);
            Assert.Equal(-1, Epilogue.CaptionPositionOf("middle"));
            Assert.Equal(4, Epilogue.CaptionPositionOf("BottomRight"));
        }

        [Fact]
        public void PortraitStemCutsFourCharactersAndTheListWraps()
        {
            Assert.Equal("hammer", Epilogue.Stem("hammer.bin"));
            Assert.Equal("harbingr", Epilogue.Stem("HARBINGR.bin"));
            Assert.Equal("cand", Epilogue.Stem("candice5"));   // no extension: the original still cuts four
            Assert.Equal("mel", Epilogue.Stem("mel"));          // shorter: the cut lands before the buffer
            Epilogue e = new Epilogue();
            e.PortFiles.AddRange(new[] { "A.bin", "B.bin", "C.bin" });
            Assert.Equal("A.bin", e.NextPort());
            Assert.Equal("B.bin", e.NextPort());
            Assert.Equal("C.bin", e.NextPort());
            Assert.Equal("A.bin", e.NextPort());
        }

        [Fact]
        public void PlacedTextUsesTheOriginalAnchors()
        {
            Soulbringer.Formats.Ui.FontFile f = new Soulbringer.Formats.Ui.FontFile();
            f.Name = "t";
            for (int c = 32; c < 128; c++)
                f.Glyphs.Add(new Soulbringer.Formats.Ui.FontGlyph { Code = c, Width = 10, Height = 10 });
            f.MaxExtent = 10;
            Soulbringer.Ui.UiFont font = new Soulbringer.Ui.UiFont(f);
            TextBlock top = EpilogueView.Place(font, "ab", 640, 5, 320, 100, 2);   // 5: top centre
            Assert.Equal(100, top.Box.Y0);
            Assert.Equal(320, (top.Box.X0 + top.Box.X1) / 2, 1);
            TextBlock right = EpilogueView.Place(font, "ab", 640, 8, 300, 100, 1); // 8: top right
            Assert.Equal(300, right.Box.X1);
            TextBlock br = EpilogueView.Place(font, "ab", 640, 9, 300, 100, 1);    // 9: bottom right
            Assert.Equal(100, br.Box.Y1);
        }

        class Ground : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return 5000; }
        }

        [Fact]
        public void FreeCamLetsTheEyeBelowTheTerrain()
        {
            Soulbringer.Camera.FollowCamera c = new Soulbringer.Camera.FollowCamera();
            c.SnapTo(new Vec3(0, 0, 0), 0, new Ground());
            Assert.True(c.Eye.Z >= 5000);
            c.KeepAboveTerrain = false;
            c.SnapTo(new Vec3(0, 0, 0), 0, new Ground());
            Assert.True(c.Eye.Z < 5000);
        }

        // ---- commands against the shipped data ----

        static PlaySession Level(string level, out ScriptWorld scripts, bool enter)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            if (enter)
                scripts.EnterLevel();
            return s;
        }

        [GameDataFact]
        public void CameraSoundUiAndFadeCommands()
        {
            ScriptWorld w;
            PlaySession s = Level("emoors", out w, false);
            Run(w, "freecam");
            Assert.False(s.Camera.KeepAboveTerrain);
            Run(w, "NormalCam");
            Assert.True(s.Camera.KeepAboveTerrain);
            Run(w, "CamNLock", "90");
            Assert.Equal(90 * 0.017451443f, s.Camera.GoalYaw, 5);
            Run(w, "SamplesOff");
            Assert.True(s.SamplesOff);
            Run(w, "SamplesOn");
            Assert.False(s.SamplesOff);
            Run(w, "AttachLoopSFXArea", "ig_253.wav", "50", "fire1");
            Run(w, "AttachLoopSFXArea", "ig_253.wav", "50", "no_such_area");
            Assert.Single(s.AttachedSounds);
            Assert.Equal(0.5f, s.AttachedSounds[0].Volume, 5);
            Run(w, "StopSFX", "IG_253.WAV");
            Assert.Empty(s.AttachedSounds);
            Assert.Contains(s.Sounds, r => r.Stop && r.Name == "IG_253.WAV");
            Run(w, "HideMouse");
            Assert.False(w.MouseShown);
            Run(w, "ShowMouse");
            Assert.True(w.MouseShown);
            Run(w, "HideTeleportNames");
            Assert.Equal(1, s.World.HideTeleportNames);
            Assert.Equal(0.5f, w.WaterAnimSpeed);
            Run(w, "SetWaterAnimSpeed", "0");
            Assert.Equal(0.0f, w.WaterAnimSpeed);
            w.Fade = new Soulbringer.Atmosphere.DistanceFade();
            float inner = w.Fade.Inner.Current, outer = w.Fade.Outer.Current;
            Run(w, "SetInsideLightRadius", "512", "0");
            Run(w, "SetOutsideLightRadius", "1024", "0");
            w.Fade.Update(1, 0, 0);
            Assert.Equal(512, w.Fade.Inner.Current);
            Assert.Equal(1024, w.Fade.Outer.Current);
            Run(w, "RestoreInsideLightRadius", "0");
            Run(w, "RestoreOutsideLightRadius", "0");
            w.Fade.Update(1, 0, 0);
            Assert.Equal((int)inner, w.Fade.Inner.Current);
            Assert.Equal((int)outer, w.Fade.Outer.Current);
            Run(w, "PalFade", "BLACK");
            bool known;
            Assert.False(w.Query("GOTORE-1", out known));
            Assert.True(known);
            Assert.True(w.Query("GOTORE-0", out known));
        }

        class Device : IAudio
        {
            public List<string> Played = new List<string>();
            public HashSet<int> Stopped = new HashSet<int>();
            public bool Has(string name) { return true; }
            public int Play(string name, bool loop, float volume, float pan) { Played.Add(name + (loop ? " loop" : "")); return Played.Count - 1; }
            public Dictionary<int, float> Gain = new Dictionary<int, float>();
            public void Set(int voice, float volume, float pan) { Gain[voice] = volume; }
            public void Stop(int voice) { Stopped.Add(voice); }
            public bool IsPlaying(int voice) { return !Stopped.Contains(voice); }
            public void PlayMusic(string name, bool loop, float volume) { }
            public void SetMusicVolume(float volume) { }
            public void StopMusic() { }
            public bool MusicPlaying() { return false; }
        }

        // manorint's hearth: AttachLoopSFXArea ig_253.wav 50 fire. The loop starts in the area's region and is kept;
        // with SamplesOff the start fails and the entry leaves the table, as in snd_queued_sound_update. emoors' fire1
        // has no rectangles in areas.dat: the sound sits at the map origin and its start fails.
        [GameDataFact]
        public void AttachedLoopStartsInItsRegionAndSamplesOffDropsIt()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "manorint", null);
            LevelObjects objects = LevelObjects.Load(fs, "manorint", null);
            AreaRecord fire = objects.Areas.Find(a => string.Equals(a.Name, "fire", System.StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(fire);
            Vec3 c = new Vec3((fire.Rects[0][0] + fire.Rects[0][2]) * 0.5f, (fire.Rects[0][1] + fire.Rects[0][3]) * 0.5f, 0);
            foreach (bool off in new[] { false, true })
            {
                Device dev = new Device();
                LevelAudio a = new LevelAudio(dev, new AudioSettings(), null, level, new LevelGround(level), objects.Areas, null);
                a.Attached = new List<AttachedSound> { new AttachedSound { Name = "ig_253.wav", Area = "fire", Volume = 0.5f } };
                a.SamplesOff = off;
                for (int i = 0; i < 10; i++)
                    a.Update(1.0f / 60, new Vec3(c.X, c.Y + 500, 1000), c, 0, c.X, c.Y);
                if (off)
                {
                    Assert.Empty(dev.Played);
                    Assert.Empty(a.Attached);
                }
                else
                {
                    Assert.Equal(new[] { "ig_253.wav loop" }, dev.Played);   // started once, then only moved
                    Assert.Single(a.Attached);
                    a.StopNamed("IG_253.wav");
                    Assert.Empty(a.Attached);
                    Assert.Contains(0, dev.Stopped);
                }
            }
            LevelTerrain moors = LevelTerrain.Load(fs, "emoors", null);
            LevelObjects moorObjects = LevelObjects.Load(fs, "emoors", null);
            Assert.Empty(moorObjects.Areas.Find(a => a.Name == "fire1").Rects);
            Device d2 = new Device();
            LevelAudio m = new LevelAudio(d2, new AudioSettings(), null, moors, new LevelGround(moors), moorObjects.Areas, null);
            m.Attached = new List<AttachedSound> { new AttachedSound { Name = "ig_253.wav", Area = "fire1", Volume = 0.5f } };
            PointRecord sp = moors.StartPoint();
            m.Update(1.0f / 60, new Vec3(sp.X, sp.Y + 500, 1000), new Vec3(sp.X, sp.Y, 0), 0, sp.X, sp.Y);
            if (moors.RegionAt(0, 0) != moors.RegionAt(sp.X, sp.Y))
            {
                Assert.Empty(d2.Played);
                Assert.Empty(m.Attached);
            }
        }

        static LevelAudio Manor(Device dev, out Vec3 c)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "manorint", null);
            LevelObjects objects = LevelObjects.Load(fs, "manorint", null);
            AreaRecord fire = objects.Areas.Find(a => string.Equals(a.Name, "fire", System.StringComparison.OrdinalIgnoreCase));
            c = new Vec3((fire.Rects[0][0] + fire.Rects[0][2]) * 0.5f, (fire.Rects[0][1] + fire.Rects[0][3]) * 0.5f, 0);
            LevelAudio a = new LevelAudio(dev, new AudioSettings(), null, level, new LevelGround(level), objects.Areas, null);
            a.Update(1.0f / 60, new Vec3(c.X, c.Y + 500, 1000), c, 0, c.X, c.Y);
            return a;
        }

        // PlayLoopSFX* voices keep their world point: gain follows the listener every frame.
        [GameDataFact]
        public void LoopVoicesAreRepositionedEveryFrame()
        {
            Device dev = new Device();
            Vec3 c;
            LevelAudio a = Manor(dev, out c);
            Assert.True(a.PlayLoopNamed("ig_77.wav", c.X, c.Y, 1.0f));
            a.Update(1.0f / 60, new Vec3(c.X, c.Y + 500, 1000), c, 0, c.X, c.Y);
            float near = dev.Gain[0];
            Vec3 far = new Vec3(c.X + 6000, c.Y, 0);
            a.Update(1.0f / 60, new Vec3(far.X, far.Y + 500, 1000), far, 0, far.X, far.Y);
            Assert.True(dev.Gain[0] < near, near + " -> " + dev.Gain[0]);
        }

        // StopSFX stops every live voice of the wav: repeated one-shots and the loop.
        [GameDataFact]
        public void StopSfxStopsEveryLiveVoiceOfTheWav()
        {
            Device dev = new Device();
            Vec3 c;
            LevelAudio a = Manor(dev, out c);
            a.PlayNamed("raal1.wav", c.X, c.Y);
            a.PlayNamed("RAAL1.wav", c.X, c.Y);
            a.PlayLoopNamed("raal1.wav", c.X, c.Y, 1.0f);
            a.PlayNamed("other.wav", c.X, c.Y);
            a.StopNamed("Raal1.wav");
            Assert.Equal(new HashSet<int> { 0, 1, 2 }, dev.Stopped);
        }

        // GameOver unloads the level: every level voice stops and nothing starts again on the menu.
        [GameDataFact]
        public void GameOverUnloadsTheLevelAudio()
        {
            Device dev = new Device();
            Vec3 c;
            LevelAudio a = Manor(dev, out c);
            a.Attached = new List<AttachedSound> { new AttachedSound { Name = "ig_253.wav", Area = "fire", Volume = 0.5f } };
            a.Update(1.0f / 60, new Vec3(c.X, c.Y + 500, 1000), c, 0, c.X, c.Y);
            a.PlayLoopNamed("ig_77.wav", c.X, c.Y, 1.0f);
            int started = dev.Played.Count;
            Assert.True(started >= 2);
            PlaySession s;
            ScriptWorld w;
            s = Level("wsoul", out w, false);
            w.SetAudio(a);
            Run(w, "gameover");
            Assert.True(w.GameOverDue());
            w.GameOverDone();
            Assert.True(a.Unloaded);
            for (int i = 0; i < started; i++)
                Assert.Contains(i, dev.Stopped);
            for (int i = 0; i < 600; i++)
                a.Update(1.0f / 60, new Vec3(c.X, c.Y + 500, 1000), c, i / 30, c.X, c.Y);
            Assert.Equal(started, dev.Played.Count);
        }

        // The ending: wsoul's VIG epi from the cut to the well to GameOver. Records what the screen shows.
        static List<string> PlayEpilogue(PlaySession s, ScriptWorld w, int maxTicks, out int ticks, out int creditTicks)
        {
            List<string> seen = new List<string>();
            w.Engine.RunBlock(w.Engine.FindVig("epi"));
            string last = null;
            creditTicks = 0;
            for (ticks = 0; ticks < maxTicks && w.Engine.Busy(); ticks++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                Epilogue e = w.Epilogue;
                if (!e.CreditsPaused)
                    creditTicks++;
                string now = (e.ShowLeft ? e.LeftPortrait : "-") + "|" + (e.ShowRight ? e.RightPortrait : "-") + "|"
                    + (w.Dialogue.SubtitleShown ? "text" : "") + (e.CaptionIds.Count > 0 ? e.CaptionIds[0] : "");
                if (now != last)
                    seen.Add(now);
                last = now;
            }
            return seen;
        }

        [GameDataFact]
        public void EndingPlaysThroughTheCreditsToGameOver()
        {
            ScriptWorld w;
            PlaySession s = Level("wsoul", out w, true);
            int ticks, creditTicks;
            List<string> seen = PlayEpilogue(s, w, 60 * 60 * 10, out ticks, out creditTicks);
            foreach (string l in seen)
                output.WriteLine(l);
            output.WriteLine("ticks {0} ({1:F0} s), credits rolled {2:F0} s, ports cycled to {3}", ticks, ticks / 60.0,
                creditTicks / 60.0, w.Epilogue.PortIndex);
            Assert.False(w.Engine.Busy());
            Assert.True(w.GameOver);
            Assert.True(w.GameOverDue());
            Assert.Contains("-|-|theend", seen);
            Assert.Contains("-|-|eplog0", seen);
            Assert.Contains("hammer|hammer5|text", seen);
            Assert.Contains("willfars|emma|text", seen);
            Assert.Contains("laenchnt|candice5|text", seen);
            Assert.Contains("-|mellissa|text", seen);
            Assert.Contains("elric|-|text", seen);
            Assert.Contains("pc5|harbingr|", seen);
            // the roll: 175 credit.dat rows of 43 pixels from the bottom of 480 until the last leaves the top
            Assert.InRange(creditTicks / 60.0, 155, 162);
            Assert.True(w.Epilogue.CreditsPaused);
            Assert.True(w.Epilogue.PortIndex > 10);   // EpiNextPort every 2.25 s
            // the reset part of the vignette
            Assert.False(w.Widescreen);
            Assert.False(w.Epilogue.ShowLeft);
            Assert.False(w.Epilogue.ShowRight);
            Assert.True(w.MouseShown);
            Assert.True(s.Camera.KeepAboveTerrain);
            Assert.Empty(w.Epilogue.CaptionIds);
            w.GameOverDone();
            Assert.False(w.GameOverDue());
        }

        // The skip key: CREDITSSKIP ends the roll loop at once and the vignette still reaches GameOver.
        [GameDataFact]
        public void SkippedEndingStillReachesGameOver()
        {
            ScriptWorld w;
            PlaySession s = Level("wsoul", out w, true);
            w.Engine.Skipping = true;
            int ticks, creditTicks;
            PlayEpilogue(s, w, 60 * 60, out ticks, out creditTicks);
            output.WriteLine("ticks {0}", ticks);
            Assert.False(w.Engine.Busy());
            Assert.True(w.GameOver);
            Assert.True(ticks < 60 * 10);
        }
    }
}
