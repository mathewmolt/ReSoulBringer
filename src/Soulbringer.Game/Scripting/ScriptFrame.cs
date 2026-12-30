// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Scripting
{
    // One running block: the next line to execute and the open IF/WHILE frames. RunS pushes a frame on top of the
    // caller's, which continues after the called block ends. was: the 0xc-byte frame of script_run_node_frame
    // (0x618fe0): +0 current line, +4 node, +8 previous frame; the block stack at interpreter +4 (kind 1 IF, 2 WHILE)
    public class ScriptFrame
    {
        public ScriptBlock Block;
        public ScriptWait SuspendedWait;
        public double SuspendedSince;
        public bool SuspendedAdvance;
        public int Pc;                                  // index into Block.Lines; past the end = finished
        public List<int> Open = new List<int>();        // per open IF: -1; per open WHILE: its line index
    }
}
