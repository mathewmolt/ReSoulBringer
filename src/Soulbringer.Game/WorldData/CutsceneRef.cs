// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // A cutscene (camera-moving or letterboxed block) and the condition that fires it.
    public class CutsceneRef
    {
        public string Level;
        public string Where;
        public string Name;
        public string Condition;
        public List<string> Cameras = new List<string>();
        public List<string> Characters = new List<string>();
        public int Lines;
    }
}
