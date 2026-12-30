// SPDX-License-Identifier: GPL-3.0-or-later
using System.Globalization;
using Soulbringer.Maths;
using Soulbringer.Progress;
using Soulbringer.World;

namespace Soulbringer.Ui
{
    // The character screen (screen 2: HUD's right round button, key C). was: ui_run_character_screen (0x42cb10),
    // ui_build_character_screen (0x66b750), gfx_load_char_screen_textures (0x62eba0). docs/mechanics/stats.md 5.
    //
    // Background: the ncof six-page set (slots 0x66..0x6b, no buttons). With advancement points at open the ten
    // -/+ buttons are drawn from the ncon set (UV presets 0x1e4b074..0x1e4b0e0) over the top row. Text objects are
    // centred on their anchor (widget mode 1, ui_widget_compute_anchor_offset 0x621774); the labels and rows use the
    // HUD default font (5pxy), the armour number, the gold and the points left use magc (font 0x213f3d8).
    public class CharacterScreen : MenuScreen
    {
        public WorldState World;
        public CharacterSheet Sheet;
        public SeculorumWheel Wheel;        // null until Malkuth has explained the Seculorum (f_SECULORUM)
        public System.Action<int> Sound;
        public int Hover = -1;
        public int HoverStat = -1;          // the top label under the pointer (row 0..4), for its tooltip (NF-038)
        public bool ToolTips = true;        // options "Tool Tips"
        float pointerX, pointerY;
        int flash = -1;
        float flashSeconds;
        bool flashRefused;

        public const int SndOpen = 0x1cb, SndClose = 0x1cd;
        // Hit codes: 0..9 the -/+ buttons (even = -, odd = +; row = code / 2); the commands that leave the screen.
        public const int Inventory = 100, CloseMiddle = 101, ClosePortrait = 102, Journal = 103;

        // Art-space (768x512) rects of the ten buttons: constants 0x36a4528.. (x, y, x2, y2), y 37..52.
        static readonly float[] ButtonX = { 31, 48, 106, 124, 184, 201, 259, 277, 337, 354, 412, 430, 490, 507, 565, 583, 643, 660, 718, 736 };
        const float ButtonY0 = 37, ButtonY1 = 52;
        // The commands queued first (0x36a4278 / 0x36a4298 / 0x36a42b8 / 0x36a42d8): results 1, back, back, 5.
        static readonly float[] JournalRect = { 620, 310, 730, 370 };

        // Text anchors (art space): labels pan004 pan015 pan156 pan005 pan006 at y 26, their "work/base" rows at
        // y 45; the bottom row's values at y 402 and labels pan010 pan011 pan194 pan149 pan150 at y 421.
        static readonly float[] ColumnX = { 77, 230, 383, 536, 689 };
        static readonly string[] TopLabels = { "pan004", "pan015", "pan156", "pan005", "pan006" };
        static readonly string[] BottomLabels = { "pan010", "pan011", "pan194", "pan149", "pan150" };

        public CharacterScreen(WorldState world, Soulbringer.Formats.Items.ActionsDat actions = null)
        {
            World = world;
            Background = "screens/ncof";
            if (world != null)
                Sheet = new CharacterSheet(world);
            if (world != null && world.Flags.Has(SeculorumWheel.KnownFlag))
                Wheel = new SeculorumWheel(world, actions);
        }

        public static UiRect Button(int code)
        {
            return UiRect.FromArt(ButtonX[code * 2], ButtonY0, ButtonX[code * 2 + 1], ButtonY1);
        }

        // NF-038 (rebuild): a tooltip on each top label saying what the stat does, after the manual's Character
        // section, checked against the code (docs/mechanics/stats.md 4). Row order as RowAttr.
        public static readonly string[][] StatTips =
        {
            new[] { "Strength: how hard you hit. Each blow does extra damage,", "and you can carry more." },
            new[] { "Speed: how fast you fight. It also raises your defence:", "your armour value and less damage from each hit." },
            new[] { "Combat: your fighting skill. Weapon moves and specials", "need a minimum Combat, so more Combat unlocks more moves." },
            new[] { "Health: your toughness. Each point raises", "your maximum hit points." },
            new[] { "Magic: your magical power. Each point raises your maximum", "mana, and spells need a minimum Magic to cast." },
        };

        // The label's area: its column, y 17..35 art px (the -/+ buttons start at 37).
        public static UiRect StatLabel(int row)
        {
            return UiRect.FromArt(ColumnX[row] - 55, 17, ColumnX[row] + 55, 35);
        }

        static UiRect Art(float[] a)
        {
            return UiRect.FromArt(a[0], a[1], a[2], a[3]);
        }

        public int HitTestAt(float x, float y)
        {
            if (Sheet != null && Sheet.CanSpend)
            {
                for (int i = 0; i < 10; i++)
                {
                    if (Button(i).Contains(x, y))
                        return i;
                }
            }
            int panelHit = PanelButtons.Hit(x, y);
            if (panelHit >= 0) return Inventory + panelHit;
            if (PanelButtons.Contains(Art(JournalRect), x, y)) return Journal;
            return -1;
        }

        void Play(int id)
        {
            if (Sound != null)
                Sound(id);
        }

        PanelButtons navigation = new PanelButtons();

        public override MenuEvent Handle(UiInput input)
        {
            int panelHit = PanelButtons.Hit(input.PointerX, input.PointerY);
            if (PanelButtons.Contains(Art(JournalRect), input.PointerX, input.PointerY)) panelHit = 3;
            int panelClick = navigation.Handle(input, panelHit);
            if (Wheel != null)
                Wheel.Update(input.Seconds);
            if (flash >= 0)
            {
                flashSeconds -= input.Seconds;
                if (flashSeconds <= 0)
                    flash = -1;
            }
            Hover = HitTestAt(input.PointerX, input.PointerY);
            pointerX = input.PointerX;
            pointerY = input.PointerY;
            HoverStat = -1;
            for (int r = 0; r < 5 && Hover < 0; r++)
            {
                if (StatLabel(r).Contains(input.PointerX, input.PointerY))
                    HoverStat = r;
            }
            // Esc or Space: sound 0x1cd, back to the game (keys 0x202f52d / 0x202f565)
            if (input.Escape || input.Enter)
            {
                Play(SndClose);
                return Leave(new MenuEvent(MenuEventKind.Back, null));
            }
            if (panelClick >= 0)
            {
                if (panelClick == 0)
                    return Leave(new MenuEvent(MenuEventKind.Activate, MenuItem.Button("inventory", "", PanelButtons.Inventory)));
                if (panelClick == 3)
                    return Leave(new MenuEvent(MenuEventKind.Activate, MenuItem.Button("journal", "", Art(JournalRect))));
                return Leave(new MenuEvent(MenuEventKind.Back, null));
            }
            if (!input.Click || panelHit >= 0 || Hover < 0)
                return new MenuEvent();
            if (Hover < 10)
            {
                bool ok = Sheet.Adjust(Hover / 2, Hover % 2 == 0 ? -1 : 1);
                flash = Hover;
                flashRefused = !ok;
                flashSeconds = 0.15f;
                return new MenuEvent();
            }
            return Leave(new MenuEvent(MenuEventKind.Back, null));
        }

        MenuEvent Leave(MenuEvent e)
        {
            if (Sheet != null)
                Sheet.Close();
            return e;
        }

        static string N(int v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }

        static void Centre(UiDrawList list, UiFont font, string s, float ax, float ay, Color32 c)
        {
            if (font == null || string.IsNullOrEmpty(s))
                return;
            font.DrawCentred(list, s, UiRect.FromArt(ax - 150, ay - 30, ax + 150, ay + 30), c);
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            list.Image(Background, 0, 0, 768, 512, new UiRect(0, 0, VirtualScreen.Width, VirtualScreen.Height));
            navigation.Build(list, "screens/ncon");
            if (World == null || Sheet == null)
                return;
            Color32 white = new Color32(255, 255, 255, 255);
            if (Sheet.CanSpend)
            {
                for (int i = 0; i < 10; i++)
                {
                    UiRect r = Button(i);
                    // every button shows the first column's glyph of the ncon set (page 0x60: minus at 31,37, plus at
                    // 107,37, 18x15); a press flashes, a refused one darker
                    list.Image("screens/ncon", i % 2 == 0 ? 31 : 107, 37, 18, 15, r);
                    if (i == flash)
                        list.Fill(r, flashRefused ? new Color32(120, 0, 0, 110) : new Color32(255, 240, 180, 90));
                }
            }
            UiFont small = fonts.Get(UiFonts.Hud);
            if (small != null)
                small.UnpairedGap = 1;   // digits have no kerning pairs: the original's 1-pixel gap (InvText)
            UiFont big = fonts.Get(UiFonts.Menu);
            HeroStats st = World.Player.Stats;
            for (int r = 0; r < 5; r++)
            {
                Centre(list, small, text.Get(TopLabels[r]), ColumnX[r], 26, white);
                Centre(list, small, N(Sheet.Work[r]) + "/" + N(st.Base[CharacterSheet.RowAttr[r]]), ColumnX[r], 45, white);
                Centre(list, small, text.Get(BottomLabels[r]), ColumnX[r], 421, white);
            }
            Centre(list, small, N(World.Hp) + "/" + N(World.HpMax), ColumnX[0], 402, white);
            Centre(list, small, N(World.Mana) + "/" + N(World.ManaMax), ColumnX[1], 402, white);
            Centre(list, small, N(World.PlayerLevel), ColumnX[2], 402, white);
            Centre(list, small, ((int)World.Experience).ToString(CultureInfo.InvariantCulture), ColumnX[3], 402, white);
            Centre(list, small, Experience.Threshold(World.PlayerLevel).ToString(CultureInfo.InvariantCulture), ColumnX[4], 402, white);
            Centre(list, big, N(World.Player.Gold), 660, 110, white);
            Centre(list, big, N(st.ArmourRating(World.Player)), 110, 110, white);
            Centre(list, small, text.Get("pan195"), 98, 325, white);
            Centre(list, big, N(Sheet.Pool), 98, 356, white);
            Centre(list, small, text.Get("pan182"), 645, 340, white);
            if (Wheel != null)
                Wheel.Build(list);
            if (ToolTips && HoverStat >= 0)
                BuildStatTip(list, small, StatTips[HoverStat]);
        }

        // Below-right of the pointer like the map's tips (+8, +36 art px), kept on screen, on the tooltip pad.
        void BuildStatTip(UiDrawList list, UiFont font, string[] lines)
        {
            if (font == null)
                return;
            float w = 0;
            foreach (string s in lines)
                w = System.Math.Max(w, font.Measure(s));
            float h = font.LineHeight * lines.Length;
            float x = pointerX + 8 * UiRect.ArtScaleX, y = pointerY + 36 * UiRect.ArtScaleY;
            float margin = VirtualScreen.Width / 100.0f;
            if (x + w > VirtualScreen.Width - margin)
                x = VirtualScreen.Width - margin - w;
            if (x < margin)
                x = margin;
            list.TooltipBackdrop(new UiRect(x, y, x + w, y + h));
            for (int i = 0; i < lines.Length; i++)
                font.Draw(list, lines[i], x, y + i * font.LineHeight, MenuScreen.Normal);
        }
    }
}
