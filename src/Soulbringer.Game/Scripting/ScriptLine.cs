// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // One command line of a block: its 1-based line number in the file and its words (quotes removed).
    public class ScriptLine
    {
        public int Number;
        public string[] Words;
        public ScriptExpr Expr;     // IF / WHILE condition, parsed on first use
        public string ExprError;
        public bool ExprParsed;

        public string Word0()
        {
            return Words[0];
        }

        public bool Is(string keyword)
        {
            return string.Equals(Words[0], keyword, System.StringComparison.OrdinalIgnoreCase);
        }

        public override string ToString()
        {
            return string.Join(" ", Words);
        }
    }
}
