// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Audio;
using Soulbringer.Formats.Text;
using Soulbringer.Play;

namespace Soulbringer.Combat
{
    // The cries of hurt and dying persons (docs/mechanics/combat-melee.md A6b).
    public partial class CombatSystem
    {
        const double LightHit = 0.15;        // 0x367c2b8: a smaller part of the archetype's hp makes no sound
        const double HeavyHit = 0.3;         // 0x367c2a0
        const int LightChance = 3;           // one light hit in three is heard (0x367c2c0)
        const int HeavyChance = 2;           // one heavy hit in two (0x367c2a8)
        const int ImmuneDeathType = 3;       // cinfo +0x20

        public VoiceSets Voices;             // null without sound: nobody cries, no random number is drawn

        // Who is crying now, and the file: nobody starts a second cry before the first has ended.
        // was: g_ouch_played_for_list
        readonly Dictionary<string, string> crying = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        CharacterProfile VoiceProfile(Fighter f)
        {
            return f.Profile ?? ProfileOfPerson(f.Name);   // the hero carries none; "P" has the archetype P
        }

        // was: rand_index in snd_ouch_pick_sfx_for_damage (0x46a088)
        string PickCry(List<string> files)
        {
            return files.Count == 0 ? null : files[(int)((long)Play.Rand.Next() * files.Count / 32768)];
        }

        // A hit the person survives. The measure is the archetype's full health (cinfo +0x54), not the person's own, so
        // the hero (archetype P: 100) cries at every blow of 30 and more, whatever the level.
        // was: snd_ouch_pick_sfx_for_damage (0x46a088)
        void PainCry(Fighter t, int damage)
        {
            if (Voices == null || crying.ContainsKey(t.Name))
                return;
            CharacterProfile p = VoiceProfile(t);
            if (p == null || p.Voice == null)
                return;
            double part = damage / (double)p.Numbers[2];
            if (part < LightHit)
                return;
            bool heavy = part >= HeavyHit;
            if ((long)Play.Rand.Next() * (heavy ? HeavyChance : LightChance) / 32768 != 0)
                return;
            VoiceSet set = Voices.Find(p.Voice);
            if (set == null)
                return;
            string file = PickCry(heavy && set.Long.Count > 0 ? set.Long : set.Short);
            if (file == null)
                return;
            crying[t.Name] = file;
            Cry(t, file);
        }

        // Somebody dies: always heard, except from persons that fall to pieces (cinfo +0x34: the skeletons; the renderer's
        // death results 0 and 4). The number is drawn for them too.
        // was: misc_obj_pick_random_voice_set_entry (0x469ef4) and the voices in 0x45e1ac / 0x455f4c
        void DeathCry(Fighter t)
        {
            CharacterProfile p = Voices == null ? null : VoiceProfile(t);
            VoiceSet set = p == null ? null : Voices.Find(p.Voice);
            string file = set == null ? null : PickCry(set.Death);
            bool pieces = file != null && p.Ints[5] != 0 && (p.Ints[0] <= 1);
            if (file != null && !pieces && p.Ints[0] != ImmuneDeathType)
                Cry(t, file);
        }

        // was: snd_3d_start_named_sound_at_obj (0x5a26a0), volume 1
        void Cry(Fighter t, string file)
        {
            Play.Sounds.Add(new SoundRequest { Name = file, X = (int)t.Mover.X, Y = (int)t.Mover.Y });
        }

        // Once a frame, after the frame's sounds have started: a cry that no longer sounds is over.
        // was: snd_ouch_played_for_list_update (0x584764)
        public void EndCries(Func<string, bool> playing)
        {
            if (crying.Count == 0)
                return;
            foreach (KeyValuePair<string, string> cry in new List<KeyValuePair<string, string>>(crying))
                if (!playing(cry.Value))
                    crying.Remove(cry.Key);
        }
    }
}
