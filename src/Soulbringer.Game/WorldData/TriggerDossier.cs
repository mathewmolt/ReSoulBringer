// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // One block of the level's scripts: when it runs (its condition, classified) and what it starts.
    public class TriggerDossier
    {
        public string File;
        public string Name;
        public int Line;
        public string Condition;     // "SETUP", "FALSE" (subroutine for RunS), or the VIG condition
        public List<string> Kinds = new List<string>();   // setup | subroutine | talk | area | door | death | damage | timer | message | flag | level | item | choice | always
        public bool Cutscene;        // moves the camera (CamCut / CamPan) or letterboxes outside a talk
        public bool Letterbox;
        public List<string> Characters = new List<string>();
        public List<string> Cameras = new List<string>();    // cam.dat nodes used
        public List<string> Captures = new List<string>();   // vigmcap clips played
        public List<DialogueLine> Lines = new List<DialogueLine>();
        public List<string> FlagsRead = new List<string>();
        public List<string> FlagsSet = new List<string>();
        public List<string> FlagsCleared = new List<string>();
        public List<string> Quest = new List<string>();
        public List<string> Rewards = new List<string>();
        public List<string> Messages = new List<string>();   // PostMsg (t_ / m_ travel, i_ clicks ...)
        public List<string> Music = new List<string>();
        public List<string> Runs = new List<string>();       // RunS targets (already walked into)
        public List<string> Areas = new List<string>();      // areas.dat names its condition / lines test
        public int Commands;
    }
}
