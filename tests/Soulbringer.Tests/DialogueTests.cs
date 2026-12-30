// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Audio;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Text;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    public class DialogueTests
    {
        readonly ITestOutputHelper output;

        public DialogueTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        [Fact]
        public void HoverMovesOnlySelectedChoiceByOriginalTwentyPixelStep()
        {
            DialogueSystem d = new DialogueSystem();
            for (int i = 0; i < 3; i++)
                d.Choices.Add(new DialogueChoice { Text = "Option" });
            Soulbringer.Formats.Ui.FontFile file = new Soulbringer.Formats.Ui.FontFile();
            file.MaxExtent = 8;
            file.Glyphs.Add(new Soulbringer.Formats.Ui.FontGlyph { Code = '?', Width = 5, Height = 8 });
            Soulbringer.Ui.UiFont font = new Soulbringer.Ui.UiFont(file);
            float[] baseline = new float[3];
            for (int i = 0; i < 3; i++)
                baseline[i] = DialogueView.ChoiceBlock(font, d, i, 10 + i * 20).Box.X0;
            for (int k = 0; k < 3; k++)
            {
                d.Hover = k;
                for (int i = 0; i < 3; i++)
                {
                    TextBlock b = DialogueView.ChoiceBlock(font, d, i, 10 + i * 20);
                    Assert.Equal(baseline[i] + (i == k ? 20 : 0), b.Box.X0);
                    Assert.Equal(10 + i * 20, b.Box.Y0);
                }
            }
            d.Hover = -1;
            for (int i = 0; i < 3; i++)
                Assert.Equal(baseline[i], DialogueView.ChoiceBlock(font, d, i, 10 + i * 20).Box.X0);
        }

        class FakeAudio : IAudio
        {
            public List<string> Played = new List<string>();
            public int Stopped;
            public bool Has(string name) { return true; }
            public int Play(string name, bool loop, float volume, float pan) { Played.Add(name); return Played.Count - 1; }
            public void Set(int voice, float volume, float pan) { }
            public void Stop(int voice) { Stopped++; }
            public bool IsPlaying(int voice) { return true; }
            public void PlayMusic(string name, bool loop, float volume) { }
            public void SetMusicVolume(float volume) { }
            public void StopMusic() { }
            public bool MusicPlaying() { return false; }
        }

        static byte[] Uni(string s)
        {
            byte[] b = System.Text.Encoding.Unicode.GetBytes(s);
            byte[] d = new byte[b.Length + 2];
            d[0] = 0xff;
            d[1] = 0xfe;
            b.CopyTo(d, 2);
            return d;
        }

        [Fact]
        public void LangTextIndexesKeysLikeTheGame()
        {
            LangText t = LangText.Read(Uni("// notes\r\ne_ad0001 - Arad Dhom Vo: \"And who?\"\r\nE_tx0003 \"Leave\"\r\ne_tx0003 \"dup\"\r\nx_zz0001 \"no\"\r\n"), 'e');
            Assert.Equal("And who?", t.Table["ad0001"]);
            Assert.Equal("Leave", t.Table["TX0003"]);
            Assert.Equal(2, t.Keys.Count);
            Assert.Equal(1, t.Duplicates);
            Assert.False(t.Table.ContainsKey("zz0001"));
        }

        // `sbtool import dialogue` writes the whole table: every field of a profile has to be one JSON can hold.
        [Fact]
        public void TheSpeakerTableIsWrittenAndReadBack()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sb-speakers-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                SpeakerTable s = new SpeakerTable();
                CharacterProfile p = new CharacterProfile();
                p.Name = "Mcitizen_Test";
                p.ArmourResist[1, 2] = 0.5f;
                s.Profiles.Add(p);
                s.AddCharacter("ALLIS", "Mcitizen_Test");
                s.Save(Path.Combine(dir, SpeakerTable.FileName));
                SpeakerTable back = SpeakerTable.Load(dir);
                Assert.Equal("Mcitizen_Test", Assert.Single(back.Profiles).Name);
                Assert.Equal("Mcitizen_Test", back.Characters["allis"]);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [GameDataFact]
        public void AllSpeechFilesParse()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string[] langs = { "dutch", "english", "french", "german", "italian", "spanish" };
            foreach (string lang in langs)
            {
                char l = lang[0];
                string dir = "data/lang/" + lang + "/" + l + "_";
                LangText speech = LangText.Read(fs.ReadAllBytes(dir + "stage1.uni"), l);
                LangText ql = LangText.Read(fs.ReadAllBytes(dir + "qltext.uni"), l);
                LangText names = LangText.Read(fs.ReadAllBytes(dir + "cinfo.uni"), l);
                output.WriteLine("{0}: {1} speech ({2} dup), {3} quest log, {4} names", lang, speech.Keys.Count, speech.Duplicates, ql.Keys.Count, names.Keys.Count);
                Assert.Equal(1227, speech.Keys.Count);
                Assert.Equal(104, ql.Keys.Count);
                Assert.Equal(158, names.Keys.Count);
                Assert.True(speech.Table.ContainsKey("ah0014"));
                Assert.True(speech.Table.ContainsKey("tx0003"));
            }
            LangText e = LangText.Read(fs.ReadAllBytes("data/lang/english/e_stage1.uni"), 'e');
            Assert.Equal("Leave", e.Table["tx0003"]);
            Assert.StartsWith("Jake lives out at the old estate", e.Table["ah0014"]);
            // English is the only language with voice clips; most lines have their first clip.
            HashSet<string> vo = new HashSet<string>(fs.ListFiles("data/wavs/vo/english"), System.StringComparer.OrdinalIgnoreCase);
            int voiced = 0;
            foreach (string k in e.Keys)
            {
                if (vo.Contains(k + "a.wav"))
                    voiced++;
            }
            output.WriteLine("english: {0} clips, {1} lines voiced", vo.Count, voiced);
            Assert.Equal(1265, vo.Count);
            Assert.Equal(1055, voiced);
            Assert.Empty(fs.ListFiles("data/wavs/vo/german"));
        }

        [GameDataFact]
        public void PortraitsBySpeakerAndPrefix()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            SpeakerTable s = new SpeakerTable();
            s.Profiles = CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat"));
            Assert.Equal(195, s.Profiles.Count);
            s.AddCharacter("ALLIS", "Mcitizen_AllisHam");
            Assert.Equal("allis", s.PortraitFor("ah0014", null));
            Assert.Equal("allis", s.PortraitFor("xx0001", "allis"));
            Assert.Equal("pc1", s.PortraitFor("Hx0001", null));
            Assert.Equal("hammer", s.PortraitFor("ha0010", "HAMMER.BIN"));
            Assert.Equal("allis", s.PortraitForPerson("ALLIS"));
        }

        [Fact]
        public void PagerBreaksAtSentenceEnds()
        {
            string src = new string('a', 150) + ". " + new string('b', 100) + " end.";
            int pos = 0;
            string p1 = TextPager.Next(src, ref pos, TextPager.MaxChunk);
            Assert.Equal(151, p1.Length);
            string p2 = TextPager.Next(src, ref pos, TextPager.MaxChunk);
            Assert.EndsWith("end.", p2);
            Assert.Null(TextPager.Next(src, ref pos, TextPager.MaxChunk));
            int q = 0;
            Assert.Equal("short", TextPager.Next("short", ref q, TextPager.MaxChunk));
        }

        [Fact]
        public void Timing()
        {
            Assert.Equal(1000u, SpeechTiming.VoiceMs(44100));
            Assert.Equal(3000u, SpeechTiming.EstimateMs(10, TextDelay.Medium));
            Assert.Equal(2100u, SpeechTiming.EstimateMs(10, TextDelay.Low));
            Assert.Equal(6000u, SpeechTiming.EstimateMs(100, TextDelay.Medium));
            Assert.Equal(3000000u, SpeechTiming.EstimateMs(1, TextDelay.Click));
            Assert.Equal(4000, SpeechTiming.SubtitleMs(5, TextDelay.Medium, true));
            Assert.Equal(2800, SpeechTiming.SubtitleMs(5, TextDelay.Low, true));
            Assert.Equal(6000, SpeechTiming.SubtitleMs(5, TextDelay.Low, false));   // the original's reversed table
        }

        static DialogueSystem NewSystem(FakeAudio audio)
        {
            DialogueSystem d = new DialogueSystem();
            d.Audio = audio;
            d.Text = new DialogueText();
            d.Text.Speech["ad0011"] = new string('a', 150) + ". " + new string('b', 100) + ".";
            d.Text.Speech["tx0003"] = "Leave";
            d.Text.Speech["tx0019"] = "Jake";
            d.AudioFiles = new AudioIndex();
            AudioFileInfo f = new AudioFileInfo();
            f.Name = "vo/english/ad0011a.wav";
            f.Channels = 1;
            f.Bits = 16;
            f.Frames = 22050;   // 44100 bytes = 1 s
            d.AudioFiles.Files.Add(f);
            return d;
        }

        [Fact]
        public void SpeechPagesFollowTheVoiceClips()
        {
            FakeAudio audio = new FakeAudio();
            DialogueSystem d = NewSystem(audio);
            Assert.True(d.Say("ad0011", null, true));
            Assert.True(d.IsBusy());
            Assert.Equal("vo/english/ad0011a.wav", audio.Played[0]);
            Assert.Equal(1000u, d.PageMs);
            Assert.False(d.Say("ad0011", null, false));   // UnimportantSay is dropped while a line runs
            d.Update(0.5f, false, false);
            Assert.Equal('a', d.Clip);
            d.Update(0.6f, false, false);                 // clip a over: page 2, clip b (missing: estimate)
            Assert.Equal('b', d.Clip);
            Assert.Equal("vo/english/ad0011b.wav", audio.Played[audio.Played.Count - 1]);
            Assert.Equal(6120u, d.PageMs);                // 102 chars (the leading space stays, as in the original) * 60
            d.Update(0.1f, true, false);                  // held since before the page: not a press
            Assert.True(d.IsBusy());
            d.Update(0.1f, false, false);                 // released: armed
            d.Update(0.1f, true, false);                  // pressed: skips the last page
            Assert.False(d.IsBusy());
        }

        [Fact]
        public void ChoiceMenuSetsChoice()
        {
            DialogueSystem d = NewSystem(new FakeAudio());
            d.AddChoice(1, "tx0019");
            d.AddChoice(0, "tx0003");
            d.ResetChoice();
            Assert.True(d.BeginChoice("ALLIS", null, true));
            d.PointChoice(1, true);                       // still held from before: ignored
            Assert.True(d.Choosing);
            d.Update(0.03f, false, false);
            d.PointChoice(1, true);
            Assert.False(d.Choosing);
            Assert.Equal(0, d.Choice);
            Assert.False(d.BeginChoice("NOBODY", null, false));
            Assert.Equal(0, d.Choice);
        }

        [Fact]
        public void SubtitleDeadline()
        {
            DialogueSystem d = NewSystem(new FakeAudio());
            d.Text.Speech["ep0001"] = "Short.";
            d.ShowSubtitle("ep0001");
            Assert.Equal(4000.0, d.SubtitleDeadlineMs);
            d.Update(3.9f, false, false);
            Assert.True(d.SubtitleBusy());
            d.Update(0.2f, false, false);
            Assert.False(d.SubtitleBusy());
        }
    }
}
