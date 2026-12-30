// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Soulbringer.Dialogue;

namespace Soulbringer.Ui
{
    // NF-034 The credits menu's own data files (src/Soulbringer.Game/Ui/Frontend/*.txt, copied next to the program
    // into frontend/): the rebuild's credits roll and the licensing page. Plain text so they are easy to extend.
    public static class FrontendData
    {
        public const string DirVariable = "SB_FRONTEND_DIR";
        public const string RemakeCreditsFile = "remake-credits.txt";
        public const string LicensingFile = "licensing.txt";

        // frontend/ next to the program, else the source folder found upwards from it (tests, dotnet run).
        public static string Dir()
        {
            string env = Environment.GetEnvironmentVariable(DirVariable);
            if (!string.IsNullOrEmpty(env) && Directory.Exists(env))
                return env;
            string local = Path.Combine(AppContext.BaseDirectory, "frontend");
            if (Directory.Exists(local))
                return local;
            DirectoryInfo d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null)
            {
                string src = Path.Combine(d.FullName, "src", "Soulbringer.Game", "Ui", "Frontend");
                if (Directory.Exists(src))
                    return src;
                d = d.Parent;
            }
            return null;
        }

        // The file's text, or null when it is missing.
        public static string Read(string file)
        {
            string dir = Dir();
            if (dir == null)
                return null;
            string path = Path.Combine(dir, file);
            try
            {
                return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        // The remake roll as an Epilogue credits list: each row's text gets a generated id in CreditText, so the
        // original's roll (EpilogueView.BuildCredits) draws it unchanged. "a | b" = two columns, a blank line = an
        // empty row, "#" = comment. Trailing empty rows are dropped (the roll ends when its last row leaves).
        public static Epilogue ParseRoll(string text, int lineHeight)
        {
            Epilogue e = new Epilogue();
            e.CreditLineHeight = lineHeight;
            e.CreditText = new Soulbringer.Formats.Text.LangText();
            StringBuilder data = new StringBuilder();
            List<string> rows = new List<string>();
            int n = 0;
            foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("#"))
                    continue;
                if (line.Trim().Length == 0)
                {
                    rows.Add("* *");
                    continue;
                }
                string left = line, right = null;
                int bar = line.IndexOf('|');
                if (bar >= 0)
                {
                    left = line.Substring(0, bar).Trim();
                    right = line.Substring(bar + 1).Trim();
                }
                else
                    left = line.Trim();
                rows.Add(Id(e, left, ref n) + " " + Id(e, right, ref n));
            }
            while (rows.Count > 0 && rows[rows.Count - 1] == "* *")
                rows.RemoveAt(rows.Count - 1);
            while (rows.Count > 0 && rows[0] == "* *")
                rows.RemoveAt(0);
            foreach (string r in rows)
                data.Append(r).Append('\n');
            e.CreditsData = data.ToString();
            e.ResetCredits();
            return e;
        }

        static string Id(Epilogue e, string text, ref int n)
        {
            if (string.IsNullOrEmpty(text))
                return "*";
            string id = "rb" + (n++).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
            e.CreditText.Keys.Add(id);
            e.CreditText.Table[id] = text;
            return id;
        }

        // One block of the licensing page.
        public class Paragraph
        {
            public bool Heading;
            public string Text;
        }

        // "## " headings, "# " comments, lines joined into paragraphs until a blank line.
        public static List<Paragraph> ParsePage(string text)
        {
            List<Paragraph> list = new List<Paragraph>();
            StringBuilder cur = new StringBuilder();
            foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("## "))
                {
                    Flush(list, cur);
                    list.Add(new Paragraph { Heading = true, Text = line.Substring(3).Trim() });
                    continue;
                }
                if (line.StartsWith("#"))
                    continue;
                if (line.Length == 0)
                {
                    Flush(list, cur);
                    continue;
                }
                if (cur.Length > 0)
                    cur.Append(' ');
                cur.Append(line);
            }
            Flush(list, cur);
            return list;
        }

        static void Flush(List<Paragraph> list, StringBuilder cur)
        {
            if (cur.Length == 0)
                return;
            list.Add(new Paragraph { Text = cur.ToString() });
            cur.Clear();
        }
    }
}
