// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The combo (sequence) screen, screen 0xc: ten tabs, the selected item's five action entries as drag sources, the
    // tab's fifteen rows (drop targets; dragged off every widget = removed), a loop mark per row, the tab's name.
    // Art: the "mac" six-tile set (screens/mac_u, pressed / lit parts from screens/mac_d). Spec:
    // docs/mechanics/combo-screen.md. was: ui_run_sequence_screen (0x43f770), ui_build_spell_sequence_screen
    // (0x657440), ui_sequence_screen_handle_input (0x441580), ui_slot_list_drop_item (0x62d1e8),
    // ui_drag_release_off_widget (0x62c8d4), ui_activate_click_target (0x62ccf4)
    public class ComboScreen : MenuScreen
    {
        public const string Up = "screens/mac_u", Down = "screens/mac_d";
        public const int SndClick = 0x1cd;
        // Drop / remove sounds by the source item's obj.dat kind 1..5 (play_drop_sound in 0x62d1e8, 0x62c8d4).
        public static readonly int[] SndDrop = { 0x1bd, 0x1bb, 0x1bc, 0x1bf, 0x1c0 };
        public static readonly int[] SndRemove = { 0x1c3, 0x1c1, 0x1c2, 0x1c5, 0x1c6 };
        public const float DragPixels = 5.0f;     // 0x36a0010
        public const float DragSeconds = 0.25f;   // 0xfa ms

        public ComboBook Book;
        public Hud Hud;                   // the HUD's item selector (shared: the screen's arrows and list icons change it)
        public int Tab;                   // 0x1e4cf44
        public DamDat Damage;             // the damage-type icon (0x366f0e0); null: no icon
        public string ComboText = "COMBO";   // pan189
        public Action<int> Sound;
        public bool Editing;              // 0x1e485dc: the name label takes the keyboard
        public string EditText = "";
        public ItemIcons Icons;

        // Hit codes (the original's command order, ui_build_spell_sequence_screen).
        public const int HitInventory = 0, HitClose = 1, HitCharacter = 2, HitPrev = 3, HitNext = 4, HitList = 5;   // 5..10
        public const int HitTab = 20, HitLoop = 40, HitCountMark = 60, HitName = 80, HitRow = 100, HitIcon = 120, HitSource = 140;

        public static UiRect TabRect(int i) { return UiRect.FromArt(3 + 64 * i, 0, 65 + 64 * i, 61); }
        public static readonly UiRect PrevRect = UiRect.FromArt(655, 9, 680, 44);
        public static readonly UiRect NextRect = UiRect.FromArt(731, 9, 755, 44);
        static readonly int[] ListX = { 652, 685, 688, 721, 724, 757 };
        static readonly int[] ListY = { 53, 75, 78, 100 };
        public static UiRect ListRect(int m) { int c = m % 3, r = m / 3; return UiRect.FromArt(ListX[2 * c], ListY[2 * r], ListX[2 * c + 1], ListY[2 * r + 1]); }
        public static UiRect SourceRect(int i) { return UiRect.FromArt(647, 118 + 20 * i, 762, 137 + 20 * i); }
        public static readonly UiRect NameRect = UiRect.FromArt(269, 80, 384, 100);
        public static UiRect RowRect(int i) { return UiRect.FromArt(269, 107 + 21 * i, 384, 127 + 21 * i); }
        public static UiRect LoopRect(int i) { return UiRect.FromArt(386, 111 + 21 * i, 410, 126 + 21 * i); }
        public static UiRect CountRect(int i) { return UiRect.FromArt(259, 116 + 21 * i, 268, 121 + 21 * i); }
        // Row icons (x0 in art pixels, 22 or 24 wide, y 111+21i..127+21i): target, damage type, five elements.
        public const int IconTarget = 28, IconDamage = 57;
        static readonly int[] ElementX = { 148, 123, 198, 98, 173 };   // flag bits 1, 2, 4, 8, 0x10
        public static UiRect UiArt(int x, int y) { return UiRect.FromArt(x, y, x + 1, y + 1); }
        public static readonly UiRect HeldRect = UiRect.FromArt(705 - 30, 27 - 30, 705 + 30, 27 + 30);

        public ComboScreen(ComboBook book, Hud hud, int tab, string comboText)
        {
            Book = book;
            Hud = hud;
            Tab = Math.Clamp(tab, 0, ComboBook.Slots - 1);
            if (comboText != null)
                ComboText = comboText;
            Background = Up;
            if (Hud != null)
                Hud.Items.First = 0;    // the screen shows the first five entries (0x357e18c = 0, restored on exit)
            if (Book != null)
                Book.EnsureName(Tab, ComboText);
        }

        void Play(int id)
        {
            if (Sound != null)
                Sound(id);
        }

        HudItems Selector { get { return Hud != null ? Hud.Items : null; } }

        // ---- hit testing (gfx_cmd_poll_mouse_hit: clickable commands, the last one queued first) ----

        public int Hit(float x, float y)
        {
            for (int i = 4; i >= 0; i--) if (SourceRect(i).Contains(x, y)) return HitSource + i;
            for (int i = 14; i >= 0; i--) if (RowRect(i).Contains(x, y)) return HitRow + i;
            if (NameRect.Contains(x, y)) return HitName;
            for (int i = 14; i >= 0; i--) if (CountRect(i).Contains(x, y)) return HitCountMark + i;
            for (int i = 14; i >= 0; i--) if (LoopRect(i).Contains(x, y)) return HitLoop + i;
            for (int i = 9; i >= 0; i--) if (TabRect(i).Contains(x, y)) return HitTab + i;
            for (int m = 5; m >= 0; m--) if (ListRect(m).Contains(x, y)) return HitList + m;
            if (NextRect.Contains(x, y)) return HitNext;
            if (PrevRect.Contains(x, y)) return HitPrev;
            int p = PanelButtons.Hit(x, y);
            if (p >= 0) return p;
            if (Book != null)
            {
                for (int i = 0; i < Book.Length(Tab); i++)
                {
                    foreach (UiRect r in RowIcons(i))
                        if (r.Contains(x, y)) return HitIcon + i;
                }
            }
            return -1;
        }

        System.Collections.Generic.List<UiRect> RowIcons(int i)
        {
            System.Collections.Generic.List<UiRect> l = new System.Collections.Generic.List<UiRect>();
            ActionDef a = Action(Book.Id(Tab, i));
            if (a == null) return l;
            for (int b = 0; b < 5; b++)
                if ((a.Flags & (1u << b)) != 0) l.Add(Icon(ElementX[b], 22, i));
            if (DamageState(a.Id) >= 0) l.Add(Icon(IconDamage, 24, i));
            if (a.TargetMode == 3 || a.TargetMode == 6 || a.TargetMode == 9) l.Add(Icon(IconTarget, 24, i));
            return l;
        }

        static UiRect Icon(int x, int w, int row) { return UiRect.FromArt(x, 111 + 21 * row, x + w, 127 + 21 * row); }

        ActionDef Action(int id)
        {
            if (Hud == null || Hud.Catalog == null) return null;
            foreach (ActionDef a in Hud.Catalog.Actions.All)
                if (a.Id == id) return a;
            return null;
        }

        // The move's damage icon from its dam.dat shares (f1 = +4, f2 = +8, f3 = +0xc): 0 f1 leads (art row 1),
        // 1 f3 leads (row 2), 2 otherwise (row 0); -1 outside the table.
        public int DamageState(int id)
        {
            DamRow r = Damage != null ? Damage.ForMove(id) : null;
            if (r == null) return -1;
            float a = r.F1, b = r.F2, c = r.F3;
            if (c >= a) return c > b ? 1 : 2;
            return a > b ? 0 : 2;
        }

        // The five drag sources: the selected item's first five entries; the original lets the first n start a
        // drag, n = the number of non-empty entries (ui_activate_click_target). Blank (gated) entries never do.
        public HudEntry Source(int i)
        {
            HudEntry e = Selector != null ? Selector.EntryAt(i) : null;
            if (e == null || e.Hidden || e.Action == null || string.IsNullOrEmpty(e.Label)) return null;
            return e;
        }

        int SourceCount()
        {
            int n = 0;
            for (int i = 0; i < 5; i++)
                if (Source(i) != null) n++;
            return n;
        }

        // ui_activate_click_target, mode 0xc: rows 0..count (the one past the end too) and sources below the count.
        public bool CanDrag(int hit)
        {
            if (Book == null) return false;
            if (hit >= HitRow && hit < HitRow + 15) return hit - HitRow <= Book.Count(Tab);
            if (hit >= HitSource && hit < HitSource + 5) return hit - HitSource < SourceCount() && Source(hit - HitSource) != null;
            return false;
        }

        // ---- the editing operations, as the drop handlers run them ----

        // A drag released on `dst` (a hit code, -1 = no widget).
        public void Release(int dst, int src)
        {
            if (Book == null || src < 0)
                return;
            if (dst == -1)
            {
                // ui_drag_release_off_widget: only a list row is removed
                if (src >= HitRow && src < HitRow + 15)
                {
                    int row = src - HitRow;
                    if (row >= Book.Count(Tab)) return;
                    int kind = Kind(Book.Group(Tab, row), Book.Record(Tab, row));
                    if (Book.Remove(Tab, row) && kind >= 1 && kind <= 5) Play(SndRemove[kind - 1]);
                }
                return;
            }
            if (dst == src || dst < HitRow || dst >= HitRow + 15)
                return;
            int written = -1;
            if (src >= HitSource && src < HitSource + 5)
            {
                HudEntry e = Source(src - HitSource);
                Item it = Selector != null ? Selector.Current() : null;
                if (e == null) return;
                int g = it != null ? it.Def.Group : 0, r = it != null ? it.Def.Record : 0;
                written = Book.DropNew(Tab, dst - HitRow, e.Action.Id, g, r, it != null ? it.Flags : 0);
            }
            else if (src >= HitRow && src < HitRow + 15)
                written = Book.DropMove(Tab, dst - HitRow, src - HitRow);
            if (written >= 0)
            {
                int kind = Kind(Book.Group(Tab, written), Book.Record(Tab, written));
                if (kind >= 1 && kind <= 5) Play(SndDrop[kind - 1]);
            }
        }

        int Kind(int group, int record)
        {
            ItemDef d = Hud != null && Hud.Catalog != null && Hud.Catalog.Defs != null ? Hud.Catalog.Defs.Get(group, record) : null;
            return d != null ? d.Kind : 0;
        }

        // select_slot (0x441580): the tab's name is kept, the new tab gets its default name when empty.
        public void SelectTab(int k)
        {
            if (k < 0 || k >= ComboBook.Slots || Book == null) return;
            Tab = k;
            Book.EnsureName(Tab, ComboText);
            Play(SndClick);
        }

        // ---- input ----

        int pressAt = -1;
        float pressX, pressY, pressSeconds;
        public int Dragging = -1;    // the dragged hit code (0x6b8880), -1 none
        float pointerX, pointerY;
        bool down;
        PanelButtons navigation = new PanelButtons();

        public override MenuEvent Handle(UiInput input)
        {
            pointerX = input.PointerX;
            pointerY = input.PointerY;
            down = input.PointerDown;
            if (Hud != null) Hud.Refresh();
            if (Selector != null) Selector.First = 0;
            if (Icons != null) Icons.Update(null, input.Seconds);
            if (Editing)
                return HandleEdit(input);
            int hit = Hit(input.PointerX, input.PointerY);
            int panel = navigation.Handle(input, hit >= 0 && hit <= 2 ? hit : -1);
            if (input.Escape)
            {
                Play(SndClick);
                Dragging = -1;
                return new MenuEvent(MenuEventKind.Back, null);
            }
            if (input.Digit >= 1 && input.Digit <= 10 && Dragging < 0)
            {
                SelectTab(input.Digit - 1);
                return new MenuEvent();
            }
            if (panel >= 0 && Dragging < 0)
            {
                pressAt = -1;
                if (panel == HitInventory) return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("inventory", "", PanelButtons.Inventory));
                if (panel == HitCharacter) return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("character", "", PanelButtons.Character));
                Play(SndClick);
                return new MenuEvent(MenuEventKind.Back, null);
            }
            pressSeconds += input.Seconds;
            if (input.Click)
            {
                pressAt = hit;
                pressX = input.PointerX;
                pressY = input.PointerY;
                pressSeconds = 0;
                return new MenuEvent();
            }
            if (input.PointerDown && pressAt >= 0 && Dragging < 0)
            {
                float dx = input.PointerX - pressX, dy = input.PointerY - pressY;
                if ((dx * dx + dy * dy > DragPixels * DragPixels || pressSeconds > DragSeconds) && CanDrag(pressAt))
                {
                    Dragging = pressAt;
                    pressAt = -1;
                }
                return new MenuEvent();
            }
            if (!input.PointerDown)
            {
                if (Dragging >= 0)
                {
                    Release(hit, Dragging);
                    Dragging = -1;
                    return new MenuEvent();
                }
                if (pressAt >= 0)
                {
                    int at = pressAt;
                    pressAt = -1;
                    if (at == hit)
                        ClickOn(at);
                }
            }
            return new MenuEvent();
        }

        void ClickOn(int at)
        {
            if (at == HitPrev || at == HitNext)
            {
                Play(SndClick);
                if (Hud != null) Selector.Step(at == HitPrev ? -1 : 1, Hud.Inv, Hud.Catalog, Hud.Flags);
                return;
            }
            if (at >= HitList && at < HitList + 6)
            {
                Play(SndClick);
                if (Hud != null) Selector.SwitchMode(at - HitList, Hud.Inv, Hud.Catalog, Hud.Flags);
                return;
            }
            if (at >= HitTab && at < HitTab + 10)
            {
                SelectTab(at - HitTab);
                return;
            }
            if (at == HitName && Book != null)
            {
                Editing = true;
                EditText = Book.Name(Tab);
                Play(SndClick);
                return;
            }
            if (at >= HitLoop && at < HitLoop + 15 && Book != null)
            {
                if (Book.ToggleLoop(Tab, at - HitLoop))
                    Play(SndClick);
            }
        }

        // The name label (0x43f770 name_entry_update): printable characters up to 16, no leading space; Backspace;
        // Enter stores the title-cased name (empty: the default). Nothing else is handled while typing.
        MenuEvent HandleEdit(UiInput input)
        {
            if (!string.IsNullOrEmpty(input.Text))
            {
                foreach (char ch in input.Text)
                {
                    if (ch < 0x20 || EditText.Length >= ComboBook.NameMax || (ch == ' ' && EditText.Length == 0))
                        continue;
                    EditText += ch;
                }
            }
            if ((input.Backspace || input.Delete) && EditText.Length > 0)
                EditText = EditText.Substring(0, EditText.Length - 1);
            if (input.Enter)
            {
                Book.CommitName(Tab, EditText, ComboText);
                Editing = false;
            }
            return new MenuEvent();
        }

        // ---- drawing ----

        static void D(UiDrawList list, int x0, int y0, int x1, int y1)
        {
            list.Image(Down, x0, y0, x1 - x0, y1 - y0, UiRect.FromArt(x0, y0, x1, y1));
        }

        // A mac_d region (u, v, w, h) drawn at an art rect.
        static void DAt(UiDrawList list, int u, int v, int w, int h, UiRect dst)
        {
            list.Image(Down, u, v, w, h, dst);
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            list.Image(Up, 0, 0, 768, 512, new UiRect(0, 0, VirtualScreen.Width, VirtualScreen.Height));
            navigation.Build(list, Down);
            UiFont font = fonts.Get(UiFonts.Hud);
            Color32 white = new Color32(255, 255, 255, 255);
            Color32 lit = new Color32(255, 255, 160, 255);
            Color32 dim = new Color32(140, 140, 140, 255);

            // the selected tab: the lit orb (mac_d 3,0 61x61)
            DAt(list, 3, 0, 61, 61, TabRect(Tab));
            // the current list's icon (+0xc0 on its colour byte, lit as the HUD does it)
            if (Selector != null)
                list.Fill(ListRect(Selector.Mode), new Color32(255, 220, 120, 110));
            BuildHeld(list);

            // the five sources (mac_d 647,118 116x18 when filled)
            for (int i = 0; i < 5; i++)
            {
                HudEntry e = Selector != null ? Selector.EntryAt(i) : null;
                if (e == null || e.Hidden || string.IsNullOrEmpty(e.Label))
                    continue;
                DAt(list, 647, 118, 116, 18, SourceRect(i));
                if (font != null)
                    font.DrawCentred(list, e.Label, SourceRect(i), e.Disabled ? dim : white);
            }

            if (Book == null)
                return;
            int count = Book.Length(Tab);
            int loop = Book.Loop(Tab);
            // the loop bracket: the right line from the marked row, the bottom line, the left line from the last row
            if (loop >= 0 && loop < 15)
            {
                D(list, 412, 117 + 21 * loop, 414, 432);
                D(list, 271, 432, 414, 434);
                DAt(list, 130, 111, 25, 14, LoopRect(loop));
            }
            if (count > 0)
            {
                D(list, 256, 116 + 21 * (count - 1), 258, 428);
                DAt(list, 3, 116, 9, 4, CountRect(count - 1));
            }
            if (count > 0 || loop >= 0)
            {
                D(list, 256, 426, 270, 440);
                D(list, 244, 426, 256, 440);
            }

            // the rows: the move's name (lit cell), its source item's name, its icons
            for (int i = 0; i < count; i++)
            {
                if (Dragging == HitRow + i)
                    continue;
                ActionDef a = Action(Book.Id(Tab, i));
                DAt(list, 269, 107, 115, 20, RowRect(i));
                string label = a != null && Hud != null && Hud.Catalog != null ? Hud.Catalog.ActionName(a) : Book.Id(Tab, i).ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (font != null)
                    font.DrawCentred(list, Fit(font, label, 104), RowRect(i), white);
                string item = ItemName(Book.Group(Tab, i), Book.Record(Tab, i), Book.Identified(Tab, i));
                if (font != null && item != null)
                    font.Draw(list, Fit(font, item, 200), 532 * UiRect.ArtScaleX, (121 + 21 * i) * UiRect.ArtScaleY - font.LineHeight / 2, white);
                if (a == null)
                    continue;
                for (int b = 0; b < 5; b++)
                {
                    if ((a.Flags & (1u << b)) != 0)
                        DAt(list, ElementX[b], 111, 22, 16, Icon(ElementX[b], 22, i));
                }
                int st = DamageState(a.Id);
                if (st >= 0)
                    DAt(list, IconDamage, st == 0 ? 131 : (st == 1 ? 152 : 110), 24, 18, Icon(IconDamage, 24, i));
                if (a.TargetMode == 3 || a.TargetMode == 6 || a.TargetMode == 9)
                    DAt(list, IconTarget, 110, 24, 18, Icon(IconTarget, 24, i));
            }

            // the name label
            if (font != null)
            {
                string name = Editing ? EditText + "_" : Book.Name(Tab);
                font.DrawCentred(list, name, NameRect, Editing ? lit : white);
            }

            // the dragged entry on the cursor: its cell art, centred (the original draws the cell's texture only;
            // the rebuild adds its label)
            if (Dragging >= 0)
            {
                UiRect src = Dragging >= HitSource ? SourceRect(Dragging - HitSource) : RowRect(Dragging - HitRow);
                float w = src.Width, h = src.Height;
                UiRect at = new UiRect(pointerX - w / 2, pointerY - h / 2, pointerX + w / 2, pointerY + h / 2);
                if (Dragging >= HitSource) DAt(list, 647, 118, 116, 18, at);
                else DAt(list, 269, 107, 115, 20, at);
                string label = DragLabel();
                if (font != null && label != null)
                    font.DrawCentred(list, label, at, lit);
            }
        }

        string DragLabel()
        {
            if (Dragging >= HitSource)
            {
                HudEntry e = Source(Dragging - HitSource);
                return e != null ? e.Label : null;
            }
            int row = Dragging - HitRow;
            if (Book == null || row >= Book.Count(Tab)) return null;
            ActionDef a = Action(Book.Id(Tab, row));
            return a != null && Hud.Catalog != null ? Hud.Catalog.ActionName(a) : null;
        }

        string ItemName(int group, int record, int identified)
        {
            if (Hud == null || Hud.Catalog == null || Hud.Catalog.Defs == null) return null;
            ItemDef d = Hud.Catalog.Defs.Get(group, record);
            if (d == null) return null;
            return Hud.Catalog.Text(identified != 0 ? d.TextId : d.AltTextId) ?? Hud.Catalog.Text(d.TextId);
        }

        static string Fit(UiFont font, string s, int artWidth)
        {
            float max = artWidth * UiRect.ArtScaleX;
            if (s == null || font.Measure(s) <= max) return s;
            while (s.Length > 1 && font.Measure(s + "..") > max)
                s = s.Substring(0, s.Length - 1);
            return s + "..";
        }

        void BuildHeld(UiDrawList list)
        {
            Item it = Selector != null ? Selector.Current() : null;
            if (it == null || Icons == null) return;
            ItemIconMesh mesh = Icons.Get(it, false);
            if (mesh != null)
            {
                float r = 30 * UiRect.ArtScaleX;
                float cx = 705 * UiRect.ArtScaleX, cy = 27 * UiRect.ArtScaleY;
                list.Mesh(mesh, new UiRect(cx - r, cy - r, cx + r, cy + r));
            }
        }
    }
}
