// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Scripting
{
    // A VIG trigger or IF/WHILE condition: words split further at ! && || ( ) into tokens, `!` binds tightest, then
    // &&, then ||; evaluation short-circuits left to right, which matters because MSG- queries consume their message.
    // A single & or | is an error. TRUE/FALSE are constants; every other token is a query (IScriptAtoms).
    // was: script_interp_split_expr_tokens (0x61a670), script_interp_classify_expr_tokens (0x61a2d4),
    // script_cond_eval_level (0x619df4): the original walks the token list by paren depth with the same result.
    public class ScriptExpr
    {
        public ScriptExprKind Kind;
        public string Text;     // Atom
        public ScriptExpr A, B; // Not: A; And/Or: A, B

        // Splits the words into tokens; null and an error text on a lone & or |.
        public static List<string> Tokens(List<string> words, int first, out string error)
        {
            List<string> tokens = new List<string>();
            error = null;
            for (int w = first; w < words.Count; w++)
            {
                string s = words[w];
                int i = 0;
                while (i < s.Length)
                {
                    char c = s[i];
                    if (c == '&' || c == '|')
                    {
                        if (i + 1 < s.Length && s[i + 1] == c)
                        {
                            tokens.Add(s.Substring(i, 2));
                            i += 2;
                            continue;
                        }
                        error = "single " + c + " in " + s;
                        return null;
                    }
                    if (c == '!' || c == '(' || c == ')')
                    {
                        tokens.Add(c.ToString());
                        i++;
                        continue;
                    }
                    if (c == ' ')
                    {
                        i++;
                        continue;
                    }
                    int start = i;
                    while (i < s.Length && !Split(s[i]))
                        i++;
                    tokens.Add(s.Substring(start, i - start));
                }
            }
            return tokens;
        }

        static bool Split(char c)
        {
            return c == '!' || c == '&' || c == '|' || c == '(' || c == ')' || c == ' ';
        }

        // Parses words[first..]; null with an error text when malformed.
        public static ScriptExpr Parse(List<string> words, int first, out string error)
        {
            List<string> tokens = Tokens(words, first, out error);
            if (tokens == null)
                return null;
            if (tokens.Count == 0)
            {
                error = "empty condition";
                return null;
            }
            int pos = 0;
            ScriptExpr e = ParseOr(tokens, ref pos, ref error);
            if (error == null && pos != tokens.Count)
                error = "unexpected " + tokens[pos];
            return error == null ? e : null;
        }

        static ScriptExpr ParseOr(List<string> t, ref int pos, ref string error)
        {
            ScriptExpr left = ParseAnd(t, ref pos, ref error);
            while (error == null && pos < t.Count && t[pos] == "||")
            {
                pos++;
                ScriptExpr right = ParseAnd(t, ref pos, ref error);
                left = Node(ScriptExprKind.Or, left, right);
            }
            return left;
        }

        static ScriptExpr ParseAnd(List<string> t, ref int pos, ref string error)
        {
            ScriptExpr left = ParseUnary(t, ref pos, ref error);
            while (error == null && pos < t.Count && t[pos] == "&&")
            {
                pos++;
                ScriptExpr right = ParseUnary(t, ref pos, ref error);
                left = Node(ScriptExprKind.And, left, right);
            }
            return left;
        }

        static ScriptExpr ParseUnary(List<string> t, ref int pos, ref string error)
        {
            if (pos >= t.Count)
            {
                error = "condition ends early";
                return null;
            }
            string s = t[pos];
            if (s == "!")
            {
                pos++;
                return Node(ScriptExprKind.Not, ParseUnary(t, ref pos, ref error), null);
            }
            if (s == "(")
            {
                pos++;
                ScriptExpr inner = ParseOr(t, ref pos, ref error);
                if (error != null)
                    return null;
                if (pos >= t.Count || t[pos] != ")")
                {
                    error = "missing )";
                    return null;
                }
                pos++;
                return inner;
            }
            if (s == ")" || s == "&&" || s == "||")
            {
                error = "unexpected " + s;
                return null;
            }
            pos++;
            ScriptExpr e = new ScriptExpr();
            if (string.Equals(s, "TRUE", StringComparison.OrdinalIgnoreCase))
                e.Kind = ScriptExprKind.True;
            else if (string.Equals(s, "FALSE", StringComparison.OrdinalIgnoreCase))
                e.Kind = ScriptExprKind.False;
            else
            {
                e.Kind = ScriptExprKind.Atom;
                e.Text = s;
            }
            return e;
        }

        static ScriptExpr Node(ScriptExprKind kind, ScriptExpr a, ScriptExpr b)
        {
            ScriptExpr e = new ScriptExpr();
            e.Kind = kind;
            e.A = a;
            e.B = b;
            return e;
        }

        // was: script_cond_eval_b (0x602ff4)
        public bool Eval(IScriptAtoms atoms)
        {
            switch (Kind)
            {
                case ScriptExprKind.True: return true;
                case ScriptExprKind.False: return false;
                case ScriptExprKind.Atom: return atoms.Atom(Text);
                case ScriptExprKind.Not: return !A.Eval(atoms);
                case ScriptExprKind.And: return A.Eval(atoms) && B.Eval(atoms);
                case ScriptExprKind.Or: return A.Eval(atoms) || B.Eval(atoms);
            }
            return false;
        }
    }
}
