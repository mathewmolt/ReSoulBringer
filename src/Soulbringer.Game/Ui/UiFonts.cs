// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;

namespace Soulbringer.Ui
{
    // The fonts the UI uses, by the original's file names (ui_init_fonts_and_conv_widgets 0x67f950):
    // magc = frontend menu, hbut = buttons, 5pxy/16xy = HUD default (5px below 800 wide; we lay out at 640),
    // 5pxr = red, phil = panel text, cred = credits. Missing fonts are null (the caller then draws nothing).
    public class UiFonts
    {
        public const string Menu = "magc";
        public const string Button = "hbut";
        public const string Hud = "5pxy";
        public const string HudRed = "5pxr";
        public const string HudLit = "5pxx";     // the selected tab (hud_set_slot_color_by_state 1), an action that cannot be used now
        public const string HudCount = "5pxb";   // stack counts on the trade screen (0x213f3e0)
        public const string HudChosen = "5pxb";  // the chosen action or combo slot of the HUD, blue
        public const string Panel = "phil";
        public const string Value = "mgrn";
        public const string Large = "16xy";

        // The TrueType font for inventory text; the platform supplies real metrics, else an approximation.
        public IUiVectorFont Vector = new ApproxVectorFont();

        Dictionary<string, UiFont> fonts = new Dictionary<string, UiFont>();

        public static UiFonts Load(string fontDir)
        {
            UiFonts f = new UiFonts();
            if (fontDir == null || !Directory.Exists(fontDir))
                return f;
            foreach (string path in Directory.GetFiles(fontDir, "*.json"))
            {
                UiFont font = UiFont.Load(path);
                if (font != null)
                    f.fonts[Path.GetFileNameWithoutExtension(path).ToLowerInvariant()] = font;
            }
            return f;
        }

        public void Add(string name, UiFont font)
        {
            fonts[name] = font;
        }

        public UiFont Get(string name)
        {
            UiFont f;
            if (fonts.TryGetValue(name, out f))
                return f;
            return null;
        }
    }
}
