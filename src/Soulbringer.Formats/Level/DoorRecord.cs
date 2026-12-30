// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Level
{
    // One door of doors.dat (text). A header line then one line per part slot; the file always writes 4 slots, of which the
    // first PartCount are real (the rest are all zeros):
    //   DOOR dallis 2 1 0 0.03 1 0 eriv
    //        name  parts state flags speed progress? lockedFlag? level
    //   90 15491 384 3340 15491 384 3340 4.71189 3.14126       part 0 (see DoorPart)
    // The record is 0xe0 bytes at runtime. Door records of all levels share one table; `level` selects the current level's.
    // was: door_table_read_records_from_stream (0x4824b0), door_record_write_to_stream (0x481fa0)
    public class DoorRecord
    {
        public string Name;          // +0x04 (the reader stores it after the 4 header bytes of the 0xe0 record)
        public int PartCount;        // +0x00 (signed byte) number of used parts
        public int State;            // +0x01 byte: 0 open, 1 closed, 2 locked, transient 4 closing / 8 opening / 0x10 locking (Interaction.DoorState)
        public int Flags;            // +0x02 ushort: bit 0 = no animation/sound calls (inferred)
        public float Speed;          // +0x24 progress per second
        public float Progress;       // +0x28 current progress 0..1 (the file value is replaced on load by the state)
        public int Extra;            // +0x2c byte, meaning unknown (0 or 1 in the shipped files)
        public string Level;         // +0x2d level directory the door belongs to
        public DoorPart[] Parts = new DoorPart[0];

        public static List<DoorRecord> Parse(string text, string source)
        {
            List<DoorRecord> list = new List<DoorRecord>();
            string[] tok = text.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int i = 0;
            while (i < tok.Length)
            {
                if (!string.Equals(tok[i], "DOOR", StringComparison.OrdinalIgnoreCase))
                    throw new FormatException(source + ": expected DOOR, found '" + tok[i] + "'");
                if (i + 9 > tok.Length)
                    throw new FormatException(source + ": truncated door header");
                DoorRecord d = new DoorRecord();
                d.Name = tok[i + 1];
                d.PartCount = Int(tok[i + 2]);
                d.State = Int(tok[i + 3]);
                d.Flags = Int(tok[i + 4]);
                d.Speed = Float(tok[i + 5]);
                d.Progress = Float(tok[i + 6]);
                d.Extra = Int(tok[i + 7]);
                d.Level = tok[i + 8];
                i += 9;
                if (i + 4 * 9 > tok.Length)
                    throw new FormatException(source + ": truncated parts of door " + d.Name);
                List<DoorPart> parts = new List<DoorPart>();
                for (int k = 0; k < 4; k++)
                {
                    DoorPart p = new DoorPart();
                    p.SavedIndex = Int(tok[i]);
                    for (int j = 0; j < 3; j++)
                    {
                        p.PoseA[j] = Int(tok[i + 1 + j]);
                        p.PoseB[j] = Int(tok[i + 4 + j]);
                    }
                    p.AngleA = Float(tok[i + 7]);
                    p.AngleB = Float(tok[i + 8]);
                    i += 9;
                    if (k < d.PartCount)
                        parts.Add(p);
                }
                d.Parts = parts.ToArray();
                list.Add(d);
            }
            return list;
        }

        static int Int(string s)
        {
            return int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        static float Float(string s)
        {
            return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
