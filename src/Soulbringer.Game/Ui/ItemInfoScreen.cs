// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The item info ("examine") screen, opened by a right click on an item in the inventory (docs/mechanics/
    // inventory.md 4c): the exa_u art, the item's picture (data/raw/<2D name>) on the left, its name in the top
    // centre slot, the obj.uni description with weight / charges / repair state on the right, and the item's actions
    // (Eat, Drink, Read ...) as clickable lines in the centre column. was: ui_run_item_examine_screen (0x443cd0),
    // ui_build_item_examine_screen (0x667490), ui_show_item_read_screen (0x62fe14), ui_item_read_text_box_setup
    // (0x667160), objmgr_fill_out_obj_info (0x5e53b4).
    public class ItemInfoScreen : MenuScreen
    {
        public Item Item;
        public ItemCatalog Catalog;
        public List<ActionDef> Actions = new List<ActionDef>();
        public int Hover = -1;     // 0.. action lines, 100 + button
        public int Chosen = -1;    // the action line clicked (Activate)

        // Art rects (768x512) from the constants 0x36a3e98.. / 0x36a3df0..
        public static readonly UiRect Picture = UiRect.FromArt(88, 112, 299, 319);
        public static readonly UiRect NameRect = UiRect.FromArt(319, 80, 449, 99);       // x 384 +-65, y 89
        public static readonly UiRect TextBox = UiRect.FromArt(460, 115, 670, 315);
        public static readonly UiRect[] Buttons = {
            UiRect.FromArt(112, 448, 172, 512),   // sel 0: the inventory
            UiRect.FromArt(352, 448, 416, 512),   // sel 1: NF-040 back to the inventory / shop (original: the game)
            UiRect.FromArt(596, 448, 660, 512),   // sel 2: the character screen
        };
        // Original bar bounds and fixed 13-art-pixel thumb (0x667490 / 0x6302e4).
        public static readonly UiRect ScrollBar = UiRect.FromArt(687, 108, 700, 325);
        public static readonly UiRect ScrollUp = UiRect.FromArt(687, 108, 700, 121);
        public static readonly UiRect ScrollDown = UiRect.FromArt(687, 312, 700, 325);
        public int ScrollTop { get; private set; }
        public int MaxScroll { get; private set; }
        public int VisibleRows { get; private set; }
        readonly PanelButtons navigation = new PanelButtons();   // acts on the release, so the click ends here
        List<string> rows = new List<string>();
        UiFonts layoutFonts;
        IUiVectorFont layoutMeasure;
        string layoutContent;
        float rowHeight, textHeight;
        bool layoutVector;
        bool dragging;
        float dragOffset, repeatTime;
        int heldArrow;

        public UiRect ScrollThumb
        {
            get
            {
                float height = 13 * UiRect.ArtScaleY;
                float travel = ScrollDown.Y0 - ScrollUp.Y1 - height;
                float y = ScrollUp.Y1 + (MaxScroll > 0 ? travel * ScrollTop / MaxScroll : 0);
                return new UiRect(ScrollBar.X0, y, ScrollBar.X1, y + height);
            }
        }

        void SetScroll(int top)
        {
            ScrollTop = System.Math.Clamp(top, 0, MaxScroll);
        }

        void Layout(UiFonts fonts, UiText text)
        {
            string content = string.Join("\n", Lines(text));
            IUiVectorFont measure = InvText.Measurer(fonts);
            float height = InvText.LineHeight(fonts, TextSize);
            // Cache wrapping: long descriptions must not be fitted again on every frame.
            // Bitmap measurers are lightweight wrappers, so compare fonts and height instead.
            if (layoutContent == content && layoutFonts == fonts && layoutVector == InvText.Vector && textHeight == height &&
                layoutMeasure == (fonts != null ? fonts.Vector : null))
                return;
            layoutContent = content;
            layoutFonts = fonts;
            layoutVector = InvText.Vector;
            layoutMeasure = fonts != null ? fonts.Vector : null;
            textHeight = height;
            rowHeight = System.Math.Max(1, height + 3);
            rows.Clear();
            foreach (string line in content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                string rest = line;
                if (rest.Length == 0)
                    rows.Add("");
                while (rest.Length > 0)
                {
                    string part = measure != null ? InventoryScreen.Fit(measure, TextSize, rest, TextBox.Width) : rest;
                    rows.Add(part);
                    rest = rest.Substring(part.Length).TrimStart();
                }
            }
            VisibleRows = System.Math.Max(1, (int)(TextBox.Height / rowHeight));
            MaxScroll = System.Math.Max(0, rows.Count - VisibleRows);
            SetScroll(ScrollTop);
        }

        bool HandleScroll(UiInput input)
        {
            if (!input.PointerDown)
            {
                dragging = false;
                heldArrow = 0;
            }
            if (MaxScroll == 0)
                return false;
            if (dragging)
            {
                UiRect thumb = ScrollThumb;
                float travel = ScrollDown.Y0 - ScrollUp.Y1 - thumb.Height;
                float fraction = (input.PointerY - dragOffset - ScrollUp.Y1) / travel;
                SetScroll((int)(System.Math.Clamp(fraction, 0, 1) * MaxScroll + 0.5f));
                return true;
            }
            if (heldArrow != 0 && input.PointerDown)
            {
                UiRect arrow = heldArrow < 0 ? ScrollUp : ScrollDown;
                if (arrow.Contains(input.PointerX, input.PointerY) && input.Seconds >= repeatTime)
                {
                    SetScroll(ScrollTop + heldArrow);
                    repeatTime = input.Seconds + 0.03f;
                }
                return true;
            }
            // NF-010 The mouse wheel over the text or its bar: one row per notch, as the arrows step (up = back).
            if (input.Wheel != 0 && (TextBox.Contains(input.PointerX, input.PointerY) ||
                ScrollBar.Contains(input.PointerX, input.PointerY)))
            {
                SetScroll(ScrollTop - input.Wheel);
                return true;
            }
            if (!input.Click || !ScrollBar.Contains(input.PointerX, input.PointerY))
                return false;
            int direction = ScrollUp.Contains(input.PointerX, input.PointerY) ? -1 :
                ScrollDown.Contains(input.PointerX, input.PointerY) ? 1 : 0;
            if (direction != 0)
            {
                SetScroll(ScrollTop + direction);
                heldArrow = input.PointerDown ? direction : 0;
                repeatTime = input.Seconds + 0.25f;
            }
            else if (ScrollThumb.Contains(input.PointerX, input.PointerY))
            {
                dragging = input.PointerDown;
                dragOffset = input.PointerY - ScrollThumb.Y0;
            }
            else
                SetScroll(ScrollTop + (input.PointerY < ScrollThumb.Y0 ? -1 : 1));
            return true;
        }

        public const int SndClose = 0x1cd;
        const int WeaponGroup = 5;   // ItemDef.Group
        const float NameSize = 12f, TextSize = 11f, ActionSize = 11f;

        public static UiRect ActionRect(int k)
        {
            return UiRect.FromArt(321, 110 + 21 * k, 446, 127 + 21 * k);
        }

        public ItemInfoScreen(Item item, ItemCatalog catalog)
        {
            Item = item;
            Catalog = catalog;
            Background = "screens/exa_u";
            Pressed = "screens/exa_d";
            if (catalog != null && item != null)
                Actions = catalog.Actions.ForItem(item.Def.Name);
        }

        // Identified (bit 1 of +0x49, or template flag 0x100000): name key +0x24, description +0x34, weight,
        // max charges, repair state, weapon damage; else the unidentified keys +0x2b / +0x3b and the weight. Viewing marks the
        // item identified only in the identified branch (ui_item_read_text_box_setup).
        public List<string> Lines(UiText text)
        {
            List<string> l = new List<string>();
            ItemDef d = Item.Def;
            bool ident = (Item.Flags & Item.FlagIdentified) != 0 || (d.Flags & 0x100000) != 0;
            string name = Catalog != null ? Catalog.Text(ident ? d.TextId : d.AltTextId) : null;
            string desc = Catalog != null ? Catalog.Text(ident ? d.UnidTextId : d.UnidDescId) : null;
            l.Add(name != null ? name : (Catalog != null ? Catalog.DisplayName(Item) : d.Name));
            l.Add("");
            if (desc != null)
                l.Add(desc);
            l.Add("");
            l.Add(Label(text, "pf0000", "Weight: ") + d.Weight.ToString(CultureInfo.InvariantCulture));
            if (!ident)
                return l;
            if (d.MaxCharges != 0)
            {
                l.Add("");
                l.Add(Label(text, "pf0001", "Max Charges: ") + d.MaxCharges.ToString(CultureInfo.InvariantCulture));
            }
            if (d.MaxCondition != 0)
            {
                l.Add("");
                l.Add(Label(text, "pf0002", "Repair State: ") + Label(text, RepairKey(Item.Condition, d.MaxCondition), RepairEnglish(RepairKey(Item.Condition, d.MaxCondition))));
            }
            if (d.Group == WeaponGroup && Catalog != null)
            {
                int low, high;
                Catalog.WeaponDamage(d, out low, out high);
                l.Add("");
                l.Add(Label(text, "pf0004", "Damage: ") + low.ToString(CultureInfo.InvariantCulture) +
                    Label(text, "pansep", " - ") + high.ToString(CultureInfo.InvariantCulture));
            }
            return l;
        }

        // Condition / max: >= 0.98 Perfect, >= 0.8 Good, >= 0.6 Fair, < 0.35 Ruined, else Worn (NaN: Perfect).
        public static string RepairKey(int cond, int max)
        {
            float r = (float)cond / max;
            if (!(0.98f > r)) return "pf0005";
            if (!(0.8f > r)) return "pf0006";
            if (!(0.6f > r)) return "pf0007";
            if (r < 0.35f) return "pf0009";
            return "pf0008";
        }

        // e_panel.uni's texts (the "key - text" lines are not in the imported panel table)
        static string RepairEnglish(string key)
        {
            switch (key)
            {
                case "pf0005": return "Perfect";
                case "pf0006": return "Good";
                case "pf0007": return "Fair";
                case "pf0009": return "Ruined";
            }
            return "Worn";
        }

        static string Label(UiText text, string key, string fallback)
        {
            string s = text != null ? text.Get(key) : null;
            return string.IsNullOrEmpty(s) || s == key ? fallback : s;
        }

        int Hit(float x, float y)
        {
            for (int k = 0; k < Actions.Count; k++)
            {
                if (ActionRect(k).Contains(x, y))
                    return k;
            }
            for (int b = 0; b < Buttons.Length; b++)
            {
                if (Buttons[b].Contains(x, y))
                    return 100 + b;
            }
            return -1;
        }

        // Back = closed (Esc, the left or the middle button); Activate = use action Chosen, or the "character" item.
        public override MenuEvent Handle(UiInput input)
        {
            Hover = Hit(input.PointerX, input.PointerY);
            if (input.Escape)
                return new MenuEvent(MenuEventKind.Back, null);
            if (HandleScroll(input))
                return new MenuEvent();
            int panelClick = navigation.Handle(input);
            if (panelClick == 2)
                return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("character", "", PanelButtons.Character));
            if (panelClick >= 0)
                return new MenuEvent(MenuEventKind.Back, null);
            if (!input.Click)
                return new MenuEvent();
            if (Hover >= 0 && Hover < 100)
            {
                Chosen = Hover;
                return new MenuEvent(MenuEventKind.Activate, null);
            }
            return new MenuEvent();
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            base.Build(list, fonts, text);
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 lit = new Color32(255, 255, 160, 255);
            string pic = PaperDoll.Image(Item);
            if (pic != null)
                list.Image(pic, 0, 0, 256, 256, Picture);
            string name = Catalog != null ? Catalog.DisplayName(Item) : Item.Def.Name;
            if (Item.Quantity > 1)
                name += " x" + Item.Quantity.ToString(CultureInfo.InvariantCulture);
            InvText.Draw(list, fonts, name, NameSize, NameRect, lit, UiAlign.Centre);
            for (int k = 0; k < Actions.Count; k++)
            {
                UiRect r = ActionRect(k);
                if (Hover == k)
                    list.Fill(r, new Color32(255, 220, 140, 50));
                string label = Catalog != null ? Catalog.ActionName(Actions[k]) : Actions[k].LabelKey;
                InvText.Draw(list, fonts, label, ActionSize, r, Hover == k ? lit : white, UiAlign.Centre);
            }
            navigation.Build(list, Pressed);
            for (int b = 0; b < Buttons.Length; b++)
            {
                if (Hover == 100 + b)
                    list.Fill(Buttons[b], new Color32(255, 220, 140, 40));
            }
            Layout(fonts, text);
            int firstCommand = list.Cmds.Count;
            for (int i = ScrollTop; i < rows.Count; i++)
            {
                float y = TextBox.Y0 + (i - ScrollTop) * rowHeight;
                if (y >= TextBox.Y1)
                    break;
                InvText.Draw(list, fonts, rows[i], TextSize,
                    new UiRect(TextBox.X0, y, TextBox.X1, y + textHeight), white, UiAlign.Left);
            }
            // Glyph offsets and over-wide single characters must also be clipped by the renderer.
            for (int i = firstCommand; i < list.Cmds.Count; i++)
            {
                list.Cmds[i].HasClip = true;
                list.Cmds[i].Clip = TextBox;
            }
            Color32 gold = MaxScroll > 0 ? new Color32(220, 190, 100, 255) : new Color32(80, 70, 40, 255);
            // Cover the thumb baked into the background before drawing the live controls.
            list.Fill(ScrollBar, new Color32(0, 0, 0, 255));
            list.Image("screens/exa_d", 688, 380, 10, 12, ScrollThumb,
                MaxScroll > 0 ? white : new Color32(100, 100, 100, 255));
            DrawArrow(list, ScrollUp, false, gold);
            DrawArrow(list, ScrollDown, true, gold);
        }

        static void DrawArrow(UiDrawList list, UiRect rect, bool down, Color32 color)
        {
            float cx = (rect.X0 + rect.X1) * 0.5f;
            float cy = (rect.Y0 + rect.Y1) * 0.5f;
            for (int i = 0; i < 3; i++)
            {
                float y = cy + (down ? -i : i);
                list.Fill(new UiRect(cx - i, y, cx + i + 1, y + 1), color);
            }
        }
    }
}
