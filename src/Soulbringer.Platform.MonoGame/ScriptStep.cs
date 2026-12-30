// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Actors;

namespace Soulbringer.Platform.MonoGame
{
    // One step of a scripted play run: keys held for a time. Text form "keys:seconds" separated by commas;
    // keys = any of W A S D, R (run), _ (none), "y<counts/s>" to turn the camera, E (interact), L (left click),
    // "M<x>/<y>" (cursor at virtual 640x480 x, y), I (open the inventory screen), N (open the map), X (skip the running cutscene),
    // Q (draw / sheathe), 1..5 (HUD action slot), 6 / 9 (quick save / quick load), C (the next --console line starting with @), e.g. "W:2,RWD:1.5,y200:1,M320/200L:1".
    public class ScriptStep
    {
        public MoveInput Move;
        public float YawCountsPerSecond;
        public float Seconds;
        public int MouseX = -1, MouseY = -1;   // M<x>/<y>: virtual 640x480 cursor position from this step on
        public bool Interact;                  // E: use the nearest thing at the start of the step
        public bool Click;                     // L: left click at the cursor at the start of the step
        public bool Inventory;                 // I: open the inventory screen at the start of the step
        public bool Map;                       // N: open the map (the M key) at the start of the step
        public bool Hold;                      // H: the left button is held through the step (menus: drag and drop)
        public bool RightClick;                // G: right click at the cursor at the start of the step (menus: item info)
        public bool Escape;                    // K: Esc pressed at the start of the step (menus)
        public bool Shift;                     // F: Shift held (menus: take one from a stack)
        public bool Console;                   // C: run the next deferred --console line ("@...") at the start of the step
        public bool Draw;                      // Q: draw / sheathe the hero's weapon at the start of the step
        public int Slot = -1;                  // 1..5: run that HUD action slot at the start of the step (weapon moves queue)
        public bool QuickSave, QuickLoad;      // 6 / 9: F6 / F9 at the start of the step
        public bool SkipCutscene;              // X: skip the running vignette (the original's Esc) at the start of the step

        public static List<ScriptStep> Parse(string text)
        {
            List<ScriptStep> steps = new List<ScriptStep>();
            foreach (string part in text.Split(','))
            {
                int colon = part.LastIndexOf(':');
                ScriptStep s = new ScriptStep();
                s.Seconds = float.Parse(part.Substring(colon + 1), CultureInfo.InvariantCulture);
                string keys = part.Substring(0, colon).Trim().ToUpperInvariant();
                for (int i = 0; i < keys.Length; i++)
                {
                    char c = keys[i];
                    if (c == 'W') s.Move.Forward += 1;
                    else if (c == 'S') s.Move.Forward -= 1;
                    else if (c == 'D') s.Move.Right += 1;
                    else if (c == 'A') s.Move.Right -= 1;
                    else if (c == 'R') s.Move.Run = true;
                    else if (c == 'Y')
                    {
                        int end = i + 1;
                        while (end < keys.Length && (char.IsDigit(keys[end]) || keys[end] == '-' || keys[end] == '.'))
                            end++;
                        s.YawCountsPerSecond = float.Parse(keys.Substring(i + 1, end - i - 1), CultureInfo.InvariantCulture);
                        i = end - 1;
                    }
                    else if (c == 'E') s.Interact = true;
                    else if (c == 'L') s.Click = true;
                    else if (c == 'I') s.Inventory = true;
                    else if (c == 'N') s.Map = true;
                    else if (c == 'X') s.SkipCutscene = true;
                    else if (c == 'Q') s.Draw = true;
                    else if (c == 'C') s.Console = true;
                    else if (c >= '1' && c <= '5') s.Slot = c - '1';
                    else if (c == '6') s.QuickSave = true;
                    else if (c == '9') s.QuickLoad = true;
                    else if (c == 'H') s.Hold = true;
                    else if (c == 'F') s.Shift = true;
                    else if (c == 'G') s.RightClick = true;
                    else if (c == 'K') s.Escape = true;
                    else if (c == 'M')
                    {
                        int slash = keys.IndexOf('/', i);
                        int end = slash + 1;
                        while (end < keys.Length && char.IsDigit(keys[end]))
                            end++;
                        s.MouseX = int.Parse(keys.Substring(i + 1, slash - i - 1), CultureInfo.InvariantCulture);
                        s.MouseY = int.Parse(keys.Substring(slash + 1, end - slash - 1), CultureInfo.InvariantCulture);
                        i = end - 1;
                    }
                    else if (c != '_')
                        throw new FormatException("script: unknown key " + c);
                }
                steps.Add(s);
            }
            return steps;
        }
    }
}
