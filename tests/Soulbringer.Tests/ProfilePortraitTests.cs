// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Text;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // ChangeProfilePortrait archetype file: the cinfo profile's portrait (+0x1c, misc_char_archetype_list_set_str_1c
    // 0x5f3ae4), read by every portrait of that profile and saved in the s_script.sav CHAR_PROFMAN record
    // (char_profile_save_to_file 0x6024a4 / char_profile_manager_load 0x602604).
    public class ProfilePortraitTests
    {
        // The hero's portraits the shipped scripts set (eriv.s:22, shadpass.s:30, thard.s:344, tpalace.s:172, lilith.s:16).
        static readonly string[] ScriptPortraits = { "PC1.BIN", "PC2.BIN", "PC3B.BIN", "PC4.BIN", "PC5.BIN" };

        static PlaySession Bare(out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            scripts = new ScriptWorld(s);
            return s;
        }

        // The dialogue's own copy of the cinfo.dat records, as the speakers.json import makes it (sbtool DialogueImport).
        static DialogueSystem DialogueOf(GameFileSystem fs)
        {
            DialogueSystem d = new DialogueSystem();
            d.Speakers.Profiles = CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat"));
            d.Speakers.AddCharacter("P", "P");
            d.Speakers.AddCharacter("ANDRUS", "mcitizen_andrus");
            return d;
        }

        static SaveProfile Find(List<SaveProfile> list, string name)
        {
            foreach (SaveProfile p in list)
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return p;
            return null;
        }

        [GameDataFact]
        public void TheCommandSetsTheProfilePortraitAndEveryConsumerSeesIt()
        {
            ScriptWorld scripts;
            PlaySession s = Bare(out scripts);
            scripts.Dialogue = DialogueOf(GameFileSystem.FromEnvironment());
            Assert.Equal("pc1", scripts.Dialogue.Speakers.PortraitFor("Hx0001", null));   // cinfo.dat: P ... pc1.bin

            scripts.Engine.ExecuteNow("ChangeProfilePortrait P PC4.BIN");
            Assert.Equal("PC4.BIN", s.Combat.FindProfile("P").Portrait);
            // the speech portrait of the hero's lines (HX prefix), at once
            Assert.Equal("pc4", scripts.Dialogue.Speakers.PortraitFor("Hx0001", null));
            Assert.True(scripts.Dialogue.Say("Hx0001", null, true));
            Assert.Equal("pc4", scripts.Dialogue.Portrait);
            Assert.True(scripts.Dialogue.HeroSide);
            scripts.Dialogue.StopSpeech();
            // a choice menu and a shop of the person, the epilogue panel by name
            Assert.Equal("pc4", scripts.Dialogue.Speakers.PortraitForPerson("P"));
            scripts.Engine.ExecuteNow("EpiLoadLeft P");
            Assert.Equal("pc4", scripts.Epilogue.LeftPortrait);

            // any archetype, not only the hero's; an unknown one changes nothing
            scripts.Engine.ExecuteNow("ChangeProfilePortrait mcitizen_andrus HAMMER.BIN");
            Assert.Equal("hammer", scripts.Dialogue.Speakers.PortraitForPerson("ANDRUS"));
            scripts.Engine.ExecuteNow("ChangeProfilePortrait NoSuchProfile PC5.BIN");
            Assert.Equal("PC4.BIN", s.Combat.FindProfile("P").Portrait);

            foreach (string file in ScriptPortraits)
            {
                scripts.Engine.ExecuteNow("ChangeProfilePortrait P " + file);
                Assert.Equal(SpeakerTable.PortraitStem(file), scripts.Dialogue.Speakers.PortraitFor("Hx0001", null));
            }
        }

        // The portrait art of every file the scripts set is in the install's data/ports.
        [GameDataFact]
        public void EveryScriptPortraitIsInTheInstall()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            foreach (string file in ScriptPortraits)
                Assert.True(fs.Exists("data/ports/" + file), file);
        }

        // Every original sample: writing the portraits back unchanged keeps s_script.sav byte-identical; a longer, a
        // shorter and no portrait rewrite only that record and read back with every other profile intact.
        [GameDataFact]
        public void EveryOriginalProfilePortraitRoundTrips()
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (string dir in SaveFormatTests.SampleDirs())
            {
                byte[] original = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.ScriptName));
                if (!seen.Add(Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(original))))
                    continue;
                SaveScriptFile f = SaveScriptFile.Read(original);
                List<SaveProfile> before = f.Profiles();
                Assert.NotNull(Find(before, "P"));
                f.SetProfilePortraits(before);
                Assert.True(original.AsSpan().SequenceEqual(f.Write()), dir);

                string[] tries = { "PC3B.BIN", "PC2.BIN", null, Find(before, "P").Portrait };
                foreach (string portrait in tries)
                {
                    f.SetProfilePortraits(new[] { new SaveProfile { Name = "P", Portrait = portrait } });
                    SaveScriptFile g = SaveScriptFile.Read(f.Write());
                    List<SaveProfile> after = g.Profiles();
                    Assert.Equal(before.Count, after.Count);
                    for (int i = 0; i < before.Count; i++)
                    {
                        Assert.Equal(before[i].Name, after[i].Name);
                        Assert.Equal(before[i].Known, after[i].Known);
                        Assert.Equal(before[i].Destiny, after[i].Destiny);
                        Assert.Equal(before[i].Name == "P" ? portrait : before[i].Portrait, after[i].Portrait);
                    }
                    Assert.Equal(f.Quests.Count, g.Quests.Count);
                    Assert.Equal(f.Tail, g.Tail);
                }
                Assert.True(original.AsSpan().SequenceEqual(f.Write()), dir);   // back to the sample's own portrait
            }
        }

        // Session -> world -> s_script.sav -> world -> session: the portrait comes back, an unchanged one leaves the
        // save's bytes as they were, and a new game goes back to cinfo.dat's.
        [GameDataFact]
        public void TheHeroPortraitRoundTripsThroughTheSaveFiles()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog items = ItemCatalog.Load(fs);
            foreach (string dir in SaveFormatTests.SampleDirs())
            {
                byte[] original = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.ScriptName));
                WorldState w = WorldState.NewGame(fs);
                OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), items, w);
                Assert.Equal(Find(SaveScriptFile.Read(original).Profiles(), "P").Portrait, Find(w.Profiles, "P").Portrait);

                SaveGameFiles t = SaveGameFiles.ReadDirectory(dir);
                OriginalSave.Apply(w, t, null);
                Assert.Equal(SaveScriptFile.Read(original).Gap2, t.Script.Gap2);

                // the command in a session, exported as the session saves its world
                ScriptWorld scripts;
                PlaySession s = Bare(out scripts);
                scripts.Engine.ExecuteNow("ChangeProfilePortrait P PC4.BIN");
                w.Profiles = s.Combat.ExportProfileFlags();
                OriginalSave.Apply(w, t, null);
                WorldState r = WorldState.NewGame(fs);
                OriginalSave.Load(SaveGameFiles.Read(t.Main.Write(), t.Script.Write(), t.Ai), items, r);
                Assert.Equal("PC4.BIN", Find(r.Profiles, "P").Portrait);

                // a loaded world restores it into a session (the speaker table shares the list) ...
                ScriptWorld scripts2;
                PlaySession s2 = Bare(out scripts2);
                scripts2.Dialogue = DialogueOf(fs);
                scripts2.ShareArchetypes();
                s2.Combat.ImportProfileFlags(r.Profiles);
                Assert.Equal("PC4.BIN", s2.Combat.FindProfile("P").Portrait);
                Assert.Equal("pc4", scripts2.Dialogue.Speakers.PortraitFor("Hx0001", null));
                // ... and a new game goes back to cinfo.dat's
                s2.Combat.ImportProfileFlags(null);
                Assert.Equal("pc1.bin", s2.Combat.FindProfile("P").Portrait);
                return;   // one sample is enough for the world path (the format test covers every file)
            }
        }
    }
}
