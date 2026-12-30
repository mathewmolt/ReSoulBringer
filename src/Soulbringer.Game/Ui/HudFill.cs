// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // A plain section of the HUD art repeated to close the gap between the 640x480 frame and a screen edge
    // (widescreen HUD only; not in the original). Rails are tiled from the frame's edge outward (x 0 -> left
    // edge, y 0 -> top edge), the last tile cut to fit; a cap is drawn once at the screen edge over the rail.
    // Spec: docs/mechanics/hud.md "Widescreen".
    public class HudFill
    {
        public string Name;
        public string Image;
        public int U, V, W, H;          // texels of one tile
        public bool Vertical;           // false: fills leftwards (x < 0); true: fills upwards (y < 0)
        public bool Cap;                // drawn once at the screen edge instead of tiled
        public float Cross0, Cross1;    // the fixed span: y range (horizontal fill) or x range (vertical fill)
        public float Length;            // virtual length of one whole tile along the fill direction

        public HudFill(string name, string image, int u, int v, int w, int h, bool vertical, bool cap, float cross0, float cross1, float length)
        {
            Name = name;
            Image = image;
            U = u;
            V = v;
            W = w;
            H = h;
            Vertical = vertical;
            Cap = cap;
            Cross0 = cross0;
            Cross1 = cross1;
            Length = length;
        }
    }
}
