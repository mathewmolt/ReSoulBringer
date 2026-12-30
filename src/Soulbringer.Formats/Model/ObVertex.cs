// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Model
{
    // A model vertex in the game's model space (Y is up), after the loader's axis swap.
    // File triple (a,b,c) becomes X = a, Y = c, Z = b.  // was: model_load_ob_file (0x55e4e4)
    public struct ObVertex
    {
        public int X;
        public int Y;
        public int Z;
    }
}
