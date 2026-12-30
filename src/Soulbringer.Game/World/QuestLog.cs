// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.World
{
    public class QuestEntry
    {
        public string Id;        // "ql001"
        public string Title;     // qltext key
        public string Body;      // qltext key
        public int Active = 1;   // node +0xc: 1 open, 0 after QLRemove (done)
        public int Extra;        // node +0x10
    }

    // CNewQuestLog (g_quest_log): an ordered list of entries. was: quest_log_add_quest, misc_named_list_clear_field_0c
    public class QuestLog
    {
        public List<QuestEntry> Entries = new List<QuestEntry>();

        public QuestEntry Find(string id)
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                if (string.Equals(Entries[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return Entries[i];
            }
            return null;
        }

        // QLAdd: appends; an existing entry is only re-activated. Returns true when added (the "new quest" message).
        public bool Add(string id, string title, string body)
        {
            QuestEntry e = Find(id);
            if (e != null)
            {
                e.Active = 1;
                return false;
            }
            e = new QuestEntry();
            e.Id = id;
            e.Title = title;
            e.Body = body;
            Entries.Add(e);
            return true;
        }

        // QLRemove: marks the entry done (kept in the log).
        public bool Complete(string id)
        {
            QuestEntry e = Find(id);
            if (e == null)
                return false;
            e.Active = 0;
            return true;
        }

        // QLDelete: unlinks it.
        public bool Delete(string id)
        {
            QuestEntry e = Find(id);
            if (e == null)
                return false;
            Entries.Remove(e);
            return true;
        }
    }
}
