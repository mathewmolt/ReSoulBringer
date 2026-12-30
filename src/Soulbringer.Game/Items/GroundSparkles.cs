// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Atmosphere;

namespace Soulbringer.Items
{
    // One running twinkle: a star billboard near a ground item.
    public class Sparkle
    {
        public float X, Y, Height;   // world units (map x, map y, height)
        public int Variant;          // row of the sprite strip (0..2)
        public double Age;           // frames shown so far; frame = (int)Age, done at GroundSparkles.Frames
        public Item SpottedItem;     // NF-045: the item this star keeps marking, null for every other star
    }

    // The star twinkle on items lying on the ground (docs/mechanics/world-items.md "Ground-item twinkle").
    // The look is the original's: a 7-frame 16x16 star from texture page 89, billboard half-size 30, added to the
    // frame, age += 0.2 per 30 ms tick, at the item +-8 units sideways and 0..7 up.
    // was: gfx_draw_map_entity_model (0x505fa8) -> fx_pool10k_spawn (0x541f4c)
    // Rebuild decision (docs/design.md): the original rolled a 1-in-50 chance per tick for every drawn item (a
    // twinkle every ~1.5 s); here each item twinkles once every 8..16 s of game time, its own random interval.
    public class GroundSparkles
    {
        public const int TexturePage = 89;
        public const int Frames = 7;
        public const double AgeRate = 0.2;             // frames per tick (fx_pool10k_spawn +0x3c)
        public const float HalfSize = 30.0f;           // billboard half-size (+0x44)
        public const int Variants = 3;                 // trunc(rand * 3 / 32768); the strip's 4th row is unused
        public const double TickSeconds = 0.03;        // the original's g_frame_dt unit (game clock)
        public const double MinIntervalSeconds = 8.0;
        public const double MaxIntervalSeconds = 16.0;
        public const double SpotSeconds = 10.0;        // NF-045: how long Spot Item marks the items (real time, as the stars)

        public readonly List<Sparkle> Active = new List<Sparkle>();
        readonly Dictionary<Item, double> untilNext = new Dictionary<Item, double>();   // ticks to the next twinkle
        readonly CrtRandom random;
        readonly HashSet<Item> spotted = new HashSet<Item>();   // NF-045: items that had their first star of this casting
        double spotTicks;   // NF-045: left of Spot Item, in the stars' own ticks

        public GroundSparkles(uint seed)
        {
            random = new CrtRandom(seed);
        }

        // Next interval in ticks: uniform in [8, 16) s of game time.
        public double NextInterval()
        {
            double s = MinIntervalSeconds + (MaxIntervalSeconds - MinIntervalSeconds) * random.Next() / 32768.0;
            return s / TickSeconds;
        }

        // Advances by `ticks` (30 ms game ticks). `ground` = the items lying on the ground of this level (never
        // container or inventory contents). A new item waits a random part of one full interval first, so items
        // seen together never start in step.
        public void Update(double ticks, IEnumerable<Item> ground)
        {
            Advance(ticks);
            UpdateItems(ticks, ground);
        }

        public bool Spotting { get { return spotTicks > 0; } }

        // NF-045 (docs/new-features.md), the spell Spot Item: for SpotSeconds every ground item in view carries the
        // star, one cycle right after the other. No cycle starts after that; the last ones play to their end.
        public void Spot()
        {
            spotTicks = SpotSeconds / TickSeconds;
            spotted.Clear();
        }

        public void EndSpot()
        {
            spotTicks = 0;
        }

        public void Advance(double ticks)
        {
            spotTicks = System.Math.Max(0, spotTicks - ticks);
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                Active[i].Age += ticks * AgeRate;
                if (Active[i].Age >= Frames)
                    Active.RemoveAt(i);
            }
        }

        public void UpdateItems(double ticks, IEnumerable<Item> ground)
        {
            if (Spotting)
            {
                SpotItems(ground);
                return;
            }
            HashSet<Item> seen = new HashSet<Item>();
            foreach (Item it in ground)
            {
                seen.Add(it);
                double left;
                if (!untilNext.TryGetValue(it, out left))
                    left = MaxIntervalSeconds / TickSeconds * random.Next() / 32768.0;
                left -= ticks;
                if (left <= 0)
                {
                    Spawn(it);
                    left += NextInterval();
                    if (left <= 0)
                        left = NextInterval();
                }
                untilNext[it] = left;
            }
            if (seen.Count != untilNext.Count)
            {
                List<Item> gone = new List<Item>();
                foreach (Item it in untilNext.Keys)
                    if (!seen.Contains(it))
                        gone.Add(it);
                foreach (Item it in gone)
                    untilNext.Remove(it);
            }
        }

        // Gives every item without a running star of the spell the next one. The first starts at a random frame, so
        // the items flash at once but not in step. The usual twinkles start over when the spell is done.
        void SpotItems(IEnumerable<Item> ground)
        {
            untilNext.Clear();
            HashSet<Item> marked = new HashSet<Item>();
            foreach (Sparkle s in Active)
                if (s.SpottedItem != null)
                    marked.Add(s.SpottedItem);
            foreach (Item it in ground)
            {
                if (!marked.Add(it))
                    continue;
                Spawn(it);
                Sparkle star = Active[Active.Count - 1];
                star.SpottedItem = it;
                if (spotted.Add(it))
                    star.Age = Frames * random.Next() / 32768.0;
            }
        }

        // Waypoint uses the same star without item-position jitter (0x546fa8 / 0x547718).
        public void SpawnAt(float x, float y, float height)
        {
            if (Active.Count >= 10000) return;
            Sparkle s = new Sparkle();
            s.X = x; s.Y = y; s.Height = height;
            s.Variant = (int)(random.Next() * Variants / 32768.0);
            Active.Add(s);
        }

        // The original's placement: x + rand*17/32768 - 8, height + rand*8/32768, y + rand*17/32768 - 8.
        void Spawn(Item it)
        {
            Sparkle s = new Sparkle();
            s.X = it.X + (int)(random.Next() * 17 / 32768.0) - 8;
            s.Y = it.Y + (int)(random.Next() * 17 / 32768.0) - 8;
            s.Height = it.Height + (int)(random.Next() * 8 / 32768.0);
            s.Variant = (int)(random.Next() * Variants / 32768.0);
            Active.Add(s);
        }

        // Texel rectangle of a frame: 16x16 cells, column = frame, row = 4 + variant (gfx_init_sprite_uv_tables
        // 0x683ed0, records 0x2b90360 + variant * 0xfc + frame * 0x24).
        public static void FrameUv(int variant, int frame, out int u0, out int v0, out int u1, out int v1)
        {
            u0 = frame * 16;
            v0 = 64 + variant * 16;
            u1 = u0 + 16;
            v1 = v0 + 16;
        }
    }
}
