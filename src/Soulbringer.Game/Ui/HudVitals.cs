// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // The values the HUD bars show. There is no hero stat block in the rebuild yet: Placeholder stays true and
    // the HUD marks the bars as placeholders until combat/stats set real values.
    public class HudVitals
    {
        public int Hp = 100;
        public int HpMax = 100;
        public int Mana = 100;
        public int ManaMax = 100;
        public bool HasTarget;
        public int TargetHp;
        public int TargetHpMax = 1;
        public string TargetName = "";
        public bool Placeholder = true;
    }
}
