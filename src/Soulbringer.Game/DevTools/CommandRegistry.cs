// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Text;

namespace Soulbringer.DevTools
{
    // The console's commands by name. A line is split into words (spaces; "double quotes" keep spaces), the
    // first word names the command, with or without a leading "--" ("--teleport jetty" = "teleport jetty"),
    // matched case-insensitively like the original's crt_stricmp keyword chain.
    // was: console_tokenize_and_run_command (0x49e3f4) + console_exec_game_command (0x496ea8)
    public class CommandRegistry
    {
        List<ConsoleCommand> commands = new List<ConsoleCommand>();

        public List<ConsoleCommand> Commands()
        {
            return commands;
        }

        public ConsoleCommand Add(string name, string usage, string help, string original, int minArgs, int maxArgs,
            ConsoleHandler handler)
        {
            ConsoleCommand c = new ConsoleCommand();
            c.Name = name.ToLowerInvariant();
            c.Usage = usage;
            c.Help = help;
            c.Original = original;
            c.MinArgs = minArgs;
            c.MaxArgs = maxArgs;
            c.Handler = handler;
            int at = 0;
            while (at < commands.Count && string.CompareOrdinal(commands[at].Name, c.Name) < 0)
                at++;
            commands.Insert(at, c);
            return c;
        }

        // "--name", "-name" or "name" -> "name" (lower case).
        public static string StripDashes(string word)
        {
            int i = 0;
            while (i < word.Length && i < 2 && word[i] == '-')
                i++;
            return word.Substring(i).ToLowerInvariant();
        }

        public ConsoleCommand Find(string word)
        {
            string name = StripDashes(word);
            foreach (ConsoleCommand c in commands)
            {
                if (c.Name == name)
                    return c;
            }
            return null;
        }

        // Splits a line into words: runs of spaces separate, "..." groups (quotes removed).
        public static List<string> Tokenize(string line)
        {
            List<string> words = new List<string>();
            StringBuilder word = new StringBuilder();
            bool quoted = false;
            bool any = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"')
                {
                    quoted = !quoted;
                    any = true;
                }
                else if ((ch == ' ' || ch == '\t') && !quoted)
                {
                    if (any)
                        words.Add(word.ToString());
                    word.Clear();
                    any = false;
                }
                else
                {
                    word.Append(ch);
                    any = true;
                }
            }
            if (any)
                words.Add(word.ToString());
            return words;
        }

        // Runs one line; false when the line was empty or the command unknown / had wrong arguments.
        public bool Execute(DevConsole console, string line)
        {
            List<string> words = Tokenize(line);
            if (words.Count == 0)
                return false;
            ConsoleCommand c = Find(words[0]);
            if (c == null)
            {
                console.Print("Unknown command '" + words[0] + "'. Type --help for the list.");
                return false;
            }
            int argc = words.Count - 1;
            if (argc < c.MinArgs || (c.MaxArgs >= 0 && argc > c.MaxArgs))
            {
                console.Print("usage: --" + c.Usage);
                return false;
            }
            string[] args = new string[words.Count];
            args[0] = c.Name;
            for (int i = 1; i < words.Count; i++)
                args[i] = words[i];
            try
            {
                c.Handler(console, args);
            }
            catch (FormatException)
            {
                console.Print("usage: --" + c.Usage);
                return false;
            }
            catch (Exception e)
            {
                // A debug command must never take the game down.
                console.Print(c.Name + ": " + e.GetType().Name + ": " + e.Message);
                return false;
            }
            return true;
        }

        // Tab completion of `line`: completes the command name (first word) or, with a completer, the last
        // argument. Returns the new line (unchanged when nothing matches) and fills `matches` with every
        // candidate for the word, so the console can list them when there are several.
        public string Complete(string line, List<string> matches)
        {
            matches.Clear();
            List<string> words = Tokenize(line);
            bool newWord = line.Length == 0 || line[line.Length - 1] == ' ';
            if (words.Count == 0 || (words.Count == 1 && !newWord))
            {
                string typed = words.Count == 0 ? "" : words[0];
                string dashes = typed.StartsWith("--") ? "--" : (typed.StartsWith("-") ? "-" : "");
                string prefix = StripDashes(typed);
                foreach (ConsoleCommand c in commands)
                {
                    if (c.Name.StartsWith(prefix, StringComparison.Ordinal))
                        matches.Add(c.Name);
                }
                if (matches.Count == 0)
                    return line;
                string common = CommonPrefix(matches);
                return dashes + common + (matches.Count == 1 ? " " : "");
            }
            ConsoleCommand cmd = Find(words[0]);
            if (cmd == null || cmd.Completer == null)
                return line;
            int index = newWord ? words.Count : words.Count - 1;
            string argPrefix = newWord ? "" : words[words.Count - 1];
            string[] candidates = cmd.Completer(index);
            if (candidates == null)
                return line;
            foreach (string s in candidates)
            {
                if (s.StartsWith(argPrefix, StringComparison.OrdinalIgnoreCase))
                    matches.Add(s);
            }
            if (matches.Count == 0)
                return line;
            string head = newWord ? line : line.Substring(0, line.Length - argPrefix.Length);
            return head + CommonPrefix(matches) + (matches.Count == 1 ? " " : "");
        }

        static string CommonPrefix(List<string> list)
        {
            string p = list[0];
            for (int i = 1; i < list.Count; i++)
            {
                int n = 0;
                while (n < p.Length && n < list[i].Length && char.ToLowerInvariant(p[n]) == char.ToLowerInvariant(list[i][n]))
                    n++;
                p = p.Substring(0, n);
            }
            return p;
        }
    }
}
