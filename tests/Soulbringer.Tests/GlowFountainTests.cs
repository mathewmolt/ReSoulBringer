// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Fx;
using Soulbringer.Audio;
using Soulbringer.Maths;
using Soulbringer.Formats.Audio;
using Soulbringer.Items;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class GlowFountainTests
    {
        class SoundDevice : IAudio
        {
            public string Name;
            public bool Loop, Playing;
            public float Volume, Pan;
            public int Sets, Stops;
            public bool Has(string name) { return true; }
            public int Play(string name, bool loop, float volume, float pan)
            { Name = name; Loop = loop; Volume = volume; Pan = pan; Playing = true; return 5; }
            public void Set(int voice, float volume, float pan) { Sets++; Volume = volume; Pan = pan; }
            public void Stop(int voice) { Stops++; Playing = false; }
            public bool IsPlaying(int voice) { return Playing; }
            public void PlayMusic(string name, bool loop, float volume) { }
            public void SetMusicVolume(float volume) { }
            public void StopMusic() { }
            public bool MusicPlaying() { return false; }
        }
        class FlatGround : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return 100; }
        }

        [Fact]
        public void OriginalBoxesRateVelocityAndSize()
        {
            GlowFountains f = new GlowFountains(6);
            f.Spawn(1000, 2000, 100, GlowColour.White);
            Assert.Equal(2, f.Emitters.Count);
            Assert.Equal(900, f.Emitters[0].X);
            Assert.Equal(970, f.Emitters[1].X);
            f.Update(0.03f, new FlatGround());
            Assert.Equal(2, f.Particles.Count);
            Assert.Equal(164, f.Emitters[0].Remaining);
            foreach (GlowParticle p in f.Particles)
            {
                Assert.InRange(p.X, 900, 1099);
                Assert.InRange(p.Y, 1900, 2099);
                Assert.InRange(p.Height, 100, 355);
                Assert.InRange(p.Velocity, 0, 31);
                Assert.InRange(p.HalfSize, 15, 39);
                Assert.Equal(48, p.TextureV());
            }
        }

        [Fact]
        public void GravityGroundRemovalAndFrameBounce()
        {
            GlowFountains f = new GlowFountains();
            GlowParticle p = new GlowParticle { Height = 100, Velocity = 3, Frame = 6 };
            f.Particles.Add(p);
            f.Update(0.03f, new FlatGround());
            Assert.Equal(103, p.Height);
            Assert.Equal(2, p.Velocity);
            Assert.Equal(7, p.Frame);
            Assert.False(p.FrameForward);
            f.Update(0.03f, new FlatGround());
            Assert.Equal(105, p.Height);
            Assert.Equal(6, p.Frame);
            f.Update(1, new FlatGround());
            Assert.Empty(f.Particles);
        }

        [Fact]
        public void FrameRateAndPauseDoNotChangeEmission()
        {
            GlowFountains a = new GlowFountains(7), b = new GlowFountains(7);
            a.Spawn(1000, 2000, 100, GlowColour.Blue);
            b.Spawn(1000, 2000, 100, GlowColour.Blue);
            a.Update(0, new FlatGround());
            Assert.Empty(a.Particles);
            for (int i = 0; i < 300; i++) a.Update(0.01f, new FlatGround());
            b.Update(3, new FlatGround());
            Assert.Equal(a.Emitters[0].Remaining, b.Emitters[0].Remaining);
            Assert.Equal(a.Particles.Count, b.Particles.Count);
            for (int i = 0; i < a.Particles.Count; i++)
            {
                Assert.Equal(a.Particles[i].X, b.Particles[i].X);
                Assert.Equal(a.Particles[i].Height, b.Particles[i].Height);
                Assert.Equal(a.Particles[i].Frame, b.Particles[i].Frame);
            }
            b.Update(5, new FlatGround());
            Assert.Empty(b.Emitters);
            Assert.Empty(b.Particles);
        }

        [Theory]
        [InlineData(GlowColour.Blue, 0)]
        [InlineData(GlowColour.Red, 16)]
        [InlineData(GlowColour.White, 48)]
        public void SpriteRowsMatchOriginalUvTable(GlowColour colour, int v)
        {
            Assert.Equal(v, new GlowParticle { Colour = colour }.TextureV());
        }

        [Fact]
        public void OriginalEmitterRecordsRoundTripAndUnknownEffectsSurvive()
        {
            GlowFountains a = new GlowFountains();
            a.Spawn(1000, 2000, 100, GlowColour.Red);
            a.Update(0.3f, new FlatGround());
            List<byte[]> records = new List<byte[]> { new byte[0x34] };
            byte[] unknown = records[0];
            a.Store(records);
            Assert.Same(unknown, records[0]);
            Assert.Equal(0x3a, SaveBytes.GetInt(records[1], 0x30));
            GlowFountains b = new GlowFountains();
            b.Load(records);
            Assert.Equal(2, b.Emitters.Count);
            Assert.Equal(a.Emitters[0].Remaining, b.Emitters[0].Remaining);
            // The original saves emitters, but not the spawned 10k-pool sparks.
            Assert.Empty(b.Particles);
            byte[] saved = (byte[])records[1].Clone();
            b.Store(records);
            Assert.Equal(saved, records[1]);
            // Opaque emitters can be interleaved, and original padding bytes must survive.
            records.RemoveAt(0); records.Insert(1, unknown);
            records[0][0x1e] = 0xab;
            b.Load(records); b.Store(records);
            Assert.Same(unknown, records[1]);
            Assert.Equal(0xab, records[0][0x1e]);
            b.Clear(); b.Store(records);
            Assert.Single(records);
            Assert.Same(unknown, records[0]);
        }

        [GameDataFact]
        public void AllShippedGlowTargetsResolveAcrossLevels()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int calls = 0, levels = 0;
            foreach (MapsDatEntry map in MapsDat.Parse(fs.ReadAllText("data/maps.dat")))
            {
                string file = "data/script/" + map.Directory + ".s";
                if (!fs.Exists(file)) continue;
                LevelObjects objects = null;
                foreach (string raw in fs.ReadAllText(file).Split('\n'))
                {
                    string line = raw.Split(new string[] { "//" }, StringSplitOptions.None)[0].Trim();
                    string[] words = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (words.Length != 2) continue;
                    string command = words[0].ToLowerInvariant();
                    if (command != "fx_whitefireglow" && command != "fx_bluefireglow" && command != "fx_redfireglow") continue;
                    if (objects == null) { objects = LevelObjects.Load(fs, map.Directory, null); levels++; }
                    calls++;
                    if (words[1] == "P") continue;
                    PointRecord point = PointRecord.Find(objects.Tele, words[1]);
                    if (point == null) point = PointRecord.Find(objects.Spos, words[1]);
                    if (point == null) point = PointRecord.Find(objects.Hexstone, words[1]);
                    Assert.True(point != null, file + ": " + words[1]);
                }
            }
            Assert.Equal(54, calls);
            Assert.Equal(11, levels);
        }

        [GameDataFact]
        public void MortanScriptGatesCentreAndRepeatsSoundWithoutModelHeuristics()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession p = PlaySession.Start(fs, LevelLoader.Load(fs, "stemptop"), LevelObjects.Load(fs, "stemptop", null));
            ScriptWorld s = new ScriptWorld(p);
            s.EnterLevel();
            s.Engine.DropRunning();
            p.World.GlowFountains.Clear(); p.Sounds.Clear();
            p.Teleport(1000, 1000, 0);
            s.Engine.Flags.Remove("gt_MORTAN_TEL_ENABLED");
            s.Engine.RunBlock(s.Engine.FindVig("TeleportGlows"));
            Assert.Equal(4, p.World.GlowFountains.Emitters.Count);
            Assert.Equal(2, p.Sounds.FindAll(r => r.Index == 741).Count);
            p.World.GlowFountains.Clear(); p.Sounds.Clear();
            s.Engine.Flags.Set("gt_MORTAN_TEL_ENABLED", 1);
            s.Engine.RunBlock(s.Engine.FindVig("TeleportGlows"));
            Assert.Equal(6, p.World.GlowFountains.Emitters.Count);
            Assert.Equal(3, p.Sounds.Count);
            foreach (SoundRequest r in p.Sounds) Assert.True(r.TrackPosition);
            s.Engine.ExecuteNow("FX_WhiteFireGlow missing_target");
            Assert.Equal(6, p.World.GlowFountains.Emitters.Count);
            s.Engine.ExecuteNow("FX_RedFireGlow P");
            Assert.Equal(8, p.World.GlowFountains.Emitters.Count);
            Assert.Equal(734, p.Sounds[p.Sounds.Count - 1].Index);
            p.World.GlowFountains.Clear(); p.Sounds.Clear();
            s.Engine.Flags.Remove("gt_MORTAN_TEL_ENABLED");
            s.Engine.RunBlock(s.Engine.FindVig("TeleportGlows"));
            Assert.Equal(4, p.World.GlowFountains.Emitters.Count);
            // DisableTeleport only edits the trigger message: it does not cancel already spawned FX.
            s.Engine.ExecuteNow("DisableTeleport ST_BOTTOM_OUT");
            Assert.Equal(4, p.World.GlowFountains.Emitters.Count);
        }

        [GameDataFact]
        public void LevelChangesClearEffects()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "stemple");
            LevelObjects objects = LevelObjects.Load(fs, "stemple", null);
            PlaySession p = PlaySession.Start(fs, level, objects);
            p.World.GlowFountains.Spawn(1000, 2000, 100, GlowColour.White);
            p.EnterLevel(level, objects, null);
            Assert.Empty(p.World.GlowFountains.Emitters);
        }

        [GameDataFact]
        public void OriginalSavePersistsActiveFlagAndLiveEmitterAndLoadArrivalKeepsIt()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SaveGameFiles files = SaveGameFiles.ReadDirectory(SaveFormatTests.SampleDirs()[0]);
            ItemCatalog items = ItemCatalog.Load(fs);
            WorldState w = new WorldState();
            OriginalSave.Load(files, items, w);
            w.GlowFountains.Clear();
            w.Flags.Set("gt_MORTAN_TEL_ENABLED", 1);
            w.GlowFountains.Spawn(1000, 2000, 100, GlowColour.Blue);
            w.GlowFountains.Update(1, new FlatGround());
            OriginalSave.Apply(w, files, null);
            WorldState loaded = new WorldState();
            OriginalSave.Load(SaveGameFiles.Read(files.Main.Write(), files.Script.Write(), files.Ai), items, loaded);
            Assert.Equal(1, loaded.Flags.Get("gt_MORTAN_TEL_ENABLED"));
            Assert.Equal(2, loaded.GlowFountains.Emitters.Count);
            Assert.Equal(w.GlowFountains.Emitters[0].Remaining, loaded.GlowFountains.Emitters[0].Remaining);
            LevelTerrain level = LevelLoader.Load(fs, loaded.Level);
            LevelObjects objects = LevelObjects.Load(fs, loaded.Level, null);
            PlaySession play = PlaySession.Start(fs, level, objects);
            play.LoadWorld(loaded);
            play.EnterLevel(level, objects, null);
            Assert.Equal(2, play.World.GlowFountains.Emitters.Count);
        }

        [GameDataFact]
        public void FountainSoundUsesOriginalSampleAndMovingListenerFalloff()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SoundDevice device = new SoundDevice();
            AudioIndex index = new AudioIndex();
            index.Sounds = SoundTable.Parse(fs.ReadAllText("data/wavs.dat"));
            LevelTerrain level = LevelLoader.Load(fs, "stemple");
            LevelAudio audio = new LevelAudio(device, new AudioSettings(), index, level, new FlatGround(), null, null);
            Vec3 eye = new Vec3(0, -1, 100), target = new Vec3(0, 1, 100);
            audio.Update(0, eye, target, 0, 0, 0);
            Assert.True(audio.PlayIndexed(741, 0, 0, true));
            Assert.Equal("flare2.wav", device.Name);
            Assert.False(device.Loop); // 0x5289a8 passes mode 0; FIVESEC repeats the request.
            float near = device.Volume;
            eye = new Vec3(0, 25599, 100); target = new Vec3(0, 25601, 100);
            audio.Update(0, eye, target, 0, 0, 0);
            Assert.Equal(near * 0.2f, device.Volume, 5);
            Assert.Equal(1, device.Sets);
            device.Playing = false;
            audio.Update(0, eye, target, 0, 0, 0);
            Assert.Equal(1, device.Sets);
            Assert.True(audio.PlayIndexed(717, 0, 0, true));
            Assert.Equal("s-sp-t2.wav", device.Name);
            audio.StopSounds();
            Assert.Equal(1, device.Stops);
        }
    }
}
