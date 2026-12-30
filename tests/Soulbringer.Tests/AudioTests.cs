// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Audio;
using Soulbringer.Formats.Audio;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Maths;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    public class AudioTests
    {
        readonly ITestOutputHelper output;

        public AudioTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // Records what LevelAudio asks the device to do.
        class FakeAudio : IAudio
        {
            public List<string> Played = new List<string>();
            public List<float> Volumes = new List<float>();
            public string Music;
            public bool Has(string name) { return true; }
            public int Play(string name, bool loop, float volume, float pan)
            {
                Played.Add(name + (loop ? " loop" : ""));
                Volumes.Add(volume);
                return Played.Count - 1;
            }
            public void Set(int voice, float volume, float pan) { }
            public void Stop(int voice) { }
            public bool IsPlaying(int voice) { return true; }
            public void PlayMusic(string name, bool loop, float volume) { Music = name; }
            public void SetMusicVolume(float volume) { }
            public void StopMusic() { }
            public bool MusicPlaying() { return Music != null; }
        }

        [Fact]
        public void NamedPlaybackCanGuardTheExperienceLevelUpSound()
        {
            FakeAudio device = new FakeAudio();
            LevelAudio audio = new LevelAudio(device, new AudioSettings(), null, null, null, null, null);
            Assert.False(audio.IsNamedPlaying("hex-stone-activation.wav"));
            Assert.True(audio.PlayNamed("hex-stone-activation.wav", 0, 0));
            Assert.True(audio.IsNamedPlaying("HEX-STONE-ACTIVATION.WAV"));
            Assert.False(audio.IsNamedPlaying("other.wav"));
        }

        [Fact]
        public void FrontendHeldSilencesLevelSoundEffects()
        {
            FakeAudio device = new FakeAudio();
            LevelAudio audio = new LevelAudio(device, new AudioSettings(), null, null, null, null, null);
            audio.FrontendHeld = true;
            Assert.True(audio.PlayNamed("river.wav", 0, 0));
            Assert.Equal(0.0f, device.Volumes[device.Volumes.Count - 1]);
            audio.FrontendHeld = false;
            Assert.True(audio.PlayNamed("river.wav", 0, 0));
            Assert.True(device.Volumes[device.Volumes.Count - 1] > 0);
        }

        [Fact]
        public void WavSkipsExtraChunksAndClampsTruncatedData()
        {
            byte[] fmt = { 1, 0, 1, 0, 0x22, 0x56, 0, 0, 0x44, 0xac, 0, 0, 2, 0, 16, 0 };
            List<byte> b = new List<byte>();
            b.AddRange(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            b.AddRange(BitConverter.GetBytes(0));
            b.AddRange(System.Text.Encoding.ASCII.GetBytes("WAVELIST"));
            b.AddRange(BitConverter.GetBytes(3));
            b.AddRange(new byte[] { 9, 9, 9, 0 });   // odd chunk + pad byte
            b.AddRange(System.Text.Encoding.ASCII.GetBytes("fmt "));
            b.AddRange(BitConverter.GetBytes(16));
            b.AddRange(fmt);
            b.AddRange(System.Text.Encoding.ASCII.GetBytes("data"));
            b.AddRange(BitConverter.GetBytes(100));  // claims 100 bytes, has 6
            b.AddRange(new byte[] { 1, 2, 3, 4, 5, 6 });
            WavFile w = WavFile.Parse(b.ToArray());
            Assert.Equal(22050, w.SampleRate);
            Assert.Equal(1, w.Channels);
            Assert.True(w.Truncated);
            Assert.Equal(3, w.Frames);
            byte[] c = w.ToCanonical(b.ToArray());
            Assert.Equal(44 + 6, c.Length);
            Assert.Equal(3, WavFile.Parse(c).Frames);
        }

        [Fact]
        public void SoundTableLineGluesIndexToName()
        {
            List<SoundTableEntry> t = SoundTable.Parse("4WAV_ERIVLOOP\t\t\t\tIG_2.wav      \t1\t  \t0\t//\r\n62WAV_SA6\t\tglug1.wav\t\t1  700\t\t//\r\n");
            Assert.Equal(2, t.Count);
            Assert.Equal(4, t[0].Index);
            Assert.Equal("WAV_ERIVLOOP", t[0].Name);
            Assert.Equal("IG_2.wav", t[0].File);
            Assert.Equal(700, t[1].Value2);
        }

        [Fact]
        public void FootstepNeverRepeatsAVariant()
        {
            FootstepSounds f = new FootstepSounds();
            string last = null;
            Random r = new Random(5);
            for (int i = 0; i < 200; i++)
            {
                string s = f.Pick((int)FootstepSurface.StoneTiled, r.Next(32768));
                Assert.NotEqual(last, s);
                Assert.StartsWith("ft_2", s);
                last = s;
            }
        }

        [Fact]
        public void FalloffIsFlatToTenCellsThenInverse()
        {
            Vec3 l = new Vec3(0, 0, 0);
            Assert.Equal(1.0f, SoundPlacement.Gain(l, new Vec3(2560, 0, 0)));
            Assert.Equal(0.5f, SoundPlacement.Gain(l, new Vec3(20 * 256, 0, 0)), 4);
            Assert.Equal(0.2f, SoundPlacement.Gain(l, new Vec3(90 * 256, 0, 0)), 4);
            // facing north (y decreasing): east is to the right
            Assert.True(SoundPlacement.Pan(l, 0, -1, new Vec3(5000, 0, 0)) > 0.9f);
            Assert.True(SoundPlacement.Pan(l, 0, -1, new Vec3(-5000, 0, 0)) < -0.9f);
        }

        [GameDataFact]
        public void AllShippedAudioParses()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            int files = 0, stereo = 0, truncated = 0;
            List<string> dirs = new List<string>();
            dirs.Add("data/wavs");
            HashSet<string> names = new HashSet<string>();
            for (int d = 0; d < dirs.Count; d++)
            {
                foreach (string sub in fs.ListDirectories(dirs[d]))
                    dirs.Add(dirs[d] + "/" + sub);
                foreach (string f in fs.ListFiles(dirs[d]))
                {
                    if (!f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                        continue;
                    WavFile w = WavFile.Parse(fs.ReadAllBytes(dirs[d] + "/" + f));
                    Assert.Equal(WavFile.FormatPcm, w.FormatTag);
                    Assert.True(w.Frames > 0, f);
                    files++;
                    if (w.Channels == 2) stereo++;
                    if (w.Truncated) truncated++;
                    names.Add((dirs[d] + "/" + f).Substring("data/wavs/".Length).ToLowerInvariant());
                }
            }
            List<SoundTableEntry> sounds = SoundTable.Parse(fs.ReadAllText("data/wavs.dat"));
            List<WorldSfxRecord> sfx = WorldSfxTable.Parse(fs.ReadAllText("data/wsfx.dat"));
            List<PlaceSoundEntry> places = PlaceSoundTable.Parse(fs.ReadAllText("data/tnames.dat"));
            output.WriteLine("wavs {0} (stereo {1}, truncated {2}), wavs.dat {3}, wsfx.dat {4}, tnames.dat {5}",
                files, stereo, truncated, sounds.Count, sfx.Count, places.Count);
            Assert.Equal(2380, files);
            Assert.Equal(783, sounds.Count);
            Assert.Equal(378, sfx.Count);
            Assert.Equal(262, places.Count);
            foreach (string f in FootstepSounds.Table)
                Assert.Contains(f, names);
            Assert.Contains("music/rpg11.wav", names);
        }

        [GameDataFact]
        public void ErivPlaysRiverLoopAndFootsteps()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelTerrain.Load(fs, "eriv", null);
            LevelObjects objects = LevelObjects.Load(fs, "eriv", null);
            AudioIndex index = new AudioIndex();
            index.WorldSfx = WorldSfxTable.Parse(fs.ReadAllText("data/wsfx.dat"));
            index.Places = PlaceSoundTable.Parse(fs.ReadAllText("data/tnames.dat"));
            FakeAudio dev = new FakeAudio();
            LevelAudio a = new LevelAudio(dev, new AudioSettings(), index, level, new LevelGround(level), objects.Areas,
                level.StartPointName);
            Assert.Equal(11, a.Sounds.Count);
            int bound = 0;
            foreach (AreaSound s in a.Sounds)
            {
                if (s.Area != null)
                    bound++;
            }
            output.WriteLine("eriv: start {0}, surface {1}, world sounds {2}, with areas {3}", level.StartPointName,
                (FootstepSurface)a.Surface, a.Sounds.Count, bound);
            Assert.Equal(11, bound);
            PointRecord p = level.StartPoint();
            Vec3 target = new Vec3(p.X, p.Y, 0);
            Vec3 eye = new Vec3(p.X, p.Y + 3000, 2000);
            a.PlayMusic("Rpg11.wav", false);
            for (int i = 0; i < 600; i++)
                a.Update(1.0f / 60, eye, target, i / 30, p.X, p.Y);
            Assert.Equal("music/rpg11.wav", dev.Music);
            Assert.Equal(19, a.FootstepsPlayed);
            Assert.Contains("ig_2.wav loop", dev.Played);   // the river
            output.WriteLine("played: " + string.Join(", ", dev.Played));
        }
    }
}
