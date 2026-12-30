// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.DevTools
{
    // Host-side switches the console commands set and the host reads each frame (free camera, fps display,
    // quit). The host writes Fps back for --fps.
    public class DevOptions
    {
        public bool FreeCam;
        public bool ShowFps;
        public bool QuitRequested;
        public float Fps;
        // Atmosphere switches (--togglefog / --togglesnow). The fog/snow renderer (rw-atmos) binds to these.
        public bool FogEnabled = true;
        public bool SnowEnabled = true;
        // Point lights (--togglelights): fires and torches brighten the terrain, objects and characters.
        public bool LightsEnabled = true;
        // In-game HUD frame (--togglehud); hidden, Classic mode's 3D view fills the window. Cursor/console stay.
        public bool HudEnabled = true;
        // Collision debug overlay (--showcoll): blocked terrain cells and object shapes around the hero.
        public bool ShowCollision;
    }
}
