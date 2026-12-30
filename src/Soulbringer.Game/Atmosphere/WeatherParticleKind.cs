// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Atmosphere
{
    // What a weather particle is, i.e. which g_fx_pool10k callbacks the original gave it (docs/mechanics/atmosphere.md).
    public enum WeatherParticleKind
    {
        RainDrop,     // channel 2: falls 25/tick with the wind, splashes on the ground (fx_weather_update 0x49bd50)
        RainSplash,   // the splash a drop leaves: two frames on the ground (fx_pool10k_cb60_kill_spawn_ground_mark 0x52db70)
        Hail,         // channel 3: falls 50/tick with the wind, hops when it lands
        HailBounce,   // the stone that hops off the ground (fx_pool10k_spawn_droplet_at_entry_ground 0x567bd0)
        Mist,         // channel 4: short streaks in the air (fx_spawn_ambient_particle_in_air 0x49d160)
        Sand,         // channel 5: grains sliding over the ground (fx_pool10k_spawn_ground_particle_near_camera 0x49da90)
    }
}
