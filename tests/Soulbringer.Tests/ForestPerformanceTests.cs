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
    public class ForestPerformanceTests
    {
        readonly ITestOutputHelper output;
        public ForestPerformanceTests(ITestOutputHelper output) { this.output = output; }

        public static string SaveDirectory()
        {
            string dir = Environment.GetEnvironmentVariable("SB_FOREST_LAG_SAVE");
            if (dir != null) return dir;
            string root = AppContext.BaseDirectory;
            while (root != null && !File.Exists(Path.Combine(root, "Soulbringer.sln")))
                root = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar));
            return root == null ? null : Path.Combine(root, "build/saves/forest-lag-save86");
        }

        static PlaySession LoadForest()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "nforest"), LevelObjects.Load(fs, "nforest", null));
            Soulbringer.Scripting.ScriptWorld scripts = new Soulbringer.Scripting.ScriptWorld(s);
            scripts.Weather = new Soulbringer.Atmosphere.Weather();
            scripts.EnterLevel();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(SaveGameFiles.ReadDirectory(SaveDirectory()), s.Items, w);
            SaveService.ReadControls(SaveDirectory(), w);
            s.LoadWorld(w);
            s.EnterPendingLevel(fs);
            Assert.Equal("nforest", s.World.Level);
            Assert.NotNull(s.Script);
            return s;
        }

        static Soulbringer.Scripting.WanderControl Farmer(PlaySession s)
        {
            Soulbringer.Combat.Fighter farmer = s.Combat.Find("MAD_FARMER_7");
            Assert.NotNull(farmer);
            Assert.Equal(65536, farmer.Mover.X);
            Assert.Equal(65536, farmer.Mover.Y);
            return Assert.IsType<Soulbringer.Scripting.WanderControl>(farmer.Actor.Control);
        }

        [ForestSaveFact]
        public void SavedNorthernForestTicksStayWithinBudget()
        {
            PlaySession s = LoadForest();
            Soulbringer.Scripting.WanderControl wander = Farmer(s);
            for (int i = 0; i < 120; i++) s.Update(PlaySession.TickSeconds, new MoveInput(), new CameraInput());
            int searches = wander.GraphSearches;
            Assert.True(searches > 0, "The saved farmer must exercise failed graph navigation");
            long ticks = s.Ticks;
            s.Profile = new TickProfile();
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
            Stopwatch watch = Stopwatch.StartNew();
            const int count = 600;
            for (int i = 0; i < count; i++) s.Update(PlaySession.TickSeconds, new MoveInput { Right = (i / 30) % 2 == 0 ? 1 : -1 }, new CameraInput());
            watch.Stop();
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            output.WriteLine($"{count} ticks: {watch.Elapsed.TotalMilliseconds:F2} ms; {allocated / count} bytes/tick; GC {GC.CollectionCount(0)-gc0}/{GC.CollectionCount(1)-gc1}/{GC.CollectionCount(2)-gc2}; NPCs {s.Combat.Npcs.Count}; carts {s.World.MineCarts.Carts.Count}");
            foreach (var entry in s.Profile.Milliseconds) output.WriteLine($"{entry.Key}: {entry.Value / count:F4} ms/tick");
            Assert.Null(s.PendingLevel);
            Assert.Equal(ticks + count, s.Ticks);
            Assert.Equal(searches, wander.GraphSearches);
            Assert.True(allocated / count < 256 * 1024, "Forest ticks allocated more than 256 KB per tick");
            Assert.True(watch.Elapsed.TotalSeconds < 15, "600 forest ticks exceeded 15 seconds");
        }

        // The engine-independent work used by TerrainViewer. GPU upload/draw requires a graphics device.
        [ForestSaveFact]
        public void SavedNorthernForestFramePreparation()
        {
            PlaySession s = LoadForest();
            var weather = s.Script.Weather;
            var audio = new Soulbringer.Audio.LevelAudio(new SilentAudio(), new Soulbringer.Audio.AudioSettings(),
                Soulbringer.Audio.AudioIndex.Load(Path.Combine(LevelLoader.AssetsDir(), "audio")), s.Level,
                s.Ground, s.Objects.Areas, s.Level.StartPointName);
            s.Script.SetAudio(audio);
            TickProfile profile = new TickProfile();
            var watch = Stopwatch.StartNew();
            var terrain = Soulbringer.Render.TerrainMeshBuilder.Build(s.Level, s.CurrentRegion);
            var objects = s.BuildStaticObjects(s.CurrentRegion);
            output.WriteLine($"Static mesh build: {watch.Elapsed.TotalMilliseconds:F2} ms; triangles {terrain.TriangleCount() + objects.OneSided.TriangleCount() + objects.TwoSided.TriangleCount()}");
            const int count = 600;
            for (int i = 0; i < count; i++)
            {
                s.Update(PlaySession.TickSeconds, new MoveInput(), new CameraInput());
                long stamp = profile.Begin();
                var target = s.Camera.Target;
                var window = Soulbringer.Atmosphere.MapWindow.Around(target.X, target.Y, weather.RangeCells,
                    s.Level.Map.Width, s.Level.Map.Height);
                weather.Update(PlaySession.TickSeconds * PlaySession.GameTimeScale / 0.03,
                    target.X, target.Y, target.Z, s.CurrentRegion, window, s.Ground);
                stamp = profile.Mark("weather", stamp);
                audio.Update(PlaySession.TickSeconds, s.Camera.Eye, target, s.HeroAnim.Footsteps,
                    s.HeroAnim.LastFootX, s.HeroAnim.LastFootY);
                s.Sounds.Clear();
                stamp = profile.Mark("audio (silent backend)", stamp);
                Soulbringer.Maths.Vec3 eye;
                s.PoseForDraw(out eye, out target);
                stamp = profile.Mark("pose for draw", stamp);
                float dx = target.X - eye.X, dy = target.Y - eye.Y, dz = target.Z - eye.Z;
                float length = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                Soulbringer.Interaction.Interactor.Pick(s, eye, new Soulbringer.Maths.Vec3(dx / length, dy / length, dz / length));
                profile.Mark("hover picking", stamp);
            }
            foreach (var entry in profile.Milliseconds) output.WriteLine($"{entry.Key}: {entry.Value / count:F4} ms/frame");
            Assert.Null(s.PendingLevel);
        }

        class SilentAudio : Soulbringer.Audio.IAudio
        {
            public bool Has(string name) { return true; }
            public int Play(string name, bool loop, float volume, float pan) { return -1; }
            public void Set(int voice, float volume, float pan) { }
            public void Stop(int voice) { }
            public bool IsPlaying(int voice) { return false; }
            public void PlayMusic(string name, bool loop, float volume) { }
            public void SetMusicVolume(float volume) { }
            public void StopMusic() { }
            public bool MusicPlaying() { return false; }
        }

        [ForestSaveFact]
        public void FailedWanderSearchInvalidatesWhenItsInputsChange()
        {
            PlaySession s = LoadForest();
            var wander = Farmer(s);
            var actor = s.Combat.Find("MAD_FARMER_7").Actor;
            wander.Tick(s.Script, actor, 0);
            int searches = wander.GraphSearches;
            s.Rand = new Soulbringer.Atmosphere.CrtRandom(1234);
            var expectedRandom = new Soulbringer.Atmosphere.CrtRandom(1234);
            for (int i = 0; i < 10; i++)
            {
                wander.Tick(s.Script, actor, 0);
                // Eight failed fallback attempts still draw one angle and one length apiece.
                for (int draw = 0; draw < 16; draw++) expectedRandom.Next();
            }
            Assert.Equal(expectedRandom.Next(), s.Rand.Next());
            Assert.Equal(searches, wander.GraphSearches);
            // Exact same failed graph query and fallback behavior, even after a controller restart.
            wander.Restart();
            wander.Tick(s.Script, actor, 0);
            Assert.Equal(searches, wander.GraphSearches);
            actor.Mover.X += 1;
            wander.Tick(s.Script, actor, 0);
            Assert.Equal(++searches, wander.GraphSearches);
            actor.Mover.Params.Radius += 1;
            wander.Tick(s.Script, actor, 0);
            Assert.Equal(++searches, wander.GraphSearches);
            s.Collision.AddCircle(100, 100, 10);
            wander.Tick(s.Script, actor, 0);
            Assert.Equal(++searches, wander.GraphSearches);
            // Door rebuilds and moving carts replace members of the Extra chain.
            s.Collision.Extra = new Soulbringer.Physics.CollisionWorld();
            wander.Tick(s.Script, actor, 0);
            Assert.Equal(++searches, wander.GraphSearches);
            s.Collision.Extra.Extra = new Soulbringer.Physics.CollisionWorld();
            wander.Tick(s.Script, actor, 0);
            Assert.Equal(++searches, wander.GraphSearches);
            s.Collision.Extra.Extra.AddCircle(200, 200, 10);
            wander.Tick(s.Script, actor, 0);
            Assert.Equal(++searches, wander.GraphSearches);
        }
    }
}
