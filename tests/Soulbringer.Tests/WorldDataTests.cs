// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Scripting;
using Soulbringer.WorldData;
using Xunit;

namespace Soulbringer.Tests
{
    // The data catalog, `validate data` and the world dossiers (docs/formats/data-map.md).
    public class WorldDataTests
    {
        [Fact]
        public void GlobMatchesSegmentsAndDeepPatterns()
        {
            Assert.True(DataCatalog.Glob("levels/*/*.ob", 0, "levels/eriv/barrel.ob", 0));
            Assert.False(DataCatalog.Glob("levels/*/*.ob", 0, "levels/eriv/er1/x.ob", 0));
            Assert.True(DataCatalog.Glob("levels/*/*/**.ty7", 0, "levels/wsoul/ws1/skornd/body.ty7", 0));
            Assert.True(DataCatalog.Glob("data/lang/*/?_stage1.uni", 0, "data/lang/english/e_stage1.uni", 0));
            Assert.False(DataCatalog.Glob("data/t?.tab", 0, "data/tpage1.tab", 0));
        }

        [Fact]
        public void WalkCarriesIfElseCaseGuardsIntoRunS()
        {
            ScriptFile f = ScriptFile.Parse(
                "VIG Talk MSG-iGUARD\r\n" +
                "IF mj_A\r\nSay k1\r\nELSE\r\nRunS Sub\r\nENDIF\r\n" +
                "END\r\n" +
                "VIG Sub FALSE\r\nSWITCH RAND-2\r\nCASE 0\r\nSay k2\r\nCASE 1\r\nSay k3\r\nENDSWITCH\r\nEND\r\n", "t.s");
            ScriptSet s = new ScriptSet();
            s.Files.Add(f);
            List<ScriptStep> steps = s.Walk(f.Find("Talk"));
            Assert.Equal(4, steps.Count);   // Say k1, RunS Sub, Say k2, Say k3
            Assert.Equal("mj_A", steps[0].Guard);
            Assert.Equal("!(mj_A)", steps[1].Guard);
            Assert.Equal("!(mj_A) && RAND-2 = 0", steps[2].Guard);
            Assert.Equal("RunS Sub", steps[3].Via);
            Assert.Equal("!(mj_A) && RAND-2 = 1", steps[3].Guard);
        }

        [Fact]
        public void AtomsAndFlags()
        {
            List<string> atoms = ScriptFacts.Atoms("!gd_PLAYED_INTRO && (gg_X=2 || MSG-iALLIS)");
            Assert.Equal(new string[] { "gd_PLAYED_INTRO", "gg_X=2", "MSG-iALLIS" }, atoms.ToArray());
            Assert.Equal("gg_X", ScriptFacts.FlagOf("gg_X=2"));
            Assert.Null(ScriptFacts.FlagOf("ONESEC"));
            Assert.Null(ScriptFacts.FlagOf("INAREA-P-brig"));
            Assert.Equal("ALLIS", ScriptFacts.ClickedCharacter("MSG-iALLIS"));
        }

        [GameDataFact]
        public void EveryInstallFileIsCataloguedAndEveryKnownTypeParses()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            DataCatalog c = DataCatalog.Scan(fs);
            Assert.Empty(c.Unclassified);
            DataValidator.Run(fs, c);
            int failed = 0, checkedFiles = 0;
            foreach (CatalogEntry e in c.Entries)
            {
                failed += e.Failed;
                checkedFiles += e.Parsed + e.Failed;
            }
            Assert.True(checkedFiles > 7000, "checked " + checkedFiles);
            Assert.Equal(0, failed);
        }

        static LevelDossier Level(DossierBuilder b, string dir)
        {
            return b.BuildLevel(MapsDat.FindByDirectory(b.Maps, dir));
        }

        // The Madrigal guard patrol: four spos.dat waypoints and three idle captures picked at random, watching the
        // hero until provoked; clicking him gives a hint that depends on the story (faith.s MadGuardPatrolAOrders).
        [GameDataFact]
        public void MadrigalGuardPatrolsAndGivesHints()
        {
            DossierBuilder b = new DossierBuilder(GameFileSystem.FromEnvironment(), "english");
            LevelDossier d = Level(b, "faith");
            NpcDossier g = d.FindNpc("MG_PATA");
            Assert.NotNull(g);
            Assert.Equal("msoldier_guard", g.Profile);
            Assert.Equal("provoked", g.Hostility);
            Assert.Equal("pMG_PAT1", g.Placements[0].Point);
            Assert.NotNull(g.Placements[0].Pos);
            NpcRoute patrol = g.Routes[0];
            Assert.Equal("random", patrol.Mode);
            Assert.Equal(4, patrol.Waypoints.Count);
            Assert.Contains("LookAtTurnFollow", patrol.OnSight);
            Assert.Single(g.Talk);
            List<string> keys = new List<string>();
            foreach (DialogueLine l in g.Talk[0].Lines)
            {
                keys.Add(l.Key);
                Assert.NotNull(l.Text);
            }
            Assert.Equal(new string[] { "mg0008", "mg0001" }, keys.ToArray());
        }

        // Dragon soldiers in the south square answer with one of three random lines from common.s.
        [GameDataFact]
        public void SouthSquareSoldiersSayARandomLine()
        {
            DossierBuilder b = new DossierBuilder(GameFileSystem.FromEnvironment(), "english");
            NpcDossier s = Level(b, "southsq").FindNpc("SS_DRAGON_1");
            Assert.Equal("tsoldier_infantry", s.Profile);
            Assert.Equal(3, s.Talk[0].Lines.Count);
            Assert.Equal("RAND-3 = 2", s.Talk[0].Lines[2].Guard);
            Assert.Equal("RunS TalkToDragonWarrior", s.Talk[0].Lines[2].Via);
        }

        [GameDataFact]
        public void ErivFerryIsACutsceneAndTheIndexLinksItsFlag()
        {
            DossierBuilder b = new DossierBuilder(GameFileSystem.FromEnvironment(), "english");
            LevelDossier d = Level(b, "eriv");
            TriggerDossier ferry = null;
            foreach (TriggerDossier t in d.Triggers)
            {
                if (t.Name == "ErivFerryVig")
                    ferry = t;
            }
            Assert.NotNull(ferry);
            Assert.True(ferry.Cutscene);
            Assert.Contains("pos100", ferry.Cameras);
            Assert.Contains("gd_PLAYED_INTRO", ferry.FlagsRead);
            NpcDossier allis = d.FindNpc("ALLIS");
            Assert.Equal("friendly", allis.Hostility);
            Assert.Equal(new int[] { 20065, 4153 }, allis.Placements[0].Pos);
            WorldIndex x = b.BuildIndex(new List<LevelDossier> { d });
            Assert.NotEmpty(x.Flags["gd_PLAYED_INTRO"].Set);
            Assert.NotEmpty(x.Flags["gd_PLAYED_INTRO"].Read);
            Assert.Contains(x.Cutscenes, delegate (CutsceneRef c) { return c.Name == "ErivFerryVig"; });
        }
    }
}
