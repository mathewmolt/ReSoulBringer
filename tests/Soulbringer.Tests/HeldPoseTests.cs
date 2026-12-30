// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class HeldPoseTests
    {
        [GameDataFact]
        public void CapturesHoldAndStandFromTheirHeldPose()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            LimbSkeleton skeleton = LimbSkeleton.Parse(fs.ReadAllText("mcap/male/SET.TY8"));
            // vigmcap.dat: Andrus kneeling, chair sitting, and Alice crouching.
            string[][] sequences = {
                new string[] { "MV5c1", "MV5h1" },
                new string[] { "RNMEbw1", "RNMEbw11" },
                new string[] { "MALa1", "MALa2" }
            };
            foreach (string[] sequence in sequences)
            {
                HeroAnimator anim = new HeroAnimator(lib);
                ScriptActor actor = new ScriptActor { Anim = anim, Mover = new PlayerMover() };
                float[] bind = new float[105];
                AnimationPlayer.SampleRaw(anim.Player.Current, anim.Player.Time, bind);
                foreach (string name in sequence)
                {
                    ClipRef clip = lib.Special(name);
                    Assert.NotNull(clip);
                    float[] previous = new float[105];
                    anim.Player.SamplePose(previous);
                    float turn = anim.Player.Current.Heading(anim.Player.Frame());
                    actor.PlayCapture(clip);
                    float[] first = new float[105];
                    AnimationPlayer.SampleRaw(clip, 0, first);
                    // The correction must come from the held pose, with its heading applied
                    // once. Returning to idle here feeds a standing pelvis into the rise.
                    for (int point = 0; point < 29; point++)
                    {
                        float px = previous[point * 3];
                        float z = previous[point * 3 + 2];
                        Assert.Equal(px * (float)Math.Cos(turn) - z * (float)Math.Sin(turn)
                            - first[point * 3], anim.Player.Blend.Offset[point * 3], 4);
                        Assert.Equal(previous[point * 3 + 1] - first[point * 3 + 1],
                            anim.Player.Blend.Offset[point * 3 + 1], 4);
                        Assert.Equal(px * (float)Math.Sin(turn) + z * (float)Math.Cos(turn)
                            - first[point * 3 + 2], anim.Player.Blend.Offset[point * 3 + 2], 4);
                    }
                    for (int tick = 0; tick < clip.FrameCount + 2; tick++)
                    {
                        actor.Drive(1 / 60f);
                        anim.Tick(1 / 60f, actor.Mover);
                        float[] pose = new float[105];
                        anim.Player.SamplePose(pose);
                        foreach (Limb limb in skeleton.Limbs)
                        {
                            if (limb.EndA >= 29 || limb.EndB >= 29) continue; // weapon markers
                            float length = Length(bind, limb.EndA, limb.EndB);
                            float ratio = Length(pose, limb.EndA, limb.EndB) / length;
                            // The shipped point tracks vary in length; reject elongation beyond
                            // 25% of the standing reference, including every stand-up tick.
                            Assert.True(ratio <= 1.25f,
                                name + " tick " + tick + " limb " + limb.Name + " ratio " + ratio);
                        }
                    }
                    Assert.Equal(ScriptTask.None, actor.Task);
                    Assert.Same(clip, anim.Player.Current);
                    Assert.True(anim.Player.Ended);
                    Assert.Equal(clip.FrameCount - 1, anim.Player.Time);
                    float[] held = new float[105];
                    anim.Player.SamplePose(held);
                    float x = actor.Mover.X, y = actor.Mover.Y;
                    for (int tick = 0; tick < 300; tick++)
                    {
                        actor.Drive(1 / 60f);
                        anim.Tick(1 / 60f, actor.Mover);
                    }
                    float[] later = new float[105];
                    anim.Player.SamplePose(later);
                    Assert.Equal(held, later);
                    Assert.Equal(x, actor.Mover.X);
                    Assert.Equal(y, actor.Mover.Y);
                }
            }
        }

        [GameDataFact]
        public void SleepingCaptureHoldsUntilWakeIsRequested()
        {
            MotionLibrary lib = new MotionLibrary(GameFileSystem.FromEnvironment(), "male");
            HeroAnimator anim = new HeroAnimator(lib);
            ScriptActor actor = new ScriptActor { Anim = anim, Mover = new PlayerMover() };
            ClipRef sleep = lib.Special("MHRd1");
            actor.PlayCapture(sleep);
            for (int tick = 0; tick < sleep.FrameCount + 300; tick++)
            {
                actor.Drive(1 / 60f);
                anim.Tick(1 / 60f, actor.Mover);
            }
            Assert.Equal(ScriptTask.None, actor.Task);
            Assert.Same(sleep, anim.Player.Current);
            Assert.True(anim.Player.Ended);
            Assert.Equal(sleep.FrameCount - 1, anim.Player.Time);
            ClipRef wake = lib.Special("MHRd2");
            actor.PlayCapture(wake);
            Assert.Same(wake, anim.Player.Current);
            Assert.Equal(0, anim.Player.Time);
            Assert.False(anim.Player.Ended);
        }

        [GameDataFact]
        public void FastForwardHoldsTheCaptureEndPose()
        {
            MotionLibrary lib = new MotionLibrary(GameFileSystem.FromEnvironment(), "male");
            HeroAnimator anim = new HeroAnimator(lib);
            ScriptActor actor = new ScriptActor { Anim = anim, Mover = new PlayerMover() };
            ClipRef clip = lib.Special("M7Kb1");
            actor.PlayCapture(clip);
            anim.Tick(1 / 60f, actor.Mover);
            actor.Finish();
            Assert.Equal(ScriptTask.None, actor.Task);
            Assert.Same(clip, anim.Player.Current);
            Assert.Equal(clip.FrameCount - 1, anim.Player.Time);
            Assert.True(anim.Player.Ended);
            Assert.Null(anim.RootMotionClip);
        }

        [GameDataFact]
        public void LoadedCorpsesHaveTheTerminalDeathPoseBeforeAnyTick()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            WorldState world = WorldState.NewGame(fs);
            world.Level = "eriv";
            string[] names = { "ER_BRIG_2", "ER_SPIDER_2" };
            foreach (string name in names)
            {
                SavedPerson person = world.Persons.Get("eriv", name);
                person.HasPosition = true;
                person.X = 11090;
                person.Y = 10675;
                person.Hp = 0;
                person.HpMax = 100;
            }
            s.LoadWorld(world);
            s.EnterPendingLevel(fs);
            foreach (string name in names)
            {
                Soulbringer.Combat.Fighter corpse = s.Combat.Find(name);
                Assert.NotNull(corpse);
                Assert.True(corpse.Dead);
                AnimationPlayer player = corpse.Anim.Player;
                Assert.True(player.Ended);
                Assert.Equal(player.Current.FrameCount - 1, player.Time);
                Assert.False(player.Blend.Active);
                float[] expected = new float[player.Current.Clip.PointCount * 3];
                float[] actual = new float[expected.Length];
                AnimationPlayer.SampleRaw(player.Current, player.Time, expected);
                player.SamplePose(actual);
                // Humanoids have weapon marker adjustment; compare body joints only.
                for (int i = 0; i < Math.Min(actual.Length, 29 * 3); i++)
                    Assert.Equal(expected[i], actual[i]);
                corpse.Anim.Tick(1 / 60f, corpse.Mover);
                Assert.Equal(player.Current.FrameCount - 1, player.Time);
            }
        }

        static float Length(float[] points, int a, int b)
        {
            float x = points[a * 3] - points[b * 3];
            float y = points[a * 3 + 1] - points[b * 3 + 1];
            float z = points[a * 3 + 2] - points[b * 3 + 2];
            return (float)Math.Sqrt(x * x + y * y + z * z);
        }
    }
}
