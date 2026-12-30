// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.DevTools
{
    // The in-game developer console (opened with the key left of 1: '§' on Nordic layouts, '`' on US).
    // Engine-free: the host forwards typed characters and editing keys and draws Lines / Input / Cursor.
    // The original had a hidden dev console too (enabled by cv.txt, docs/mechanics/console.md); this one is the
    // rebuild's own, with a small set of testing commands (GameCommands).
    // was: g_dev_console (console_toggle_input 0x49e590, console_print_line 0x4d8864)
    public class DevConsole
    {
        public const int MaxLines = 500;
        public const int MaxHistory = 100;

        public bool IsOpen;
        public List<string> Lines = new List<string>();
        public string Input = "";
        public int Cursor;               // insert position in Input
        public int Scroll;               // lines scrolled back from the newest
        public int PageLines = 10;       // lines PageUp/PageDown move (the host sets it to the visible count)
        public List<string> History = new List<string>();
        public CommandRegistry Registry = new CommandRegistry();
        int historyAt = -1;              // -1: editing a new line
        string draft = "";
        List<string> matches = new List<string>();

        public void Print(string text)
        {
            string[] parts = text.Replace("\r", "").Split('\n');
            foreach (string p in parts)
                Lines.Add(p);
            while (Lines.Count > MaxLines)
                Lines.RemoveAt(0);
            Scroll = 0;
        }

        public void Clear()
        {
            Lines.Clear();
            Scroll = 0;
        }

        public void Open()
        {
            IsOpen = true;
        }

        public void Close()
        {
            IsOpen = false;
        }

        public void Toggle()
        {
            IsOpen = !IsOpen;
        }

        // A typed printable character goes in at the cursor.
        public void Type(char ch)
        {
            if (ch < ' ' || ch == (char)127)
                return;
            Input = Input.Insert(Cursor, ch.ToString());
            Cursor++;
        }

        // Runs `line` as if typed (echoed, kept in the history).
        public void Submit(string line)
        {
            Print("> " + line);
            string trimmed = line.Trim();
            if (trimmed.Length > 0 && (History.Count == 0 || History[History.Count - 1] != trimmed))
            {
                History.Add(trimmed);
                if (History.Count > MaxHistory)
                    History.RemoveAt(0);
            }
            Registry.Execute(this, line);
        }

        public void Key(ConsoleEditKey key)
        {
            switch (key)
            {
                case ConsoleEditKey.Enter:
                    {
                        string line = Input;
                        Input = "";
                        Cursor = 0;
                        historyAt = -1;
                        Submit(line);
                        break;
                    }
                case ConsoleEditKey.Backspace:
                    if (Cursor > 0)
                    {
                        Input = Input.Remove(Cursor - 1, 1);
                        Cursor--;
                    }
                    break;
                case ConsoleEditKey.Delete:
                    if (Cursor < Input.Length)
                        Input = Input.Remove(Cursor, 1);
                    break;
                case ConsoleEditKey.Left:
                    if (Cursor > 0) Cursor--;
                    break;
                case ConsoleEditKey.Right:
                    if (Cursor < Input.Length) Cursor++;
                    break;
                case ConsoleEditKey.Home:
                    Cursor = 0;
                    break;
                case ConsoleEditKey.End:
                    Cursor = Input.Length;
                    break;
                case ConsoleEditKey.Up:
                    if (History.Count == 0)
                        break;
                    if (historyAt < 0)
                    {
                        draft = Input;
                        historyAt = History.Count - 1;
                    }
                    else if (historyAt > 0)
                        historyAt--;
                    SetInput(History[historyAt]);
                    break;
                case ConsoleEditKey.Down:
                    if (historyAt < 0)
                        break;
                    historyAt++;
                    if (historyAt >= History.Count)
                    {
                        historyAt = -1;
                        SetInput(draft);
                    }
                    else
                        SetInput(History[historyAt]);
                    break;
                case ConsoleEditKey.Tab:
                    {
                        string before = Input.Substring(0, Cursor);
                        string done = Registry.Complete(before, matches);
                        if (matches.Count > 1 && done == before)
                            Print(string.Join("  ", matches.ToArray()));
                        Input = done + Input.Substring(Cursor);
                        Cursor = done.Length;
                        break;
                    }
                case ConsoleEditKey.PageUp:
                    Scroll += PageLines;
                    if (Scroll > Lines.Count - 1) Scroll = System.Math.Max(0, Lines.Count - 1);
                    break;
                case ConsoleEditKey.PageDown:
                    Scroll -= PageLines;
                    if (Scroll < 0) Scroll = 0;
                    break;
                case ConsoleEditKey.Escape:
                    Close();
                    break;
            }
        }

        void SetInput(string text)
        {
            Input = text;
            Cursor = text.Length;
        }
    }
}
