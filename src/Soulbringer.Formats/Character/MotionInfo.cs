// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Character
{
    // One line of a motion set's Info.txt: "AHL1 swinghl 88 169 97 /strike 0". The ints are the action window
    // start/end and the hit frame (docs/mechanics/animation.md A9); a missing hit frame defaults to (a + b) / 2.
    public class MotionInfoEntry
    {
        public string Clip;        // clip name in the set ("AHL1")
        public string Action;      // action word ("swinghl", "blockhl", "draw", "direct", "turn" ...)
        public int Start = -1;     // +0x30
        public int End = -1;       // +0x34
        public int Hit = -1;       // +0x38
        public int Strike = -1;    // "/strike N" comment (not read by the game: the strike index is the attack line order)
    }

    // mcap/<type>/<SET>/Info.txt. '/' starts a comment; blank and comment-only lines are skipped.
    // was: ai_parse_anim_action_line_add_entry (ai 0x1003cba0)
    public class MotionInfo
    {
        public List<MotionInfoEntry> Entries = new List<MotionInfoEntry>();

        public static MotionInfo Parse(string text)
        {
            MotionInfo m = new MotionInfo();
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                int slash = raw.IndexOf('/');
                string body = slash >= 0 ? raw.Substring(0, slash) : raw;
                string comment = slash >= 0 ? raw.Substring(slash + 1) : "";
                string[] t = body.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (t.Length < 2)
                    continue;
                MotionInfoEntry e = new MotionInfoEntry();
                e.Clip = t[0];
                e.Action = t[1];
                if (t.Length > 2) e.Start = Int(t[2]);
                if (t.Length > 3) e.End = Int(t[3]);
                if (t.Length > 4) e.Hit = Int(t[4]);
                else if (e.Start >= 0 && e.End >= 0) e.Hit = (e.Start + e.End) / 2;
                string[] c = comment.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (c.Length >= 2 && string.Equals(c[0], "strike", StringComparison.OrdinalIgnoreCase))
                    e.Strike = Int(c[1]);
                m.Entries.Add(e);
            }
            return m;
        }

        // Attack action words: their lines are numbered in file order, the strike index of actions.dat moves
        // (+0x16). was: ai_parse_anim_action_line_add_entry (ai 0x1003cba0)
        public static bool IsAttackWord(string w)
        {
            string a = w.ToLowerInvariant();
            return a.StartsWith("swing") || a.StartsWith("overhead") || a.StartsWith("lunge") || a.StartsWith("uppercut")
                || a == "unblockable";
        }

        // The attack lines in strike order.
        public List<MotionInfoEntry> Attacks()
        {
            List<MotionInfoEntry> l = new List<MotionInfoEntry>();
            foreach (MotionInfoEntry e in Entries)
            {
                if (IsAttackWord(e.Action))
                    l.Add(e);
            }
            return l;
        }

        public MotionInfoEntry Find(string clip)
        {
            foreach (MotionInfoEntry e in Entries)
            {
                if (string.Equals(e.Clip, clip, StringComparison.OrdinalIgnoreCase))
                    return e;
            }
            return null;
        }

        public MotionInfoEntry ByStrike(int strike)
        {
            List<MotionInfoEntry> a = Attacks();
            return strike >= 0 && strike < a.Count ? a[strike] : null;
        }

        static int Int(string s)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : -1;
        }
    }
}
