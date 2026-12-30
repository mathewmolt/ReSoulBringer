// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Items
{
    // Playing the flute (docs/mechanics/hud-actions.md A3, flutes). Item actions of kind 2 bound by name in
    // spell_init_all_defs (0x68f430); target mode 0, so spell_use_by_index (0x4168cc) plays the hero's Special clip
    // (actions.dat +0x18 RNmedc1 / RNmedc2 / RNmedb1, release frame 160). At its start
    // spell_play_cast_effects_from_str (0x4180c0) -> snd_play_or_queue_spell_sound (0x41aa38) plays the tune
    // (wavs.dat WAV_SA<id>: flute1..flute5.wav); at the release spell_cast_from_str (0x417fc0) calls the handler:
    //
    //   id 43 dummyflute "Play Flute"         flute1.wav  spell_effect_noop_id2b (0x4023d0): nothing
    //   id 60 flute "Play Flute"              flute1.wav  spell_effect_noop_id3c (0x403b60): nothing
    //   id 61 flute "Desert Rain"             flute2.wav  misc_strtab_append_flute1 (0x403b70): posts FLUTE1
    //   id 62 flute "Prelude in D minor"      flute3.wav  misc_strtab_append_flute2 (0x403ba0): posts FLUTE2
    //   id 63 flute "Majesty"                 flute4.wav  misc_strtab_append_flute3 (0x403bd0): posts FLUTE3
    //   id 64 flute "Free Spirits"            flute5.wav  misc_strtab_append_flute4 (0x403c00): posts FLUTE4
    //
    // The message is posted wherever the flute is played; only well.s reads it (FluteTune_1..4, INAREA-P-NEAR_WELL).
    // Nothing is consumed and there is no release sound (snd_3d_request_event_sound_at_obj 0x41a878 stops at id 0x31).
    public static class FluteUse
    {
        public const int DummyFlute = 43;
        public const int First = 60, Last = 64;

        public static bool Supported(int id)
        {
            return id == DummyFlute || (id >= First && id <= Last);
        }

        // The script message the action's handler posts (g_misc_strtab, read by MSG-FLUTEn); null for the no-ops.
        public static string Message(int id)
        {
            switch (id)
            {
                case 61: return "FLUTE1";
                case 62: return "FLUTE2";
                case 63: return "FLUTE3";
                case 64: return "FLUTE4";
            }
            return null;
        }
    }
}
