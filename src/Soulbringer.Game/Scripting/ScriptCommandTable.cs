// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Scripting
{
    // Keyword -> bound commands. was: the handler chain at interpreter +0x20 (script_register_builtin_commands
    // 0x5f3fc0): flag, message/fx, profile/quest, character/dialog/door, camera, world/fx/sound, person control.
    public class ScriptCommandTable
    {
        public Dictionary<string, List<ScriptCommand>> Commands = new Dictionary<string, List<ScriptCommand>>(StringComparer.OrdinalIgnoreCase);

        public void Add(string name, int minWords, int maxWords, ScriptHandler handler)
        {
            ScriptCommand c = new ScriptCommand();
            c.Name = name;
            c.MinWords = minWords;
            c.MaxWords = maxWords;
            c.Handler = handler;
            List<ScriptCommand> list;
            if (!Commands.TryGetValue(name, out list))
            {
                list = new List<ScriptCommand>();
                Commands[name] = list;
            }
            list.Add(c);
        }

        public void Add(string name, int words, ScriptHandler handler)
        {
            Add(name, words, words, handler);
        }

        public ScriptCommand Find(string name, int words)
        {
            List<ScriptCommand> list;
            if (!Commands.TryGetValue(name, out list))
                return null;
            foreach (ScriptCommand c in list)
            {
                if (c.Accepts(words))
                    return c;
            }
            return null;
        }

        public bool Has(string name)
        {
            return Commands.ContainsKey(name);
        }
    }
}
