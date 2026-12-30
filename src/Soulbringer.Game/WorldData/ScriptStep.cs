// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Scripting;

namespace Soulbringer.WorldData
{
    // One command line reached from a block, with the IF / SWITCH conditions it sits under and the RunS
    // chain that led to it (empty when it is in the block itself).
    public class ScriptStep
    {
        public ScriptBlock Block;   // the block the line is in
        public ScriptLine Line;
        public string Guard = "";   // "gt_X && !(mj_Y)": the enclosing IF / ELSE / CASE conditions, "" = none
        public string Via = "";     // "RunS MadGuardPatrolAOrders" chain from the walked block

        public string Where()
        {
            return Block.File + ":" + Line.Number + " " + Block.Name;
        }
    }
}
