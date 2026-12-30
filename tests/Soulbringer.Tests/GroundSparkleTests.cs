// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Items;
using Xunit;

namespace Soulbringer.Tests
{
    // Ground-item twinkle (docs/mechanics/world-items.md "Ground-item twinkle").
    public class GroundSparkleTests
    {
        static Item At(int x, int y, int h)
        {
            Item it = new Item();
            it.X = x;
            it.Y = y;
            it.Height = h;
            return it;
        }

        // Ticks between the twinkle spawns of one item over a long run.
        static List<double> SpawnTimes(GroundSparkles g, List<Item> items, Item watch, double seconds)
        {
            List<double> times = new List<double>();
            int ticks = (int)(seconds / GroundSparkles.TickSeconds);
            for (int t = 0; t < ticks; t++)
            {
                int before = g.Active.Count;
                g.Update(1, items);
                foreach (Sparkle s in g.Active)
                {
                    if (s.Age == 0 && s.X >= watch.X - 8 && s.X <= watch.X + 8 && s.Y >= watch.Y - 8 && s.Y <= watch.Y + 8)
                        times.Add((t + 1) * GroundSparkles.TickSeconds);
                }
            }
            return times;
        }

        [Fact]
        public void EachItemTwinklesEvery8To16Seconds()
        {
            GroundSparkles g = new GroundSparkles(7);
            Item a = At(1000, 1000, 50);
            List<Item> items = new List<Item> { a };
            List<double> times = SpawnTimes(g, items, a, 600);
            Assert.True(times.Count >= 600 / 16 - 1 && times.Count <= 600 / 8 + 1, "count " + times.Count);
            Assert.True(times[0] <= 16.0 + 1e-6);
            for (int i = 1; i < times.Count; i++)
            {
                double gap = times[i] - times[i - 1];
                Assert.InRange(gap, 8.0 - 0.031, 16.0 + 0.031);
            }
        }

        [Fact]
        public void ItemsDoNotBlinkInStep()
        {
            GroundSparkles g = new GroundSparkles(3);
            Item a = At(1000, 1000, 0), b = At(5000, 5000, 0);
            List<Item> items = new List<Item> { a, b };
            List<double> ta = new List<double>(), tb = new List<double>();
            for (int t = 0; t < 4000; t++)
            {
                g.Update(1, items);
                foreach (Sparkle s in g.Active)
                    if (s.Age == 0)
                        (s.X < 3000 ? ta : tb).Add(t);
            }
            Assert.NotEqual(ta, tb);
        }

        [Fact]
        public void SparkleLooksLikeTheOriginal()
        {
            GroundSparkles g = new GroundSparkles(1);
            Item a = At(1000, 2000, 300);
            List<Item> items = new List<Item> { a };
            while (g.Active.Count == 0)
                g.Update(1, items);
            Sparkle s = g.Active[0];
            Assert.InRange(s.X, 992, 1008);
            Assert.InRange(s.Y, 1992, 2008);
            Assert.InRange(s.Height, 300, 307);
            Assert.InRange(s.Variant, 0, 2);
            // 7 frames at 0.2 per tick: gone after 35 ticks.
            int life = 0;
            while (g.Active.Count > 0)
            {
                g.Update(1, items);
                life++;
            }
            Assert.Equal(35, life);
            int u0, v0, u1, v1;
            GroundSparkles.FrameUv(2, 6, out u0, out v0, out u1, out v1);
            Assert.Equal(96, u0);
            Assert.Equal(96, v0);
            Assert.Equal(112, u1);
            Assert.Equal(112, v1);
        }

        [Fact]
        public void ItemsNoLongerOnTheGroundStop()
        {
            GroundSparkles g = new GroundSparkles(1);
            Item a = At(0, 0, 0);
            List<Item> none = new List<Item>();
            g.Update(1, new List<Item> { a });
            for (int t = 0; t < 2000; t++)
                g.Update(1, none);
            Assert.Empty(g.Active);
        }

        // NF-045 (docs/new-features.md): Spot Item. Every item has a star all the time for ten seconds, wherever it lies.
        [Fact]
        public void SpottedItemsSparkleWithoutAPauseForTenSeconds()
        {
            GroundSparkles g = new GroundSparkles(5);
            List<Item> items = new List<Item>();
            for (int i = 0; i < 200; i++)
                items.Add(At(1000 + 100 * i, 1000, 50));
            g.Update(1, items);
            g.Spot();
            HashSet<int> firstFrames = new HashSet<int>();
            int ticks = 0;
            while (g.Spotting)
            {
                g.UpdateItems(1, items);
                Dictionary<Item, int> stars = new Dictionary<Item, int>();
                foreach (Sparkle s in g.Active)
                    if (s.SpottedItem != null)
                    {
                        int n;
                        stars.TryGetValue(s.SpottedItem, out n);
                        stars[s.SpottedItem] = n + 1;
                        Assert.InRange(s.X, s.SpottedItem.X - 8, s.SpottedItem.X + 8);
                        if (ticks == 0)
                            firstFrames.Add((int)s.Age);
                    }
                Assert.Equal(items.Count, stars.Count);
                foreach (int n in stars.Values)
                    Assert.Equal(1, n);
                g.Advance(1);
                ticks++;
            }
            Assert.InRange(ticks * GroundSparkles.TickSeconds, 9.97, 10.03);
            Assert.Equal(GroundSparkles.Frames, firstFrames.Count);   // not in step

            // The running cycles end (35 ticks) and the usual twinkles take over, 8..16 s apart.
            int marked = 0;
            for (int t = 0; t < 36; t++)
                g.Update(1, items);
            foreach (Sparkle s in g.Active)
                if (s.SpottedItem != null)
                    marked++;
            Assert.Equal(0, marked);
            Assert.InRange(g.Active.Count, 0, 40);
        }

        [Fact]
        public void AnItemThatComesIntoViewIsSpottedAndOneThatIsTakenIsNot()
        {
            GroundSparkles g = new GroundSparkles(5);
            Item a = At(1000, 1000, 50), b = At(3000, 1000, 50);
            g.Spot();
            g.UpdateItems(1, new List<Item> { a });
            Assert.Same(a, Assert.Single(g.Active).SpottedItem);
            for (int t = 0; t < 40; t++)
            {
                g.Advance(1);
                g.UpdateItems(1, new List<Item> { b });
            }
            Assert.Same(b, Assert.Single(g.Active).SpottedItem);
        }
    }
}
