// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.World
{
    // Height of the ground at a world point (x east, y south), the terrain function of movement.md A6.
    public interface IGroundHeight
    {
        float GroundHeight(float x, float y);
    }
}
