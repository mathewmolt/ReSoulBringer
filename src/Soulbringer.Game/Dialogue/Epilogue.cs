// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Dialogue
{
    // The Well of Souls epilogue screen state (wsoul.s VIG epi): the two portrait panels, the rolling credits and the
    // single centred/cornered credit caption. All of it is drawn over the game every frame by gfx_render_frame_passes
    // (0x596670): left panel (0x608950), right panel (0x6086b0), the EpiText subtitle, the credits roll (0x5e2034),
    // the caption (0x5dfc94). Times are real milliseconds (timeGetTime). Layout is the 640x480 virtual screen.
    // docs/mechanics/epilogue.md.
    public class Epilogue
    {
        // ---- portrait panels (EpiLoadLeft/Right, EpiShow/HideLeft/Right, EpiNextPortLeft/Right) ----

        public string LeftPortrait;          // texture slot 0x35: asset stem under textures/ports, null = none loaded
        public string RightPortrait;         // texture slot 0x36
        public bool ShowLeft;                // 0x1e786ac
        public bool ShowRight;               // 0x1e786b0
        public List<string> PortFiles = new List<string>();   // data/ports/*.bin in FindFirstFile order (gfx_subtitle_setup 0x672fe0)
        public int PortIndex;                // 0x1e78678 (never reset by the original)

        // The stem the original's portrait loaders make of a name: the person's archetype portrait file when the name
        // is a person (g_npc_info_list), else the name itself, with the last four characters cut (the extension;
        // cut unconditionally, a shorter name keeps its text). was: ui_portrait_load_for_npc (0x5f5064)
        public static string Stem(string file)
        {
            if (file == null)
                return null;
            string s = file.Length >= 4 ? file.Substring(0, file.Length - 4) : file;
            return s.ToLowerInvariant();
        }

        // EpiNextPortLeft / Right: the next file of the ports list into that panel. was: ui_portrait_load_next_in_list (0x5f4b14)
        public string NextPort()
        {
            if (PortFiles.Count == 0)
                return null;
            if (PortIndex >= PortFiles.Count)
                PortIndex = 0;
            string f = PortFiles[PortIndex];
            PortIndex++;
            if (PortIndex >= PortFiles.Count)
                PortIndex = 0;
            return f;
        }

        // ---- rolling credits (CreditsUnpause / CreditsReset / CREDITSPAUSED), object 0x1e78698 ----

        public const double ScrollPerMs = 0.001;     // 0x3696590
        public const int DefaultSpeed = 50;          // +0x14 (pixels per second)
        public const float GapFactor = 0.2f;         // 0x36a81b8: +0x1c = (int)(line height * 0.2)
        public const double EdgeFade = 0.05;         // 0x3696598: alpha band at the top and bottom, a share of the height

        public class CreditRow
        {
            public string Left, Right;   // credit.uni ids ("*" in credit.dat = none)
            public bool Visible;         // its widgets exist (in the band -lineHeight < y <= height)
        }

        public List<CreditRow> Credits = new List<CreditRow>();
        public bool CreditsPaused = true;    // +0x28 (CREDITSPAUSED)
        public double CreditsStartMs;        // +0x20
        public double CreditsPausedAtMs;     // +0x24
        public int CreditsSpeed = DefaultSpeed;
        public int CreditLineHeight = 36;    // +0x18: cred.fnt max extent (35) + the font object's +0x20 (1)
        public string CreditsData;           // the credit.dat text, kept for CreditsReset
        public Soulbringer.Formats.Text.LangText CreditText;   // lang/<language>/<l>_credit.uni (the roll and the caption)

        // credit.dat: whitespace-separated pairs "left right", "*" for none. was: ui_rolling_credits_init (0x5e1c40)
        public static List<CreditRow> ParseCredits(string text)
        {
            List<CreditRow> rows = new List<CreditRow>();
            if (text == null)
                return rows;
            string[] w = text.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i + 1 < w.Length; i += 2)
            {
                CreditRow r = new CreditRow();
                r.Left = w[i] == "*" ? null : w[i];
                r.Right = w[i + 1] == "*" ? null : w[i + 1];
                rows.Add(r);
            }
            return rows;
        }

        // CreditsReset: reloads the list; paused, speed 50, start 0. was: ui_rolling_credits_load_localized (0x5f8530)
        // -> ui_rolling_credits_open (0x676f80) -> ui_rolling_credits_clear_b (0x40d110)
        public void ResetCredits()
        {
            Credits = ParseCredits(CreditsData);
            CreditsPaused = true;
            CreditsStartMs = 0;
            CreditsPausedAtMs = 0;
            CreditsSpeed = DefaultSpeed;
        }

        // CreditsUnpause: the start time moves on by the paused time. With the paused-at time 0 (after a reset or the
        // end of a roll) that is the whole clock, so the roll starts from the bottom of the screen.
        public void UnpauseCredits(double nowMs)
        {
            if (!CreditsPaused)
                return;
            CreditsPaused = false;
            CreditsStartMs += nowMs - CreditsPausedAtMs;
        }

        // CreditsPause.
        public void PauseCredits(double nowMs)
        {
            if (CreditsPaused)
                return;
            CreditsPaused = true;
            CreditsPausedAtMs = nowMs;
        }

        // lang/english/e_credit.dat and e_credit.uni and cred.fnt's line height; the roll reset (paused, at the
        // bottom). Shared by the epilogue's script commands and the title's Credits (NF-034).
        public void LoadOriginalCredits(Soulbringer.Formats.IO.IFileSystem files)
        {
            const string dir = "data/lang/english/";
            CreditsData = files.Exists(dir + "e_credit.dat") ? files.ReadAllText(dir + "e_credit.dat") : "";
            if (files.Exists(dir + "e_credit.uni"))
                CreditText = Soulbringer.Formats.Text.LangText.Read(files.ReadAllBytes(dir + "e_credit.uni"), 'e');
            if (files.Exists("data/cred.fnt"))
            {
                Soulbringer.Formats.Ui.FontFile f = Soulbringer.Formats.Ui.FontFile.Read("cred", files.ReadAllBytes("data/cred.fnt"));
                CreditLineHeight = f.MaxExtent + 1;   // misc_obj_sum_18_20: +0x18 max extent, +0x20 = 1
            }
            ResetCredits();
        }

        public int CreditRowPitch()
        {
            return CreditLineHeight + (int)(CreditLineHeight * GapFactor);
        }

        public int CreditScroll(double nowMs)
        {
            uint diff = (uint)(long)(nowMs - CreditsStartMs);
            return (int)(diff * ScrollPerMs * CreditsSpeed);
        }

        // Row top y on a screen of `height`.
        public int CreditRowY(int row, double nowMs, int height)
        {
            return CreditRowPitch() * row + height - CreditScroll(nowMs);
        }

        // One frame of the roll: rows entering the band get widgets, rows leaving lose them, and the last row
        // leaving pauses the roll with start and paused-at times zeroed (the roll is over: CREDITSPAUSED).
        // was: ui_rolling_credits_update_and_draw (0x5e2034), ui_rolling_credits_sync_entry_widgets (0x5e09c4)
        public void UpdateCredits(double nowMs, int height)
        {
            if (CreditsPaused)
                return;
            for (int i = 0; i < Credits.Count; i++)
            {
                CreditRow r = Credits[i];
                if (r.Left == null && r.Right == null)
                    continue;
                int y = CreditRowY(i, nowMs, height);
                if (y > -CreditLineHeight && y <= height)
                {
                    r.Visible = true;
                    continue;
                }
                if (!r.Visible)
                    continue;
                r.Visible = false;
                if (i == Credits.Count - 1)
                {
                    CreditsPaused = true;
                    CreditsStartMs = 0;
                    CreditsPausedAtMs = 0;
                }
            }
        }

        // The alpha (0..255) of a credit line at y: 0 off the screen, a linear ramp within 5 % of the height at the top
        // and the bottom, opaque between. was: ui_rolling_credits_update_and_draw (0x5e2034)
        public static int CreditAlpha(int y, int height, int lineHeight)
        {
            if (y < 0)
                return 0;
            int lim = height - lineHeight;
            if (y > lim)
                return 0;
            double t = EdgeFade * height;
            if (y > t && (height - t) - lineHeight > y)
                return 255;
            if (!(y > t))
                return (int)((uint)(4278190080.0 / t * y) >> 24);
            if ((height - t) - lineHeight > y)
                return 255;
            return (int)((uint)(4278190080.0 / t * (lim - y)) >> 24);
        }

        // ---- the single credit caption (SglCredit / SglCreditClear), object 0x1e7869c ----

        public string Banner;                      // "GAME OVER" of the death screen (widget 0x3557bac), or null
        public const double CaptionFadeMs = 500;    // fade in and out; 0x36963d8 / 0x36963e0 = 1/500

        public int CaptionPosition;          // +0x18: 0 centre, 1 top left, 2 bottom left, 3 top right, 4 bottom right
        public List<string> CaptionIds = new List<string>();  // up to three credit.uni ids (+0x2c lines)
        public double CaptionStartMs;        // +0x1c
        public double CaptionDurationMs;     // +0x20

        // SglCredit position duration id [id [id]]. was: misc_font_file_owner_setup_text_widgets (0x5dfae4)
        public void ShowCaption(int position, int durationMs, double nowMs, params string[] ids)
        {
            ClearCaption();
            foreach (string id in ids)
            {
                if (id != null)
                    CaptionIds.Add(id);
            }
            CaptionPosition = position;
            CaptionStartMs = nowMs;
            CaptionDurationMs = durationMs;
        }

        // SglCreditClear, and the caption's own end. was: misc_font_file_release_entries (0x5df8c4)
        public void ClearCaption()
        {
            CaptionIds.Clear();
            CaptionPosition = 0;
            CaptionStartMs = 0;
            CaptionDurationMs = 0;
        }

        // The caption clears itself once its time is up. was: misc_font_file_owner_draw_timed_caption (0x5dfc94)
        public void UpdateCaption(double nowMs)
        {
            if (CaptionIds.Count > 0 && nowMs > CaptionStartMs + CaptionDurationMs)
                ClearCaption();
        }

        // 0..255: 500 ms fade in, 500 ms fade out.
        public int CaptionAlpha(double nowMs)
        {
            if (nowMs < CaptionStartMs + CaptionFadeMs)
                return Math.Max(0, Math.Min(255, (int)((uint)((nowMs - CaptionStartMs) * 4278190080.0 * 0.002) >> 24)));
            if (nowMs > CaptionDurationMs + CaptionStartMs - CaptionFadeMs)
                return Math.Max(0, Math.Min(255, (int)((uint)((CaptionDurationMs + CaptionStartMs - nowMs) * 4278190080.0 * 0.002) >> 24)));
            return 255;
        }

        public static int CaptionPositionOf(string word)
        {
            switch ((word ?? "").ToLowerInvariant())
            {
                case "centre": return 0;
                case "topleft": return 1;
                case "bottomleft": return 2;
                case "topright": return 3;
                case "bottomright": return 4;
            }
            return -1;
        }

        // ---- clock ----

        public double NowMs;                 // timeGetTime, advanced by real time

        public void Update(double realSeconds, int height)
        {
            NowMs += realSeconds * 1000.0;
            UpdateCredits(NowMs, height);
            UpdateCaption(NowMs);
        }
    }
}
