// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Progress;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/stats.md 5: the character screen's buttons.
    public class CharacterScreenTests
    {
        // The screen: + on strength spends a point, Esc leaves with the pool as the new unspent count; the inventory
        // button switches to the inventory screen.
        [Fact]
        public void CharacterScreenButtons()
        {
            Soulbringer.Ui.UiFlow f = new Soulbringer.Ui.UiFlow();
            WorldState w = new WorldState();
            w.StatPoints = 6;
            f.World = w;
            f.Inventory = w.Player;
            f.Open(Soulbringer.Ui.UiScreen.Character);
            Soulbringer.Ui.UiRect plus = Soulbringer.Ui.CharacterScreen.Button(1);
            Soulbringer.Ui.UiInput click = new Soulbringer.Ui.UiInput { PointerX = plus.X0 + 2, PointerY = plus.Y0 + 2, Click = true };
            f.Update(click);
            Assert.Equal(10, w.Player.Stats.Base[HeroStats.Strength]);
            Assert.Equal(5, w.StatPoints);
            Soulbringer.Ui.UiRect inv = Soulbringer.Ui.UiRect.FromArt(112, 448, 172, 512);
            f.Update(new Soulbringer.Ui.UiInput { PointerX = inv.X0 + 5, PointerY = inv.Y0 + 5, Click = true });
            Assert.Equal(Soulbringer.Ui.UiScreen.Inventory, f.Screen);
            f.Back();
            Assert.Equal(Soulbringer.Ui.UiScreen.Game, f.Screen);
        }

        // NF-038: the pointer over a top label shows that stat's tip (Speed: defence); not over a -/+ button, not
        // with Tool Tips off.
        [Fact]
        public void StatLabelsShowTheirTooltip()
        {
            WorldState w = new WorldState();
            w.StatPoints = 3;
            Soulbringer.Ui.CharacterScreen s = new Soulbringer.Ui.CharacterScreen(w);
            Soulbringer.Formats.Ui.FontFile file = new Soulbringer.Formats.Ui.FontFile { MaxExtent = 9 };
            for (int ch = 32; ch < 127; ch++)
                file.Glyphs.Add(new Soulbringer.Formats.Ui.FontGlyph { Code = ch, Page = 78, U = ch, Width = 4, Height = 9 });
            Soulbringer.Ui.UiFonts fonts = new Soulbringer.Ui.UiFonts();
            fonts.Add(Soulbringer.Ui.UiFonts.Hud, new Soulbringer.Ui.UiFont(file));
            Soulbringer.Ui.UiRect speed = Soulbringer.Ui.CharacterScreen.StatLabel(1);
            s.Handle(new Soulbringer.Ui.UiInput { PointerX = (speed.X0 + speed.X1) / 2, PointerY = (speed.Y0 + speed.Y1) / 2 });
            Assert.Equal(1, s.HoverStat);
            Assert.Contains("defence", Shown(s, fonts));
            Soulbringer.Ui.UiRect plus = Soulbringer.Ui.CharacterScreen.Button(3);
            s.Handle(new Soulbringer.Ui.UiInput { PointerX = plus.X0 + 2, PointerY = plus.Y0 + 2 });
            Assert.Equal(-1, s.HoverStat);
            s.Handle(new Soulbringer.Ui.UiInput { PointerX = (speed.X0 + speed.X1) / 2, PointerY = (speed.Y0 + speed.Y1) / 2 });
            s.ToolTips = false;
            Assert.DoesNotContain("defence", Shown(s, fonts));
        }

        static string Shown(Soulbringer.Ui.CharacterScreen s, Soulbringer.Ui.UiFonts fonts)
        {
            Soulbringer.Ui.UiDrawList list = new Soulbringer.Ui.UiDrawList();
            s.Build(list, fonts, new Soulbringer.Ui.UiText());
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (Soulbringer.Ui.UiDrawCmd c in list.Cmds)
                if (c.Image == "fonts/page78")
                    b.Append((char)c.U);
            return b.ToString();
        }
    }
}
