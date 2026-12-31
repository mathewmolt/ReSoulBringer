// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using static Soulbringer.Formats.Save.Ai.AiFields;
using Soulbringer.Formats.Character;

namespace Soulbringer.Formats.Save.Ai
{
    // How a new actor holds itself (docs/formats/savegame.md 5.9).
    public enum AiNewPose
    {
        Standing,     // the type's standing motion at its last frame
        Fallen,       // died: a fall motion at its last frame
        Placed,       // created in a capture (`PlaceC person point mcap`, a body on its bier): that capture's frame, for good
        Captured,     // the end of a capture it was told to play (Capture person clip), held
    }

    // The s_ai.sav record of a person the source file does not have, as ai.dll itself makes a person that has never
    // moved: ai_actor_motion_state_init (ai:0x10052380), ai_actor_motion_init_from_index (ai:0x100525d0) or
    // _init_from_resource (ai:0x10052770), ai_obj_build_wrapper_chain (ai:0x10054f60) and
    // ai_obj_restart_snapshots_and_point_buffers (ai:0x100582c0). It has no AI task.
    public class AiNewActor
    {
        public const uint None = 0xffffffff;
        const float Reach = 120.0f;                  // +0x24 before a weapon was ever drawn (0x42f00000)
        const uint Field3c = 0x3f20d51f;

        public int Type;                             // index into mcap/ctypes.txt
        public int Points;                           // the type's capture points
        public float FootMovement, StepOffset;       // ctype.txt maxfootmovement, maxstepoffset
        public ProportionsDat Shape = new ProportionsDat();   // the model's proportions.dat
        public AiNewPose Pose;
        public bool Dead;                            // no health: on the current level a body, not in anyone's way
        public int Pair = -1;                        // the motion: a pathfind pair (Standing, Fallen)
        public string Motion;                        // or a capture's motion cache name, "special\Mv5k1" (Placed, Captured)
        public bool Done;                            // Standing: its last order is carried out
        public int Frame;
        public float Turn;                           // the motion's own turn at Frame (its root track's heading)
        public float X, Y;
        public float Heading;                        // where the person faces: the record's heading, the turn included
        public bool Skeleton;                        // cinfo +0x34 (+0x30 bit 3)
        public uint Flags;                           // the other +0x30 bits: 1 frozen, 4 good, 0x10 cinfo +0x38
        public bool Runs;                            // +0x44: the way of walking, 3 run, 0 walk (SetWalkType)
        public uint Field8;                          // +0x8: cinfo +0x40, 0 once dead
        public uint WeaponGroup = None, WeaponNumber = None, WeaponClass = None;   // the held item, its stance class
        public uint LastClass = None;                // Fallen: the stance class it had in hand (the reach stays as it was)
        public int Seed;                             // the two random phases (+0xc, +0x10)
        public Func<AiKeyPool, AiShared> Orders;     // its controller (+0x130, AiOrders); null: none

        // The actor with fresh keys of `pool` and the motion keys of `f`; null when f has no such motion.
        // Linking it to the level, or marking it as away, is AiActorForm's part.
        public AiActorEntry Build(AiSaveFile f, AiKeyPool pool)
        {
            uint source, aux;
            if (!FindMotion(f, pool, out source, out aux))
                return null;
            float reachAngle, reach;
            AiShared motion = Chain(pool, source, out reachAngle, out reach);
            Random rand = new Random(Seed);
            AiRecord a = new AiRecord("actor");
            Ref(a, "+0xa4", motion);
            Str(a, "+0xc0");
            Str(a, "+0x128");
            U16(a, "+0xe0", Dead ? Clamp(X) : 0);
            U16(a, "+0xe2", Dead ? Clamp(Y) : 0);
            U32(a, "+0x0", None);
            U32(a, "+0x4", None);
            U32(a, "+0x8", Pose == AiNewPose.Fallen ? 0 : Field8);
            F32(a, "+0xc", (float)(rand.NextDouble() * 480.0));
            F32(a, "+0x10", (float)((rand.NextDouble() * 0.1 + 0.95) * (1.0 / 1.1)));
            U32(a, "+0x14", Done || Pose == AiNewPose.Fallen || Pose == AiNewPose.Captured ? 1u : 0);
            U32(a, "+0x18", 0);
            F32(a, "+0x1c", Shape.Scale);
            F32(a, "+0x20", reachAngle);
            F32(a, "+0x24", reach);
            Snapshot(a, "+0x28", motion, reachAngle, reach);
            Snapshot(a, "+0x2c", motion, reachAngle, reach);
            U32(a, "+0x30", Flags | (Skeleton ? 8u : 0));
            F32(a, "+0x34", FootMovement * Shape.Scale);
            F32(a, "+0x38", StepOffset * Shape.Scale);
            U32(a, "+0x3c", Field3c);
            U32(a, "+0x40", 0);
            U32(a, "+0x44", Runs ? 3u : 0);
            U32(a, "+0x48", None);
            U32(a, "+0x4c", None);
            U32(a, "+0x50", Pose == AiNewPose.Fallen ? 2u : Pose == AiNewPose.Captured ? 5u : 0);
            U32(a, "+0x54", 0);
            F32(a, "+0x58", Frame);
            U32(a, "+0x5c", 0);
            for (int k = 0; k < 2; k++)
            {
                U32(a, k == 0 ? "+0x70" : "+0x7c", WeaponGroup);
                U32(a, k == 0 ? "+0x74" : "+0x80", WeaponNumber);
                // the second class of a person that never had a weapon is 0
                U32(a, k == 0 ? "+0x78" : "+0x84", k == 1 && WeaponGroup == None ? 0 : WeaponClass);
            }
            U32(a, "+0x88", None);
            U32(a, "+0x8c", None);
            U32(a, "+0x90", None);
            U16(a, "+0xf4", 0);
            U16(a, "+0xf6", 0);
            uint points = pool.Next();   // a pointer in the original: only compared with the next one
            U32(a, "+0xe4", points);
            U32(a, "+0xec", points);
            U32s(a, "array+0xe4", Points * 3);
            U32s(a, "array+0xe8", Points * 3);
            U32(a, "+0xf8", 0);
            U32(a, "+0xfc", 0);
            U32s(a, "+0x100", 3);
            U32(a, "+0x120", Pose == AiNewPose.Fallen ? 1u : 0);
            U32(a, "+0x124", 0);
            U32(a, "+0x12c", 0);
            AiShared orders = Orders != null && Pose != AiNewPose.Fallen ? Orders(pool) : null;
            U32(a, "+0x130", orders != null ? orders.Key : 0);
            if (orders != null)
                Ref(a, "obj+0x130", orders);
            U32(a, "+0x134", 0);
            F32(a, "+0x138", 1.0f);
            U32(a, "+0x13c", (uint)Type);
            for (int at = 0x140; at <= 0x158; at += 4)
                U32(a, "+0x" + at.ToString("x"), (at == 0x148 && Pose != AiNewPose.Standing && Pose != AiNewPose.Placed)
                    || (at == 0x150 && Pose == AiNewPose.Captured) ? 1u : 0);
            U32(a, "+0xc4", None);
            U32(a, "+0x15c", 0);
            Str(a, "+0x160");
            Str(a, "+0x164");
            U32(a, "+0x168", (uint)Frame);
            float own = AiActorPlacement.Wrap(Heading - Turn);
            F32(a, "+0x16c", own);
            F32(a, "+0x170", (float)Math.Sin(own));
            F32(a, "+0x174", (float)Math.Cos(own));
            U32(a, "+0xa8", 1);
            U32(a, "+0xa0", aux);
            U32(a, "+0xac", None);
            U32(a, "+0xb0", None);
            U32(a, "+0xb4", 0);
            U32(a, "+0xb8", 0);
            Str(a, "+0x178");
            U32(a, "+0x17c", 0);
            U32(a, "+0xbc", None);
            U32(a, "+0x60", 0);
            U32(a, "+0xc8", 0);
            Str(a, "+0xcc");
            Str(a, "+0xd0");
            U32(a, "+0x180", None);
            U32(a, "+0x190", 0);
            for (int at = 0x194; at <= 0x1b8; at += 4)
                U32(a, "+0x" + at.ToString("x"), at == 0x198 || at == 0x19c ? None : 0);
            U32(a, "+0x1bc", 0);
            U32(a, "+0x1c0", 0);
            U32(a, "+0x1c4", 0);
            a.Fields.Add(new AiField { Name = "+0x9c", Kind = AiFieldKind.TimedNames, Data = new List<AiTimedName>() });
            return new AiActorEntry { Link = new AiSpatialEntry(), Actor = a, PointCount = Points };
        }

        // The motion's two keys: the pair's, or the motion cache entry's (added when f has none of that name).
        // was: ai_motion_cache_acquire
        bool FindMotion(AiSaveFile f, AiKeyPool pool, out uint source, out uint aux)
        {
            source = aux = 0;
            if (Motion == null)
            {
                if (Pair < 0 || Pair >= f.PathfindPairs.Count)
                    return false;
                source = f.PathfindPairs[Pair].A;
                aux = f.PathfindPairs[Pair].B;
                return true;
            }
            AiMotionCacheEntry m = f.Motions.Find(x => string.Equals(x.Name, Motion, StringComparison.OrdinalIgnoreCase));
            if (m == null)
            {
                m = new AiMotionCacheEntry { Name = Motion, Field08 = (int)pool.Next(), Field0c = (int)pool.Next() };
                f.Motions.Add(m);
            }
            m.Field10++;
            source = (uint)m.Field08;
            aux = (uint)m.Field0c;
            return true;
        }

        // The pathfind pair an actor's motion is, -1 when it is a capture's.
        public static int PairOf(AiSaveFile f, AiActorEntry a)
        {
            AiRef r = a.Actor.Ref("+0xa4");
            while (r != null && r.Target != null && r.Target.Body.Ref("source") != null)
                r = r.Target.Body.Ref("source");
            if (r == null || r.Target == null)
                return -1;
            uint key = r.Target.Body.U32("source");
            return f.PathfindPairs.FindIndex(x => x.A == key);
        }

        // The wrappers around the motion, inside out: the model's proportions, the child's (type 3), the reach of the
        // held weapon (every type but the spider), the plain outer one, and for a skeleton in any later motion than its
        // first the index remap of +0x30 bit 3.
        AiShared Chain(AiKeyPool pool, uint source, out float angle, out float reach)
        {
            angle = 0;
            reach = Reach;
            if (Pose == AiNewPose.Fallen || Pose == AiNewPose.Captured)
                ReachOf(Pose == AiNewPose.Fallen ? LastClass : WeaponClass, out angle, out reach);
            AiShared w = null;
            if (Pose == AiNewPose.Captured)
                w = Wrap(pool, 0, Motion, w, source);
            if (Shape.Scale != 1.0f) w = Wrap(pool, 0x14, "", w, source, Shape.Scale);
            if (Shape.UpperBody != 1.0f) w = Wrap(pool, 0x15, "", w, source, Shape.UpperBody);
            if (Shape.LeftArm != 1.0f) w = Wrap(pool, 0x16, "", w, source, Shape.LeftArm);
            if (Shape.RightArm != 1.0f) w = Wrap(pool, 0x17, "", w, source, Shape.RightArm);
            if (Shape.ShoulderWidthOffset != 0.0f) w = Wrap(pool, 0x18, "", w, source, Shape.ShoulderWidthOffset);
            if (Type == 3) w = Wrap(pool, 0x20, "", w, source);
            if (Type != 2) w = Wrap(pool, 0x19, "", w, source, angle, reach);
            w = Wrap(pool, 0, Pose == AiNewPose.Placed ? Motion : "", w, source);
            if (Skeleton && (Pose == AiNewPose.Fallen || Pose == AiNewPose.Captured))
                w = Wrap(pool, 0x1d, "", w, source);
            // the weapon in hand is drawn after the actor was made: the fields say so, the wrapper does not
            if (Pose != AiNewPose.Fallen && WeaponGroup != None)
                ReachOf(WeaponClass, out angle, out reach);
            return w;
        }

        // was: ai_obj_init_anim_slots_and_rebuild_pathfind (ai:0x100531d0)
        static void ReachOf(uint stanceClass, out float angle, out float reach)
        {
            angle = stanceClass == 3 ? -185.0f : 0;
            reach = stanceClass == 3 ? 265.0f : stanceClass == None ? Reach : 160.0f;
        }

        // was: ai_wrapper_ctor and push_wrapper of ai:0x10054f60. +0x14: the wrapper owns the one inside it.
        static AiShared Wrap(AiKeyPool pool, int type, string name, AiShared inner, uint source, params float[] values)
        {
            AiRecord b = new AiRecord("resource " + type);
            Str(b, "name", name);
            U32(b, "+0x14", inner != null ? 1u : 0);
            b.Fields.Add(new AiField { Name = "nested", Kind = AiFieldKind.U8, Value = inner != null ? 1u : 0 });
            if (inner != null)
                Ref(b, "source", inner);
            else
                U32(b, "source", source);
            for (int i = 0; i < values.Length; i++)
                F32(b, i == 0 ? "+0x1c" : "+0x20", values[i]);
            return new AiShared { Family = AiFamily.Resource, Key = pool.Next(), ClassId = type, Body = b };
        }

        // was: ai_obj_create_state_snapshot (ai:0x10052e10)
        void Snapshot(AiRecord a, string name, AiShared motion, float angle, float reach)
        {
            AiRecord s = new AiRecord("snapshot");
            Ref(s, "+0x0", motion);
            U32(s, "+0x4", 0);
            U32(s, "+0xc", 0);
            U32(s, "+0x10", 0);
            U32(s, "+0x20", (uint)Frame);
            F32(s, "+0x24", AiActorPlacement.Wrap(Heading));
            U16(s, "+0x28", Clamp(X));
            U16(s, "+0x2a", Clamp(Y));
            U32(s, "+0x2c", 0);
            U32(s, "+0x30", 0);
            F32(s, "+0x38", angle);
            F32(s, "+0x3c", reach);
            a.Fields.Add(new AiField { Name = name, Kind = AiFieldKind.Record, Data = s });
        }

        static uint Clamp(float v)
        {
            return (uint)Math.Max(1, Math.Min(0xfffe, (int)Math.Round(v)));
        }
    }
}
