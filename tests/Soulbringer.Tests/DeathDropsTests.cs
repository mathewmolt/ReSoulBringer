// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using Soulbringer.Atmosphere;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // The red drops when the game is lost: ui_death_screen_update (0x456650).
    public class DeathDropsTests
    {
        [Fact]
        public void TheyRunDownInAboutTheOriginalsTimeAndStay()
        {
            for (uint seed = 1; seed <= 20; seed++)
            {
                DeathDrops d = new DeathDrops();
                d.Start(new CrtRandom(seed));
                Assert.InRange(d.Rate.Min(), 1.0f, 8.0f);
                Assert.InRange(d.Rate.Max(), 9.0f, 14.0f);
                int frames = 0;
                while (d.Level.Any(x => x < 1) && frames < 3600)
                {
                    d.Tick(1 / 60.0f / 0.03f);
                    frames++;
                }
                Assert.InRange(frames / 60.0, 1.2, 4.5);        // the original: about 2.1 s
                d.Tick(1000);
                Assert.True(d.Shown && d.Level.All(x => x == 1));
            }
        }

        [Fact]
        public void TheColumnsFillThePicture()
        {
            DeathDrops d = new DeathDrops();
            d.Start(new CrtRandom(1));
            Array.Fill(d.Level, 1.0f);
            foreach (int[] size in new[] { new[] { 640, 480 }, new[] { 1920, 1080 }, new[] { 1366, 768 } })
            {
                foreach (bool letterbox in new[] { false, true })
                {
                    int end = 0, bar = letterbox ? size[1] / 8 : 0;
                    for (int i = 0; i < DeathDrops.Columns; i++)
                    {
                        int x0, x1, top, bottom;
                        d.Column(i, size[0], size[1], letterbox, out x0, out x1, out top, out bottom);
                        Assert.Equal(end, x0);
                        end = x1;
                        Assert.Equal(bar, top);
                        Assert.Equal(size[1] - bar, bottom);
                    }
                    Assert.Equal(size[0], end);
                }
            }
        }
    }
}
