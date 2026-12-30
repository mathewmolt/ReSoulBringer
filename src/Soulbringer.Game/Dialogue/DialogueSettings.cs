// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Dialogue
{
    // Maps the rebuild's option values to the dialogue's.
    public static class DialogueSettings
    {
        // GameSettings.TextDelay (rw-hud's order: 0 Click, 1 Low, 2 Medium, 3 High) -> the original's TextDelay.
        public static TextDelay Delay(int settingsValue)
        {
            switch (settingsValue)
            {
                case 0: return TextDelay.Click;
                case 1: return TextDelay.Low;
                case 2: return TextDelay.Medium;
                case 3: return TextDelay.High;
            }
            return TextDelay.Medium;
        }
    }
}
