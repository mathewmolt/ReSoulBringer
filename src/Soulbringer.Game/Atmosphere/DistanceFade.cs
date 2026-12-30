// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Atmosphere
{
    // The black distance fade (docs/mechanics/atmosphere.md): every light value is pulled linearly towards
    // shade -128 (black) between an inner and an outer radius, measured in the ground plane from the camera's
    // look-at point B. Terrain, objects and characters use it; beyond Outer nothing is drawn.
    public class DistanceFade
    {
        public const int DefaultRangeCells = 11;    // order-table renderer; 16 in the other D3D path

        public EasedValue Inner = new EasedValue();   // g_terrain_fade_radius_min 0x21404f0, target 0x214051c
        public EasedValue Outer = new EasedValue();   // g_terrain_fade_radius_max 0x3556334, target 0x2140518
        public int RangeCells;                        // 0x6b8140: view window half-size in cells
        public int PreviousRangeCells;                // 0x6b84d4 (RestoreRadius)
        public float CentreX, CentreY;                // look-at B, x/y (g_camera_b_cur)
        float rangeRcp;

        public DistanceFade()
        {
            SetRange(DefaultRangeCells);
            SetRange(DefaultRangeCells);
        }

        // Script SetRadius n: view window n cells, inner (n-3)*256, outer (n-1)*256, both immediate.
        // was: map_set_range_for_cell_count (0x543844)
        public void SetRange(int cells)
        {
            PreviousRangeCells = RangeCells;
            RangeCells = cells;
            Inner.Set((cells - 3) << 8);
            Outer.Set((cells - 1) << 8);
            rangeRcp = 1.0f / (Outer.Current - Inner.Current);
        }

        // SetInsideLightRadius r seconds / SetOutsideLightRadius r seconds.
        // was: script_handler_world_fx_sound_commands (0x5beb90)
        public void CueInner(int radius, int duration) { Inner.Cue(radius, duration); }
        public void CueOuter(int radius, int duration) { Outer.Cue(radius, duration); }

        // Per frame: ease both radii, keep outer > inner, refresh 1/(outer-inner).
        // was: map_update_vis_cells_and_fade_bounds (0x5438d0)
        public void Update(double ticks, float centreX, float centreY)
        {
            CentreX = centreX;
            CentreY = centreY;
            Inner.Step(ticks, true);
            Outer.Step(ticks, true);
            if (Inner.Current >= Outer.Current)
            {
                float mx = Inner.Current + 1.0f;
                Inner.Target = Inner.Current;
                Outer.Current = mx;
                Outer.Target = mx;
            }
            rangeRcp = 1.0f / (Outer.Current - Inner.Current);
        }

        public float Distance(float x, float y)
        {
            float dx = x - CentreX, dy = y - CentreY;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        // The cell shade (-128..127) faded by distance: unchanged inside Inner, -128 beyond Outer, else
        // shade - round(t * (shade + 128)), t = (d - inner) / (outer - inner).
        // was: terrain_cell_shade_distance_faded (0x50f62c), inlined in gfx_project_visible_map_cells (0x50f710)
        public int FadeShade(int shade, float x, float y)
        {
            float d = Distance(x, y);
            if (Inner.Current > d)
                return shade;
            if (!(Outer.Current >= d))
                return -128;
            float amount = (float)((shade + 0x80) * ((d - Inner.Current) * rangeRcp));
            int n = (int)Math.Round(amount, MidpointRounding.ToEven);   // FISTP, round to nearest even
            return (sbyte)(shade - n);
        }

        // 1 inside Inner, 0 beyond Outer, linear between: the brightness factor for things without a cell shade
        // (water, character sprites in the rebuild).
        public float Factor(float x, float y)
        {
            float d = Distance(x, y);
            if (Inner.Current > d)
                return 1.0f;
            if (!(Outer.Current >= d))
                return 0.0f;
            return 1.0f - (d - Inner.Current) * rangeRcp;
        }

        // Shared submission gate for additive effects and rebuild item tags. Plain original billboards
        // are unlit (0x47c5f0 / 0x5d84cc); do not invent an alpha fade inside the cutoff.
        // The radial mist cutoff is requested by the rebuild user (2026-10-25); the original
        // pool renderer (0x4def90) instead clips to the rectangular visible cell window.
        public static bool Visible(DistanceFade fade, float x, float y)
        {
            return fade == null || !fade.Beyond(x, y, 0);
        }

        // Objects whose bounding circle starts beyond Outer are not drawn.
        // was: gfx_draw_visible_xform_models (0x4dcf20), dist - bias >= g_terrain_fade_radius_max
        public bool Beyond(float x, float y, float radius)
        {
            return Distance(x, y) - radius >= Outer.Current;
        }
    }
}
