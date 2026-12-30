// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // A person whose mover flips between walking and turning in place every few ticks restarts the gait and the
    // stop clip each time (HeroAnimator.TickGait). Each restart used to carry the old transition offset at its weight
    // now, about 1 for a leg whose foot has not lifted, so the offsets grew without bound and a leg card was drawn
    // several times the person's height (thard townspeople, playtest 2026-12-06). AnimationPlayer.Play caps the
    // carried offset at what the original's clip-end transitions can reach (AnimationPlayer.CarryCap).
    public class LimbStretchTests
    {
        readonly ITestOutputHelper output;
        public LimbStretchTests(ITestOutputHelper output) { this.output = output; }

        const int Body = 29;   // humanoid points below the weapon points

        // Longest each body limb gets in the clips a walking / stopping person plays, unblended.
        static Dictionary<int, float> LongestRaw(MotionLibrary lib, LimbSkeleton sk)
        {
            Dictionary<int, float> longest = new Dictionary<int, float>();
            ClipRef[] clips =
            {
                lib.Resolve("norm", "walkr", false), lib.Resolve("norm", "walkr", true),
                lib.Resolve("norm", "stopl", false), lib.Resolve("norm", "stopr", false), lib.Resolve("norm", "stopr", true),
            };
            float[] p = new float[MotionLibrary.HumanoidPoints * 3];
            foreach (ClipRef c in clips)
            {
                for (int f = 0; f < c.FrameCount; f++)
                {
                    AnimationPlayer.SampleRaw(c, f, p);
                    for (int i = 0; i < sk.Limbs.Count; i++)
                    {
                        Limb l = sk.Limbs[i];
                        if (l.EndA >= Body || l.EndB >= Body)
                            continue;
                        float len = Dist(p, l.EndA, l.EndB);
                        float had;
                        if (!longest.TryGetValue(i, out had) || len > had)
                            longest[i] = len;
                    }
                }
            }
            return longest;
        }

        // Worst ratio of a posed body limb to its longest raw length over `seconds` of a mover that walks for
        // `period` ticks, turns in place for `period` ticks, and so on.
        static float WorstStretch(MotionLibrary lib, LimbSkeleton sk, Dictionary<int, float> longest, int period, float seconds,
                                  out float worstOffset)
        {
            HeroAnimator a = new HeroAnimator(lib);
            PlayerMover m = new PlayerMover();
            float[] o = new float[MotionLibrary.HumanoidPoints * 3];
            float worst = 0;
            worstOffset = 0;
            int ticks = (int)(seconds * 60);
            for (int t = 0; t < ticks; t++)
            {
                bool walk = (t / period) % 2 == 0;
                m.State = walk ? MoveState.Walk : MoveState.TurnInPlace;
                m.Speed = walk ? 50 : 0;
                a.Tick(1 / 60f, m);
                a.Player.SamplePose(o);
                foreach (KeyValuePair<int, float> e in longest)
                {
                    Limb l = sk.Limbs[e.Key];
                    worst = Math.Max(worst, Dist(o, l.EndA, l.EndB) / e.Value);
                }
                if (a.Player.Blend.Active)
                    for (int i = 0; i < Body; i++)
                        worstOffset = Math.Max(worstOffset, a.Player.Blend.Length[i]);
            }
            return worst;
        }

        [GameDataFact]
        public void StuckTurnKeepsLimbsBounded()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            LimbSkeleton sk = LimbSkeleton.Parse(fs.ReadAllText("mcap/male/SET.TY8"));
            Dictionary<int, float> longest = LongestRaw(lib, sk);
            Assert.NotEmpty(longest);
            foreach (int period in new int[] { 1, 2, 3, 5, 8, 15, 30, 60, 120 })
            {
                float off10, off60;
                float s10 = WorstStretch(lib, sk, longest, period, 10, out off10);
                float s60 = WorstStretch(lib, sk, longest, period, 60, out off60);
                output.WriteLine("period " + period + ": stretch 10 s " + s10 + ", 60 s " + s60 + "; offset 10 s " + off10 + ", 60 s " + off60);
                // Nothing grows after the first 10 s, and no limb is drawn much past the ~1.5 x that an ordinary single
                // walk -> stop transition already reaches (period 120; the knee's weight runs ahead of the ankle's, A6).
                // Before the cap: 6-9 x after 10 s, 20-23 x after 60 s for periods 1..8.
                Assert.True(s60 < 2.25f, "period " + period + ": a limb is drawn " + s60 + " x its longest clip length");
                Assert.True(s60 <= s10 + 0.01f, "period " + period + ": the limbs kept stretching (" + s10 + " -> " + s60 + ")");
                Assert.True(off60 <= off10 + 1.0f, "period " + period + ": the transition offset kept growing (" + off10 + " -> " + off60 + ")");
            }
        }

        // The hero's ordinary stop: idle, walk half a second, stop. The walk is still in its transition from the idle
        // pose when the stop clip starts, so the cap is consulted, but it does not bind: the stop's offset is the
        // whole jump from the blended walk pose (turned into the stop clip's frame) to the stop's first frame.
        [GameDataFact]
        public void OrdinaryStopKeepsItsWholeOffset()
        {
            IFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            HeroAnimator a = new HeroAnimator(lib);
            PlayerMover m = new PlayerMover();
            for (int t = 0; t < 35; t++)
            {
                m.State = t < 5 ? MoveState.Idle : MoveState.Walk;
                m.Speed = t < 5 ? 0 : 273;
                a.Tick(1 / 60f, m);
            }
            Assert.True(a.Player.Blend.Active);
            float[] old = new float[MotionLibrary.HumanoidPoints * 3], first = new float[MotionLibrary.HumanoidPoints * 3];
            a.Player.SamplePose(old);
            float turn = a.Player.Current.Heading(Math.Min((int)a.Player.Time, a.Player.Current.FrameCount - 1));
            float s = (float)Math.Sin(turn), c = (float)Math.Cos(turn);
            ClipRef stop = lib.Resolve("norm", "stopr", false);
            AnimationPlayer.SampleRaw(stop, 0, first);
            a.Player.Play(stop, TransitionBlend.WalkLead);
            for (int i = 0; i < Body; i++)
            {
                float x = old[i * 3], z = old[i * 3 + 2];
                Assert.Equal(x * c - z * s - first[i * 3], a.Player.Blend.Offset[i * 3], 2);
                Assert.Equal(old[i * 3 + 1] - first[i * 3 + 1], a.Player.Blend.Offset[i * 3 + 1], 2);
                Assert.Equal(x * s + z * c - first[i * 3 + 2], a.Player.Blend.Offset[i * 3 + 2], 2);
            }
        }

        static float Dist(float[] p, int a, int b)
        {
            float x = p[b * 3] - p[a * 3], y = p[b * 3 + 1] - p[a * 3 + 1], z = p[b * 3 + 2] - p[a * 3 + 2];
            return (float)Math.Sqrt(x * x + y * y + z * z);
        }
    }
}
