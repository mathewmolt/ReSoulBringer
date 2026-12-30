// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Animation;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // TDCapture person clip point a b: the person stands where the clip's point b at frame a lands on the point,
    // facing the point's angle (ai 0x100595f0 / 0x10009360), not on the point itself (Allis's bell, eriv.s). The
    // original's sideways root correction reads the forward channel (PickMotion.CaptureOffset).
    public class TDCaptureStandTests
    {
        readonly ITestOutputHelper output;
        public TDCaptureStandTests(ITestOutputHelper output) { this.output = output; }

        [GameDataFact]
        public void BellRingerStandsBackFromTheBellAsInTheOriginal()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("eriv", out scripts);
            string[] w = { "TDCapture", "P", "cM_RING_BELL2", "pRING_BELL", "120", "9" };
            CaptureControl c = (CaptureControl)scripts.BuildControl(scripts.Actor("P"), w, 0);
            PointRecord p = s.FindPoint("pRING_BELL");
            Assert.NotNull(c.Walk);
            float px = p.X + p.W * 0.5f, py = p.Y + p.H * 0.5f;
            float dx = c.Walk.X - px, dy = c.Walk.Y - py;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            output.WriteLine("stand-off " + d + " at " + c.Walk.X + "," + c.Walk.Y + " heading " + p.Angle);
            Assert.InRange(d, 20, 200);
            Assert.Equal(p.Angle, c.Heading);
            // ai 0x100595f0 reads root channel 0 for both corrections (ai 0x1005965a / 0x1005966a push 0): the clip's
            // forward travel at frame 120 (26.2) replaces its sideways travel (2.3), so the right hand lands 23.8 units
            // to the side of the bell point, along the hero's right axis, not on it
            PickEntry e = new PickEntry();
            float h;
            ClipRef clip = scripts.CaptureClip("cM_RING_BELL2");
            PickMotion.PointAt(clip, 120, 9, out e.Forward, out e.Right, out h);
            float[] r = clip.Clip.Root;
            float shift = (r[360] - r[0]) - (r[362] - r[2]);
            Assert.InRange(shift, 23.5f, 24.1f);
            float sn = (float)Math.Sin(p.Angle), co = (float)Math.Cos(p.Angle);
            float hx = c.Walk.X + e.Forward * sn - e.Right * co, hy = c.Walk.Y + e.Forward * co + e.Right * sn;
            // the hero's right is (-cos, sin) of its heading: the hand is shift units short of the point along it
            Assert.InRange(hx - (px + shift * co), -0.5f, 0.5f);
            Assert.InRange(hy - (py - shift * sn), -0.5f, 0.5f);
            // the stand point itself: point - (sin, cos)(heading + angle) * distance from ai 0x100595f0's (v0', v2')
            float f2, r2;
            PickMotion.CaptureOffset(clip, 120, 9, out f2, out r2);
            Assert.Equal(e.Forward, f2);
            Assert.InRange(r2 - (e.Right + shift), -0.01f, 0.01f);
        }
    }
}
