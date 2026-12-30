// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // A load runs EnteringMap and TempSetup, never SETUP (save_read_game_file 0x598190). Playtest 2026-12-29: a save made
    // in lilith's gear room came back at the level's start with everything taken again (lilith.s SETUP `PlaceC P pP`,
    // `StealAllPlayersEquipmentAndPlaceAt pEQUIP`). Spec: docs/formats/savegame.md 6.2.
    public class LoadRunsNoSetupTests
    {
        static PlaySession Start(GameFileSystem fs)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            new ScriptWorld(s).Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            s.Script.EnterLevel();   // the new game: loads the shared scripts
            return s;
        }

        static void Tick(PlaySession s, int n)
        {
            for (int i = 0; i < n; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
        }

        static string Lib()
        {
            return Path.Combine(SampleSaves.Dir(), "start", "save");
        }

        [GameDataFact]
        public void ASaveInTheIceDomainKeepsTheHerosPlaceAndGear()
        {
            if (!Directory.Exists(Path.Combine(Lib(), "save2"))) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string tmp = Path.Combine(Path.GetTempPath(), "sb-nosetup-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = Lib() };
                string err;
                PlaySession s = Start(fs);
                WorldState w = svc.Load(fs, s.Items, 2, out err);
                Assert.Null(err);
                s.LoadWorld(w);
                s.EnterPendingLevel(fs);
                s.RequestLevel("lilith", null);
                s.EnterPendingLevel(fs);
                Assert.Equal(0, s.World.Player.UsedSlots());   // walked in: SETUP takes everything
                Tick(s, 60 * 20);
                Item mace = s.World.MapItems.Find(i => i.Level == "lilith" && i.Def.Name == "mace");   // back from the floor
                Assert.NotNull(mace);
                s.World.MapItems.Remove(mace);
                s.World.Player.Backpack[0] = mace;
                s.World.Flags.Set("gt_ICE_SWITCH", 1);
                s.World.Flags.Set("gt_ICE_SKELES", 3);
                s.Teleport(8300, 19700, 0);
                Assert.True(svc.Save(s, 3, "gear", out err), err);

                PlaySession r = Start(fs);
                r.LoadWorld(svc.Load(fs, r.Items, 3, out err));
                r.EnterPendingLevel(fs);
                Tick(r, 30);
                Assert.Equal("lilith", r.Level.Directory);
                Assert.InRange(r.Hero.X, 8200, 8400);
                Assert.InRange(r.Hero.Y, 19600, 19800);
                Assert.Equal(1, r.World.Player.Count("mace"));
                Assert.Equal(1, r.World.Flags.Get("gt_ICE_SWITCH"));
                Assert.Equal(3, r.World.Flags.Get("gt_ICE_SKELES"));
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }

        [GameDataFact]
        public void ANewGameStillRunsSetup()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Start(fs);
            s.NewGame();
            s.EnterPendingLevel(fs);
            Assert.True(s.World.Flags.Has("gd_RUN_STARTUP"));
            Assert.True(s.World.Flags.Has("gd_PLACED_ALLIS_AND_PLAYER"));
            Assert.NotNull(s.Combat.Find("ALLIS"));
        }

        // Doves are in the original's save, not in the rebuild's: SETUP's dove lines place them on a load too.
        [GameDataFact]
        public void TheMoorsKeepTheirDoveAfterALoad()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Start(fs);
            s.RequestLevel("emoors", null);
            s.EnterPendingLevel(fs);
            Assert.NotEmpty(s.Doves.Doves);
            s.World.Flags.Set("gd_DOVE_FLIGHT", 5);
            s.World.Level = "emoors";
            s.LoadWorld(s.World);
            s.EnterPendingLevel(fs);
            Assert.NotEmpty(s.Doves.Doves);
            Assert.Equal(0, s.World.Flags.Get("gd_DOVE_FLIGHT"));   // back at pDOVE_START, so its route starts over
        }

        // A person placed anew without orders is not saved with the routine of an earlier record of its name
        // (moon's PlaceTWMDenizens; the SETUP of the load hid it).
        [GameDataFact]
        public void AnOldRoutineIsNotSavedForAPersonPlacedAnew()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Start(fs);
            Fighter f = s.PlacePerson("RENYA", s.Hero.X + 2000, s.Hero.Y, 0);
            s.Script.Engine.ExecuteNow("LookAtTurnFollow RENYA P");
            s.RequestLevel("faith", null);
            s.EnterPendingLevel(fs);
            Assert.NotNull(s.World.Persons.Find("eriv", "RENYA").Control);
            f.Actor = null;
            s.RequestLevel("eriv", null);
            s.EnterPendingLevel(fs);
            s.Combat.Find("RENYA").Actor = null;
            s.RequestLevel("faith", null);
            s.EnterPendingLevel(fs);
            Assert.Null(s.World.Persons.Find("eriv", "RENYA").Control);
        }

        // Without s_rebuild.sav (an original save) the persons' routines come from SETUP, but nothing else of it.
        [GameDataTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnOriginalSaveTakesOnlyTheRoutines(bool sidecar)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = Start(fs);
            s.RequestLevel("faith", null);
            s.EnterPendingLevel(fs);
            Fighter g = s.Combat.Find("MG_PATA");
            Assert.NotNull(g);
            Assert.NotNull(g.Actor.Control);
            foreach (Fighter f in s.Combat.Npcs)
                f.Actor = null;   // no controller records
            float x = g.Mover.X + 300, y = g.Mover.Y;
            g.Mover.X = x;
            s.RequestLevel("eriv", null);
            s.EnterPendingLevel(fs);   // parks faith's persons in World.Persons
            s.World.Level = "faith";
            foreach (SavedPerson p in s.World.Persons.Persons)
                p.Control = null;
            s.World.HasControlRecords = sidecar;
            s.LoadWorld(s.World);
            s.EnterPendingLevel(fs);
            g = s.Combat.Find("MG_PATA");
            Assert.NotNull(g);
            Assert.InRange(g.Mover.X, x - 5, x + 5);
            Assert.Equal(!sidecar, g.Actor != null && g.Actor.Control != null);
        }
    }
}
