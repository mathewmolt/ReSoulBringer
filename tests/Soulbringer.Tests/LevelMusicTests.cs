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
using Xunit;

namespace Soulbringer.Tests
{
    // The music stream over a level switch. The host's order: PlaySession.EnterPendingLevel runs the new level's entry
    // scripts, then AudioHost.LevelChanged makes the new LevelAudio and calls ScriptWorld.SetAudio.
    public class LevelMusicTests
    {
        class Device : IAudio
        {
            public string Music;
            public bool Loop;
            public float Volume;
            public int Starts;
            public System.Collections.Generic.HashSet<string> Files;   // null: every file exists
            public bool Has(string name) { return Files == null || Files.Contains(name); }
            public int Play(string name, bool loop, float volume, float pan) { return -1; }
            public void Set(int voice, float volume, float pan) { }
            public void Stop(int voice) { }
            public bool IsPlaying(int voice) { return false; }
            public void PlayMusic(string name, bool loop, float volume) { Music = name; Loop = loop; Volume = volume; Starts++; }
            public void SetMusicVolume(float volume) { Volume = volume; }
            public void StopMusic() { Music = null; }
            public bool MusicPlaying() { return Music != null; }
        }

        class Host
        {
            public GameFileSystem Files = GameFileSystem.FromEnvironment();
            public Device Device = new Device();
            public AudioSettings Settings = new AudioSettings();
            public PlaySession Play;
            public ScriptWorld Script;
            public LevelAudio Audio;
            public MenuMusic Menu = new MenuMusic();
            public bool Frontend;

            public Host(string level)
            {
                Play = PlaySession.Start(Files, LevelLoader.Load(Files, level), LevelObjects.Load(Files, level, null));
                Script = new ScriptWorld(Play);
                Script.Dialogue = new DialogueSystem();
                Audio = Make();
                Script.SetAudio(Audio);
                Script.EnterLevel();
            }

            LevelAudio Make()
            {
                return new LevelAudio(Device, Settings, null, Play.Level, Play.Ground, Play.Objects.Areas, Play.Level.StartPointName);
            }

            // TerrainViewer.FollowLevel, then AudioHost.LevelChanged.
            public void FollowLevel()
            {
                Play.EnterPendingLevel(Files);
                Audio.StopSounds();
                Audio = Make();
                Script.SetAudio(Audio);
            }

            public void Travel(string level)
            {
                Play.RequestLevel(level, null);
                FollowLevel();
            }

            // TerrainViewer.UpdateMenuMusic.
            public void MenuFrame()
            {
                Menu.Update(0.1f, Device, Audio, Frontend, true, 1.0f);
            }

            // Sound frames only: the level's triggers do not run, so what plays comes from the entry scripts.
            public void Frames(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    MenuFrame();
                    AudioFrame();
                }
            }

            public void AudioFrame()
            {
                Audio.Update(0.1f, default(Vec3), default(Vec3), 0, 0, 0);
            }
        }

        // Levels whose SETUP or TempSetup asks for music on a first visit, reached from a level whose track plays.
        [GameDataTheory]
        [InlineData("newhex", "rpg31.wav", true)]
        [InlineData("hadesrim", "rpg22.wav", true)]
        [InlineData("stemple", "rpg22.wav", false)]
        [InlineData("thard", "rpg12.wav", false)]
        [InlineData("newshad", "music01.wav", false)]
        [InlineData("emerald", "rpg26.wav", false)]
        [InlineData("voc1", "rpg26.wav", false)]
        public void MusicOfTheEntryScriptsReplacesThePreviousLevelsTrack(string level, string track, bool loop)
        {
            Host h = new Host("rockpass");
            h.Audio.PlayMusic("rpg18.wav", false);
            h.Frames(3);
            Assert.Equal("music/rpg18.wav", h.Device.Music);
            h.Travel(level);
            h.Frames(3);
            Assert.Equal("music/" + track, h.Device.Music);
            Assert.Equal(loop, h.Device.Loop);
            Assert.Equal(h.Settings.MusicGain(), h.Device.Volume);
            Assert.Equal(2, h.Device.Starts);
        }

        [GameDataFact]
        public void MusicFadesOutIntoALevelThatAsksForNone()
        {
            Host h = new Host("rockpass");
            h.Audio.PlayMusic("rpg31.wav", true);
            h.Frames(3);
            h.Travel("eriv");
            h.Audio.Update(0.02f, default(Vec3), default(Vec3), 0, 0, 0);
            Assert.Equal("music/rpg31.wav", h.Device.Music);   // a fade, not a cut
            Assert.True(h.Device.Volume < h.Settings.MusicGain());
            h.Frames(20);
            Assert.Null(h.Device.Music);
            Assert.Null(h.Audio.CurrentMusic);
            Assert.Equal(1, h.Device.Starts);
            // a request the level left had not started yet is dropped
            h.Audio.PlayMusic("rpg12.wav", true);
            h.Travel("rockpass");
            h.Frames(20);
            Assert.Null(h.Device.Music);
            Assert.Equal(1, h.Device.Starts);
        }

        // A load from the title: rpg02 fades out undisturbed, then the loaded level's entry music starts; what the game
        // left behind played or asked for does not come back.
        [GameDataFact]
        public void ALoadFromTheFrontendStartsOnlyTheLoadedLevelsMusic()
        {
            foreach (string level in new[] { "newhex", "eriv" })
            {
                Host h = new Host("rockpass");
                h.Audio.PlayMusic("rpg15.wav", true);
                h.Frames(3);
                h.Frontend = true;
                h.Frames(10);
                Assert.Equal(MenuMusic.Track, h.Device.Music);
                h.Frontend = false;
                WorldState w = WorldState.NewGame(h.Files);
                w.Level = level;
                h.Play.LoadWorld(w);
                h.MenuFrame();
                h.FollowLevel();
                h.AudioFrame();
                Assert.Equal(MenuMusic.Track, h.Device.Music);   // still fading
                h.Frames(10);
                Assert.False(h.Menu.Owning);
                Assert.False(h.Audio.MusicSuspended);
                Assert.Equal(level == "newhex" ? "music/rpg31.wav" : null, h.Device.Music);
                if (level == "newhex")
                    Assert.True(h.Device.Loop);
            }
        }

        // A load in the game (quickload): the running track fades out, an unstarted request is dropped.
        [GameDataFact]
        public void ALoadInTheGameDropsTheOldWorldsRequest()
        {
            Host h = new Host("rockpass");
            h.Audio.PlayMusic("rpg18.wav", true);
            h.Frames(3);
            h.Audio.PlayMusic("rpg15.wav", true);
            h.Audio.Update(0.02f, default(Vec3), default(Vec3), 0, 0, 0);
            WorldState w = WorldState.NewGame(h.Files);
            w.Level = "eriv";
            h.Play.LoadWorld(w);
            h.FollowLevel();
            h.Frames(20);
            Assert.Null(h.Device.Music);
            Assert.Equal(1, h.Device.Starts);
        }

        // Both commands wait for an audio that is not there yet, the loop flag included.
        [GameDataFact]
        public void RequestsWithoutAudioStartWithTheFirstAudio()
        {
            foreach (string command in new[] { "PlayLoopedMusic", "PlayMusic" })
            {
                Host h = new Host("rockpass");
                h.Script.Audio = null;
                h.Script.Engine.ExecuteNow(command + " rpg05.wav");
                h.Script.SetAudio(h.Audio);
                h.Frames(2);
                Assert.Equal("music/rpg05.wav", h.Device.Music);
                Assert.Equal(command == "PlayLoopedMusic", h.Device.Loop);
            }
        }

        // The shipped sound files as IAudio names ("rpg25.wav", "music/rpg11.wav").
        static HashSet<string> Shipped(GameFileSystem fs)
        {
            HashSet<string> names = new HashSet<string>();
            foreach (string f in fs.ListFiles("data/wavs"))
                names.Add(System.IO.Path.GetFileName(f).ToLowerInvariant());
            foreach (string f in fs.ListFiles("data/wavs/music"))
                names.Add("music/" + System.IO.Path.GetFileName(f).ToLowerInvariant());
            return names;
        }

        // OB-026: the tracks shipped in data/wavs play; off, or for a track not shipped at all, the old track still stops.
        [GameDataTheory]
        [InlineData("rpg25.wav", false, "rpg25.wav")]
        [InlineData("RPG29.WAV", false, "rpg29.wav")]
        [InlineData("rpg32.wav", false, "rpg32.wav")]
        [InlineData("rpg32.wav", true, null)]
        [InlineData("rpg13.wav", false, null)]
        [InlineData("rpg30.wav", false, null)]        // misplaced too, but never asked for: not part of the fix
        [InlineData("ig_2.wav", false, null)]         // other sounds are not music
        [InlineData("Rpg11.wav", false, "music/rpg11.wav")]
        public void OB026MisplacedTracksPlay(string track, bool original, string played)
        {
            Host h = new Host("rockpass");
            h.Device.Files = Shipped(h.Files);
            h.Settings.OriginalMissingMusic = original;
            h.Audio.PlayMusic("rpg18.wav", false);
            h.Frames(3);
            Assert.Equal("music/rpg18.wav", h.Device.Music);
            h.Audio.PlayMusic(track, false);
            h.Frames(3);
            Assert.Equal(played, h.Device.Music);
        }

        // The survey in docs/original-bug-fixes.md, and one of the scenes: arriving outside the barrow.
        [GameDataFact]
        public void OB026NineScenesAskForThem()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<string> asks = new List<string>();
            foreach (string f in fs.ListFiles("data/script"))
            {
                if (!f.ToLowerInvariant().EndsWith(".s"))
                    continue;
                foreach (string line in fs.ReadAllText("data/script/" + System.IO.Path.GetFileName(f)).Split('\n'))
                {
                    string[] w = line.Trim().ToLowerInvariant().Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length > 1 && w[0] == "playmusic" && System.Array.IndexOf(OriginalBugFixes.MisplacedMusic, w[1]) >= 0)
                        asks.Add(System.IO.Path.GetFileNameWithoutExtension(f).ToLowerInvariant() + " " + w[1]);
                }
            }
            asks.Sort(string.CompareOrdinal);
            Assert.Equal(new[] { "barrowex rpg25.wav", "barrowin rpg29.wav", "barrowin rpg32.wav", "blood rpg29.wav", "faith rpg25.wav",
                "misc1 rpg32.wav", "stemple rpg32.wav", "talen rpg32.wav", "well rpg32.wav" }, asks);

            Host h = new Host("rockpass");
            h.Device.Files = Shipped(fs);
            h.Travel("barrowex");
            h.Frames(3);
            Assert.Equal("rpg25.wav", h.Device.Music);
        }
    }
}
