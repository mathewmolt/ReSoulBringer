// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Play;

namespace Soulbringer.Interaction
{
    // Using a key ("Unlock", act144) on a door. Spec: docs/mechanics/hud-actions.md A4.
    // The original binds each key action to one door by its handler (the code-embedded table at 0x68f5c8, record id+1):
    // misc_dispatch_<door>_record (0x401f60..0x4023e0) compares the clicked target's name with its door and issues
    // "u_<door>" (right door: door_unlock_by_name_consume_key 0x4894b4 + door_activate_by_name) or "f_<door>" (any
    // other target: ui_post_named_message_unless_dwell 0x688250, message 0xe0 + the locked sound).
    // data/script/doors.s states the same pairs with AddDoorKey (a list the code never reads back).
    public static class KeyUse
    {
        public const string UnlockedKey = "pan225";    // message 0xe1 "Unlocked."
        public const string LockedKey = "pan224";      // message 0xe0 "Locked."

        // action id -> door. alvaris_key (36) has a no-op handler; dummyflute (43) shares the key range but is a flute (FluteUse).
        static readonly Dictionary<int, string> Doors = new Dictionary<int, string> {
            { 32, "nf_tdoor" },      // tower_key
            { 33, "voc!_bar" },      // voc_key
            { 34, "dmels_key" },     // fay_key
            { 35, "dinf" },          // asm_key (unlocking also queues FREE_FARANGIS)
            { 37, "guild_door" },    // ashs_key
            { 38, "djake_cellar" },  // jakes_key
            { 39, "dpos" },          // shadows_key
            { 40, "dcart" },         // mines_key
            { 41, "dallis" },        // allis_key
            { 42, "ttop_7" },        // ravcar_key
            { 44, "guildtemp_2" },   // crux_key
        };

        public static string DoorOf(int actionId)
        {
            string d;
            return Doors.TryGetValue(actionId, out d) ? d : null;
        }

        public static bool IsKeyAction(ActionDef a)
        {
            return a != null && (DoorOf(a.Id) != null || a.Id == 36);
        }

        // doorsfx.dat type of a door (0 when not listed): picks the key sounds.
        public static Dictionary<string, int> SfxTypes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public static void LoadSfxTypes(string text)
        {
            SfxTypes.Clear();
            foreach (string line in text.Split('\n'))
            {
                string[] t = line.Split(new char[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                int v;
                if (t.Length >= 2 && int.TryParse(t[1], out v) && !SfxTypes.ContainsKey(t[0]))
                    SfxTypes[t[0]] = v;
            }
        }

        static int SfxType(string door)
        {
            int v;
            return SfxTypes.TryGetValue(door, out v) ? v : 0;
        }

        // door_play_random_sound_by_type (0x48d704): types 1/3 KEY_SL1/2 (0x1ee/0x1ef), else KEY_SS1..3 (0x1f0..0x1f2).
        public static int UnlockSound(string door, int roll)
        {
            int t = SfxType(door);
            if (t == 1 || t == 3)
                return 0x1ee + (roll & 1);
            return 0x1f0 + (roll % 3);
        }

        // ui_play_named_sound_by_type (0x6880c0): types 1/3 KEY_UL1 (0x1f3), else KEY_US1 (0x1f6).
        public static int LockedSound(string door)
        {
            int t = SfxType(door);
            return t == 1 || t == 3 ? 0x1f3 : 0x1f6;
        }

        // The armed key action meets a door (click or E). Right door: unlock if locked (message 0xe1, sound, the key
        // is consumed), then use it like any door (open). Any other door: "Locked." and the locked sound.
        public static DoorResult Apply(PlaySession s, ActionDef a, Door door)
        {
            string want = DoorOf(a.Id);
            if (want == null || door == null || !string.Equals(door.Name, want, StringComparison.OrdinalIgnoreCase))
            {
                s.Post(Text(s, LockedKey, "Locked."));
                Sound(s, LockedSound(door != null ? door.Name : ""));
                return DoorResult.Locked;
            }
            if (door.State == DoorState.Locked || door.State == DoorState.Locking)
            {
                door.State = DoorState.Closed;
                if (door.Entry != null)
                    door.Entry.State = DoorState.Closed;
                s.Post(Text(s, UnlockedKey, "Unlocked."), true);
                Sound(s, UnlockSound(door.Name, s.Rand.Next()));
                if (a.Item != null)
                    s.World.Player.Remove(a.Item, 1);
                if (string.Equals(want, "dinf", StringComparison.OrdinalIgnoreCase) && s.Script != null)
                    s.Script.Engine.Messages.Post("FREE_FARANGIS");
            }
            return DoorSet.Activate(s, door, false);
        }

        static void Sound(PlaySession s, int index)
        {
            HudActions.Sound(s, index);
        }

        static string Text(PlaySession s, string key, string fallback)
        {
            string t = s.PanelString(key);
            return t != null ? t.Trim() : fallback;
        }
    }
}
