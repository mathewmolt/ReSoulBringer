// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Dialogue;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // NF-034 The title's Credits sub-menu. The original's Credits entry (ui_frontend_menu_handle_click 0x425f10,
    // entry 3: sound 0x1cd, screen code 0x12) went straight to the rolling credits (ui_run_rolling_credits_screen
    // 0x4285a0: credit.dat / credit.uni in cred.fnt over a black screen, any key or mouse button ends it, back to the
    // frontend; the menu music goes on). The rebuild puts a sub-menu in between, on the same fe art and its five
    // button slots: Opening Cinematic (the original's intro movie, data/intro.bik, played by the host), Original Credits (that
    // roll), Remake Credits (the same roll over FrontendData's remake-credits.txt, WIP), Licensing (licensing.txt
    // laid out on the spellbook's pages, SpellBookScreen's art, fonts and panel buttons, WIP) and Back. Messages use the title's confirmation panel (screens/confirm) with one button.
    public class CreditsMenu : MenuScreen
    {
        public enum Page { Menu, OriginalRoll, RemakeRoll, Licensing }

        public Page Shown = Page.Menu;
        public Epilogue Roll;                          // the running roll (OriginalRoll / RemakeRoll)
        public string Notice;                          // the message panel's text (null = no panel)
        public System.Func<string> TrailerUnavailable; // host: why the movie cannot play (null = it can)
        public System.Func<Epilogue> OriginalCredits;  // host: the original roll loaded from the game files (null = none)
        public System.Action<int> Sound;
        public int PageIndex;                          // licensing: the shown book page
        public bool WantTrailer;                       // set by Trailer when the host can play it (UiFlow -> PlayTrailer)

        public const int SndClick = 0x1cd, SndBack = 0x1ca;
        public const int RollLineHeight = 36;          // cred.fnt max extent 35 + 1 (Epilogue.CreditLineHeight)

        // The licensing pages use the spellbook's layout (SpellBookScreen): body lines from art y 93 to 410, the
        // page number above the panel buttons; the left button (and the book's left edge) turns back, the right
        // one forward, the middle (close) one returns to the menu.
        public const float BodyTopArt = 93, BodyBottomArt = 410, PageNumberArt = 428;
        public static readonly UiRect BackRect = PanelButtons.Close;
        public static readonly UiRect PrevRect = PanelButtons.Inventory;
        public static readonly UiRect NextRect = PanelButtons.Character;

        MenuScreen ok = new MenuScreen();
        PanelButtons bookButtons = new PanelButtons();
        List<PageLine> lines;
        List<List<PageLine>> pages;

        class PageLine
        {
            public string Text;
            public bool Heading;
        }

        public static readonly string[] Ids = { "cinematic", "original_credits", "remake_credits", "licensing", "back" };
        public static readonly string[] Labels = { "Opening Cinematic", "Original Credits", "Remake Credits (WIP)", "Licensing (WIP)", "pan167" };

        public CreditsMenu()
        {
            Background = "screens/fe_u";
            for (int i = 0; i < 5; i++)
                Items.Add(MenuItem.Button(Ids[i], Labels[i], UiRect.FromArt(289, 81 + 75 * i, 478, 130 + 75 * i)));
            Focus = 0;
            // The panel's bottom bar has its orb in the middle: the label sits in the left (Yes) half, the whole bar clicks.
            MenuItem okItem = MenuItem.Button("notice_ok", "OK", UiRect.FromArt(256, 248, 512, 320));
            okItem.ValueRect = UiRect.FromArt(256, 248, 383, 320);
            ok.Items.Add(okItem);
            ok.Focus = 0;
        }

        void Play(int id)
        {
            if (Sound != null)
                Sound(id);
        }

        public bool Rolling()
        {
            return Shown == Page.OriginalRoll || Shown == Page.RemakeRoll;
        }

        public override MenuEvent Handle(UiInput input)
        {
            MenuItem trailer = Find("cinematic");
            trailer.Dimmed = TrailerUnavailable != null && TrailerUnavailable() != null;
            if (Notice != null)
            {
                MenuEvent n = ok.Handle(input);
                if (n.Kind == MenuEventKind.Back || n.Kind == MenuEventKind.Activate)
                {
                    Play(n.Kind == MenuEventKind.Back ? SndBack : SndClick);
                    Notice = null;
                }
                return new MenuEvent();
            }
            if (Rolling())
            {
                Roll.Update(input.Seconds, VirtualScreen.Height);
                // ui_run_rolling_credits_screen: the roll's end (CREDITSPAUSED), a key or a mouse button leave it.
                if (Roll.CreditsPaused || input.Click || input.RightClick || input.Escape || input.Enter)
                    ShowMenu();
                return new MenuEvent();
            }
            if (Shown == Page.Licensing)
                return HandlePage(input);
            MenuEvent e = base.Handle(input);
            if (e.Kind == MenuEventKind.Back)
            {
                Play(SndBack);
                return e;
            }
            if (e.Kind != MenuEventKind.Activate)
                return e;
            switch (e.Item.Id)
            {
                case "cinematic":
                    string why = TrailerUnavailable != null ? TrailerUnavailable() : "No movie player.";
                    if (why != null)
                    {
                        Play(SndBack);
                        Notice = why;
                        return new MenuEvent();
                    }
                    Play(SndClick);
                    WantTrailer = true;
                    return e;
                case "original_credits":
                    Play(SndClick);
                    Epilogue original = OriginalCredits != null ? OriginalCredits() : null;
                    if (original == null || original.Credits.Count == 0)
                    {
                        Notice = "The original credits need the game's data files.";
                        return new MenuEvent();
                    }
                    StartRoll(original, Page.OriginalRoll);
                    return new MenuEvent();
                case "remake_credits":
                    Play(SndClick);
                    Epilogue remake = FrontendData.ParseRoll(FrontendData.Read(FrontendData.RemakeCreditsFile), RollLineHeight);
                    if (remake.Credits.Count == 0)
                    {
                        Notice = "remake-credits.txt is missing.";
                        return new MenuEvent();
                    }
                    StartRoll(remake, Page.RemakeRoll);
                    return new MenuEvent();
                case "licensing":
                    Play(SndClick);
                    OpenLicensing();
                    return new MenuEvent();
                case "back":
                    Play(SndBack);
                    return e;
            }
            return e;
        }

        public void StartRoll(Epilogue roll, Page page)
        {
            Roll = roll;
            Roll.NowMs = 0;
            Roll.ResetCredits();
            Roll.UnpauseCredits(Roll.NowMs);
            Shown = page;
        }

        public void OpenLicensing()
        {
            Shown = Page.Licensing;
            PageIndex = 0;
            lines = null;
            pages = null;
        }

        void ShowMenu()
        {
            Shown = Page.Menu;
            Roll = null;
        }

        MenuEvent HandlePage(UiInput input)
        {
            int hit = PanelButtons.Hit(input.PointerX, input.PointerY);
            if (PanelButtons.Contains(SpellBookScreen.LeftEdge, input.PointerX, input.PointerY)) hit = 3;
            int click = bookButtons.Handle(input, hit);
            if (input.Escape || input.Enter || click == 1)
            {
                Play(SndBack);
                ShowMenu();
                return new MenuEvent();
            }
            int step = 0;
            if (click == 0 || click == 3) step -= 1;
            if (click == 2) step += 1;
            if (input.Wheel != 0) step -= input.Wheel;
            if (input.Up || input.Left || input.PageUp) step -= 1;
            if (input.Down || input.Right || input.PageDown) step += 1;
            int before = PageIndex;
            PageIndex += step;
            if (input.Home) PageIndex = 0;
            if (input.End) PageIndex = int.MaxValue / 2;
            ClampPage();
            if (PageIndex != before)
                Play(SpellBookScreen.SndOpen);
            return new MenuEvent();
        }

        public int LineCount()
        {
            return lines != null ? lines.Count : 0;
        }

        public int PageCount()
        {
            return pages != null ? pages.Count : 0;
        }

        // The text lines on book page i (empty strings are blank lines).
        public List<string> PageLines(int i)
        {
            List<string> r = new List<string>();
            if (pages != null && i >= 0 && i < pages.Count)
                foreach (PageLine l in pages[i]) r.Add(l.Text);
            return r;
        }

        void ClampPage()
        {
            int max = System.Math.Max(0, PageCount() - 1);
            if (PageIndex > max) PageIndex = max;
            if (PageIndex < 0) PageIndex = 0;
        }

        static int Pitch(UiFont body)
        {
            return body.LineHeight + 2;
        }

        public static int LinesPerPage(UiFont body)
        {
            float h = (BodyBottomArt - BodyTopArt) * 480f / 512;
            return System.Math.Max(1, (int)(h / Pitch(body)));
        }

        // Wraps licensing.txt to the spellbook's body width (once): headings in magc, text in phil; then splits it
        // into book pages, never starting a page with a blank line and keeping a heading with its next line.
        public void LayoutPage(UiFonts fonts)
        {
            UiFont body = fonts.Get(UiFonts.Panel);
            UiFont head = fonts.Get(UiFonts.Menu);
            lines = new List<PageLine>();
            pages = new List<List<PageLine>>();
            if (body == null)
                return;
            int width = SpellBookScreen.BodyWidth();
            foreach (FrontendData.Paragraph p in FrontendData.ParsePage(FrontendData.Read(FrontendData.LicensingFile)))
            {
                if (p.Heading && lines.Count > 0)
                    lines.Add(new PageLine { Text = "" });
                UiFont f = p.Heading && head != null ? head : body;
                foreach (string l in TextLayout.Wrap(f, p.Text, width))
                    lines.Add(new PageLine { Text = l, Heading = p.Heading });
                if (!p.Heading)
                    lines.Add(new PageLine { Text = "" });
            }
            if (lines.Count == 0)
                lines.Add(new PageLine { Text = "licensing.txt is missing." });
            int per = LinesPerPage(body);
            List<PageLine> page = null;
            for (int i = 0; i < lines.Count; i++)
            {
                PageLine l = lines[i];
                bool full = page != null && (page.Count >= per ||
                    (l.Heading && page.Count >= per - 1 && i + 1 < lines.Count));
                if (page == null || full)
                {
                    if (l.Text.Length == 0)
                        continue;
                    page = new List<PageLine>();
                    pages.Add(page);
                }
                page.Add(l);
            }
            ClampPage();
        }

        public override void Build(UiDrawList list, UiFonts fonts, UiText text)
        {
            if (Rolling())
            {
                list.Fill(new UiRect(0, 0, VirtualScreen.Width, VirtualScreen.Height), new Color32(0, 0, 0, 255));
                EpilogueView.BuildCredits(list, fonts, Roll, true);
                return;
            }
            if (Shown == Page.Licensing)
            {
                BuildPage(list, fonts, text);
                return;
            }
            base.Build(list, fonts, text);
            if (Notice != null)
                BuildNotice(list, fonts, text, Notice, ok);
        }

        // The title's confirmation panel with one button over its whole bottom bar.
        public static void BuildNotice(UiDrawList list, UiFonts fonts, UiText text, string message, MenuScreen buttons)
        {
            list.ModalBackdrop();
            list.Image("screens/confirm", 0, 0, 256, 192, UiRect.FromArt(256, 128, 512, 320));
            UiFont font = fonts.Get(UiFonts.Panel) ?? fonts.Get(UiFonts.Menu);
            if (font != null)
            {
                UiRect area = UiRect.FromArt(280, 150, 488, 236);
                List<string> rows = TextLayout.Wrap(font, message, (int)area.Width);
                float h = rows.Count * (font.LineHeight + 1);
                float y = area.Y0 + (area.Height - h) / 2;
                foreach (string r in rows)
                {
                    font.DrawCentred(list, r, new UiRect(area.X0, y, area.X1, y + font.LineHeight), Normal);
                    y += font.LineHeight + 1;
                }
            }
            buttons.Build(list, fonts, text);
        }

        void BuildPage(UiDrawList list, UiFonts fonts, UiText text)
        {
            if (lines == null)
                LayoutPage(fonts);
            SpellBookScreen.BuildBook(list, bookButtons);
            UiFont body = fonts.Get(UiFonts.Panel);
            UiFont head = fonts.Get(UiFonts.Menu);
            if (body == null)
                return;
            SpellBookScreen.Title(list, body, "Licensing");
            if (PageCount() == 0)
                return;
            float y = BodyTopArt * 480f / 512;
            foreach (PageLine l in pages[PageIndex])
            {
                if (l.Text.Length > 0)
                    SpellBookScreen.BodyLine(list, l.Heading && head != null ? head : body, l.Text, y, l.Heading ? Lit : Normal);
                y += Pitch(body);
            }
            SpellBookScreen.Centre(list, body, (PageIndex + 1) + " / " + PageCount(), 384, PageNumberArt);
        }
    }
}
