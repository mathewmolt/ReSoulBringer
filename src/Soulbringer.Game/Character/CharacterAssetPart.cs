// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Character
{
    // One body part of an imported character.
    public class CharacterAssetPart
    {
        public string Name;
        public bool HasViews;
        public bool Oriented;                 // .ty7 flags bit 0 clear
        public float AxisScale = 1;           // scaling.dat
        public float CentreFraction = 0.5f;   // scaling.dat
        public List<CharacterAssetView> Views = new List<CharacterAssetView>();
    }
}
