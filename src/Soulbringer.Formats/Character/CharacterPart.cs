// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Formats.Character
{
    // One body part of a character model: its view set plus the scaling.dat values.
    public class CharacterPart
    {
        public string Name;            // limb name (SET.TY8) = file name without .ty7
        public string FileName;        // file as stored on disk; null when the part has no .ty7 (attachments)
        public TyFile Views;
        public float AxisScale = 1.0f;       // scaling.dat first value (part +0x2c): axis length multiplier
        public float CentreFraction = 0.5f;  // scaling.dat second value (part +0x28): centre = b + (a - b) * f
    }
}
