// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save.Ai
{
    // Whether two controllers tell a person the same: the same objects in the same places with the same settings
    // (docs/formats/savegame.md 5.10). What they keep while they run (planned paths, times, where a loop is, the foe) is
    // left out, but not the step a run-once sequence has reached.
    public static class AiOrderCompare
    {
        static readonly Dictionary<int, string[]> Settings = new Dictionary<int, string[]>
        {
            { 7, new[] { "+0x8", "+0xc" } },
            { 0xf, new[] { "count", "+0xc" } },
            { 0x11, new[] { "+0xc", "+0xe", "+0x10", "+0x14b" } },
            { 0x13, new[] { "+0x10" } },
            { 0x26, new[] { "+0x4", "+0x8", "+0x24" } },
            { 0x29, new[] { "+0x84", "+0x86", "+0x6c", "+0x48", "+0x60", "+0x64", "+0x70" } },
            { 0x2b, new[] { "+0x80", "+0x82", "+0x84", "+0x86" } },
            { 0x37, new[] { "+0x10" } },
            { 0x3a, new[] { "+0x10", "+0x12", "+0x18" } },
            { 0x3b, new[] { "+0xc", "+0x18" } },
            { 0x3c, new[] { "+0xc" } },
            { 0x40, new[] { "+0x4" } },
        };

        // The parts that belong to the orders; the others (a path under way) come and go.
        static readonly string[] Parts = { "+0x4", "+0x8", "item", "+0x40", "+0x88" };

        public static bool Same(AiShared a, AiShared b)
        {
            if (a == null || b == null)
                return a == b;
            if (a.Family != b.Family || a.ClassId != b.ClassId)
                return false;
            if (a.Family != AiFamily.Poly)
                return a.ClassId == 4 || a.ClassId == 3 ? Equal(a, b, "+0x4") && Equal(a, b, "+0x6") : Equal(a, b, "+0x8");
            string[] settings;
            if (Settings.TryGetValue(a.ClassId, out settings))
                foreach (string s in settings)
                    if (!Equal(a, b, s) && !(a.ClassId == 0x29 && Approaches(a) && s.StartsWith("+0x8", StringComparison.Ordinal)))
                        return false;
            if (a.ClassId == 0xf && a.Body.U32("+0xc") == 0 && Step(a) != Step(b))
                return false;
            if (a.ClassId == 0x26 && !SameFlags(a.Body, b.Body))
                return false;
            if (a.ClassId == 0x37 && !SameAttack(a.Body, b.Body))
                return false;
            string faces = a.ClassId == 0x29 ? "+0x6c" : a.ClassId == 0x3a ? "+0x18" : null;   // MoveCDir, KeepPositionD: the way to face
            if (faces != null && a.Body.U32(faces) != 0 && !Equal(a, b, a.ClassId == 0x29 ? "+0x68" : "+0x14"))
                return false;
            List<AiShared> x = PartsOf(a), y = PartsOf(b);
            if (x.Count != y.Count)
                return false;
            for (int i = 0; i < x.Count; i++)
                if (!Same(x[i], y[i]))
                    return false;
            return true;
        }

        // Engage: the place is where its target stood then.
        static bool Approaches(AiShared a) { return a.Body.U32("+0x48") != 0; }

        static int Step(AiShared sequence) { return Math.Max(0, (int)sequence.Body.U32("current")); }

        // Capture: the script flags it sets at its frames.
        static bool SameFlags(AiRecord a, AiRecord b)
        {
            AiField x = a.Find("+0xc"), y = b.Find("+0xc");
            if (x == null || y == null)
                return x == y;
            List<AiRecord> m = (List<AiRecord>)x.Data, n = (List<AiRecord>)y.Data;
            if (m.Count != n.Count)
                return false;
            for (int i = 0; i < m.Count; i++)
                if (!string.Equals((string)m[i].Find("+0x0").Data, (string)n[i].Find("+0x0").Data, StringComparison.OrdinalIgnoreCase))
                    return false;
            return true;
        }

        static bool SameAttack(AiRecord a, AiRecord b)
        {
            AiRecord x = (AiRecord)a.Find("+0x6c").Data, y = (AiRecord)b.Find("+0x6c").Data;
            List<AiRecord> m = (List<AiRecord>)x.Find("entries").Data, n = (List<AiRecord>)y.Find("entries").Data;
            AiField p = ((AiRecord)a.Find("+0x70").Data).Find("type"), q = ((AiRecord)b.Find("+0x70").Data).Find("type");
            if (m.Count != n.Count || x.U32("+0x28") != y.U32("+0x28") || (p == null ? 0 : p.Value) != (q == null ? 0 : q.Value))
                return false;
            for (int i = 0; i < m.Count; i++)
                foreach (string s in new[] { "+0x8", "+0xc", "+0x1c" })
                    if (m[i].U32(s) != n[i].U32(s))
                        return false;
            return true;
        }

        static List<AiShared> PartsOf(AiShared a)
        {
            List<AiShared> l = new List<AiShared>();
            foreach (AiField f in a.Body.Fields)
                if (f.Data is AiRef r && r.Target != null && Array.IndexOf(Parts, f.Name) >= 0)
                    l.Add(r.Target);
            return l;
        }

        static bool Equal(AiShared a, AiShared b, string name)
        {
            AiField x = a.Body.Find(name), y = b.Body.Find(name);
            if (x == null || y == null)
                return x == y;
            if (x.Data is string s)
                return string.Equals(s, y.Data as string, StringComparison.OrdinalIgnoreCase);
            if (x.Data is uint[] u)
                return y.Data is uint[] v && u.AsSpan().SequenceEqual(v);
            return x.Value == y.Value;
        }
    }
}
