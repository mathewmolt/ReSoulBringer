// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // The HUD opens a screen on the press; that press's release must not also hit the opened screen's
    // bottom bar (the HUD inventory/character buttons overlap the screens' own Inventory/Character buttons).
    public class HudOpenClickTests
    {
        static void Frame(UiFlow flow, float x, float y, bool click, bool down)
        {
            UiInput input = new UiInput(); input.PointerX = x; input.PointerY = y; input.Click = click; input.PointerDown = down;
            flow.Update(input);
        }

        [Theory]
        [InlineData(118, 447, UiScreen.Inventory)]
        [InlineData(520, 447, UiScreen.Character)]
        public void HudButtonClickKeepsTheOpenedScreen(float x, float y, UiScreen expected)
        {
            UiFlow flow = new UiFlow();
            Frame(flow, x, y, true, true);      // press: the HUD opens the screen
            Assert.Equal(expected, flow.Screen);
            Frame(flow, x, y, false, true);     // held
            Frame(flow, x, y, false, false);    // release over the same spot
            Frame(flow, x, y, false, false);
            Assert.Equal(expected, flow.Screen);
        }
    }
}
