// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Ui
{
    // The journal (quest log screen: character screen's Journal pill, key J). was: ui_run_quest_log_screen
    // (0x439570), ui_build_quest_log_screen (0x64d410), gfx_load_quest_tile_textures (0x637ef0).
    // docs/mechanics/journal.md.
    //
    // Background: the qst*u six-page set (assets/ui/screens/qst_u); the scroll arrows come from the qst*d set.
    // List mode: 13 rows of quest titles (insertion order) centred in x 125..640, y 93 + 20 n; a done quest
    // (QLRemove) is struck through. A row click opens the detail view (title + wrapped body); the left page edge
    // goes back to the list. Text: phil.fnt (font 0x1e4b06c = "phil.fnt" via ui_create_widget_slots_and_font).
    public class QuestScreen : MenuScreen
    {
        public static readonly Color32 StrikeInk = new Color32(0, 0, 0, 255);
        public QuestLog Log;
        public System.Func<string, string> QuestText;   // qltext.uni lookup (host); null = the keys
        public System.Action<int> Sound;
        public int Scroll;
        public int Detail = -1;                          // the open entry (detail view), -1 = list
        public int Hover = -1;

        public const int Rows = 13;
        public const int SndClick = 0x1cc, SndClose = 0x1cd;
        // hit codes: 0..12 rows; the rest
        public const int Inventory = 100, Close = 101, Character = 102, LeftEdge = 103, Prev = 104, Next = 105;

        static readonly float[] LeftEdgeRect = { 0, 0, 90, 446 };
        static readonly float[] PrevRect = { 600, 68, 632, 87 };
        static readonly float[] NextRect = { 600, 374, 632, 393 };
        const float RowX0 = 125, RowX1 = 640, RowY0 = 93, RowStep = 20, RowH = 15;

        public QuestScreen(QuestLog log)
        {
            Log = log ?? new QuestLog();
            Background = "screens/qst_u";
        }

        static UiRect Art(float[] a)
        {
            return UiRect.FromArt(a[0], a[1], a[2], a[3]);
        }

        public static UiRect Row(int n)
        {
            return UiRect.FromArt(RowX0, RowY0 + RowStep * n, RowX1, RowY0 + RowStep * n + RowH);
        }

        int Count { get { return Log.Entries.Count; } }

        public int HitTestAt(float x, float y)
        {
            int panelHit = PanelButtons.Hit(x, y);
            if (panelHit >= 0) return Inventory + panelHit;
            if (PanelButtons.Contains(Art(LeftEdgeRect), x, y)) return LeftEdge;
            if (Detail >= 0)
                return -1;
            if (Art(PrevRect).Contains(x, y)) return Prev;
            if (Art(NextRect).Contains(x, y)) return Next;
            for (int i = 0; i < Rows && Scroll + i < Count; i++)
            {
                if (Row(i).Contains(x, y))
                    return i;
            }
            return -1;
        }

        void Play(int id)
        {
            if (Sound != null)
                Sound(id);
        }

        string Get(string key)
        {
            string s = QuestText != null ? QuestText(key) : null;
            return string.IsNullOrEmpty(s) ? key : s;
        }

        // One row up / down (the original scrolls by a single row, to at most count - 13).
        public void ScrollBy(int d)
        {
            int max = System.Math.Max(0, Count - Rows);
            Scroll = System.Math.Max(0, System.Math.Min(max, Scroll + d));
        }

        PanelButtons navigation = new PanelButtons();

        public override MenuEvent Handle(UiInput input)
        {
            int panelHit = PanelButtons.Hit(input.PointerX, input.PointerY);
            if (PanelButtons.Contains(Art(LeftEdgeRect), input.PointerX, input.PointerY)) panelHit = 3;
            int panelClick = navigation.Handle(input, panelHit);
            Hover = HitTestAt(input.PointerX, input.PointerY);
            if (input.Escape || input.Enter)
            {
                Play(SndClose);
                return new MenuEvent(MenuEventKind.Back, null);
            }
            if (Detail < 0 && input.Up) ScrollBy(-1);
            if (Detail < 0 && input.Down) ScrollBy(1);
            if (panelClick >= 0)
            {
                if (panelClick == 0)
                    return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("inventory", "", PanelButtons.Inventory));
                if (panelClick == 2)
                    return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("character", "", PanelButtons.Character));
                if (panelClick == 1)
                    return new MenuEvent(MenuEventKind.Back, null);
                Play(SndClick);
                if (Detail >= 0)
                {
                    Detail = -1;
                    return new MenuEvent();
                }
                return new MenuEvent(MenuEventKind.Activate, MenuItem.Button("character", "", Art(LeftEdgeRect)));
            }
            if (!input.Click || panelHit >= 0 || Hover < 0)
                return new MenuEvent();
            if (Hover < Rows)
            {
                Detail = Scroll + Hover;
                Play(SndClick);
                return new MenuEvent();
            }
            switch (Hover)
            {
                case Prev: ScrollBy(-1); return new MenuEvent();
                case Next: ScrollBy(1); return new MenuEvent();
            }
            return new MenuEvent(MenuEventKind.Back, null);
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            list.Image(Background, 0, 0, 768, 512, new UiRect(0, 0, VirtualScreen.Width, VirtualScreen.Height));
            navigation.Build(list, "screens/qst_d");
            UiFont font = fonts.Get(UiFonts.Panel) ?? fonts.Get(UiFonts.Hud);
            if (font == null)
                return;
            Color32 ink = new Color32(255, 255, 255, 255);
            if (Detail >= 0 && Detail < Count)
            {
                QuestEntry e = Log.Entries[Detail];
                font.DrawCentred(list, Get(e.Title), UiRect.FromArt(125, 75, 640, 130), ink);
                UiRect body = UiRect.FromArt(140, 130, 600, 440);
                float y = body.Y0;
                foreach (string line in UiFlow.Wrap(font, Get(e.Body), (int)body.Width))
                {
                    font.Draw(list, line, body.X0, y, ink);
                    y += font.LineHeight;
                }
                return;
            }
            font.DrawCentred(list, text.Get("pan182"), UiRect.FromArt(125, 60, 640, 85), ink);
            // the scroll arrows (qsttrd UV 90,70 30x18 and qstbrd UV 90,118 30x20 = the d composite at 602,70 / 602,374)
            if (Scroll > 0)
                list.Image("screens/qst_d", 602, 70, 30, 18, Art(PrevRect));
            if (Scroll + Rows < Count)
                list.Image("screens/qst_d", 602, 374, 30, 20, Art(NextRect));
            for (int i = 0; i < Rows && Scroll + i < Count; i++)
            {
                QuestEntry e = Log.Entries[Scroll + i];
                UiRect r = Row(i);
                string s = Get(e.Title);
                Color32 c = i == Hover ? MenuScreen.Lit : ink;
                font.DrawCentred(list, s, r, c);
                if (e.Active == 0)
                {
                    // draw_entry_boxes (0x439570): a thin band through the middle of the text, 2 px past each end.
                    // Its quad samples one texel of tpage77 (UV 250,1: map_edit_tile_uv_tables_init 0x685c60),
                    // which is black, modulated by g_gfx_vertex_color (0xff808080, gfx_init_renderer 0x597110):
                    // black, not the text ink, whatever the hover state.
                    float w = font.Measure(s);
                    float cx = (r.X0 + r.X1) / 2, cy = (r.Y0 + r.Y1) / 2;
                    list.Fill(new UiRect(cx - w / 2 - 2, cy - 0.5f, cx + w / 2 + 2, cy + 1.0f), StrikeInk);
                }
            }
        }
    }
}
