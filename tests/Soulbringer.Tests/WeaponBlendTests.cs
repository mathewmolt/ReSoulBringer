// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;
using Soulbringer.Character;
using Xunit;
using Xunit.Abstractions;
namespace Soulbringer.Tests
{
    // The held weapon's frame (points 29 tip, 30 grip, 31 twist) never snaps at clip changes: the transition blend
    // (AnimationPlayer.Play) pins only the grip to the hand, so blade orientation eases like the rest of the arm.
    public class WeaponBlendTests
    {
        readonly ITestOutputHelper output;
        public WeaponBlendTests(ITestOutputHelper o) { output = o; }
        static float Ang(Vec3 a, Vec3 b) { float d = VecMath.Dot(a, b) / (VecMath.Length(a) * VecMath.Length(b) + 1e-9f); return (float)(Math.Acos(Math.Max(-1, Math.Min(1, d))) * 180 / Math.PI); }
        [GameDataFact]
        public void BladeDoesNotSnapAtTransitions()
        {
            foreach (string set in new[] { "comb1", "comb2" })
            {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            MotionLibrary lib = new MotionLibrary(fs, "male");
            HeroAnimator anim = new HeroAnimator(lib);
            PlayerMover m = new PlayerMover();
            string[] seq = set == "comb1" ? new[] { "draw", "idle", "walk", "stop", "walk", "stop", "a:DAHR1", "a:DALL1", "walk", "stop", "a:DATH1", "undraw" }
                                          : new[] { "draw", "idle", "walk", "stop", "walk", "stop", "a:AHR1", "a:ALR1", "walk", "stop", "undraw" };
            Vec3 pa = new Vec3(), pu = new Vec3(); bool have = false; float worst = 0; string where = ""; int tick = 0;
            foreach (string st in seq)
            {
                m.State = MoveState.Idle; m.Speed = 0; bool wait = false; float secs = 1.2f;
                if (st == "walk") { m.State = MoveState.Walk; m.Speed = m.Params.WalkSpeed; }
                else if (st == "draw") { anim.Stance = set; anim.PlayAction(lib.Resolve(set, "draw", false), -1, false); wait = true; }
                else if (st == "undraw") { anim.PlayAction(lib.Resolve(set, "undraw", false), -1, false); wait = true; }
                else if (st.StartsWith("a:")) { anim.PlayAction(lib.Resolve(set, st.Substring(2), false), -1, false); wait = true; }
                float t = 0;
                for (int g = 0; g < 2000; g++, tick++)
                {
                    if (wait ? !anim.Busy() : t >= secs) break;
                    anim.Tick(1 / 60f, m); t += 1 / 60f;
                    anim.Pose(0, 0, 0, null);
                    Vec3 ax = VecMath.Sub(anim.World[29], anim.World[30]);
                    Vec3 up = VecMath.RemoveComponent(VecMath.Sub(anim.World[31], anim.World[30]), VecMath.WithLength(ax, 1));
                    if (have) { float j = Math.Max(Ang(ax, pa), Ang(up, pu)); if (j > worst) { worst = j; where = st + " t=" + t.ToString("0.00") + " clip " + anim.Player.Current?.Name; } }
                    pa = ax; pu = up; have = true;
                }
            }
            output.WriteLine(set + " WORST per-tick blade turn " + worst.ToString("0.0") + " deg at " + where);
            Assert.InRange(worst, 0, 30);   // was 118 (walk start), 76 (attack start), 43 (stop); clip-internal swings reach ~25
            }
        }
    }
}
