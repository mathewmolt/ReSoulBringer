// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // One textured quad of the in-game HUD frame: a texel rectangle of a HUD page drawn at Dst (640x480 space).
    public class HudPiece
    {
        public string Name;
        public string Image;     // "hud/panel" (tpage73) ... "hud/fills" (tpage77)
        public int U, V, W, H;
        public UiRect Dst;
        public HudCommand Command;   // what a click does (None = decoration)

        public HudPiece(string name, string image, int u, int v, int w, int h, UiRect dst, HudCommand command)
        {
            Name = name;
            Image = image;
            U = u;
            V = v;
            W = w;
            H = h;
            Dst = dst;
            Command = command;
        }
    }
}
