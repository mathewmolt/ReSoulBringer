// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    public enum MenuItemKind
    {
        Button = 0,   // Enter / click activates
        Choice = 1,   // Enter / click / Right cycles forward, Left backward
        Slider = 2,   // Left/Right step, click/drag on the bar sets
        Label = 3     // not focusable
    }
}
