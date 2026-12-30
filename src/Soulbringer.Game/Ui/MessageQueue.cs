// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Ui
{
    // The on-screen message line (docs/mechanics/world-items.md A6): "Gained object: ...", "Found an item!", sign
    // texts. A queue shown oldest first, one at a time, in the green (mgrn.fnt) or red (mred.fnt) font. A message
    // stays ShortMs once another one is waiting, else LongMs (both from when it first showed, real time).
    // was: ui_post_text_message (0x44d1ec) -> ui_text_list_add_node (0x5fb490), ui_text_list_update_and_draw (0x5967a0)
    public class MessageQueue
    {
        public const int ShortMs = 1500;   // 0x5dc
        public const int LongMs = 3000;    // 0xbb8

        public class Entry
        {
            public string Text;
            public bool Green;
            public double ShownMs = -1;     // -1: not shown yet
            public int Short = ShortMs, Long = LongMs;   // per message (the level-up message: 5000 / 10000)
        }

        public List<Entry> Entries = new List<Entry>();
        double nowMs;

        public void Post(string text, bool green)
        {
            Post(text, green, ShortMs, LongMs);
        }

        // Script MessagesOff: posts are dropped until MessagesOn (0x6b80e8 == 0 in ui_post_message_by_key and its
        // siblings).
        public bool Muted;

        public void Post(string text, bool green, int shortMs, int longMs)
        {
            if (string.IsNullOrEmpty(text) || Muted)
                return;
            Entry e = new Entry();
            e.Text = text;
            e.Green = green;
            e.Short = shortMs;
            e.Long = longMs;
            Entries.Add(e);
        }

        // Advances real time; drops the current message when its time is up.
        public void Update(float seconds)
        {
            nowMs += seconds * 1000.0;
            while (Entries.Count > 0)
            {
                Entry e = Entries[0];
                if (e.ShownMs < 0)
                {
                    e.ShownMs = nowMs;
                    return;
                }
                double limit = Entries.Count == 1 ? e.Long : e.Short;
                if (nowMs - e.ShownMs <= limit)
                    return;
                Entries.RemoveAt(0);
            }
        }

        // The message on screen, or null.
        public Entry Current()
        {
            return Entries.Count > 0 ? Entries[0] : null;
        }

        public void Clear()
        {
            Entries.Clear();
        }
    }
}
