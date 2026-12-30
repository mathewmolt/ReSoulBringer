// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // A named place of the level (tele.dat / spos.dat / hexstone.dat point, areas.dat area, cam.dat camera,
    // doors.dat door) and the script blocks that use it.
    public class PointDossier
    {
        public string Name;
        public string Table;     // tele | spos | hexstone | area | cam | door
        public int X, Y, W, H;   // point: position and rectangle; area: bounding box; cam: eye x, y
        public string Message;   // tele.dat message (m_ = within the level, t_ = travel), door state, cam target
        public string Effect;    // what entering / using it does
        public List<string> UsedBy = new List<string>();
    }
}
