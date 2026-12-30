// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // How the in-game HUD frame meets a wide screen (docs/mechanics/hud.md "Widescreen").
    public enum HudMode
    {
        Widescreen = 0,   // 3D fills the screen; the frame is right-anchored, the bottom bar extended to the left edge
        Classic = 1       // the original 640x480 frame pillarboxed; 3D only in its 536x420 view
    }
}
