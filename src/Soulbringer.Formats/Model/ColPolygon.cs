// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Model
{
    // A collision polygon in the object's local ground plane; Points holds x,y pairs.
    // The original reads at most 32 points into a stack buffer without a bounds check.
    public class ColPolygon
    {
        public int[] Points;

        public int PointCount()
        {
            return Points.Length / 2;
        }
    }
}
