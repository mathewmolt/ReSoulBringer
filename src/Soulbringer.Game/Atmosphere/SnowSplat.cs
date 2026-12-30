// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Atmosphere
{
    // The flat ground mark a flake leaves where it lands: a square on the terrain whose sides close in by 1/7
    // unit per tick until it vanishes. was: fx_pool10k_cb60_kill_spawn_scaled_box_decal_b (0x567980),
    // misc_drift_rect_step_exited (0x568650), fx_pool10k_draw_frame_edge_split_b (0x567490)
    public struct SnowSplat
    {
        public float X0, Y0, X1, Y1;   // ground rectangle, world units
        public int Frame;              // sprite frame of the flake that landed
        public float Z;                // ground height where the flake landed (rebuild: anchors the corners)

        // Height for a corner whose ground sample is `ground`: clamped to Z +- the current half-width, so a mark
        // straddling a wall/feature edge stays a gentle slope instead of a long vertical sliver.
        public float CornerHeight(float ground)
        {
            float half = 0.5f * System.Math.Max(X1 - X0, Y1 - Y0);
            if (ground > Z + half)
                return Z + half;
            if (ground < Z - half)
                return Z - half;
            return ground;
        }
    }
}
