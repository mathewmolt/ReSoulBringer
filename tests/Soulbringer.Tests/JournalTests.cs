// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/journal.md: the quest log screen.
    public class JournalTests
    {
        static UiInput ClickAt(UiRect r)
        {
            return new UiInput { PointerX = (r.X0 + r.X1) / 2, PointerY = (r.Y0 + r.Y1) / 2, Click = true };
        }

        // The character screen's Journal pill opens the journal; a row opens its detail; the left page edge goes
        // back to the list, then to the character screen; Esc returns to the game.
        [Fact]
        public void JournalFlow()
        {
            UiFlow f = new UiFlow();
            WorldState w = new WorldState();
            w.Quests.Add("ql001", "qlt001", "qlb001");
            w.Quests.Add("ql002", "qlt002", "qlb002");
            w.Quests.Complete("ql001");
            f.World = w;
            f.Inventory = w.Player;
            f.Open(UiScreen.Character);
            f.Update(ClickAt(UiRect.FromArt(620, 310, 730, 370)));
            Assert.Equal(UiScreen.Journal, f.Screen);
            QuestScreen q = (QuestScreen)f.Menu;
            f.Update(ClickAt(QuestScreen.Row(1)));
            Assert.Equal(1, q.Detail);
            f.Update(ClickAt(UiRect.FromArt(0, 0, 90, 446)));
            Assert.Equal(-1, q.Detail);
            f.Update(ClickAt(UiRect.FromArt(0, 0, 90, 446)));
            Assert.Equal(UiScreen.Character, f.Screen);
            f.Update(ClickAt(UiRect.FromArt(620, 310, 730, 370)));
            f.Update(new UiInput { Escape = true });
            Assert.Equal(UiScreen.Game, f.Screen);
        }

        // Scrolling moves one row at a time, within 0 .. count - 13.
        [Fact]
        public void ScrollLimits()
        {
            QuestLog log = new QuestLog();
            for (int i = 0; i < 15; i++)
                log.Add("ql" + i, "t" + i, "b" + i);
            QuestScreen q = new QuestScreen(log);
            q.ScrollBy(-1);
            Assert.Equal(0, q.Scroll);
            q.ScrollBy(5);
            Assert.Equal(2, q.Scroll);
        }
    }
}
