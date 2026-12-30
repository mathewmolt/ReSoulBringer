// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Dialogue
{
    // The "Text Delay" option in the original's order (global 0x6b8118, default 1; labels optlow, optmed, opt0hi,
    // optclk from the table at 0x6b892c). Click waits for a key/mouse press (its factor is 1000).
    public enum TextDelay
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Click = 3
    }
}
