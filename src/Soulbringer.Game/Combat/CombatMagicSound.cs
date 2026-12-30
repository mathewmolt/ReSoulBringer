// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Audio;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        List<SoundTableEntry> magicSounds;
        List<PendingSpellSound> pendingSpellSounds = new List<PendingSpellSound>();

        // was: 0x41aa38 (BS_) / 0x41a878 (S_): adjacent wavs.dat entries, each with its own delay.
        void SpellSound(Fighter caster, int id, bool begin)
        {
            if (id < 0x100 && (begin ? id > 0x63 : id > 0x31)) return;
            int index = id < 0x100 ? 0x32 + 2 * id + (begin ? 0 : 1) : SpellRules.Sound(id) - (begin ? 1 : 0);
            if (magicSounds == null)
                magicSounds = SoundTable.Parse(Play.Files.ReadAllText("data/wavs.dat"));
            int delay = 0;
            foreach (SoundTableEntry entry in magicSounds)
                if (entry.Index == index) { delay = entry.Value2; break; }
            if (delay <= 0)
            {
                Sound(caster, index);
                return;
            }
            if (pendingSpellSounds.Count >= 256) return;
            PendingSpellSound sound = new PendingSpellSound();
            sound.Owner = caster; sound.Index = index; sound.Milliseconds = delay; sound.Level = Play.World.Level;
            pendingSpellSounds.Add(sound);
        }

        // was: snd_update_per_frame (0x590c00), delay -= 33 * g_frame_dt, truncating each frame.
        void TickSpellSounds(float seconds)
        {
            for (int i = pendingSpellSounds.Count - 1; i >= 0; i--)
            {
                PendingSpellSound sound = pendingSpellSounds[i];
                if (sound.Level != Play.World.Level) { pendingSpellSounds.RemoveAt(i); continue; }
                sound.Milliseconds = (int)(sound.Milliseconds - seconds * MagicProjectile.UnitsPerSecond * 33.0);
                if (sound.Milliseconds <= 0)
                {
                    Sound(sound.Owner, sound.Index);
                    pendingSpellSounds.RemoveAt(i);
                }
            }
        }
    }
}
