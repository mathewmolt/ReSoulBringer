// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Atmosphere;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Distance fade and snow (docs/mechanics/atmosphere.md).
    public class AtmosphereTests
    {
        class Flat : IGroundHeight
        {
            public float GroundHeight(float x, float y) { return 0; }
        }

        [Fact]
        public void DefaultRadiiFromRangeElevenCells()
        {
            DistanceFade f = new DistanceFade();
            Assert.Equal(2048.0f, f.Inner.Current);
            Assert.Equal(2560.0f, f.Outer.Current);
            f.SetRange(16);
            Assert.Equal(3328.0f, f.Inner.Current);
            Assert.Equal(3840.0f, f.Outer.Current);
            Assert.Equal(11, f.PreviousRangeCells);
        }

        [Fact]
        public void FadeShadeIsLinearToBlackBetweenRadii()
        {
            DistanceFade f = new DistanceFade();
            f.Update(0, 1000, 1000);
            Assert.Equal(20, f.FadeShade(20, 1000 + 2000, 1000));
            Assert.Equal(-128, f.FadeShade(20, 1000 + 2600, 1000));
            // halfway: 0 - round(0.5 * 128) = -64
            Assert.Equal(-64, f.FadeShade(0, 1000 + 2304, 1000));
            Assert.Equal(0.5f, f.Factor(1000, 1000 + 2304), 3);
            Assert.True(f.Beyond(1000 + 3000, 1000, 100));
            Assert.False(f.Beyond(1000 + 2600, 1000, 100));
        }

        [Fact]
        public void LightRadiusCueIsLinearOverDuration()
        {
            DistanceFade f = new DistanceFade();
            f.CueInner(1024, 2);   // 2 x 33 ticks
            for (int i = 0; i < 33; i++)
                f.Update(1, 0, 0);
            Assert.Equal(1536.0f, f.Inner.Current, 0);
            for (int i = 0; i < 40; i++)
                f.Update(1, 0, 0);
            Assert.Equal(1024.0f, f.Inner.Current);
        }

        [Fact]
        public void SnowSpawnsAboveLookAtFallsAndLands()
        {
            Weather w = new Weather();
            w.UpdateWeather();
            w.CueSnow(3, 0);   // density 1.0: 1.21 flakes per tick at range 11
            MapWindow win = MapWindow.Around(5000, 5000, 11, 64, 64);
            Flat g = new Flat();
            for (int i = 0; i < 100; i++)
                w.Update(1, 5000, 5000, 100, 0, win, g);
            Assert.InRange(w.Flakes.Count, 115, 125);
            foreach (SnowFlake s in w.Flakes)
            {
                Assert.InRange(s.X, win.MinX * 256, win.MaxX * 256);   // spawned in B +- 2816, wrapped into the window
                Assert.InRange(s.Z, 100 + 1500 - 500, 100 + 1500);
                Assert.InRange(s.Size, 10, 19);
            }
            // Region 1 has no weather: the flakes stand still and are hidden (0x4dfc10 / 0x4def90 skip +0x40 = 0xff).
            // The first update still runs the pool with the previous frame's byte.
            w.Update(1, 5000, 5000, 100, 1, win, g);
            int count = w.Flakes.Count;
            float z = w.Flakes[0].Z;
            for (int i = 0; i < 400; i++)
                w.Update(1, 5000, 5000, 100, 1, win, g);
            Assert.Equal(0, w.Enable);
            Assert.Equal(count, w.Flakes.Count);
            Assert.Equal(z, w.Flakes[0].Z);
            w.CueSnow(0, 0);
            for (int i = 0; i < 400; i++)
                w.Update(1, 5000, 5000, 100, 0, win, g);   // back outside, snow stopped: they fall and land
            Assert.Empty(w.Flakes);
        }

        [Fact]
        public void WindAngleNinetyBlowsEast()
        {
            Weather w = new Weather();
            w.CueWind(2, 90, 0);
            w.UpdateWeather();
            w.Update(1, 0, 0, 0, 0, MapWindow.Around(0, 0, 11, 64, 64), new Flat());
            Assert.Equal(10.0f, w.WindX.Current, 3);
            Assert.Equal(0.0f, w.WindY.Current, 3);
        }

        [Fact]
        public void SplatCornersDoNotStretchUpWalls()
        {
            SnowSplat s = new SnowSplat { X0 = 0, Y0 = 0, X1 = 30, Y1 = 30, Z = 100 };
            Assert.Equal(115.0f, s.CornerHeight(600.0f));   // wall top 500 above: clamped to half-width
            Assert.Equal(85.0f, s.CornerHeight(-400.0f));
            Assert.Equal(104.0f, s.CornerHeight(104.0f));   // gentle terrain follows the ground
        }
    }
}
