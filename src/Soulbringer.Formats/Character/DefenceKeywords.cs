// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Character
{
    // mcap/KEYWORDS.TXT: which defence words answer an attack word ("swinghl": blockhl, dodgebackh). An attack word
    // stands on a line of its own; "block=<word>" lines under it name its answers, each with "height=all" (the only
    // height in the shipped file). "unblockable" has none, "..._ob" words only a block, "..._od" words only a dodge.
    // was: the range table asked by ai_range_table_match, as ai_task_try_start_synced_response_anim (ai 0x10028970) does
    public class DefenceKeywords
    {
        public Dictionary<string, List<string>> Answers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        public static DefenceKeywords Parse(string text)
        {
            DefenceKeywords k = new DefenceKeywords();
            List<string> answers = null;
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0)
                    continue;
                int eq = line.IndexOf('=');
                if (eq < 0)
                {
                    answers = new List<string>();
                    k.Answers[line] = answers;
                }
                else if (answers != null && string.Equals(line.Substring(0, eq).Trim(), "block", StringComparison.OrdinalIgnoreCase))
                    answers.Add(line.Substring(eq + 1).Trim());
            }
            return k;
        }

        public bool Answer(string attack, string defence)
        {
            List<string> answers;
            if (!Answers.TryGetValue(attack, out answers))
                return false;
            foreach (string a in answers)
            {
                if (string.Equals(a, defence, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
