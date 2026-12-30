// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // A bound command: keyword (case-insensitive) and the word counts it accepts (keyword included, as the
    // original's argc). The original only matches a keyword with its exact argc; other counts fall through.
    public class ScriptCommand
    {
        public string Name;
        public int MinWords;
        public int MaxWords;
        public ScriptHandler Handler;

        public bool Accepts(int words)
        {
            return words >= MinWords && words <= MaxWords;
        }
    }
}
