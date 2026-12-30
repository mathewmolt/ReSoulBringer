// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Save;
using Soulbringer.World;

namespace Soulbringer.Fx
{
    // was: fx_spawn_ground_effect_pair_at_named_target (0x5289a8). Scripts repeat the
    // five-second box emitters; there is no model-name or EnableTeleport effect flag.
    public class GlowFountains
    {
        public const float TickSeconds = 0.03f;
        public List<GlowEmitter> Emitters = new List<GlowEmitter>();
        public List<GlowParticle> Particles = new List<GlowParticle>();
        Random random;
        double accumulated;
        int otherEmitters;

        public GlowFountains() : this(1) { }
        public GlowFountains(int seed) { random = new Random(seed); }

        public void Clear()
        {
            Emitters.Clear();
            Particles.Clear();
            accumulated = 0;
            otherEmitters = 0;
        }

        public bool Spawn(float x, float y, float height, GlowColour colour)
        {
            // The original needs two free slots in its 100-emitter pool.
            if (Emitters.Count + otherEmitters > 98) return false;
            AddBox(x, y, height, 100, colour);
            AddBox(x, y, height, 30, colour);
            return true;
        }

        // FX_Obelisk's glow: three pairs of the same box emitters (blue 0x5297c0, red 0x529680, white 0x529540, one
        // pair each), boxes of +-100 and +-30 around the centre from ground + 500 to ground + 1000 (floats
        // 0x36895c0..0x36895e4), 165 ticks each. The original allocates the pair's slots one by one and stops at
        // the first full pool; the rebuild stops before a pair that does not fit.
        // was: fx_spawn_lightning_strike_at_named_rect (0x525134), its tail
        public int SpawnObelisk(double cx, double cy, int ground)
        {
            int added = 0;
            for (int k = 0; k < 3; k++)
            {
                if (Emitters.Count + otherEmitters > 98) break;
                GlowColour colour = k == 0 ? GlowColour.Blue : k == 1 ? GlowColour.Red : GlowColour.White;
                AddObeliskBox(cx, cy, ground, 100, colour);
                AddObeliskBox(cx, cy, ground, 30, colour);
                added += 2;
            }
            return added;
        }

        void AddObeliskBox(double cx, double cy, int ground, int radius, GlowColour colour)
        {
            Emitters.Add(new GlowEmitter { X = (int)(cx - radius), Y = (int)(cy - radius), Height = ground + 500,
                EndX = (int)(cx + radius), EndY = (int)(cy + radius), EndHeight = ground + 1000, Colour = colour });
        }

        void AddBox(float x, float y, float height, int radius, GlowColour colour)
        {
            Emitters.Add(new GlowEmitter { X = (int)(x - radius), Y = (int)(y - radius),
                Height = height, EndX = (int)(x + radius), EndY = (int)(y + radius),
                EndHeight = height + 256, Colour = colour });
        }

        // Fixed original ticks make emission and integration independent of host frame rate.
        // 0x4dfc10 updates particles before emitters. 0x4681c0 integrates position then velocity.
        public void Update(float seconds, IGroundHeight ground)
        {
            if (seconds <= 0 || !float.IsFinite(seconds)) return;
            accumulated += seconds;
            while (accumulated + 1e-8 >= TickSeconds)
            {
                accumulated -= TickSeconds;
                for (int i = Particles.Count - 1; i >= 0; i--)
                {
                    GlowParticle p = Particles[i];
                    p.Height += p.Velocity;
                    p.Velocity -= 1;
                    p.Frame += p.FrameForward ? 1 : -1;
                    if (p.Frame >= 7) { p.Frame = 7; p.FrameForward = false; }
                    if (p.Frame < 0) { p.Frame = 0; p.FrameForward = true; }
                    if (ground != null && (int)(p.Height - ground.GroundHeight((int)p.X, (int)p.Y)) < 0)
                        Particles.RemoveAt(i);
                }
                for (int i = Emitters.Count - 1; i >= 0; i--)
                {
                    GlowEmitter e = Emitters[i];
                    e.Fraction += e.Rate;
                    int count = (int)e.Fraction;
                    e.Fraction -= count;
                    for (int k = 0; k < count && Particles.Count < 10000; k++)
                        Particles.Add(new GlowParticle { X = e.X + random.Next((int)(e.EndX - e.X)),
                            Y = e.Y + random.Next((int)(e.EndY - e.Y)),
                            Height = e.Height + random.Next((int)(e.EndHeight - e.Height)),
                            Velocity = random.Next(32), HalfSize = 15 + random.Next(25), Colour = e.Colour });
                    e.Remaining -= 1;
                    if (e.Remaining < 0) Emitters.RemoveAt(i);
                }
            }
        }

        // EMSTART handlers are table ids (0x67b780), never native pointers in the file.
        public static bool IsGlow(byte[] b)
        {
            if (b == null || b.Length != 0x34) return false;
            int id = SaveBytes.GetInt(b, 0x30);
            return b[0x1c] == 1 && SaveBytes.GetInt(b, 0x28) == 2 &&
                SaveBytes.GetInt(b, 0x2c) == 5 && id >= 0x39 && id <= 0x3c;
        }

        public void Load(List<byte[]> records)
        {
            Clear();
            foreach (byte[] b in records)
            {
                if (!IsGlow(b)) { otherEmitters++; continue; }
                int id = SaveBytes.GetInt(b, 0x30);
                Emitters.Add(new GlowEmitter { X = SaveBytes.GetFloat(b, 0), Y = SaveBytes.GetFloat(b, 4),
                    Height = SaveBytes.GetFloat(b, 8), EndX = SaveBytes.GetFloat(b, 12),
                    EndY = SaveBytes.GetFloat(b, 16), EndHeight = SaveBytes.GetFloat(b, 20),
                    Remaining = SaveBytes.GetFloat(b, 24), Rate = SaveBytes.GetFloat(b, 32),
                    Fraction = SaveBytes.GetFloat(b, 36),
                    Colour = id == 0x39 ? GlowColour.Blue : id == 0x3a ? GlowColour.Red : GlowColour.White,
                    SaveRecord = (byte[])b.Clone() });
            }
        }

        public void Store(List<byte[]> records)
        {
            // Keep opaque effects in their original positions, so loading then saving is
            // byte-identical even when different kinds of emitter share the pool.
            List<byte[]> updated = new List<byte[]>();
            int next = 0;
            foreach (byte[] b in records)
            {
                if (!IsGlow(b)) updated.Add(b);
                else if (next < Emitters.Count) updated.Add(Record(Emitters[next++]));
            }
            while (next < Emitters.Count && updated.Count < 100)
                updated.Add(Record(Emitters[next++]));
            records.Clear();
            records.AddRange(updated);
        }

        static byte[] Record(GlowEmitter e)
        {
            byte[] b = e.SaveRecord == null ? new byte[0x34] : (byte[])e.SaveRecord.Clone();
            SaveBytes.SetFloat(b, 0, e.X); SaveBytes.SetFloat(b, 4, e.Y); SaveBytes.SetFloat(b, 8, e.Height);
            SaveBytes.SetFloat(b, 12, e.EndX); SaveBytes.SetFloat(b, 16, e.EndY); SaveBytes.SetFloat(b, 20, e.EndHeight);
            SaveBytes.SetFloat(b, 24, e.Remaining);
            if (e.SaveRecord == null) { b[0x1c] = 1; b[0x1d] = 255; }
            SaveBytes.SetFloat(b, 32, e.Rate); SaveBytes.SetFloat(b, 36, e.Fraction);
            SaveBytes.SetInt(b, 0x28, 2); SaveBytes.SetInt(b, 0x2c, 5);
            if (e.SaveRecord == null)
                SaveBytes.SetInt(b, 0x30, e.Colour == GlowColour.Blue ? 0x39 : e.Colour == GlowColour.Red ? 0x3a : 0x3b);
            return b;
        }
    }
}
