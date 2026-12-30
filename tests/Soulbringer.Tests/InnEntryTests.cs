// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The Madrigal inn the first night, in play order: market (from the south square, MM_EAST_ARCH) with the global
    // scripts loaded by eriv's setup.s, Barthelago walks to the inn, EnterPub plays, the hero walks through the front
    // door (MM_FRONT, t_PB_FRONT) into market1 at PB_FRONT, and market1.s PubIntro starts with Will, Emma, Alph and
    // Barthelago at the bar.
    public class InnEntryTests
    {
        readonly ITestOutputHelper output;
        public InnEntryTests(ITestOutputHelper o) { output = o; }

        static void Walk(PlaySession s, int ticks)
        {
            // The camera behind the hero first (numpad 2; teleports leave it 36 degrees off the front, as the original),
            // so forward is the way the hero faces.
            s.Camera.Yaw = s.Camera.GoalYaw = PlaySession.YawBehind(s.Hero.Heading);
            for (int i = 0; i < ticks && s.PendingLevel == null; i++)
            {
                Soulbringer.Actors.MoveInput mi = new Soulbringer.Actors.MoveInput();
                mi.Forward = 1;
                s.Tick(mi, new Soulbringer.Camera.CameraInput());
            }
        }

        [GameDataFact]
        public void FrontDoorLeadsToThePubIntro()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            scripts.EnterLevel();   // eriv SETUP loads setup.s: doors.s (dinn open), common.s, demo.s ...
            PersonControlTests.Settle(s, scripts);
            s.EnterLevel(LevelLoader.Load(fs, "market"), LevelObjects.Load(fs, "market", null), "MM_EAST_ARCH");
            Fighter barth = s.Combat.Find("BARTH");
            Assert.NotNull(barth);
            Assert.Equal(DoorState.Open, s.Doors.Find("dinn").State);

            // The hero follows Barthelago to the inn (BarthGoingToPub, BarthGoingToPub2; staying close keeps
            // BarthInPub, !DISTFROM-P-BARTH-5, from sending him in alone), then steps into the far (west) end of
            // pub_in, so EnterPub's Face P BARTH cuts the hero's MoveC P pCHANT_OUTSIDE short.
            for (int i = 0; i < 2000; i++)
            {
                float dx = s.Hero.X - barth.Mover.X, dy = s.Hero.Y - barth.Mover.Y;
                float d = (float)Math.Sqrt(dx * dx + dy * dy);
                if (i % 50 == 0 && d > 300)
                    s.Teleport(barth.Mover.X + dx / d * 250, barth.Mover.Y + dy / d * 250, s.Hero.Heading);
                PersonControlTests.Play(s, scripts, 1);
            }
            Assert.Equal(2, s.World.Flags.Get("gd_PLACED_BARTH"));
            Assert.False(s.World.Flags.Has("gd_DONE_PUB"));
            s.Teleport(13850, 12600, (float)Math.PI);
            for (int i = 0; i < 6000 && !(s.World.Flags.Has("gd_DONE_PUB") && !scripts.Engine.Busy()); i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.True(s.World.Flags.Has("gd_DONE_PUB"), "EnterPub played");
            Assert.Contains("vig: EnterPub (market.s)", scripts.Engine.Log);
            Assert.False(s.Hero.Params.NoClip, "a cut-short scripted walk leaves the hero clipping against walls");

            // through the front door: the tele trigger MM_FRONT fires (t_PB_FRONT)
            s.Teleport(14208, 12700, (float)Math.PI);
            Walk(s, 300);
            Assert.True(s.Level.RegionAt((int)s.Hero.X, (int)s.Hero.Y) == 0, "the hero stays outside the market's inn shell");
            Assert.Equal("market1", s.PendingLevel);
            Assert.Equal("PB_FRONT", s.PendingPoint);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            int ax, ay;
            TelePoints.ArrivalPoint(s.FindPoint("PB_FRONT"), out ax, out ay);
            Assert.Equal("market1", s.Level.Directory);
            Assert.Equal(ax, (int)s.Hero.X);
            Assert.Equal(ay, (int)s.Hero.Y);
            Assert.Equal(1, s.CurrentRegion);   // the inn interior (.rom region 1)

            PersonControlTests.Play(s, scripts, 120);
            Assert.True(scripts.Engine.Log.Contains("vig: PubIntro (market1.s)"), string.Join("\n", scripts.Engine.Log));
            Assert.True(s.World.Flags.Has("f_PLAYED_INTRO_PUB_VIG"));
            Assert.True(scripts.Widescreen, "PubIntro letterbox");
            foreach (string n in new[] { "WILL", "EMMA", "ALPH", "BARTH" })
            {
                Fighter f = s.Combat.Find(n);
                Assert.True(f != null, n + " placed in the inn");
                Assert.Equal(1, s.Level.RegionAt((int)f.Mover.X, (int)f.Mover.Y));
            }
            output.WriteLine("hero " + s.Hero.X + "," + s.Hero.Y);
        }
            // NoClip is derived: on only while a MoveControl walk owns the mover.
        static void AssertNoClipFree(PlaySession s, string when)
        {
            Assert.False(s.Hero.Params.NoClip, "hero NoClip " + when);
            foreach (Fighter f in s.Combat.Npcs)
                Assert.False(f.Mover.Params.NoClip && !(f.Actor != null && f.Actor.WalkOwnsMover()), f.Name + " NoClip without a walk " + when);
        }

        [GameDataFact]
        public void WalkReplacedByAnotherCommandDropsNoClip()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("market1", out scripts, "ce_ANDRUS", "f_PLAYED_INTRO_PUB_VIG");
            PersonControlTests.Settle(s, scripts);
            Fighter will = s.Combat.Find("WILL");
            scripts.Engine.ExecuteNow("MoveC WILL pEMMA_LEAVE");
            PersonControlTests.Play(s, scripts, 5);
            Assert.False(will.Mover.Params.NoClip, "NPC scripted walks collide with the level");
            Assert.True(will.Mover.Params.IgnoreActors);
            scripts.Engine.ExecuteNow("LookAtTurn WILL P");
            PersonControlTests.Play(s, scripts, 1);
            Assert.False(will.Mover.Params.NoClip);
            Assert.False(will.Mover.Params.IgnoreActors);
            scripts.Engine.ExecuteNow("MoveC WILL pEMMA_LEAVE");
            PersonControlTests.Play(s, scripts, 5);
            scripts.Engine.ExecuteNow("StopC WILL");
            PersonControlTests.Play(s, scripts, 1);
            Assert.False(will.Mover.Params.NoClip, "StopC");
        }

        [GameDataFact]
        public void SwitchControlSwapDropsNoClip()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("market1", out scripts, "ce_ANDRUS", "f_PLAYED_INTRO_PUB_VIG");
            PersonControlTests.Settle(s, scripts);
            Fighter will = s.Combat.Find("WILL");
            PointRecord p = s.FindPoint("pEMMA_LEAVE");
            SwitchControl sw = new SwitchControl();
            sw.Flag = "gt_TEST_SWITCH";
            sw.Normal = new MoveControl(p.X, p.Y, false, 0, false);
            sw.Sub = new TurnControl { Target = "P" };
            ScriptWorld.ActorOf(will).SetControl(sw);
            PersonControlTests.Play(s, scripts, 5);
            Assert.False(will.Mover.Params.NoClip);
            Assert.True(will.Mover.Params.IgnoreActors);
            s.World.Flags.Set("gt_TEST_SWITCH", 1);
            PersonControlTests.Play(s, scripts, 2);
            Assert.False(will.Mover.Params.NoClip, "the switch's other branch took the person over");
            Assert.False(will.Mover.Params.IgnoreActors);
        }

        [GameDataFact]
        public void SkippedAndFastForwardedPubIntroLeaveNoNoClip()
        {
            foreach (bool skip in new[] { true, false })
            {
                ScriptWorld scripts;
                PlaySession s = PersonControlTests.Enter("market1", out scripts);
                PersonControlTests.Play(s, scripts, 30);   // PubIntro: P, Emma, Laen walking
                Assert.True(scripts.Engine.Busy());
                for (int i = 0; i < 20000 && scripts.Engine.Busy(); i++)
                {
                    if (skip) scripts.Skip(); else scripts.FastForward();
                    PersonControlTests.Play(s, scripts, 1);
                }
                Assert.False(scripts.Engine.Busy());
                PersonControlTests.Play(s, scripts, 2);
                AssertNoClipFree(s, skip ? "after Esc" : "after fast-forward");
            }
        }
            // EnterPub: MoveC_1tel BARTH MM_FRONT i_ENTER_INN with the hero at pCHANT_OUTSIDE, on Barthelago's line to
        // the door. The walk passes through people (person-control.md E), so he reaches the door instead of standing
        // behind the hero until the stuck timeout.
        [GameDataFact]
        public void BarthelagoWalksPastTheHeroToTheDoor()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.Dialogue = new Soulbringer.Dialogue.DialogueSystem();
            scripts.EnterLevel();
            PersonControlTests.Settle(s, scripts);
            s.EnterLevel(LevelLoader.Load(fs, "market"), LevelObjects.Load(fs, "market", null), "MM_EAST_ARCH");
            s.World.Flags.Set("gd_DONE_PUB", 1);
            Fighter barth = s.Combat.Find("BARTH");
            scripts.Engine.ExecuteNow("StopC BARTH");
            PointRecord enter = s.FindPoint("pMM_BARTH_ENTERINN"), outside = s.FindPoint("pCHANT_OUTSIDE");
            barth.Mover.X = enter.X; barth.Mover.Y = enter.Y;
            s.Teleport(outside.X, outside.Y, 0);
            scripts.Engine.ExecuteNow("MoveC_1tel BARTH MM_FRONT i_ENTER_INN");
            int ticks = 0;
            while (ticks < 2000 && barth.Mover.Y > 5000) { PersonControlTests.Play(s, scripts, 1); ticks++; }
            output.WriteLine("teleported after " + ticks + " ticks");
            Assert.True(barth.Mover.Y < 5000, "Barthelago went in");
            Assert.True(ticks < 150, "not held back by the hero (" + ticks + " ticks)");
            PersonControlTests.Play(s, scripts, 1);
            Assert.False(barth.Mover.Params.NoClip);
            Assert.False(s.Hero.Params.NoClip);
        }
    }
}
