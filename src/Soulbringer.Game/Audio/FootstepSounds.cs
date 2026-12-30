// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Audio
{
    // Footstep sounds: four variations per surface, chosen so the same one never plays twice in a row.
    // was: snd_pick_footstep_sfx (0x5a66b4), table g_snd_footstep_table (0x6b8628), variant g_snd_footstep_variant (0x200d510)
    public class FootstepSounds
    {
        public const int Variations = 4;
        public const float Volume = 0.3f;        // was: 0x3689fd4, snd_play_footstep_at_pos_if_near (0x534b28)
        public const int AudibleCells = 8;       // gfx_pos_far_from_camera(8, ...) culls farther steps

        // Index = surface * 4 + variant. The exe's table has 40 slots; slot 36..39 are empty.
        public static readonly string[] Table = {
            "ft_3.wav", "ft_4.wav", "ft_3x.wav", "ft_4x.wav",         // 0 generic
            "ft_32.wav", "ft_33.wav", "ft_32x.wav", "ft_33x.wav",     // 1 gravel
            "ft_3.wav", "ft_4.wav", "ft_3x.wav", "ft_4x.wav",         // 2 light sand & stone
            "ft_5.wav", "ft_6.wav", "ft_5x.wav", "ft_6x.wav",         // 3 deep sand
            "ft_24.wav", "ft_25.wav", "ft_24x.wav", "ft_25x.wav",     // 4 stone tiled
            "ft_11.wav", "ft_12.wav", "ft_11x.wav", "ft_12x.wav",     // 5 wet ground
            "ft_28.wav", "ft_29.wav", "ft_28x.wav", "ft_29x.wav",     // 6 wooden floor
            "ft_15.wav", "ft_16.wav", "ft_15x.wav", "ft_16x.wav",     // 7 icy ground
            "ft_26.wav", "ft_27.wav", "ft_26x.wav", "ft_27x.wav",     // 8 carpet
        };

        public int Variant;

        // `random` is the original's crt_rand() value 0..32767: the variant advances by 1..3 (mod 4).
        public string Pick(int surface, int random)
        {
            if (surface < 0 || surface * Variations >= Table.Length)
                surface = 0;
            int d = (int)(random * 3.0f * (1.0f / 32768.0f));
            Variant = (Variant + d + 1) % Variations;
            return Table[surface * Variations + Variant];
        }
    }
}
