// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Fx
{
    public partial class ParticleSystem
    {
        // An invisible light left where a Flare fountain spark (0x4f39a0) hits the ground: its death callback
        // 0x4f5bd0 (fx_pool10k_alloc_at_pos) appends an entry at the spark's position with timer +0x48 = 100.0, light
        // +0x58 = 0x575630 (intensity trunc(50 - |t - 50|), rising to 50 and back) and +0x5c = 0x47c920 (t -= dt,
        // removed below 0). The light is added before the timer ticks (docs/mechanics/lighting.md A9).
        public class PulseLight
        {
            public int X, Y, Z;
            public float Timer;
        }

        public const float PulseLightTimer = 100.0f;    // 0x4f5c2c: mov [eax+0x48], 100.0f
        public const float PulseLightPeak = 50.0f;      // 0x368e330 / 0x368e338
        public List<PulseLight> PulseLights = new List<PulseLight>();

        // was: fx_particle_update_point_light_triangle_pulse_peak50 (0x575630)
        public static int PulseIntensity(float timer)
        {
            float t = timer - PulseLightPeak;
            if (0 > t) t = -t;
            return (int)(PulseLightPeak - t);
        }

        void AddPulseLight(FxParticle p)
        {
            PulseLights.Add(new PulseLight { X = (int)p.X, Y = (int)p.Y, Z = (int)p.Height, Timer = PulseLightTimer });
        }

        // was: misc_float_timer_tick_expired (0x47c920) on +0x48
        void UpdatePulseLights(float dt)
        {
            for (int i = PulseLights.Count - 1; i >= 0; i--) {
                PulseLights[i].Timer -= dt;
                if (PulseLights[i].Timer < 0) PulseLights.RemoveAt(i);
            }
        }
    }
}
