// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Atmosphere;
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
    // Rain, hail, mist, sand and the thunderstorm (docs/mechanics/atmosphere.md section 2).
    public class WeatherTests
    {
        readonly ITestOutputHelper output;
        public WeatherTests(ITestOutputHelper output) { this.output = output; }

        class Flat : IGroundHeight
        {
            public float Height;
            public float GroundHeight(float x, float y) { return Height; }
        }

        static readonly MapWindow Win = MapWindow.Around(5000, 5000, 11, 64, 64);

        static Weather Outdoors()
        {
            Weather w = new Weather();
            w.UpdateWeather();
            return w;
        }

        static void Run(Weather w, int ticks, IGroundHeight g, int region = 0)
        {
            for (int i = 0; i < ticks; i++)
                w.Update(1, 5000, 5000, 100, region, Win, g);
        }

        static int Count(Weather w, WeatherParticleKind kind)
        {
            int n = 0;
            foreach (WeatherParticle p in w.Particles)
                if (p.Kind == kind)
                    n++;
            return n;
        }

        [Fact]
        public void CueLevelsAreTheOriginalPresets()
        {
            Weather w = new Weather();
            w.CueRain(5, 0); w.CueHail(4, 0); w.CueMist(1, 0); w.CueSand(3, 0);
            Assert.Equal(8.0f, w.Rain.Target);    // 0x55fc28: 0, 0.5, 1, 2, 4, 8
            Assert.Equal(4.0f, w.Hail.Target);    // 0x55fb48
            Assert.Equal(0.25f, w.Mist.Target);   // 0x55f9d8: 0, 0.25, 0.5, 1, 3, 6
            Assert.Equal(2.0f, w.Sand.Target);    // 0x55f8f8
            w.CueRain(6, 0);                      // out of range: ignored
            Assert.Equal(8.0f, w.Rain.Target);
            // a duration eases linearly in units of 33 ticks
            w.CueMist(5, 2);
            w.UpdateWeather();
            Run(w, 33, new Flat());
            Assert.Equal(3.0f, w.Mist.Current, 1);
        }

        [Fact]
        public void RainFallsWithTheWindAndSplashesForTwoTicks()
        {
            Weather w = Outdoors();
            w.CueRain(3, 0);                 // density 2: 0.01 * 2 * 11^2 = 2.42 drops per tick
            w.CueWind(2, 90, 0);             // 10 per tick east
            Flat g = new Flat();
            Run(w, 10, g);
            int drops = Count(w, WeatherParticleKind.RainDrop);
            Assert.InRange(drops, 22, 26);
            foreach (WeatherParticle p in w.Particles)
            {
                Assert.Equal(-25.0f, p.VelZ);
                Assert.InRange(p.Size, 22, 26);
                Assert.InRange(p.Z, 100 + 1500 - 250, 100 + 1500);
            }
            // 1600 / 25 = 64 ticks to the ground
            Run(w, 70, g);
            Assert.True(Count(w, WeatherParticleKind.RainSplash) > 0);
            foreach (WeatherParticle p in w.Particles)
            {
                if (p.Kind == WeatherParticleKind.RainDrop && p.Z < 1600)
                    Assert.Equal(10.0f, p.VelX, 3);   // the wind, copied every tick (once it has moved)
                if (p.Kind == WeatherParticleKind.RainSplash)
                {
                    Assert.Equal(1.0f, p.Z);
                    Assert.InRange(p.Size, 11, 13);
                    Assert.InRange(p.Timer, 0.0f, 1.0f);
                }
            }
            // stopped: the drops still in the air land, every splash is gone two ticks after its drop
            w.CueRain(0, 0);
            Run(w, 70, g);
            Assert.Empty(w.Particles);
        }

        [Fact]
        public void HailHopsOnceAndIsGone()
        {
            Weather w = Outdoors();
            w.CueHail(5, 0);                 // density 8: 9.68 stones per tick
            Flat g = new Flat();
            Run(w, 1, g);
            int stones = Count(w, WeatherParticleKind.Hail);
            Assert.InRange(stones, 9, 10);
            foreach (WeatherParticle p in w.Particles)
            {
                Assert.Equal(-50.0f, p.VelZ);
                Assert.Equal(12.0f, p.Size);
            }
            Run(w, 40, g);                   // 1600 / 50 = 32 ticks (+ the fresh skip)
            bool sawHop = false;
            foreach (WeatherParticle p in w.Particles)
            {
                if (p.Kind != WeatherParticleKind.HailBounce)
                    continue;
                sawHop = true;
                Assert.Equal(-2.0f, p.AccZ);
                Assert.InRange(p.VelX, -10, 9);
                Assert.InRange(p.Timer, 0, 319);
            }
            Assert.True(sawHop);
            w.CueHail(0, 0);
            Run(w, 60, g);                   // no hop climbs fast enough for a second bounce
            Assert.Empty(w.Particles);
        }

        [Fact]
        public void MistDriftsWithAQuarterOfTheWindForThirtyThreeTicks()
        {
            Weather w = Outdoors();
            w.CueWind(2, 180, 0);            // 10 per tick south
            Flat g = new Flat { Height = 200 };
            Run(w, 1, g);                    // the wind speed the spawner reads is the last update's
            w.CueMist(5, 0);                 // density 6: 7.26 per tick
            Run(w, 10, g);
            Assert.InRange(Count(w, WeatherParticleKind.Mist), 65, 80);
            foreach (WeatherParticle p in w.Particles)
            {
                Assert.InRange(p.Z, 200 - 100, 200 + 1500 + 100);
                Assert.Equal(20.0f, p.Width);
                Assert.Equal(1.5f, p.Length);
                Assert.True(p.Timer <= 33.0f);
                if (p.Timer < 33.0f)
                    Assert.Equal(2.5f, p.VelY, 3);
            }
            w.CueMist(0, 0);
            Run(w, 35, g);
            Assert.Empty(w.Particles);
        }

        [Fact]
        public void SandSlidesOnTheGroundTowardsAThirdOfTheWind()
        {
            Weather w = Outdoors();
            w.CueSand(5, 0);                 // density 8: 0.002 * 8 * 121 = 1.94 per tick
            w.CueWind(5, 90, 0);             // 50 east
            Flat g = new Flat { Height = 300 };
            Run(w, 100, g);
            int grains = Count(w, WeatherParticleKind.Sand);
            Assert.InRange(grains, 185, 200);
            foreach (WeatherParticle p in w.Particles)
            {
                Assert.Equal(300.0f, p.Z);            // flat ground: never lifted
                Assert.InRange(p.VelX, 0.0f, 50.0f / 3.0f);
                Assert.Equal(400.0f, Math.Max(p.Timer, 400.0f));
            }
            w.CueSand(0, 0);
            Run(w, 402, g);                  // 400-tick timer
            Assert.Empty(w.Particles);
        }

        [Fact]
        public void NoSpawnAtTenFramesPerSecond()
        {
            Weather w = Outdoors();
            w.CueRain(5, 0);
            w.FramesPerSecond = 10;
            Run(w, 20, new Flat());
            Assert.Empty(w.Particles);
            w.FramesPerSecond = 11;
            Run(w, 1, new Flat());
            Assert.NotEmpty(w.Particles);
        }

        [Fact]
        public void IndoorsTheParticlesFreezeAndSpellByteTwoKeepsThemMoving()
        {
            Weather w = Outdoors();
            w.CueRain(5, 0);
            Flat g = new Flat();
            Run(w, 5, g);
            Run(w, 1, g, 1);                 // the pool still runs with the previous byte
            int n = w.Particles.Count;
            float z = w.Particles[0].Z;
            Run(w, 50, g, 1);
            Assert.Equal(0, w.Enable);
            Assert.Equal(n, w.Particles.Count);
            Assert.Equal(z, w.Particles[0].Z);
            // byte 2 (spell 0x10d): moving, nothing new
            w.RegionEnabled[1] = 2;
            Run(w, 2, g, 1);
            z = w.Particles[0].Z;
            n = w.Particles.Count;
            Run(w, 5, g, 1);
            Assert.False(w.Active);
            Assert.True(w.Particles[0].Z < z);
            Assert.True(w.Particles.Count <= n);
        }

        [Fact]
        public void ThunderstormOnlyAboveDensitySevenOnceASecond()
        {
            Flat g = new Flat { Height = 50 };
            Weather w = Outdoors();
            w.CueRain(4, 0);                 // density 4: no storm
            for (int i = 0; i < 2000; i++)
            {
                w.OneSecond = true;
                w.Update(1, 5000, 5000, 100, 0, Win, g);
                Assert.Equal(0, w.Flash);
                Assert.Empty(w.NewStrikes);
            }
            w.CueRain(5, 0);                 // density 8
            w.Update(1, 5000, 5000, 100, 0, Win, g);
            int dims = 0, strikes = 0, rolls = 0;
            for (int i = 0; i < 2000; i++)
            {
                w.Update(1, 5000, 5000, 100, 0, Win, g);   // no ONESEC: never
                Assert.Equal(0, w.Flash);
            }
            for (int i = 0; i < 4000; i++)
            {
                w.OneSecond = true;
                w.Update(1, 5000, 5000, 100, 0, Win, g);
                rolls++;
                if (w.Flash == 1) dims++;
                if (w.Flash == 2)
                {
                    strikes++;
                    Assert.Single(w.NewStrikes);
                    LightningStrike s = w.NewStrikes[0];
                    Assert.False(s.Flash);
                    Assert.InRange(s.X, 5000 - 1716, 5000 + 1716);   // 0x9c * 11 around B
                    Assert.Equal(50 + 2000.0f, s.Points[0].Z);
                    Assert.Equal(50.0f, s.Points[10].Z);
                    Assert.Equal(s.Points[0].X, s.Points[10].X);       // straight down
                }
                w.NewStrikes.Clear();
            }
            // 1 in 8 per second calls the storm; of those 1/3 strike, 1/3 brighten by 10
            output.WriteLine("rolls " + rolls + " dims " + dims + " strikes " + strikes);
            Assert.InRange(strikes, 4000 / 24 - 60, 4000 / 24 + 60);
            Assert.InRange(dims, 4000 / 24 - 60, 4000 / 24 + 60);
        }

        [Fact]
        public void LightningFlashesTheWindowAndThunders()
        {
            Weather w = new Weather();
            w.Flash = 2;
            w.NewStrikes.Add(LightningStrike.WeatherBolt(1000, 1200, 10, new CrtRandom(7)));
            w.NewStrikes[0].X = 1000; w.NewStrikes[0].Y = 1200;
            var lights = new LightGridProbe(32, 32);
            List<LightningStrike> strikes = new List<LightningStrike>();
            List<SoundRequest> sounds = new List<SoundRequest>();
            MapWindow win = MapWindow.Around(1000, 1200, 11, 32, 32);
            int rev = lights.Grid.Revision;
            w.ApplyLightning(win, lights.Grid, strikes, sounds);
            Assert.Equal(0x7f, lights.Grid.Shade[win.MinY * 32 + win.MinX]);
            Assert.Equal(0x7f, lights.Grid.Shade[win.MaxY * 32 + win.MaxX]);
            Assert.True(lights.Grid.Revision > rev);
            Assert.Single(strikes);
            Assert.Single(sounds);
            Assert.Equal(0x12, sounds[0].Index);
            Assert.Equal(1000.0f, sounds[0].X);
            Assert.Empty(w.NewStrikes);
            Assert.Equal(0, w.Flash);
            // the sparks: every 60 units down the 2000-unit bolt, size 40, 5 ticks
            Assert.InRange(strikes[0].Sparks.Count, 2000 / 60, 2000 / 60 + 25);
            strikes[0].Update(5.0f);
            Assert.True(strikes[0].Done);
        }

        // A LightGrid of a blank map (shade 0).
        class LightGridProbe
        {
            public LightGrid Grid;
            public LightGridProbe(int width, int height)
            {
                var map = new Soulbringer.Formats.Map.MapFile();
                map.Width = width;
                map.Height = height;
                map.Cells = new Soulbringer.Formats.Map.MapCell[width * height];
                for (int i = 0; i < map.Cells.Length; i++)
                    map.Cells[i] = new Soulbringer.Formats.Map.MapCell();
                Grid = new LightGrid(map, null);
            }
        }

        [Fact]
        public void AmbienceIsRainOrWindWithAnEaseOut()
        {
            Weather w = Outdoors();
            w.CueRain(5, 0);
            Run(w, 1, new Flat());
            Assert.True(w.AmbienceRaining());
            Assert.Equal(0.5f, w.AmbienceVolume(), 4);   // x = 8 / 8
            w.CueRain(0, 0);
            w.CueWind(3, 90, 0);                          // 20: x = 1/3
            Run(w, 1, new Flat());
            Assert.False(w.AmbienceRaining());
            Assert.Equal(0.5f * (1 - (2.0f / 3) * (2.0f / 3)), w.AmbienceVolume(), 3);
        }

        // ---- the level scripts ----

        static PlaySession Enter(string level, Weather weather, out ScriptWorld scripts, params string[] flags)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            foreach (string f in flags)
                s.World.Flags.Set(f, 1);
            scripts = new ScriptWorld(s);
            scripts.Dialogue = new DialogueSystem();
            scripts.Weather = weather;
            scripts.Engine.LoadFile("common.s");   // loaded by eriv's setup.s in a real game (CueWeather, WeatherControl)
            scripts.EnterLevel();
            PersonControlTests.Play(s, scripts, 3);
            PersonControlTests.Settle(s, scripts);
            return s;
        }

        static void AssertOneOf(float value, params float[] allowed)
        {
            Assert.Contains(value, allowed);
        }

        // TempSetup of each level: Set gd_WEATHER_TYPE, Set gd_WIND_TYPE, RunS CueWeather (common.s): every channel to 0,
        // then WeatherControl's random pick for the type, then UpdateWeather (region 0 on).
        [GameDataTheory]
        [InlineData("rainbow", 2)]
        [InlineData("hadesrim", 2)]
        [InlineData("efens", 3)]
        [InlineData("tortoise", 3)]
        [InlineData("dune", 4)]
        public void LevelScriptsCueTheirWeather(string level, int type)
        {
            Weather w = new Weather();
            ScriptWorld scripts;
            PlaySession s = Enter(level, w, out scripts);
            output.WriteLine(level + ": rain " + w.Rain.Target + " mist " + w.Mist.Target + " sand " + w.Sand.Target
                + " wind " + w.WindX.Target + "," + w.WindY.Target);
            Assert.Equal(type, s.World.Flags.Get("gd_WEATHER_TYPE"));
            Assert.Equal(1, w.RegionEnabled[0]);
            Assert.Equal(0.0f, w.Snow.Target);
            Assert.Equal(0.0f, w.Hail.Target);
            if (type == 2)
                AssertOneOf(w.Rain.Target, 0, 0.5f, 1, 2, 4);      // gentle wind: CueRain 0..4 over 5
            if (type == 3)
                AssertOneOf(w.Mist.Target, 0, 0.25f, 0.5f, 1, 3, 6);
            if (type == 4)
            {
                Assert.Equal(8.0f, w.Sand.Target);                  // CueSand 5 0
                w.Update(1, s.Camera.Target.X, s.Camera.Target.Y, s.Camera.Target.Z, 0,
                    MapWindow.Around(s.Camera.Target.X, s.Camera.Target.Y, 11, s.Level.Map.Width, s.Level.Map.Height), s.Ground);
                Assert.Equal(8.0f, w.Sand.Current);                 // duration 0: at once
                Assert.InRange(Count(w, WeatherParticleKind.Sand), 1, 2);   // 0.002 * 8 * 121 = 1.94 per tick
            }
            Assert.True(w.Rain.Target == 0 || w.Rain.Timer == 5);
        }

        // Rain after Andrus's death (AndrusWeather) with the exposed-area wind of emoors can reach CueRain 5: the storm.
        [GameDataFact]
        public void AndrusDeadRainsInTheWesternMoors()
        {
            Weather w = new Weather();
            ScriptWorld scripts;
            PlaySession s = Enter("emoors", w, out scripts, "f_ANDRUS_DEAD");
            Assert.Equal(2, s.World.Flags.Get("gd_WEATHER_TYPE"));
            Assert.Equal(2, s.World.Flags.Get("gd_WIND_TYPE"));
            AssertOneOf(w.Rain.Target, 0.5f, 1, 2, 4, 8);           // high wind: CueRain 1..5
        }

        [GameDataFact]
        public void ScriptCommandsCueEveryChannel()
        {
            Weather w = new Weather();
            ScriptWorld scripts;
            PlaySession s = Enter("eriv", w, out scripts);
            scripts.Engine.ExecuteNow("CueHail 4 5");
            scripts.Engine.ExecuteNow("CueRain 5 0");
            scripts.Engine.ExecuteNow("CueMist 2 10");
            scripts.Engine.ExecuteNow("CueSand 1 3");
            scripts.Engine.ExecuteNow("SetWeather 0 1 0 0 0 0 0 0");
            Assert.Equal(4.0f, w.Hail.Target);
            Assert.Equal(5.0f, w.Hail.Timer);
            Assert.Equal(8.0f, w.Rain.Target);
            Assert.Equal(0.5f, w.Mist.Target);
            Assert.Equal(10.0f, w.Mist.Timer);
            Assert.Equal(0.5f, w.Sand.Target);
            Assert.Equal(1, w.RegionEnabled[1]);
            Assert.Equal(0, w.RegionEnabled[0]);
            scripts.Engine.ExecuteNow("RunS CueWeather");               // common.s: every channel back to 0
            PersonControlTests.Play(s, scripts, 3);
            PersonControlTests.Settle(s, scripts);
            Assert.Equal(0.0f, w.Hail.Target);
            Assert.Equal(0.0f, w.Mist.Target);
            Assert.Equal(0.0f, w.Sand.Target);
        }

        // The original saves none of the weather (no channel, wind or region byte in the save; the effect pool is
        // emptied on load): what survives is gd_WEATHER_TYPE / gd_WIND_TYPE, and TempSetup cues the weather again.
        [GameDataFact]
        public void SaveAndLoadCueTheWeatherAgainFromTheLevelScript()
        {
            Weather w = new Weather();
            ScriptWorld scripts;
            PlaySession s = Enter("rainbow", w, out scripts);
            scripts.Engine.ExecuteNow("CueRain 5 0");                   // a storm the save does not keep
            for (int i = 0; i < 30; i++)
                w.Update(1, s.Camera.Target.X, s.Camera.Target.Y, s.Camera.Target.Z, 0,
                    MapWindow.Around(s.Camera.Target.X, s.Camera.Target.Y, 11, s.Level.Map.Width, s.Level.Map.Height), s.Ground);
            Assert.NotEmpty(w.Particles);
            string dir = Path.Combine(Path.GetTempPath(), "sb-weather-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = new SaveService { SaveDir = dir, FallbackDir = s.Files.ResolveDirectory("data/save") };
                string error;
                Assert.True(service.Save(s, 8, "weather", out error), error);
                GameFileSystem fs = (GameFileSystem)s.Files;
                WorldState world = service.Load(fs, s.Items, 8, out error);
                Assert.Null(error);
                Weather fresh = new Weather();
                PlaySession loaded = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
                ScriptWorld loadedScripts = new ScriptWorld(loaded);
                loadedScripts.Dialogue = new DialogueSystem();
                loadedScripts.Weather = fresh;
                loadedScripts.Engine.LoadFile("common.s");
                loaded.LoadWorld(world);
                loaded.EnterLevel(LevelLoader.Load(fs, loaded.PendingLevel), LevelObjects.Load(fs, loaded.PendingLevel, null),
                    loaded.PendingPoint);
                PersonControlTests.Play(loaded, loadedScripts, 3);
                PersonControlTests.Settle(loaded, loadedScripts);
                Assert.Equal("rainbow", loaded.Level.Directory, StringComparer.OrdinalIgnoreCase);
                Assert.Equal(2, loaded.World.Flags.Get("gd_WEATHER_TYPE"));
                Assert.Equal(1, fresh.RegionEnabled[0]);
                Assert.Empty(fresh.Particles);
                AssertOneOf(fresh.Rain.Target, 0, 0.5f, 1, 2, 4);      // re-picked, not the saved-over storm
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
