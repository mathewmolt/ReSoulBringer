// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Audio;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The cries of hurt and dying persons (snd_ouch_pick_sfx_for_damage 0x46a088, 0x45e1ac; combat-melee.md A6b).
    public class CryTests
    {
        const string Soldier = "Esoldier_MaceSoldier";   // voice ML, 200 hp

        static AudioIndex Index()
        {
            AudioIndex index = new AudioIndex();
            foreach (string file in new[] { "ml/short/a", "ml/short/b", "ml/long/c", "ml/death/d", "ml/death/e",
                "dh1/short/f", "dh1/long/g", "dh1/death/h", "ck/short/i", "sk/death/j", "sp/death/k" })
                index.Files.Add(new AudioFileInfo { Name = "screams/" + file + ".wav" });
            index.Files.Add(new AudioFileInfo { Name = "sword1.wav" });
            return index;
        }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear();
            new ScriptWorld(s);
            s.Combat.Voices = new VoiceSets(Index());
            s.Sounds.Clear();
            return s;
        }

        static Fighter Person(PlaySession s, string archetype)
        {
            Fighter f = s.Combat.Spawn("SOMEBODY", s.Combat.FindProfile(archetype), s.Hero.X + 5000, s.Hero.Y, 0);
            f.Hp = f.HpMax = 30000;
            return f;
        }

        // The cries among the sounds asked for; the sounds are then taken, as the audio side does each frame.
        static List<string> Taken(PlaySession s)
        {
            List<string> cries = new List<string>();
            foreach (SoundRequest r in s.Sounds)
                if (r.Name != null && r.Name.StartsWith("screams/"))
                    cries.Add(r.Name.Substring(8));
            s.Sounds.Clear();
            return cries;
        }

        // `hits` blows of `damage`, each after the last cry has ended.
        static List<string> Blows(PlaySession s, Fighter f, int damage, int hits)
        {
            List<string> all = new List<string>();
            for (int i = 0; i < hits; i++)
            {
                f.Hp = 30000;
                s.Combat.Damage(f, damage, null);
                all.AddRange(Taken(s));
                s.Combat.EndCries(name => false);
            }
            return all;
        }

        [GameDataFact]
        public void TheWeightOfTheBlowDecides()
        {
            PlaySession s = Session();
            Fighter f = Person(s, Soldier);
            Assert.Empty(Blows(s, f, 29, 300));                    // under 15 % of the archetype's 200
            List<string> light = Blows(s, f, 30, 3000);            // 15 %: one in three, the short ones
            Assert.InRange(light.Count, 900, 1100);
            Assert.All(light, c => Assert.StartsWith("ml/short/", c));
            Assert.Contains("ml/short/a.wav", light);
            Assert.Contains("ml/short/b.wav", light);
            Assert.InRange(Blows(s, f, 59, 3000).Count, 900, 1100);
            List<string> heavy = Blows(s, f, 60, 3000);            // 30 %: one in two, the long ones
            Assert.InRange(heavy.Count, 1400, 1600);
            Assert.All(heavy, c => Assert.Equal("ml/long/c.wav", c));
        }

        [GameDataFact]
        public void WithoutLongCriesAHeavyBlowGetsAShortOne()
        {
            PlaySession s = Session();
            Fighter f = Person(s, Soldier);
            f.Profile = new CharacterProfile { Name = Soldier, Voice = "CK", Ints = f.Profile.Ints, Numbers = f.Profile.Numbers };
            List<string> heavy = Blows(s, f, 200, 100);
            Assert.NotEmpty(heavy);
            Assert.All(heavy, c => Assert.Equal("ck/short/i.wav", c));
        }

        [GameDataFact]
        public void NobodyCriesTwiceAtOnce()
        {
            PlaySession s = Session();
            Fighter f = Person(s, Soldier);
            string first = null;
            for (int i = 0; i < 100 && first == null; i++)
            {
                s.Combat.Damage(f, 100, null);
                List<string> c = Taken(s);
                first = c.Count > 0 ? c[0] : null;
            }
            Assert.NotNull(first);
            for (int i = 0; i < 100; i++)
            {
                s.Combat.EndCries(name => name == "screams/" + first);   // it still sounds
                s.Combat.Damage(f, 100, null);
            }
            Assert.Empty(Taken(s));
            s.Combat.EndCries(name => false);
            Assert.NotEmpty(Blows(s, f, 100, 50));
        }

        [GameDataFact]
        public void TheHeroIsMeasuredByTheArchetypeOfHundred()
        {
            PlaySession s = Session();
            Fighter hero = s.Combat.Hero;
            hero.HpMax = 30000;
            Assert.Empty(Blows(s, hero, 14, 200));
            Assert.All(Blows(s, hero, 15, 200), c => Assert.Equal("dh1/short/f.wav", c));
            Assert.All(Blows(s, hero, 30, 200), c => Assert.Equal("dh1/long/g.wav", c));
        }

        [GameDataFact]
        public void ADeathIsAlwaysHeardEvenOverACry()
        {
            for (int i = 0; i < 5; i++)
            {
                PlaySession s = Session();
                Fighter f = Person(s, Soldier);
                f.Hp = 1;
                s.Combat.Damage(f, 1000, null);
                Assert.True(f.Dead);
                Assert.StartsWith("ml/death/", Assert.Single(Taken(s)));
            }
            PlaySession h = Session();
            h.Combat.Hero.Hp = 1;
            h.Combat.Damage(h.Combat.Hero, 50, null);
            Assert.Equal("dh1/death/h.wav", Assert.Single(Taken(h)));
        }

        [GameDataFact]
        public void SkeletonsFallToPiecesInSilenceAndSpidersDoNot()
        {
            PlaySession s = Session();
            Fighter skeleton = Person(s, "Gdemon_IceSkeleton");
            Assert.Equal("SK", skeleton.Profile.Voice);
            s.Combat.Damage(skeleton, 40000, null);
            Assert.True(skeleton.Dead);
            Assert.Empty(Taken(s));
            Fighter spider = Person(s, "Mmonster_Spider");
            s.Combat.Damage(spider, 40000, null);
            Assert.Equal("sp/death/k.wav", Assert.Single(Taken(s)));
        }

        [GameDataFact]
        public void WithoutSoundNothingIsDrawnOrAsked()
        {
            PlaySession a = Session(), b = Session();
            a.Combat.Voices = b.Combat.Voices = null;
            Fighter fa = Person(a, Soldier);
            a.Rand = new Soulbringer.Atmosphere.CrtRandom(7);
            b.Rand = new Soulbringer.Atmosphere.CrtRandom(7);
            Assert.Empty(Blows(a, fa, 100, 50));
            Assert.Equal(b.Rand.Next(), a.Rand.Next());
        }

        class Device : IAudio
        {
            public List<string> Played = new List<string>();
            public bool Sounding = true;
            public bool Has(string name) { return true; }
            public int Play(string name, bool loop, float volume, float pan) { Played.Add(name); return Played.Count - 1; }
            public void Set(int voice, float volume, float pan) { }
            public void Stop(int voice) { }
            public bool IsPlaying(int voice) { return Sounding; }
            public void PlayMusic(string name, bool loop, float volume) { }
            public void SetMusicVolume(float volume) { }
            public void StopMusic() { }
            public bool MusicPlaying() { return false; }
        }

        // As AudioComponent does each frame: play what was asked for, then ask which cries are over.
        [GameDataFact]
        public void ThePlayingFileHoldsTheNextCry()
        {
            PlaySession s = Session();
            Fighter f = Person(s, Soldier);
            Device device = new Device();
            LevelAudio audio = new LevelAudio(device, new AudioSettings(), null, null, null, null, null);
            for (int frame = 0; frame < 200; frame++)
            {
                if (frame == 100)
                {
                    Assert.Equal(new[] { "screams/ml/long/c.wav" }, device.Played);
                    device.Sounding = false;
                }
                f.Hp = 30000;
                s.Combat.Damage(f, 100, null);
                foreach (string cry in Taken(s))
                    audio.PlayNamed("screams/" + cry, 0, 0);
                s.Combat.EndCries(audio.IsNamedPlaying);
            }
            Assert.InRange(device.Played.Count, 25, 75);
        }

        // Every voice of cinfo.dat has its recordings among the converted files, but for "MG" (two women; the original
        // finds no folder either).
        [GameDataFact]
        public void EveryShippedVoiceIsThere()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            AudioIndex index = AudioIndex.Load(Path.Combine(LevelLoader.AssetsDir(), "audio"));
            if (index == null)
                return;
            VoiceSets sets = new VoiceSets(index);
            Assert.Equal(37, sets.Count);
            HashSet<string> missing = new HashSet<string>();
            foreach (CharacterProfile p in CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat")))
                if (p.Voice != null && sets.Find(p.Voice) == null)
                    missing.Add(p.Voice);
            Assert.Equal(new[] { "MG" }, missing);
            Assert.Equal(13, sets.Find("ml").Short.Count);
            Assert.Equal(11, sets.Find("DH1").Death.Count);
        }
    }
}
