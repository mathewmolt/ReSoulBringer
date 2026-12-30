// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;

namespace Soulbringer.Scripting
{
    // One parsed data/script/*.s file: its SETUP and VIG blocks in file order. Lines end at CR (the LF of a CRLF pair
    // is leading white space of the next line); the text after the last CR is never read, as in the original.
    // Loading stops at the first structure error (a command outside a block, END without a block, a block inside a
    // block, a block header with the wrong word count); the blocks before it are kept. Comment lines (`//...`, REM)
    // inside a block stay in it and execute as no-ops. was: script_load_file (0x603840)
    public class ScriptFile
    {
        public string Name;
        public List<ScriptBlock> Blocks = new List<ScriptBlock>();
        public List<string> Errors = new List<string>();
        public int LineCount;
        public int CommandCount;   // non-comment lines inside blocks

        public static ScriptFile Parse(byte[] data, string name)
        {
            return Parse(Encoding.Latin1.GetString(data), name);
        }

        public static ScriptFile Parse(string text, string name)
        {
            ScriptFile f = new ScriptFile();
            f.Name = name;
            string[] lines = text.Split('\r');
            ScriptBlock block = null;
            // The last piece has no CR: the original's reader hits EOF on it and stops without parsing it.
            for (int li = 0; li < lines.Length - 1; li++)
            {
                int number = li + 1;
                f.LineCount = number;
                List<string> argv = ScriptWords.Split(lines[li]);
                if (argv.Count == 0)
                    continue;
                ScriptBlockKind kind = Classify(argv[0]);
                if (kind == ScriptBlockKind.None)
                {
                    if (block != null)
                    {
                        ScriptLine l = new ScriptLine();
                        l.Number = number;
                        l.Words = argv.ToArray();
                        block.Lines.Add(l);
                        if (!IsComment(argv[0]))
                            f.CommandCount++;
                        continue;
                    }
                    if (IsComment(argv[0]))
                        continue;
                    f.Errors.Add(name + ":" + number + ": command not inside a SETUP/VIG block: " + string.Join(" ", argv));
                    break;
                }
                if (kind == ScriptBlockKind.End)
                {
                    if (block == null)
                    {
                        f.Errors.Add(name + ":" + number + ": END without a block");
                        break;
                    }
                    block = null;
                    continue;
                }
                if (block != null)
                {
                    f.Errors.Add(name + ":" + number + ": " + argv[0] + " inside block " + block.Name);
                    break;
                }
                if (argv.Count == 1 && kind == ScriptBlockKind.Setup)
                {
                    block = f.Add(ScriptBlockKind.Setup, "setup", null, number);
                }
                else if (kind == ScriptBlockKind.Vig && argv.Count >= 2)
                {
                    List<string> cond = null;
                    if (argv.Count > 2)
                        cond = argv.GetRange(2, argv.Count - 2);
                    block = f.Add(ScriptBlockKind.Vig, argv[1], cond, number);
                    if (cond != null)
                    {
                        string error;
                        block.Trigger = ScriptExpr.Parse(cond, 0, out error);
                        if (error != null)
                            f.Errors.Add(name + ":" + number + ": condition of " + argv[1] + ": " + error);
                    }
                }
                else if (argv.Count == 2)
                {
                    block = f.Add(kind, argv[1], null, number);
                }
                else
                {
                    f.Errors.Add(name + ":" + number + ": wrong number of words in block header: " + string.Join(" ", argv));
                    break;
                }
            }
            return f;
        }

        ScriptBlock Add(ScriptBlockKind kind, string blockName, List<string> cond, int line)
        {
            ScriptBlock b = new ScriptBlock();
            b.File = Name;
            b.Kind = kind;
            b.Name = blockName;
            b.Condition = cond;
            b.Line = line;
            Blocks.Add(b);
            return b;
        }

        public static ScriptBlockKind Classify(string word)
        {
            if (string.Equals(word, "SETUP", StringComparison.OrdinalIgnoreCase)) return ScriptBlockKind.Setup;
            if (string.Equals(word, "VIG", StringComparison.OrdinalIgnoreCase)) return ScriptBlockKind.Vig;
            if (string.Equals(word, "END", StringComparison.OrdinalIgnoreCase)) return ScriptBlockKind.End;
            return ScriptBlockKind.None;
        }

        // `//...` (as a word prefix) and REM lines: kept, executed as no-ops.
        public static bool IsComment(string word)
        {
            return word.StartsWith("//", StringComparison.Ordinal) || string.Equals(word, "REM", StringComparison.OrdinalIgnoreCase);
        }

        public ScriptBlock Find(string blockName)
        {
            foreach (ScriptBlock b in Blocks)
            {
                if (string.Equals(b.Name, blockName, StringComparison.OrdinalIgnoreCase))
                    return b;
            }
            return null;
        }
    }
}
