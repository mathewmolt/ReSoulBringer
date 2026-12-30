// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Soulbringer.Character;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // SetPCModel / ClearPCModel: the hero's model stage (g_player_stage_name 0x1e4cfc8), its model directory and its
    // place in s_script.sav (save_write_greg_logic_section 0x59dab4).
    public class HeroStageTests
    {
        // The stages the shipped scripts set (eriv.s:21, shadpass.s:29, thard.s:343, tpalace.s:171, lilith.s:15).
        static readonly string[] ScriptStages = { "PCstage1", "PCstage2", "PCstage3B", "PCstage4", "PCstage5" };

        [Fact]
        public void NoNameIsStageOneAndTheDirectoryIsTheStageTwice()
        {
            Assert.Equal("pcstage1", HeroStage.Name(null));
            Assert.Equal("pcstage1", HeroStage.Name(""));
            Assert.Equal("PCstage3B", HeroStage.Name("PCstage3B"));
            Assert.Equal("data/pcstage1/pcstage1", HeroStage.DataDir(null));
            Assert.Equal("data/pcstage3b/pcstage3b", HeroStage.DataDir("PCstage3B"));
            Assert.True(HeroStage.Same("PCstage2", "pcstage2"));
            Assert.False(HeroStage.Same(null, "PCstage1"));
            Assert.True(HeroStage.Same(null, null));
        }

        static byte[] Head(string stage)
        {
            List<byte> b = new List<byte>();
            b.AddRange(Encoding.Latin1.GetBytes("GREG_LOGIC_START\0"));
            for (int i = 0; i < 15; i++)
                b.AddRange(BitConverter.GetBytes(i + 1));
            if (stage == null)
                b.AddRange(new byte[] { 0, 0 });
            else
            {
                b.AddRange(BitConverter.GetBytes((ushort)stage.Length));
                b.AddRange(Encoding.Latin1.GetBytes(stage + "\0"));
            }
            b.AddRange(BitConverter.GetBytes(0));                  // 0x1e4d014: no 0x20-byte block
            b.AddRange(Encoding.Latin1.GetBytes("FLAGS_START\0"));
            return b.ToArray();
        }

        [Fact]
        public void TheStageNameIsRewrittenInPlace()
        {
            SaveScriptFile f = new SaveScriptFile();
            f.Head = Head("PCstage1");
            Assert.Equal("PCstage1", f.StageName());
            f.SetStageName("PCstage1");
            Assert.Equal(Head("PCstage1"), f.Head);
            f.SetStageName("PCstage3B");
            Assert.Equal(Head("PCstage3B"), f.Head);
            f.SetStageName(null);
            Assert.Equal(Head(null), f.Head);
            Assert.Null(f.StageName());
            f.SetStageName("PCstage5");
            Assert.Equal(Head("PCstage5"), f.Head);
        }

        // Every original sample: the stage name reads, and writing it back keeps the file byte-identical; a later
        // stage written over it reads back with every other section intact.
        [GameDataFact]
        public void EveryOriginalStageNameRoundTrips()
        {
            foreach (string dir in SaveFormatTests.SampleDirs())
            {
                byte[] original = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.ScriptName));
                SaveScriptFile f = SaveScriptFile.Read(original);
                Assert.NotNull(f.StageName());
                f.SetStageName(f.StageName());
                Assert.True(original.AsSpan().SequenceEqual(f.Write()), dir);
                f.SetStageName("PCstage3B");
                SaveScriptFile g = SaveScriptFile.Read(f.Write());
                Assert.Equal("PCstage3B", g.StageName());
                Assert.Equal(f.Flags.Count, g.Flags.Count);
                Assert.Equal(f.Quests.Count, g.Quests.Count);
                Assert.Equal(f.Tail, g.Tail);
            }
        }

        // The model directory of every stage the scripts set exists in the install (case-insensitive lookup).
        [GameDataFact]
        public void EveryScriptStageHasAModelDirectory()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            foreach (string stage in ScriptStages)
                Assert.True(CharacterDir.IsCharacterDir(fs, HeroStage.DataDir(stage)), stage);
        }

        static ScriptWorld Bare(out PlaySession s)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            return new ScriptWorld(s);
        }

        [GameDataFact]
        public void SetPCModelAndClearPCModelChangeTheWorldStage()
        {
            PlaySession s;
            ScriptWorld scripts = Bare(out s);
            Assert.Null(s.World.HeroStage);
            scripts.Engine.ExecuteNow("SetPCModel PCstage3B");
            Assert.Equal("PCstage3B", s.World.HeroStage);
            Assert.Equal("data/pcstage3b/pcstage3b", HeroStage.DataDir(s.World.HeroStage));
            scripts.Engine.ExecuteNow("SetPCModel pcstage3b");   // same but for case: the stored name stays
            Assert.Equal("PCstage3B", s.World.HeroStage);
            scripts.Engine.ExecuteNow("ClearPCModel");
            Assert.Null(s.World.HeroStage);
            Assert.Equal("data/pcstage1/pcstage1", HeroStage.DataDir(s.World.HeroStage));
        }

        // Load -> unchanged apply keeps s_script.sav byte-identical; a stage set in the world is saved and loads back.
        [GameDataFact]
        public void TheStageRoundTripsThroughTheSaveFiles()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog items = ItemCatalog.Load(fs);
            foreach (string dir in SaveFormatTests.SampleDirs())
            {
                byte[] original = File.ReadAllBytes(Path.Combine(dir, SaveGameFiles.ScriptName));
                WorldState w = WorldState.NewGame(fs);
                OriginalSave.Load(SaveGameFiles.ReadDirectory(dir), items, w);
                Assert.Equal(SaveScriptFile.Read(original).StageName(), w.HeroStage);

                SaveGameFiles t = SaveGameFiles.ReadDirectory(dir);
                OriginalSave.Apply(w, t, null);
                Assert.Equal(SaveScriptFile.Read(original).Head, t.Script.Head);

                w.HeroStage = "PCstage4";
                OriginalSave.Apply(w, t, null);
                WorldState r = WorldState.NewGame(fs);
                OriginalSave.Load(SaveGameFiles.Read(t.Main.Write(), t.Script.Write(), t.Ai), items, r);
                Assert.Equal("PCstage4", r.HeroStage);

                r.HeroStage = null;   // ClearPCModel: a zero length, as the original writes a NULL name
                OriginalSave.Apply(r, t, null);
                Assert.Null(SaveScriptFile.Read(t.Script.Write()).StageName());
                return;   // one sample is enough for the world path (the format test covers every file)
            }
        }
    }
}
