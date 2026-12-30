// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Atmosphere;

namespace Soulbringer.Combat
{
    // The kraken body's controller (ai.dll class vtable 0x1007e01c, installed at actor +0x130 by renderer +0x290, ai
    // 0x1000b7f0). Pure logic over the distance to the target (the hero), the AI clock (s) and the AI tick time.
    //   slot 4 (ai 0x1002dcf0): picks a state request, runs the state machine and poses the eight tentacles NAME0..7;
    //   slot 6 (ai 0x1002e190): the body's S_328 cast on a cooldown;
    //   slot 13 (ai 0x1002dce0): one more hit (Hits);
    //   slot 15 (ai 0x1002dcc0): dead and settled (state 7 at frame 60).
    // Fields as in the original object (0x40 bytes, ai_obj_ctor_copy_ctx_float ai 0x1002c9c0, saved by ai 0x1002c890).
    public class KrakenController
    {
        public const string Spell = "S_328";
        public const int Tentacles = 8;
        public const int DyingFrame = 60;               // int 0x1008368c
        public const float CloseHitRange = 130.0f;      // slot 4: the body hits a target this close every tick (OB-029: once a second)
        public const float StrikeHitRange2 = 10000.0f;  // float 0x1007e0b8: squared reach of the slamming tip
        public const float StrikeCone = 0.392657489f;   // floats 0x1007e0b0 / 0x1007e0b4 (+-)
        public const float SpitScatter = 70.0f, SpitHalf = 35.0f;   // ai_rand_scaled_float(70) - float 0x1007e0bc
        public const double TentacleAngle = 0.7853149771690369;    // float 0x1007d370: ring spokes
        public const double RandScale = 3.0518509447574615e-05;    // float 0x1007ee3c (1 / 32767)

        public KrakenState State;  // +4
        public int Sector;         // +8: the struck tentacle of state 8
        public int Choice;         // +0xc: its clip, table index 0..4 (tmot3..7)
        public float Timer;        // +0x10: frames into the state (at 120 per AI second)
        public int Hits;           // +0x14: hits taken (renderer +0xa4 -> slot 13)
        public double LastSweep;   // +0x18: AI clock while in state 4
        public double LastRing;    // +0x20: ... state 6
        public double LastCast;    // +0x28: slot 6's last S_328
        public double LastSpit;    // +0x30: ... state 9
        public double LastBodyBlow = double.NegativeInfinity;   // rebuild: AI clock at the last contact blow (OB-029; not saved)
        public int CastCount;      // S_328 casts started (the markers cast 0x148: CombatSystem.KrakenBodyMarker)
        public bool CastClose;     // the last cast was the two-marker close form (d < 500, Hits > 3)
        public List<KrakenEvent> Events = new List<KrakenEvent>();   // fired during the last Step

        // Frame counts of the TENTACLE NORM clip table (Info.txt order tmot3..tmot12), the context nodes' vtable +4.
        int[] clipFrames;

        public KrakenController(int[] tentacleClipFrames)
        {
            clipFrames = tentacleClipFrames;
        }

        // The shared cooldown of both slots: 14 s, 11 after 5 hits, -3 after 10, -3 after 15, -3 inside 700.
        public static double Cooldown(int n, float d)
        {
            double k = 14.0;
            if (n > 5) k = 11.0;
            if (n > 10) k -= 3.0;
            if (n > 15) k -= 3.0;
            if (!(d >= 700.0f)) k -= 3.0;
            return k;
        }

        // The TENTACLE clip table index tentacle `index` plays in `state` (0..9 = tmot3..tmot12).
        // was: ai_get_context_node (ai 0x1002ca00), ai_selector_get_table_value (ai 0x1002cb10)
        public static int ClipIndex(KrakenState state, int sector, int choice, int index)
        {
            switch (state)
            {
                case KrakenState.Sweep: return 9;
                case KrakenState.Ripple: return 8;
                case KrakenState.Ring: return 7;
                case KrakenState.Dying:
                case KrakenState.Spit: return 6;
                case KrakenState.Strike: return index == sector ? choice : 0;
            }
            return 5;
        }

        public int ClipIndex(int index)
        {
            return ClipIndex(State, Sector, Choice, index);
        }

        int Frames(int index)
        {
            return clipFrames[ClipIndex(index)];
        }

        // State length in frames: the clip of tentacle 0 (+140 for 4, +350 for 5); 1 for the rests.
        // was: ai_state_timer_advance (ai 0x1002d940), jump tables 0x1002db14 / 0x1002db3c
        public int Duration()
        {
            switch (State)
            {
                case KrakenState.Coil:
                case KrakenState.Unfurl:
                case KrakenState.Ring:
                case KrakenState.Dying:
                case KrakenState.Strike:
                case KrakenState.Spit:
                    return Frames(0);
                case KrakenState.Sweep:
                    return Frames(0) + 0x8c;
                case KrakenState.Ripple:
                    return Frames(0) + 0x15e;
            }
            return 1;
        }

        static readonly int[] RippleOrder = { 0, 4, 1, 5, 2, 6, 3, 7 };

        // The frame tentacle `slot` shows now: the state timer, backwards for 1 and 2, staggered for 4 and 5, the
        // neighbours of the struck tentacle at a fraction of its swing for 8.
        // was: ai_obj_compute_slot_value (ai 0x1002cca0); the /2.1 is double 0x1007e080 (0.47619...)
        public int TentacleFrame(int slot)
        {
            int v = (int)Timer;
            int step, idx;
            switch (State)
            {
                case KrakenState.Spread:
                case KrakenState.Coil:
                    return Frames(slot) - v - 1;
                case KrakenState.Sweep:
                    idx = slot;
                    step = slot * 20;
                    break;
                case KrakenState.Ripple:
                    idx = RippleOrder[slot];
                    step = idx * 50;
                    break;
                case KrakenState.Strike:
                {
                    if (slot == Sector)
                        return v;
                    int max = Frames(0);
                    if (!((double)(max / 2) >= Timer))
                        v = max - v - 1;
                    if (slot == ((Sector + 1) & 7) || slot == ((Sector - 1) & 7))
                        return (int)(v * 0.47619047619047616);
                    if (slot == ((Sector + 2) & 7) || slot == ((Sector - 2) & 7))
                        return v / 3;
                    if (slot == ((Sector + 3) & 7) || slot == ((Sector - 3) & 7))
                        return v / 4;
                    return v / 5;
                }
                default:
                    return v;
            }
            if (v <= step)
                return 0;
            v -= step;
            int lim = clipFrames[ClipIndex(State, Sector, Choice, idx)];
            return v < lim ? v : lim - 1;
        }

        // Slot 4's request from the target's offset (dx, dy) = target - kraken in map units. sector / choice are only
        // set for request 8, the close-in strike. `rand` is ai.dll's crt rand() (its own static CRT), drawn only where the
        // original draws (ai_rand_scaled_float for request 8, misc_rand_range(10) for request 9); `alive` is host +0x128
        // (the body's hp) != 0.
        // was: ai_vtbl_1007e01c_slot_4_pick_request_by_target_distance (ai 0x1002dcf0), before the transition
        public KrakenState PickRequest(float dx, float dy, bool haveTarget, bool alive, double clock, CrtRandom rand,
            out int sector, out int choice)
        {
            sector = 0; choice = 0;
            KrakenState request = KrakenState.Coiled;
            if (haveTarget)
            {
                float d = (float)Math.Sqrt((double)dy * dy + (double)dx * dx);
                if (State == KrakenState.Coiled)
                {
                    if (!(d >= 1800.0f) && d > 800.0f)
                        request = KrakenState.Spread;
                    else if (!(d >= 700.0f))
                    {
                        float a = (float)(Math.Atan2(dx, dy) - 1.57063f);
                        double v = Hits > 12 ? 12 : Hits;
                        float sc = (float)(v * 1.57063f * 0.0833333358f);
                        double rnd = RandScaled(rand.Next(), sc);
                        a = (float)(rnd + a - sc * 0.5 + 0.392657f);
                        a = NormalizeAngle(a);
                        double t = a * 8.0 * 0.159172f;
                        sector = (int)t;
                        if (sector < 0) sector = 0; else if (sector >= 8) sector = 7;
                        request = KrakenState.Strike;
                        int q = (int)(t * -5.0);
                        int idx = -5 * sector - q;
                        if (idx < 0) idx = 0; else if (idx >= 5) idx = 4;
                        choice = ChoiceTable[idx];
                    }
                }
                else if (d > 2200.0f || !(d >= 730.0f))
                    request = KrakenState.Coiled;
                else
                {
                    request = KrakenState.Ripple;
                    if (!(d >= 1600.0f) && !(LastSweep + 15.0 >= clock)) request = KrakenState.Sweep;
                    if (!(d >= 1200.0f) && !(LastSweep + 6.0 >= clock)) request = KrakenState.Sweep;
                    if (!(d >= 1000.0f) && !(LastSweep + 3.0 >= clock)) request = KrakenState.Sweep;
                    double k = Cooldown(Hits, d);
                    if ((!(d >= 1600.0f) || Hits > 0) && !(k + LastRing >= clock))
                        request = KrakenState.Ring;
                    if (Hits > 3 && !(LastSpit + 10.0 >= clock) && RandRange(rand.Next(), 10) == 0)
                        request = KrakenState.Spit;
                }
            }
            if (!alive)
                request = KrakenState.Dying;
            return request;
        }

        static readonly int[] ChoiceTable = { 2, 3, 0, 4, 1 };

        // ai_rand_scaled_float (ai 0x1005c5f0): rand * scale / 32767, 0 when that lands exactly on scale.
        public static double RandScaled(int rand, float scale)
        {
            double v = rand * (double)scale * RandScale;
            if (v == scale)
                return 0;
            return v;
        }

        // misc_rand_range (ai 0x1005c620): the same with a float n, truncated.
        public static int RandRange(int rand, int n)
        {
            double v = rand * (double)n * (double)3.0518511e-05f;
            if (v == n)
                return 0;
            return (int)v;
        }

        public const float AiPi = 3.14125991f, AiTwoPi = 6.28251982f;   // floats 0x1007d36c / 0x1007d3a8

        // was: ai_angle_normalize_0_2pi (ai 0x10016f60), period float 0x1007d3a8
        static float NormalizeAngle(float a)
        {
            while (a < 0) a += AiTwoPi;
            while (a >= AiTwoPi) a -= AiTwoPi;
            return a;
        }

        // was: ai_angle_normalize (ai 0x10017020): into -pi..pi with floats 0x1007d36c / 0x1007d3a8 / 0x1007d3ac
        public static float NormalizeSigned(float a)
        {
            while (a >= AiPi) a -= AiTwoPi;
            while (a < -AiPi) a += AiTwoPi;
            return a;
        }

        // One AI tick of the state machine with the tick's dt (s): applies the request from a rest state and runs the
        // timer, carrying leftover time into the next state. Events fired on the way are in Events.
        // was: ai_state_request_transition (ai 0x1002dba0); the dt is the ai sub-tick's (ai 0x10085a8c) * 120
        public void Step(KrakenState request, int sector, int choice, float dt, double clock)
        {
            Events.Clear();
            double prod = (double)dt * 120.0f;
            float t = (float)prod;
            if (prod == 0.0)
                return;
            double r;
            do
            {
                if (State == KrakenState.Coiled)
                {
                    if (request == KrakenState.Coiled)
                        break;
                    if (request == KrakenState.Strike)
                    {
                        State = request;
                        Sector = sector;
                        Choice = choice;
                        request = KrakenState.Coiled;
                    }
                    else
                        State = KrakenState.Unfurl;
                }
                else if (State == KrakenState.Spread)
                {
                    if (request == KrakenState.Spread)
                        break;
                    if (request == KrakenState.Coiled || request == KrakenState.Strike)
                        State = KrakenState.Coil;
                    else
                    {
                        State = request;
                        Sector = sector;
                        Choice = choice;
                        request = KrakenState.Spread;
                    }
                }
                r = Advance(t, clock);
                t = (float)r;
            } while (r < 0.0 || r > 0.0);
        }

        // Advances the timer by t frames; returns the time left over when the state ended (0 otherwise).
        // was: ai_state_timer_advance (ai 0x1002d940)
        double Advance(float t, double clock)
        {
            if (State == KrakenState.Sweep)
                LastSweep = clock;
            else if (State == KrakenState.Ring)
                LastRing = clock;
            else if (State == KrakenState.Spit)
                LastSpit = clock;
            int oldFrame = (int)Timer;
            double sum = (double)t + Timer;
            Timer = (float)sum;
            int newFrame = (int)sum;
            FireEvents(oldFrame, newFrame);
            if (State == KrakenState.Dying && !(DyingFrame > Timer))
            {
                Timer = DyingFrame;
                return 0;
            }
            if (newFrame < Duration())
                return 0;
            double left = (double)t - (Duration() - oldFrame);
            if (State == KrakenState.Coiled || State == KrakenState.Spread || State == KrakenState.Coil
                || State == KrakenState.Dying || State == KrakenState.Strike)
                State = KrakenState.Coiled;
            else
                State = KrakenState.Spread;
            Timer = 0;
            return left;
        }

        // was: ai_state_fire_timer_threshold_events (ai 0x1002cfc0)
        void FireEvents(int prev, int now)
        {
            if (State == KrakenState.Spit && prev < 50 && now >= 50)
                Events.Add(new KrakenEvent { Kind = KrakenEventKind.Spit });
            if (State == KrakenState.Strike && prev < 110 && now >= 110)
                Events.Add(new KrakenEvent { Kind = KrakenEventKind.Strike, Tentacle = Sector });
            if (State == KrakenState.Ring)
            {
                // doubles 0x1007c498 / 0x1007e0a8, 0x1007e0a0 / 0x1007e098, 0x1007e090 / 0x1007e088
                if (prev < 70 && now >= 70)
                    Events.Add(new KrakenEvent { Kind = KrakenEventKind.Ring, RingAngle = 0.1, RingDistance = 1000.0 });
                if (prev < 85 && now >= 85)
                    Events.Add(new KrakenEvent { Kind = KrakenEventKind.Ring, RingAngle = 0.22, RingDistance = 1100.0 });
                if (prev < 100 && now >= 100)
                    Events.Add(new KrakenEvent { Kind = KrakenEventKind.Ring, RingAngle = 0.34, RingDistance = 1200.0 });
            }
        }

        // Slot 15: dead and settled (state 7, timer exactly 60).
        // was: ai_obj_is_kind7_and_value_60 (ai 0x1002dcc0)
        public bool Settled()
        {
            return State == KrakenState.Dying && Timer == DyingFrame;
        }

        // Slot 6: true when S_328 is cast now (and LastCast moves to the clock). The body then plays KRAKEN NORM table
        // entry 0 (claw1) with the S_328 marker at frame 60, and a second at 70 for the close form.
        // was: ai_vtbl_1007e01c_slot_6_queue_s328_action_on_cooldown (ai 0x1002e190)
        public bool TryCast(float d, bool alive, bool haveTarget, double clock)
        {
            if (State == KrakenState.Coiled || State == KrakenState.Coil || State == KrakenState.Strike || !alive || !haveTarget)
                return false;
            double k = Cooldown(Hits, d);
            if (d >= 1600.0f && Hits <= 0)
                return false;
            if (k + LastCast >= clock)
                return false;
            LastCast = clock;
            CastClose = !(d >= 500.0f) && Hits > 3;
            CastCount++;
            return true;
        }
    }
}
