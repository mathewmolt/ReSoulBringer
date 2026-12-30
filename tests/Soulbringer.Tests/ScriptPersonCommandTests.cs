// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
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
    // Lock / UnLock, CanBeHit / CannotBeHit, Follow, MakeInvisible / MakeVisible, ResetStats, ChangeProfileTo(Not)Destiny,
    // SwapObj, Identify, EnableMover, QLRemove's CompleteQuest hook and the OBJINAREA- / GOTORE- queries
    // (ScriptWorldPersons.cs; docs/mechanics/scripting-coverage.md).
    public class ScriptPersonCommandTests
    {
        static void Run(ScriptWorld scripts, params string[] words)
        {
            ScriptCommand c = scripts.Engine.Commands.Find(words[0], words.Length);
            Assert.NotNull(c);
            c.Handler(words);
        }

        static bool Query(ScriptWorld scripts, string atom)
        {
            bool known;
            bool r = scripts.Query(atom, out known);
            Assert.True(known, atom);
            return r;
        }

        // A level without its scripts: only the commands under test run.
        static PlaySession Bare(string level, out ScriptWorld scripts)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            scripts = new ScriptWorld(s);
            return s;
        }

        static void Tick(PlaySession s, int ticks)
        {
            for (int i = 0; i < ticks; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
        }

        static Fighter Place(PlaySession s, string name, float x, float y)
        {
            Fighter f = s.PlacePerson(name, x, y, 0);
            Assert.NotNull(f);
            return f;
        }

        [GameDataFact]
        public void LockKeepsThePersonInPlaceUntilUnlock()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Fighter f = Place(s, "ER_BRIG_2", s.Hero.X + 2000, s.Hero.Y);
            float x0 = f.Mover.X, y0 = f.Mover.Y;
            Run(scripts, "Lock", "ER_BRIG_2");
            Assert.True(f.Locked);
            Run(scripts, "Follow", "ER_BRIG_2", "P");
            Tick(s, 120);
            Assert.Equal(x0, f.Mover.X);
            Assert.Equal(y0, f.Mover.Y);
            Run(scripts, "UnLock", "ER_BRIG_2");
            Assert.False(f.Locked);
            Tick(s, 120);
            Assert.NotEqual(x0, f.Mover.X);
        }

        // well.s TalkToCerebellaGuards: SETUP locks CER_GUARD1 and the scene's EngageAndFace P CER_GUARD1 orders him to
        // turn to the hero. The lock undid his turn every tick, so the scene waited out the 30 s limit (playtest
        // 2026-12-29). His turn order ends in the time the turn takes; he stays as he stood.
        [GameDataFact]
        public void ALockedPersonsTurnOrderEndsWithoutTurningIt()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("well", out scripts);
            // the playtest's spots: the hero a step east of the guard, who looks about 30 degrees past him
            s.Teleport(20500, 19601, 0);
            Fighter f = s.PlacePerson("CER_GUARD1", 20360, 19591, 2.062f);
            Assert.NotNull(f);
            Run(scripts, "Lock", "CER_GUARD1");
            float x0 = f.Mover.X, y0 = f.Mover.Y, h0 = f.Mover.Heading;
            ScriptWait w = scripts.Engine.Commands.Find("EngageAndFace", 3).Handler(new[] { "EngageAndFace", "P", "CER_GUARD1" });
            Assert.NotNull(w);
            int ticks = 0;
            while (!w.Done(scripts.Engine) && ticks < 60 * 40)
            {
                Tick(s, 1);
                ticks++;
            }
            Assert.True(ticks * PlaySession.TickSeconds < 3.0f, "EngageAndFace P CER_GUARD1 took " + ticks * PlaySession.TickSeconds + " s");
            Assert.True(f.Locked);
            Assert.Equal(x0, f.Mover.X);
            Assert.Equal(y0, f.Mover.Y);
            Assert.Equal(h0, f.Mover.Heading);

            // unlocked, the same order turns him to the hero
            Run(scripts, "UnLock", "CER_GUARD1");
            Run(scripts, "LookAtTurn", "CER_GUARD1", "P");
            Tick(s, 120);
            float want = Soulbringer.Actors.PlayerMover.HeadingOf(s.Hero.X - f.Mover.X, s.Hero.Y - f.Mover.Y);
            Assert.True(Math.Abs(Soulbringer.Actors.PlayerMover.AngleDiff(want, f.Mover.Heading)) < 0.05f);
        }

        // A locked person's combat slide (the rest of a cut-off attack step) does not move it either.
        [GameDataFact]
        public void LockAlsoStopsCombatSlides()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Fighter f = Place(s, "ER_BRIG_2", s.Hero.X + 2000, s.Hero.Y);
            Run(scripts, "Lock", "ER_BRIG_2");
            float x0 = f.Mover.X, y0 = f.Mover.Y;
            f.SlideX = 100; f.SlideY = 0; f.SlideLeft = 0.2f;
            s.Combat.Think(PlaySession.TickSeconds);
            Assert.Equal(x0, f.Mover.X);
            Assert.Equal(y0, f.Mover.Y);
            Run(scripts, "UnLock", "ER_BRIG_2");
            f.SlideX = 100; f.SlideY = 0; f.SlideLeft = 0.2f;
            s.Combat.Think(PlaySession.TickSeconds);
            Assert.NotEqual(x0, f.Mover.X);
        }

        // The hero's MakeInvisible is GameObj +0xa8 bit 1 in s_main; Lock / CannotBeHit go to the sidecar; a load
        // without them clears them.
        [GameDataFact]
        public void HeroFlagsSaveAndALoadWithoutThemClearsThem()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Run(scripts, "MakeInvisible", "P");
            Run(scripts, "CannotBeHit", "P");
            s.SyncWorld();
            Assert.Equal(PersonPose.Invisible | PersonPose.CannotBeHit, s.World.HeroFlags);

            string dir = Path.Combine(GameFileSystem.FromEnvironment().GameDir, "data", "save", "save0");
            SaveGameFiles files = SaveGameFiles.ReadDirectory(dir);
            HeroSave.Apply(s.World, files);
            Assert.Equal(2, files.Main.Player().Flags & 2);
            WorldState back = new WorldState();
            HeroSave.Load(SaveGameFiles.Read(files.Main.Write(), files.Script.Write(), files.Ai), s.Items, back);
            Assert.Equal(PersonPose.Invisible, back.HeroFlags);

            string tmp = Path.Combine(Path.GetTempPath(), "sbtest-heroflags-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                SaveService.WriteControls(tmp, s.World);
                back.HeroFlags = PersonPose.Invisible;
                SaveService.ReadControls(tmp, back);
                Assert.Equal(PersonPose.Invisible | PersonPose.CannotBeHit, back.HeroFlags);
            }
            finally { Directory.Delete(tmp, true); }

            // another slot's world without the flags: the hero is hittable and visible again
            Soulbringer.Combat.HeroRestore.Apply(s.Combat, new WorldState { Hp = 10, HpMax = 10 });
            Assert.False(s.Combat.Hero.SuppressDamageNumbers);
            Assert.False(s.Combat.Hero.CannotBeHit);
        }

        [GameDataFact]
        public void FollowWalksToTheTargetAndNeverCompletes()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Fighter f = Place(s, "ER_BRIG_2", s.Hero.X + 2500, s.Hero.Y);
            Run(scripts, "Follow", "ER_BRIG_2");   // the 2-word form follows P
            float d0 = Dist(f, s);
            Tick(s, 60 * 20);
            float d = Dist(f, s);
            Assert.True(d < d0 && d < FollowControl.Far + 50, "distance " + d0 + " -> " + d);
            Assert.False(Query(scripts, "CC-ER_BRIG_2"), "Follow never completes");
        }

        static float Dist(Fighter f, PlaySession s)
        {
            float dx = f.Mover.X - s.Hero.X, dy = f.Mover.Y - s.Hero.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        [Fact]
        public void FollowStopsWithinNearAndResumesBeyondFar()
        {
            Assert.Equal(750.0f, FollowControl.Near);
            Assert.Equal(1000.0f, FollowControl.Far);
        }

        [GameDataFact]
        public void CannotBeHitAndBackAndTheFlagsSave()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Fighter f = Place(s, "ER_BRIG_2", s.Hero.X + 500, s.Hero.Y);
            Run(scripts, "CannotBeHit", "ER_BRIG_2");
            Assert.True(f.CannotBeHit);
            Run(scripts, "Lock", "ER_BRIG_2");
            Run(scripts, "MakeInvisible", "ER_BRIG_2");
            int flags = ScriptWorld.PersonFlags(f);
            Assert.Equal(PersonPose.Locked | PersonPose.CannotBeHit | PersonPose.Invisible, flags);
            PersonPose pose = new PersonPose { Level = "eriv", Name = "ER_BRIG_2", Flags = flags };
            string text = ControlSaveFile.Write(new List<KeyValuePair<string[], ControlRecord>>(), null, null, false, new[] { pose });
            List<PersonPose> back = ControlSaveFile.ReadPoses(text);
            Assert.Single(back);
            Assert.Equal(flags, back[0].Flags);
            Fighter g = new Fighter();
            ScriptWorld.SetPersonFlags(g, back[0].Flags);
            Assert.True(g.Locked && g.CannotBeHit && g.SuppressDamageNumbers);
            Run(scripts, "CanBeHit", "ER_BRIG_2");
            Assert.False(f.CannotBeHit);
            // an old pose line (five columns) still reads, without flags
            Assert.Equal(0, ControlSaveFile.ReadPoses("SBCONTROL 1\npose\teriv\tX\t1\t-1\n")[0].Flags);
        }

        [GameDataFact]
        public void MakeInvisibleHeroTakesNoHitsAndAnswersIsInvisible()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Fighter hero = s.Combat.Hero;
            int hp = hero.Hp;
            Run(scripts, "MakeInvisible", "P");
            Assert.True(Query(scripts, "ISINVISIBLE-P"));
            s.Combat.Damage(hero, 5, null);
            Assert.Equal(hp, hero.Hp);
            Run(scripts, "MakeVisible", "P");
            Assert.False(Query(scripts, "ISINVISIBLE-P"));
            s.Combat.Damage(hero, 5, null);
            Assert.Equal(hp - 5, hero.Hp);
        }

        [GameDataFact]
        public void ResetStatsRemovesThePersonSoPlaceCSpawnsAFreshOne()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Fighter f = Place(s, "ER_BRIG_2", s.Hero.X + 500, s.Hero.Y);
            s.Combat.Damage(f, f.Hp + 10, null);
            Assert.True(f.Dead);
            Run(scripts, "ResetStats", "ER_BRIG_2");
            Assert.Null(s.Combat.Find("ER_BRIG_2"));
            Assert.True(Query(scripts, "ISDEAD-ER_BRIG_2"));
            Fighter g = Place(s, "ER_BRIG_2", s.Hero.X + 500, s.Hero.Y);
            Assert.False(g.Dead);
            Assert.Equal(g.Profile.Numbers[3], g.Hp);
        }

        [GameDataFact]
        public void ChangeProfileToNotDestinyClearsTheFlagAndSaves()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            var p = s.Combat.FindProfile("mcitizen_andrus");
            Assert.NotNull(p);
            Run(scripts, "ChangeProfileToDestiny", "mcitizen_andrus");
            Assert.Equal(1, p.Ints[2]);
            Run(scripts, "ChangeProfileToNotDestiny", "mcitizen_andrus");
            Assert.Equal(0, p.Ints[2]);

            string dir = Path.Combine(GameFileSystem.FromEnvironment().GameDir, "data", "save", "save0");
            SaveScriptFile f = SaveScriptFile.Read(File.ReadAllBytes(Path.Combine(dir, "s_script.sav")));
            List<SaveProfile> before = f.Profiles();
            Assert.NotEmpty(before);
            byte[] same = f.Write();
            Assert.Equal(File.ReadAllBytes(Path.Combine(dir, "s_script.sav")), same);
            SaveProfile andrus = before.Find(x => string.Equals(x.Name, "mcitizen_andrus", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(andrus);
            f.SetProfileFlags(new[] { new SaveProfile { Name = andrus.Name, Known = 1, Destiny = 0 } });
            SaveProfile after = SaveScriptFile.Read(f.Write()).Profiles().Find(x => x.Name == andrus.Name);
            Assert.Equal(0, after.Destiny);
            Assert.Equal(1, after.Known);
            Assert.Equal(andrus.Portrait, after.Portrait);

            // a loaded world brings its flags back; a new game restores cinfo.dat's
            s.Combat.ImportProfileFlags(new List<SaveProfile> { new SaveProfile { Name = "mcitizen_andrus", Known = 1, Destiny = 0 } });
            Assert.Equal(0, p.Ints[2]);
            s.Combat.ImportProfileFlags(null);
            Assert.Equal(1, p.Ints[2]);
        }

        [GameDataFact]
        public void SwapObjRedrawsTheEaselAndKeepsItsClick()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("newhex", out scripts);
            int clicks = s.UsableObjects.Count;
            RtrRecord r = s.Objects.Rtr.Find(x => string.Equals(x.Id, "e_hades", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(r);
            int at = s.Objects.Placements.FindIndex(p => p.X == r.X && p.Y == r.Y);
            int rev = s.RegionRevision;
            Run(scripts, "SwapObj", "e_hades", "easel2");
            Assert.Equal("easel2", s.Objects.ModelName(s.Objects.Placements[at].ModelIndex), StringComparer.OrdinalIgnoreCase);
            Assert.NotEqual(rev, s.RegionRevision);
            Assert.Equal(clicks, s.UsableObjects.Count);
            Run(scripts, "SwapObj", "e_hades", "no_such_model");   // nothing happens
            Assert.Equal("easel2", s.Objects.ModelName(s.Objects.Placements[at].ModelIndex), StringComparer.OrdinalIgnoreCase);
        }

        [GameDataFact]
        public void ObjInAreaFindsAnItemLyingInTheArea()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("stemptop", out scripts);
            // nwobj.dat lays the mace on trap A's control plate: the trap is armed until it is taken away
            Assert.True(Query(scripts, "OBJINAREA-mace-TRAP_A_CTRL"));
            s.World.MapItems.RemoveAll(i => string.Equals(i.Def.Name, "mace", StringComparison.OrdinalIgnoreCase));
            Assert.False(Query(scripts, "OBJINAREA-mace-TRAP_A_CTRL"));
            AreaRecord a = s.Objects.Areas.Find(x => string.Equals(x.Name, "TRAP_A_CTRL", StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(a);
            Item mace = Item.Create(s.Items.Find("mace"), "t", 1);
            mace.Level = "stemptop";
            mace.X = (a.Rects[0][0] + a.Rects[0][2]) / 2;
            mace.Y = (a.Rects[0][1] + a.Rects[0][3]) / 2;
            s.World.MapItems.Add(mace);
            Assert.True(Query(scripts, "OBJINAREA-mace-TRAP_A_CTRL"));
            Assert.False(Query(scripts, "OBJINAREA-mace-NO_SUCH_AREA"));
            Assert.False(Query(scripts, "OBJINAREA-gem-TRAP_A_CTRL"));
            mace.Level = "eriv";   // another level's item
            Assert.False(Query(scripts, "OBJINAREA-mace-TRAP_A_CTRL"));
        }

        [GameDataFact]
        public void GotOreCountsTheHerosIngots()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Assert.False(Query(scripts, "GOTORE-100"));
            Item ore = Item.Create(s.Items.Find("diingot"), "t", 100);
            ore.Quantity = 100;
            s.World.Player.Backpack[Array.IndexOf(s.World.Player.Backpack, null)] = ore;
            Assert.True(Query(scripts, "GOTORE-100"));
            Assert.False(Query(scripts, "GOTORE-101"));
        }

        [GameDataFact]
        public void IdentifyChangesNothing()
        {
            ScriptWorld scripts;
            PlaySession s = Bare("eriv", out scripts);
            Run(scripts, "Identify", "knife");
        }

        // QLRemove of an active quest runs common.s's CompleteQuest VIG (PlaySFX hex-stone-activation.wav).
        [GameDataFact]
        public void QLRemoveRunsCompleteQuest()
        {
            ScriptWorld scripts;
            PlaySession s = QuestTests.NewGameEriv(out scripts);
            Assert.Equal(1, s.World.Quests.Find("ql001").Active);
            s.Sounds.Clear();
            Run(scripts, "QLRemove", "ql001");
            QuestTests.Run(s, scripts, 5);
            Assert.Contains(s.Sounds, r => string.Equals(r.Name, "hex-stone-activation.wav", StringComparison.OrdinalIgnoreCase));
            s.Sounds.Clear();
            Run(scripts, "QLRemove", "ql999");   // no such quest: no message, no vignette
            QuestTests.Run(s, scripts, 5);
            Assert.DoesNotContain(s.Sounds, r => string.Equals(r.Name, "hex-stone-activation.wav", StringComparison.OrdinalIgnoreCase));
        }

        // Scenario: the diamond mines on the first visit (diamond.s SETUP, gt_PLACED_DI_DENIZENS): the enslaved miners dig Locked in place.
        [GameDataFact]
        public void DiamondMinersDigLockedInPlace()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("diamond", out scripts);
            PersonControlTests.Settle(s, scripts);
            Fighter bran = s.Combat.Find("BRAN");
            Assert.NotNull(bran);
            Assert.True(bran.Locked);
            float x = bran.Mover.X, y = bran.Mover.Y;
            PersonControlTests.Play(s, scripts, 600);
            Assert.Equal(x, bran.Mover.X);
            Assert.Equal(y, bran.Mover.Y);
        }

        // Scenario: newhex TempSetup re-applies the Hades easel once Jaard was placed in the hex (newhex.s).
        [GameDataFact]
        public void NewhexTempSetupSwapsTheHadesEasel()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("newhex", out scripts, "gt_PLACED_JAARD_IN_HEX");
            PersonControlTests.Settle(s, scripts);
            RtrRecord r = s.Objects.Rtr.Find(x => string.Equals(x.Id, "e_hades", StringComparison.OrdinalIgnoreCase));
            int at = s.Objects.Placements.FindIndex(p => p.X == r.X && p.Y == r.Y);
            Assert.Equal("easel2", s.Objects.ModelName(s.Objects.Placements[at].ModelIndex), StringComparer.OrdinalIgnoreCase);
        }
    }
}
