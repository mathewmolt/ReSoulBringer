using System;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.World;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // After a cutscene the hero walks where the keys say (camera-relative, at walking speed, driven by nothing else)
    // and a ground click sets a waypoint; both also after loading another game in the same session.
    // PlayerControl (0x6b84e8) gates world clicks only (ui_handle_world_mouse_click 0x58a820), never the keys.
    public class AfterCutsceneControlTests
    {
        // Keyboard forward (else back, if a wall is ahead) then right (else left) for 30 ticks each: the hero moves
        // along the camera's forward / right at walking speed and no script controller holds him afterwards.
        public static void AssertKeysWalk(PlaySession s, ScriptWorld scripts, string when)
        {
            Assert.False(scripts.InputLocked(), "input locked " + when);
            Assert.False(s.Hero.Params.NoClip, "NoClip " + when);
            // The camera behind the hero first (numpad 2): arrivals leave it 36 degrees off the hero's front, as the
            // original, and the turn toward the camera would bend the first steps.
            s.Camera.Yaw = s.Camera.GoalYaw = PlaySession.YawBehind(s.Hero.Heading);
            foreach (int axis in new[] { 0, 1 })
            {
                string name = axis == 0 ? "forward" : "right";
                float best = 0, cos = 0;
                foreach (int sign in new[] { 1, -1 })
                {
                    s.GroundClick.Cancel();
                    float x0 = s.Hero.X, y0 = s.Hero.Y;
                    float c = (float)Math.Cos(s.Camera.Yaw), sn = (float)Math.Sin(s.Camera.Yaw);
                    float wx = (axis == 0 ? -sn : c) * sign, wy = (axis == 0 ? -c : -sn) * sign;
                    for (int i = 0; i < 30; i++)
                    {
                        MoveInput m = new MoveInput();
                        if (axis == 0) m.Forward = sign; else m.Right = sign;
                        s.Tick(m, new CameraInput());
                    }
                    float dx = s.Hero.X - x0, dy = s.Hero.Y - y0;
                    best = (float)Math.Sqrt(dx * dx + dy * dy);
                    cos = best > 0 ? (dx * wx + dy * wy) / best : 0;
                    Assert.False(scripts.Hero != null && scripts.Hero.Busy(), "a script controller still drives the hero " + when);
                    if (best > 60)
                        break;
                }
                Assert.True(best > 60, name + " moved only " + best + " " + when);
                Assert.True(cos > 0.8f, name + " went the wrong way (cos " + cos + ") " + when);
            }
        }

        // A click on open ground beside the hero sets a waypoint.
        public static void AssertClickWalks(PlaySession s, ScriptWorld scripts, string when)
        {
            Assert.False(scripts.WorldClicksLocked(), "world clicks locked " + when);
            bool set = false;
            for (int a = 0; a < 16 && !set; a++)
            {
                float ang = a * (float)Math.PI / 8;
                set = s.GroundClick.Set(s, s.Hero.X + 300 * (float)Math.Cos(ang), s.Hero.Y + 300 * (float)Math.Sin(ang), false);
            }
            Assert.True(set, "no waypoint from a ground click " + when);
            Assert.True(s.GroundClick.Active);
            s.GroundClick.Cancel();
        }

        static void Reload(PlaySession s, ScriptWorld scripts, string level)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            Soulbringer.World.WorldState w = Soulbringer.World.WorldState.NewGame(fs);
            w.Level = level;
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            for (int i = 0; i < 20; i++)
            {
                PersonControlTests.Settle(s, scripts);   // the loaded level's entry vignettes
                PersonControlTests.Play(s, scripts, 5);
                if (!scripts.Engine.Busy())
                    break;
            }
        }

        [GameDataFact]
        public void FestivalReachesFaithHexAndClearsItsControlFlag()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("faith", out scripts, "gt_FESTIVAL_PREP");
            scripts.Engine.LoadFile("common.s");
            scripts.Engine.LoadFile("hexstns.s");
            scripts.Engine.RunBlock(scripts.Engine.FindVig("InitHexStones"));
            for (int i = 0; i < 30000 && s.PendingLevel == null; i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.Contains("vig: FestivalOfLights (faith.s)", scripts.Engine.Log);
            Assert.Equal("newhex", s.PendingLevel);
            Assert.Equal(0, s.World.Flags.Get("gg_JUST_AFTER_FEST"));
            Assert.True(scripts.PlayerControl);
            Assert.Contains("vig: ReachedFaithHex (hexstns.s)", scripts.Engine.Log);
            s.EnterLevel(LevelLoader.Load((GameFileSystem)s.Files, s.PendingLevel),
                LevelObjects.Load((GameFileSystem)s.Files, s.PendingLevel, null), s.PendingPoint);
            for (int i = 0; i < 12000; i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.True(s.World.Flags.Has("ce_MALKUTH"));
            s.World.Flags.Set("gt_PLACED_CRUCIBUS_IN_HEX", 1);
            scripts.Engine.RunBlock(scripts.Engine.FindVig("CrucibusPowerUp"));
            PersonControlTests.Play(s, scripts, 100);
            Assert.True(scripts.PlayerControl);
            AssertClickWalks(s, scripts, "after the festival and CrucibusPowerUp");
        }

        [GameDataFact]
        public void DefaultHexSpawnCanWalk()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("newhex", out scripts, "mj_BEEN_TO_HEX", "ce_MALKUTH", "gt_PLACED_MALKUTH_IN_HEX");
            PersonControlTests.Settle(s, scripts);
            Assert.True(s.Collision.Overlaps(13056, 23552, 50));
            Assert.False(s.Collision.Overlaps(s.Hero.X, s.Hero.Y, s.Hero.Params.Radius));
            Assert.Equal(13312, s.Hero.X);
            Assert.Equal(23936, s.Hero.Y);
            AssertKeysWalk(s, scripts, "at the default hex arrival");
        }

        // market1.s PubIntro played through (no skip), then the keys and a click; again after loading another game.
        [GameDataFact]
        public void ControlsWorkAfterPubIntroAndAfterALoad()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("market1", out scripts);
            PersonControlTests.Play(s, scripts, 30);
            Assert.True(scripts.Engine.Busy());
            for (int i = 0; i < 20000 && scripts.Engine.Busy(); i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.Contains("vig: PubIntro (market1.s)", scripts.Engine.Log);
            PersonControlTests.Play(s, scripts, 5);
            AssertKeysWalk(s, scripts, "after PubIntro");
            AssertClickWalks(s, scripts, "after PubIntro");
            Reload(s, scripts, "eriv");
            AssertKeysWalk(s, scripts, "after a load");
            AssertClickWalks(s, scripts, "after a load");
        }

        // newhex: once Crucibus is placed (the Anvil of Horath given to Malkuth), common.s CrucibusPowerUp runs every
        // game minute and, with gg_JUST_AFTER_FEST still set, turns PlayerControl Off. The keys keep working (only
        // world clicks are off, as in the original); a loaded game has world clicks back.
        [GameDataFact]
        public void PlayerControlOffBlocksClicksNotKeysAndALoadClearsIt()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("newhex", out scripts, "gt_PLACED_CRUCIBUS_IN_HEX", "gg_JUST_AFTER_FEST");
            PersonControlTests.Settle(s, scripts);
            PointRecord smithy = s.FindPoint("pCRUCIBUS_IN_SMITHY");
            s.Teleport(smithy.X + 200, smithy.Y, 0);   // open floor for this controller scenario
            PersonControlTests.Play(s, scripts, 5);
            PersonControlTests.Settle(s, scripts);
            if (scripts.Engine.Blocks.Find(b => b.Name == "CrucibusPowerUp") == null)
                scripts.Engine.LoadFile("common.s");   // loaded by eriv's setup.s in a real game
            ScriptBlock power = scripts.Engine.Blocks.Find(b => b.Name == "CrucibusPowerUp");
            Assert.NotNull(power);
            scripts.Engine.RunBlock(power);
            for (int i = 0; i < 100 && scripts.Engine.Busy(); i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.False(scripts.PlayerControl, "CrucibusPowerUp: PlayerControl Off");
            Assert.True(scripts.WorldClicksLocked());
            Assert.False(s.GroundClick.Set(s, s.Hero.X + 300, s.Hero.Y, false), "PlayerControl Off blocks world clicks");
            AssertKeysWalk(s, scripts, "with PlayerControl Off");
            Reload(s, scripts, "market1");
            Assert.True(scripts.PlayerControl);
            AssertKeysWalk(s, scripts, "after a load");
            AssertClickWalks(s, scripts, "after a load");
        }

        // A vignette left running when another game is loaded does not keep the input locked in the loaded game.
        [GameDataFact]
        public void ALoadDropsAVignetteStillRunning()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("market1", out scripts);
            PersonControlTests.Play(s, scripts, 30);
            Assert.True(scripts.Engine.Busy(), "PubIntro running");
            Reload(s, scripts, "eriv");
            Assert.False(scripts.Engine.Busy());
            AssertKeysWalk(s, scripts, "after loading during a vignette");
            AssertClickWalks(s, scripts, "after loading during a vignette");
        }

        // The two reported scenes leave a never-ending follow controller on the hero: PubIntro's
        // `LookAtTurnFollow P LAEN` (market1.s) and TalkToMalkuth's `AddControl P LookAtTurnFollow HEX_KEEPER`
        // (newhex.s, giving Malkuth the Anvil of Horath). Outside the vignette a key press or a ground click takes
        // the hero back (its turn task used to override every key and the camera-relative yaw).
        [GameDataFact]
        public void LeftoverFollowControllerYieldsToTheKeys()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("market1", out scripts, "f_PLAYED_INTRO_PUB_VIG");
            PersonControlTests.Settle(s, scripts);
            scripts.Engine.ExecuteNow("LookAtTurnFollow P WILL");
            PersonControlTests.Play(s, scripts, 5);
            Assert.True(scripts.Hero.Busy(), "the follow controller holds the hero");
            Assert.False(scripts.InputLocked());
            AssertKeysWalk(s, scripts, "after LookAtTurnFollow P");
            AssertClickWalks(s, scripts, "after LookAtTurnFollow P");
        }

        [GameDataFact]
        public void LeftoverAddControlFollowYieldsToAClick()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("newhex", out scripts, "gt_PLACED_MALKUTH_IN_HEX", "mj_BEEN_TO_HEX");
            PersonControlTests.Settle(s, scripts);
            PointRecord smithy = s.FindPoint("pCRUCIBUS_IN_SMITHY");
            s.Teleport(smithy.X + 200, smithy.Y, 0);
            PersonControlTests.Play(s, scripts, 5);
            PersonControlTests.Settle(s, scripts);
            scripts.Engine.ExecuteNow("AddControl P LookAtTurnFollow HEX_KEEPER");
            PersonControlTests.Play(s, scripts, 5);
            Assert.True(scripts.Hero.Busy(), "the follow controller holds the hero");
            // a click alone (no keys): the waypoint walk wins
            float x0 = s.Hero.X, y0 = s.Hero.Y;
            AssertClickWalks(s, scripts, "with AddControl P LookAtTurnFollow");
            bool set = false;
            for (int a = 0; a < 16 && !set; a++)
            {
                float ang = a * (float)Math.PI / 8;
                set = s.GroundClick.Set(s, s.Hero.X + 400 * (float)Math.Cos(ang), s.Hero.Y + 400 * (float)Math.Sin(ang), false);
            }
            float tx = s.GroundClick.X, ty = s.GroundClick.Y;
            float before = (float)Math.Sqrt((tx - x0) * (tx - x0) + (ty - y0) * (ty - y0));
            for (int i = 0; i < 20; i++)
                s.Tick(new MoveInput(), new CameraInput());
            float after = (float)Math.Sqrt((tx - s.Hero.X) * (tx - s.Hero.X) + (ty - s.Hero.Y) * (ty - s.Hero.Y));
            Assert.True(after < before - 60, "the click walk heads for the waypoint: " + before + " -> " + after);
            Assert.False(scripts.Hero.Busy());
            AssertKeysWalk(s, scripts, "after the click walk");
        }
    }
}
