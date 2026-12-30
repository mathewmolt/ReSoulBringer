// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Fx
{
    // was: FX_Invisible/Visible controllers 0x522f40 / 0x522e70.
    // The original changes signed shade, then visibility; it does not blend alpha.
    public class HexVanish
    {
        public const float Duration = 1.26f; // 63 / (1.5 / 0.03)
        public bool Hidden;
        public int ShadeOffset;
        public bool Active;
        public bool Appearing;
        float remaining;

        public void Start(bool appearing)
        {
            Appearing = appearing;
            Hidden = false;
            remaining = 63;
            ShadeOffset = appearing ? -127 : 0;
            Active = true;
        }

        public void Update(float realSeconds)
        {
            if (!Active) return;
            remaining -= realSeconds * 50;
            if (remaining < 0)
            {
                Active = false;
                Hidden = !Appearing;
                ShadeOffset = Appearing ? 0 : -128;
                return;
            }
            ShadeOffset = Appearing ? (int)(-remaining * 2) : (int)(remaining * 2 - 128);
        }
    }
}
