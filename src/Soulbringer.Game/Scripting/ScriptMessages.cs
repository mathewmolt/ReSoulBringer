// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Scripting
{
    // The posted-message queue that `MSG-<name>` conditions read: 16 slots of names such as "iALLIS" (the player used
    // the character ALLIS), "od_dwell" (the hero used a door that is not open), "t_SS_MEL_HOUSE_IN" (PostMsg). Reading a
    // message in a condition removes it, so a message fires at most one vignette. `MSG-x` matches a queued "x", or
    // a queued message equal to x without its first letter. was: g_misc_strtab (16 x 256 bytes),
    // script_cb_strtab_remove_msg_entry (0x5f0e90), PostMsg in script_handler_character_dialog_door_commands
    //
    // A message no condition reads is dropped: misc_strtab_process_pending_commands (0x5468d0) empties the table
    // every frame no vignette runs (game_run_frame 0x5edbd4), re-posting only i_ names. Here a message that was
    // queued when a full trigger pass began and is still there when the pass ends is dropped (EndPass), so every
    // vignette has seen it once; posted commands (IsCommand) stay for ScriptWorld.RunPendingCommands. Keeping them
    // filled the 16 slots with clicks on people who have no talk vignette (moon: BANE_GUARD*, WMC_BLOODKIN*) and
    // every later talk was dropped until a load (playtest 2026-11-03, save 30).
    public class ScriptMessages
    {
        public const int Slots = 16;
        public List<string> Queue = new List<string>();
        readonly List<string> passStart = new List<string>();

        public void Post(string name)
        {
            if (Queue.Count < Slots)
                Queue.Add(name);
        }

        // A command for misc_strtab_process_pending_commands: t_/m_ travel, i_ re-post, f_/r_/x_ object clicks,
        // p_/u_/o_/b_ doors and tables.
        public static bool IsCommand(string m)
        {
            return m.Length >= 3 && m[1] == '_' && "tmifrxpuob".IndexOf(m[0]) >= 0;
        }

        // was: script_cb_strtab_remove_msg_entry (0x5f0e90); `name` is the text after "MSG-"
        public bool Take(string name)
        {
            for (int i = 0; i < Queue.Count; i++)
            {
                if (string.Equals(Queue[i], name, StringComparison.OrdinalIgnoreCase)
                    || (name.Length > 0 && string.Equals(Queue[i], name.Substring(1), StringComparison.OrdinalIgnoreCase)))
                {
                    Queue.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        // A trigger pass starts: the messages it is the last chance for.
        public void BeginPass()
        {
            passStart.Clear();
            foreach (string m in Queue)
            {
                if (!IsCommand(m))
                    passStart.Add(m);
            }
        }

        // The pass has evaluated every trigger: what it found and nobody took is dropped. Messages posted during the
        // pass (by a vignette it started) get the next pass.
        public void EndPass()
        {
            foreach (string m in passStart)
                Queue.Remove(m);
            passStart.Clear();
        }

        public void Clear()
        {
            Queue.Clear();
            passStart.Clear();
        }
    }
}
