// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // Screen 3, not the affinity overview (screen 4).
    // was: ui_run_item_spells_screen (0x430730), ui_build_item_spells_screen (0x648dc0).
    public class SpellBookScreen : MenuScreen
    {
        public ItemCatalog Catalog;
        public int School;
        public List<ActionDef> Spells;
        public int Detail = -1;
        public Action<int> Sound;
        public const int SndOpen = 0x1cc, SndClose = 0x1cd;
        public static readonly UiRect Inventory = PanelButtons.Inventory;
        public static readonly UiRect Close = PanelButtons.Close;
        public static readonly UiRect Character = PanelButtons.Character;
        public static readonly UiRect LeftEdge = UiRect.FromArt(0, 0, 90, 446);
        public static readonly UiRect BackList = UiRect.FromArt(8, 0, 52, 90);

        public SpellBookScreen(ItemCatalog catalog, int school)
        {
            Catalog = catalog;
            School = Math.Clamp(school, 0, HudItems.Schools.Length - 1);
            Spells = catalog != null ? catalog.Actions.ForSchool(HudItems.Schools[School]) : new List<ActionDef>();
            Background = Book;
        }

        // 0x36a1dc0..dd0: x 125..640; y 93+30n..108+30n, in art pixels.
        public static UiRect Row(int i)
        {
            return UiRect.FromArt(125, 93 + 30 * i, 640, 108 + 30 * i);
        }

        PanelButtons navigation = new PanelButtons();

        public override MenuEvent Handle(UiInput input)
        {
            int panelHit = PanelButtons.Hit(input.PointerX, input.PointerY);
            if (PanelButtons.Contains(LeftEdge, input.PointerX, input.PointerY)) panelHit = 3;
            int panelClick = navigation.Handle(input, panelHit);
            if (input.Escape || input.Enter)
            {
                if (Sound != null) Sound(SndClose);
                return new MenuEvent(MenuEventKind.Back, null);
            }
            if (panelClick >= 0)
            {
                if (panelClick == 0)
                    return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("inventory", "", Inventory));
                if (panelClick == 2)
                    return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("character", "", Character));
                if (panelClick == 1 || Detail < 0)
                    return new MenuEvent(MenuEventKind.Back, null);
                Detail = -1;
                if (Sound != null) Sound(SndOpen);
                return new MenuEvent();
            }
            if (!input.Click || panelHit >= 0)
                return new MenuEvent();
            if (Detail < 0)
            {
                for (int i = 0; i < Spells.Count; i++)
                {
                    if (Row(i).Contains(input.PointerX, input.PointerY))
                    {
                        Detail = i;
                        if (Sound != null) Sound(SndOpen);
                        break;
                    }
                }
            }
            return new MenuEvent();
        }

        // The book's page (shared with the Credits menu's licensing pages, NF-034): the qst_u art with its
        // pressed panel buttons, the title centred at art (384, 73) and body text from art x 140 to 625.
        public const string Book = "screens/qst_u", BookPressed = "screens/qst_d";
        public const float BodyX0 = 140, BodyX1 = 625;

        public static int BodyWidth()
        {
            return (int)((BodyX1 - BodyX0) * 640f / 768);
        }

        public static void BuildBook(UiDrawList list, PanelButtons navigation)
        {
            list.Image(Book, 0, 0, 768, 512, new UiRect(0, 0, 640, 480));
            navigation.Build(list, BookPressed);
        }

        public static void Title(UiDrawList list, UiFont font, string value)
        {
            Centre(list, font, value, 384, 73);
        }

        // One body line at art y (screen-space top), left-aligned at the body margin.
        public static void BodyLine(UiDrawList list, UiFont font, string value, float y, Color32 colour)
        {
            font.Draw(list, value, BodyX0 * 640f / 768, y, colour);
        }

        public static void Centre(UiDrawList list, UiFont font, string value, float ax, float ay)
        {
            UiRect r = UiRect.FromArt(ax - 250, ay - 10, ax + 250, ay + 10);
            font.DrawCentred(list, value, r, Normal);
        }

        static void Label(UiDrawList list, UiFont font, string value, float ax, float ay)
        {
            // Widget anchor 6: left edge, vertical centre.
            font.Draw(list, value, ax * 640 / 768, ay * 480 / 512 - font.LineHeight / 2, Normal);
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            BuildBook(list, navigation);
            UiFont font = fonts.Get(UiFonts.Panel);
            if (font == null || Catalog == null)
                return;
            if (Detail < 0 || Detail >= Spells.Count)
            {
                ItemDef book = Catalog.Find(HudItems.Schools[School] + "_book");
                string title = book != null ? Catalog.Text(book.TextId) : null;
                Title(list, font, title ?? HudItems.Schools[School]);
                for (int i = 0; i < Spells.Count; i++)
                    font.DrawCentred(list, Catalog.ActionName(Spells[i]), Row(i), Normal);
                return;
            }
            ActionDef spell = Spells[Detail];
            Title(list, font, Catalog.ActionName(spell));
            Label(list, font, text.Get("pan194"), 150, 100);
            Label(list, font, Math.Max(1, spell.Word20).ToString(CultureInfo.InvariantCulture), 280, 100);
            Label(list, font, text.Get("pan011"), 150, 120);
            Label(list, font, spell.Cost.ToString(CultureInfo.InvariantCulture), 280, 120);
            Label(list, font, text.Get("pan191"), 150, 140);
            string[] keys = { "pan097", "pan098", "pan096", "pan099", "pan095" };
            float x = 280 * 640f / 768;
            for (int i = 0; i < 5; i++)
            {
                if ((spell.Flags & (1u << i)) == 0) continue;
                string label = text.Get(keys[i]);
                font.Draw(list, label, x, 140 * 480f / 512 - font.LineHeight / 2, Normal);
                x += font.Measure(label) + 10 * 640f / 768;
            }
            Label(list, font, text.Get("pan192"), 150, 160);
            Label(list, font, text.Get(spell.TargetMode == 3 || spell.TargetMode == 6 || spell.TargetMode == 9 ? "pan092" : "pan093"), 280, 160);
            Label(list, font, text.Get("pan193"), 150, 190);
            string description = Catalog.ActionDescription(spell);
            float y = 235 * 480f / 512;
            foreach (string line in UiFlow.Wrap(font, description ?? "", BodyWidth()))
            {
                BodyLine(list, font, line, y, Normal);
                y += font.LineHeight;
            }
        }
    }
}
