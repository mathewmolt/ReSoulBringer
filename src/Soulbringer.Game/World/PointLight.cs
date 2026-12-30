// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.World
{
    // A point light that brightens the terrain vertex light around it every frame (docs/mechanics/lighting.md).
    // The original keeps these as fx pool entries whose per-frame callback adds the light: AddBigFire
    // (fx_spawn_ground_fire_at_c 0x561468, callback 0x4f3fc0) and FX_Torch (callback 0x4f3eb0), both flickering
    // with intensity 0x20.
    public class PointLight
    {
        public int X, Y, Z;          // world units; Z is absolute (the light weakens with height over the ground)
        public int Intensity;        // shade units added at distance 0
        public bool Flicker;         // random +0..I/4 - I/8 per frame (map_add_point_light_shade_flicker)
        public string Source;        // the script command that made it, for the console
        public float Remaining = -1; // timed lights (FX_Lava): game ticks left, -1 = until the level ends

        public PointLight(int x, int y, int z, int intensity, bool flicker, string source)
        {
            X = x;
            Y = y;
            Z = z;
            Intensity = intensity;
            Flicker = flicker;
            Source = source;
        }
    }
}
