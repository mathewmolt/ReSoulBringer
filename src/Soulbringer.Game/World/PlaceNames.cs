// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Audio;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Text;

namespace Soulbringer.World
{
    // In-game location names of tele points: data/tnames.dat (point -> tlNNNN) and lang/english/e_tnames.uni
    // (tlNNNN -> text). The travel map shows them over a stone (ui_button_get_tooltip_text 0x637994 looks the
    // stone's point up in the same message list).
    public class PlaceNames
    {
        List<PlaceSoundEntry> points = new List<PlaceSoundEntry>();
        LangText text;

        public static PlaceNames Load(IFileSystem fs)
        {
            PlaceNames n = new PlaceNames();
            if (fs == null)
                return n;
            if (fs.Exists("data/tnames.dat"))
                n.points = PlaceSoundTable.Parse(fs.ReadAllText("data/tnames.dat"));
            if (fs.Exists("data/lang/english/e_tnames.uni"))
                n.text = LangText.Read(fs.ReadAllBytes("data/lang/english/e_tnames.uni"), 'e');
            return n;
        }

        // The name of point `point` ("FS_HEXSTONE" -> "Madrigal Town Square"), or null.
        public string Of(string point)
        {
            PlaceSoundEntry e = PlaceSoundTable.Find(points, point);
            string s;
            if (e == null || text == null || !text.Table.TryGetValue(e.TextId, out s))
                return null;
            return s;
        }
    }
}
