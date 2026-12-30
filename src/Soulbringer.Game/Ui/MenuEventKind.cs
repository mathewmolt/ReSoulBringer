// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    public enum MenuEventKind
    {
        None = 0,
        Activate,   // a button was clicked / Enter
        Changed,    // a choice or slider changed value
        Back        // Esc
    }
}
