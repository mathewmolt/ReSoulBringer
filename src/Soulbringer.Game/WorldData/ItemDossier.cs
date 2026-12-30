// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.WorldData
{
    // An item of the level: a nwobj.dat placement (ground item or container with contents) or an rtr.dat
    // object message (c_r_<label> container, sign, bell ...).
    public class ItemDossier
    {
        public string Source;     // nwobj | rtr
        public string Label;
        public string Template;   // obj.dat id
        public string Name;       // e_obj.uni name of the template
        public int X, Y;
        public bool AutoPlace;
        public List<string> Contents = new List<string>();
        public List<string> UsedBy = new List<string>();
    }
}
