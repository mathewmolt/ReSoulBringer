// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using static Soulbringer.Formats.Save.Ai.AiFields;

namespace Soulbringer.Formats.Save.Ai
{
    // One row of a person's macro as ai.dll keeps it (host slot +0x184, 0x533f30).
    public class AiAttackRow
    {
        public uint Group = 0xffffffff, Number = 0xffffffff, Found, Class = 0xffffffff, Move = 0xffffffff;
        public string Action = "";     // "S_<id>": not a weapon move
    }

    // One of the archetype's abilities (host slot +0x18c).
    public class AiSpellRow
    {
        public string Action, Kind, Condition = "";
        public float Delay, Near, Far;
        public int Group = -1, Number;    // the launcher it is shot with; -1: it needs none, or the person has none
    }

    // Builds the controllers ai.dll's factories put at actor +0x130 for the script's person commands (0x5c4130), as they
    // are before their first step: the classes and fields of docs/formats/savegame.md 5.4, their meaning in 5.10. Every
    // call makes a new object with a fresh key.
    public class AiOrders
    {
        const uint None = 0xffffffff;
        public const float LookStep = 0.31415927f;   // pi / 10
        readonly AiKeyPool pool;
        readonly float scale;                        // the person's size (ProportionsDat.Scale)

        public AiOrders(AiKeyPool pool, float scale)
        {
            this.pool = pool;
            this.scale = scale;
        }

        // MoveC / MoveCDir. was: ai_manager_attach_clamped_pos_component (ai 0x100047b0)
        public AiShared Goto(int x, int y, float? angle, uint mode)
        {
            return GotoBody(x, y, angle, 20, 0, true, mode);
        }

        // The walk of a TDCapture: 210 units are near enough. was: 0x10009360
        public AiShared GotoStand(int x, int y, float angle)
        {
            return GotoBody(x, y, angle, 210, 0, false, 0);
        }

        // Engage / EngagePoint: stops `distance` before the place. was: 0x10007f50
        public AiShared Approach(int x, int y, float distance)
        {
            return GotoBody(x, y, null, 20, distance, false, 0);
        }

        AiShared GotoBody(int x, int y, float? angle, float near, float distance, bool paced, uint mode)
        {
            AiShared s = New(0x29);
            AiRecord r = s.Body;
            Component(r, x, y, angle, near, distance, paced, mode);
            U32(r, "+0x80", 0);
            U16(r, "+0x84", (uint)x);
            U16(r, "+0x86", (uint)y);
            Zeros(r, 0x88, 0x94);
            Buffers(r, "+0x98");
            return s;
        }

        // was: ai_component_with_owned_subobject_constructor (ai 0x100210d0); the wrapper starts it again for ever
        public AiShared Wander()
        {
            AiShared s = New(0x2a);
            Component(s.Body, 0, 0, null, 20, 0, false, 0);
            Zeros(s.Body, 0x80, 0x8c);
            Buffers(s.Body, "+0x90");
            return Forever(s);
        }

        public AiShared WanderIn(int x1, int y1, int x2, int y2)
        {
            AiShared s = New(0x2b);
            Component(s.Body, 0, 0, null, 20, 0, false, 0);
            U16(s.Body, "+0x80", (uint)x1);
            U16(s.Body, "+0x82", (uint)y1);
            U16(s.Body, "+0x84", (uint)x2);
            U16(s.Body, "+0x86", (uint)y2);
            Zeros(s.Body, 0x88, 0x94);
            Buffers(s.Body, "+0x98");
            return Forever(s);
        }

        // RunAwayFrom a person, or a point when name is null. was: 0x10007210, 0x10007350
        public AiShared FleeFrom(string name, int x, int y)
        {
            AiShared s = New(0x2c);
            Component(s.Body, 0, 0, null, 20, 0, false, 0);
            AiShared from = name != null ? Add(AiFamily.TypedNode, 1, "typed 1") : Add(AiFamily.TypedNode, 3, "typed 3");
            if (name != null)
            {
                Str(from.Body, "+0x8", name);
                U32(from.Body, "+0x10", 0);
            }
            else
            {
                U16(from.Body, "+0x4", (uint)x);
                U16(from.Body, "+0x6", (uint)y);
            }
            Ref(s.Body, "+0x88", from);
            U64(s.Body, "+0x80", 0);
            Zeros(s.Body, 0x8c, 0x98);
            Buffers(s.Body, "+0x9c");
            return Forever(Gated(0x16, s));
        }

        // Capture: `motion` "special\\<file>", with the script flags it sets at frames.
        public AiShared Capture(string motion, List<KeyValuePair<int, string>> notifies)
        {
            AiShared s = New(0x26);
            AiRecord r = s.Body;
            int n = notifies.Count;
            U32(r, "+0x4", (uint)n);
            if (n > 0)
            {
                r.Fields.Add(new AiField { Name = "+0x8", Kind = AiFieldKind.U32Array, Value = (ulong)n, Data = notifies.ConvertAll(x => (uint)x.Key).ToArray() });
                Subs(r, "+0xc", notifies.ConvertAll(x =>
                {
                    AiRecord e = new AiRecord("name3");
                    Str(e, "+0x0", "g_" + x.Value);
                    Zeros(e, 0x4, 0xc);
                    return e;
                }));
            }
            U32(r, "+0x10", 0);
            Str(r, "+0x14");
            Str(r, "+0x18");
            U32(r, "+0x1c", None);
            U32(r, "+0x20", 0);
            Str(r, "+0x24", motion);
            U32(r, "+0x28", 0);
            return s;
        }

        // mode 0: once, 1: SequenceLoops, 2: SequenceRandomlySelects; current: the item it is at
        public AiShared Sequence(List<AiShared> items, uint mode, int current)
        {
            AiShared s = New(0xf);
            U32(s.Body, "current", (uint)current);
            U32(s.Body, "count", (uint)items.Count);
            foreach (AiShared i in items)
                Ref(s.Body, "item", i);
            U32(s.Body, "+0xc", mode);
            return s;
        }

        // SwitchOnSightOfPlayer; SwitchOnScriptFlag with `flag`
        public AiShared Switch(AiShared when, AiShared otherwise, string flag)
        {
            AiShared s = New(flag == null ? 0x12 : 0x13);
            Ref(s.Body, "+0x4", when);
            Ref(s.Body, "+0x8", otherwise);
            U32(s.Body, "+0xc", 0);
            if (flag != null)
                Str(s.Body, "+0x10", flag);
            return s;
        }

        public AiShared Forever(AiShared s) { return Gated(0x9, s); }                // Permanent, the ...Follow and Wander commands
        public AiShared OnSight(AiShared s) { return Gated(0xa, s); }                // CompletesOnSightOfPlayer
        public AiShared FailCompletes(AiShared s) { return Gated(0xc, s); }
        public AiShared UntilSuccess(AiShared s) { return Gated(0x16, s); }
        public AiShared FilterToStart(AiShared s) { return Gated(0x18, s); }

        public AiShared OnDamaged(AiShared s)
        {
            AiShared g = Gated(0xb, s);
            U32(g.Body, "+0xc", 0);
            return g;
        }

        // until: the AI clock at which it is over
        public AiShared Timeout(AiShared s, float seconds, double until)
        {
            AiShared g = Gated(0x3c, s);
            F32(g.Body, "+0xc", seconds);
            U64(g.Body, "+0x10", (ulong)BitConverter.DoubleToInt64Bits(until));
            return g;
        }

        // DontGoFar(From), the leash of WanderNotFar and RestrictedWander...
        public AiShared Leash(AiShared s, int x, int y, float near, float far)
        {
            AiShared g = Gated(0x11, s);
            U16(g.Body, "+0xc", (uint)x);
            U16(g.Body, "+0xe", (uint)y);
            F32(g.Body, "+0x10", near);
            F32(g.Body, "+0x14", -1);
            F32(g.Body, "+0x14b", far);
            F32(g.Body, "+0x18", far);
            U32(g.Body, "+0x1c", 0);
            return g;
        }

        // KeepPosition(D)
        public AiShared KeepPosition(AiShared s, int x, int y, float? angle)
        {
            AiShared g = New(0x3a);
            U32(g.Body, "+0x4", 0);
            Ref(g.Body, "+0x8", s);
            U16(g.Body, "+0x10", (uint)x);
            U16(g.Body, "+0x12", (uint)y);
            F32(g.Body, "+0x14", angle ?? 0);
            U32(g.Body, "+0x18", angle.HasValue ? 1u : 0);
            return g;
        }

        // LookAtTurn (the body turns) / LookAt (the head)
        public AiShared Look(AiShared target, bool turn)
        {
            AiShared s = New(turn ? 1 : 2);
            Ref(s.Body, "+0x4", target);
            if (turn)
            {
                AiShared t = New(0x24);
                U32(t.Body, "+0xc", 0);
                Ref(t.Body, "+0x8", target);
                F32(t.Body, "+0x14", LookStep);
                U32(t.Body, "+0x18", 0);
                Ref(s.Body, "+0x8", t);
            }
            return s;
        }

        public AiShared Person(string name)
        {
            AiShared s = Add(AiFamily.KeyedNode, 11, "keyed 11");
            Str(s.Body, "+0x8", name);
            U32(s.Body, "+0x10", 0);
            return s;
        }

        public AiShared Point(int x, int y)
        {
            AiShared s = Add(AiFamily.KeyedNode, 4, "keyed 4");
            U16(s.Body, "+0x4", (uint)x);
            U16(s.Body, "+0x6", (uint)y);
            return s;
        }

        // until: the AI clock at which it is over; 0 when it has not begun
        public AiShared Delay(float a, float b, double until)
        {
            AiShared s = New(7);
            U32(s.Body, "+0x4", until != 0 ? 1u : 0);
            F32(s.Body, "+0x8", a);
            F32(s.Body, "+0xc", b);
            U64(s.Body, "+0x10", (ulong)BitConverter.DoubleToInt64Bits(until));
            return s;
        }

        public AiShared SetFlag(string flag)
        {
            AiShared s = New(0x40);
            Str(s.Body, "+0x4", flag);
            U32(s.Body, "+0x8", 0);
            return s;
        }

        public AiShared WaitUntilDamaged()
        {
            AiShared s = New(6);
            U32(s.Body, "+0x4", 0);
            return s;
        }

        // AttackDemo2 of a spider, SpiderAttack
        public AiShared SpiderAttack()
        {
            AiShared s = Gated(0x1a, Pursue(0x2d, "P"));
            Zeros(s.Body, 0xc, 0x10);
            return s;
        }

        // Follow: walks after the person once it is far away, for ever. was: 0x10008090
        public AiShared Follow(string name)
        {
            AiShared s = Pursue(0x2e, name);
            U32(s.Body, "+0x48", 0);   // 1: near enough, waiting
            return Forever(s);
        }

        // was: ai_construct_two_value_child_container (ai 0x10022fa0)
        AiShared Pursue(int classId, string who)
        {
            AiShared c = New(classId), name = Add(AiFamily.KeyedName, 0, "name");
            Path(c.Body);
            Str(name.Body, "+0x8", who);
            U32(name.Body, "+0x10", 0);
            Ref(c.Body, "+0x40", name);
            U32(c.Body, "+0x2c", 0);
            U64(c.Body, "+0x30", 0);
            Zeros(c.Body, 0x38, 0x3c);
            return c;
        }

        // The attack controllers. melee: MeleeAttack 5, MeleeAttackBLands 8 (they choose among the persons around),
        // 0: AttackDemo2, the hero only. was: ai 0x10004f50, 0x100062e0, 0x10005e10
        public AiShared Attack(List<AiAttackRow> rows, int loopFrom, List<AiSpellRow> spells, int melee, bool still)
        {
            AiShared s = New(0x37);
            AiRecord r = s.Body;
            U32(r, "+0x4", 0);
            U64(r, "+0x8", 0);
            U32(r, "+0x10", still ? 1u : 0);
            Zeros(r, 0x14, 0x18);
            Str(r, "+0x1c", melee == 0 ? "p" : "");
            U32(r, "+0x2c", 0);
            U32(r, "+0x20", 0);
            U32(r, "+0x28", melee == 0 ? 1u : 0);
            U32(r, "+0x24", melee == 0 ? 2u : 0);
            Zeros(r, 0x3c, 0x40);
            U32(r, "+0x4c", None);
            U32(r, "+0x50", 0);
            U32(r, "+0x54", None);
            U32(r, "+0x58", None);
            U32(r, "+0x5c", 0);
            U32(r, "+0x68", 0);
            AiRecord macro = new AiRecord("objref");
            U32(macro, "value", pool.Next());
            U32(macro, "type", 7);
            U32(macro, "count", (uint)rows.Count);
            Subs(macro, "entries", rows.ConvertAll(x =>
            {
                AiRecord e = new AiRecord("entry");
                U32(e, "+0x8", x.Group);
                U32(e, "+0xc", x.Number);
                U32(e, "+0x10", x.Found);
                Str(e, "+0x14", x.Action);
                U32(e, "+0x18", x.Class);
                U32(e, "+0x1c", x.Move);
                return e;
            }));
            Zeros(macro, 0x20, 0x24);
            U32(macro, "+0x28", (uint)loopFrom);
            Sub(r, "+0x6c", macro);
            AiRecord foes = new AiRecord("objref");
            U32(foes, "value", melee == 0 ? 0 : pool.Next());
            if (melee != 0)
            {
                U32(foes, "type", (uint)melee);
                U64(foes, "+0x8", 0);
            }
            Sub(r, "+0x70", foes);
            if (spells.Count == 0)
                return s;

            AiShared g = Gated(0x3b, s);
            U32(g.Body, "+0x1c", 0);
            Str(g.Body, "+0x18", melee == 0 ? "P" : "nobody");
            U32(g.Body, "+0xc", (uint)spells.Count);
            U32s(g.Body, "+0x14", spells.Count * 2);
            Subs(g.Body, "+0x10", spells.ConvertAll(x =>
            {
                AiRecord e = new AiRecord("entry");
                Str(e, "+0x0", x.Action);
                U32(e, "+0x4", x.Group >= 0 ? 1u : 0);
                if (x.Group >= 0)
                {
                    U32(e, "+0x8", (uint)x.Group);
                    U32(e, "+0xc", (uint)x.Number);
                }
                Str(e, "+0x10", x.Kind);
                F32(e, "+0x14", x.Delay);
                F32(e, "+0x18", x.Near);
                F32(e, "+0x1c", x.Far);
                Str(e, "+0x20", x.Condition);
                return e;
            }));
            return g;
        }

        // ---- parts ----

        AiShared New(int classId)
        {
            return Add(AiFamily.Poly, classId, "poly 0x" + classId.ToString("x"));
        }

        AiShared Add(AiFamily family, int classId, string type)
        {
            return new AiShared { Family = family, Key = pool.Next(), ClassId = classId, Body = new AiRecord(type) };
        }

        AiShared Gated(int classId, AiShared child)
        {
            AiShared s = New(classId);
            U32(s.Body, "+0x4", 1);
            Ref(s.Body, "+0x8", child);
            return s;
        }

        static void Zeros(AiRecord r, int first, int last)
        {
            for (int at = first; at <= last; at += 4)
                U32(r, "+0x" + at.ToString("x"), 0);
        }

        static void Buffers(AiRecord r, string name)
        {
            AiRecord b = new AiRecord("buffers");
            U32(b, "count", 0);
            U32(b, "dwords", 0);
            Sub(r, name, b);
        }

        // no path planned yet (ai_load_buffer_owner_record_with_reference ai 0x1006b4e0)
        static void Path(AiRecord r)
        {
            Buffers(r, "+0x4");
            U32(r, "+0x18", 0);
            U32(r, "+0x1c", 0);
            U32(r, "+0x20", None);
            U32(r, "+0x14", 0);
            U32(r, "+0x20b", 0);
            U32(r, "+0x24", 0);
        }

        // ai_load_entity_component_record (ai 0x1001f260), ai_obj_ctor_two_words (ai 0x1001f3c0)
        void Component(AiRecord r, int x, int y, float? angle, float near, float distance, bool paced, uint mode)
        {
            Path(r);
            U32(r, "+0x28", 0);
            Str(r, "+0x54");
            U64(r, "+0x30", 0);
            F32(r, "+0x38", 2000 * scale);
            F32(r, "+0x68", angle ?? 0);
            U32(r, "+0x6c", angle.HasValue ? 1u : 0);
            U32(r, "+0x3c", 1);
            Zeros(r, 0x40, 0x44);
            F32(r, "+0x70", near);
            U32(r, "+0x74", 0);
            F32(r, "+0x78", 2500 * scale);
            F32(r, "+0x48", distance);
            U32(r, "+0x60", paced ? 1u : 0);
            if (paced)
                U32(r, "+0x64", mode);
            Zeros(r, 0x4c, 0x50);
            U16(r, "+0x2c", (uint)x);
            U16(r, "+0x2e", (uint)y);
        }
    }
}
