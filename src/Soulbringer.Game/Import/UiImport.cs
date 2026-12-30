// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Ui;
using Soulbringer.Ui;
using Soulbringer.World;

namespace Soulbringer.Import
{
    // sbtool import ui: the HUD and menu graphics, fonts and strings (docs/formats/ui.md):
    //   assets/ui/hud/{panel,bar,buttons,circles,fills}.png   tpage73..77, the in-game HUD frame pages
    //   assets/ui/screens/<set>.png                           768x512 six-page menu screens (fe_u, opt_u, opt_d, ls_u ...)
    //   assets/ui/screens/confirm.png                         qu.bin (quit-confirm panel, texture slot 0x0b)
    //   assets/ui/fonts/<name>.json + page78..81.png          the .fnt glyph tables and their font pages
    //   assets/ui/text/<language>.json                        <p>_panel.uni strings by key
    //   assets/ui/raw/<name>.png                              data/raw item pictures (obj.dat 2D name, lower case):
    //                                                         the paper doll and the item info screen
    //   assets/ui/seculorum/{fire,spirit,air,earth,water,rim,parts}.png   the character screen's element wheel (sec0..4,
    //                                                         charsecb, charico2)
    //   assets/ui/map/{earth,elemental}.png                   ea1..12 / el1..12 as one 1024x768 image (4x3 pages), the
    //                                                         hex-stone map; map/uihex.png, map/maphrt.png (frame button)
    //   assets/ui/layout.json                                 HUD pieces and menu item rects (640x480 space)
    public static class UiImport
    {
        static readonly string[] HudPages = { "tpage73", "panel", "tpage74", "bar", "tpage75", "buttons", "tpage76", "circles", "tpage77", "fills" };
        static readonly string[] FontPages = { "tpage78", "tpage79", "tpage80", "tpage81" };

        static readonly string[] SeculorumPages = { "sec0", "seculorum/fire", "sec1", "seculorum/spirit", "sec2", "seculorum/air",
            "sec3", "seculorum/earth", "sec4", "seculorum/water", "charsecb", "seculorum/rim", "charico2", "seculorum/parts" };

        public static int Run(IFileSystem fs, ImportJob job)
        {
            string ui = Path.Combine(LevelLoader.AssetsDir(), "ui");
            Palette palette = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
            List<TextureEntry> entries = TextureCatalog.Scan(fs);
            int written = 0;
            Directory.CreateDirectory(Path.Combine(ui, "hud"));
            for (int i = 0; i < HudPages.Length; i += 2)
                written += Page(fs, entries, palette, HudPages[i], Path.Combine(ui, "hud", HudPages[i + 1] + ".png"), job);
            Directory.CreateDirectory(Path.Combine(ui, "fonts"));
            for (int i = 0; i < FontPages.Length; i++)
                written += Page(fs, entries, palette, FontPages[i], Path.Combine(ui, "fonts", "page" + (78 + i) + ".png"), job);
            string screens = Path.Combine(ui, "screens");
            Directory.CreateDirectory(screens);
            foreach (ScreenSet set in ScreenSet.Find(entries))
            {
                byte[][] pages = new byte[6][];
                for (int i = 0; i < 6; i++)
                    pages[i] = TextureCatalog.DecodeRgba(fs, set.Pages[i], palette);
                PngWriter.Write(Path.Combine(screens, set.Name + ".png"), ScreenSet.Width, ScreenSet.Height, ScreenSet.Compose(pages));
                written++;
            }
            written += Page(fs, entries, palette, "qu", Path.Combine(screens, "confirm.png"), job);
            Directory.CreateDirectory(Path.Combine(ui, "seculorum"));
            for (int i = 0; i < SeculorumPages.Length; i += 2)
                written += Page(fs, entries, palette, SeculorumPages[i], Path.Combine(ui, SeculorumPages[i + 1] + ".png"), job);
            written += MapArt(fs, entries, palette, Path.Combine(ui, "map"), job);
            written += RawPictures(fs, palette, Path.Combine(ui, "raw"), job);

            JsonSerializerOptions o = new JsonSerializerOptions();
            o.IncludeFields = true;
            int fonts = 0;
            foreach (string file in fs.ListFiles("data"))
            {
                if (!file.ToLowerInvariant().EndsWith(".fnt"))
                    continue;
                string name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                FontFile f = FontFile.Read(name, fs.ReadAllBytes("data/" + Path.GetFileName(file)));
                File.WriteAllText(Path.Combine(ui, "fonts", name + ".json"), JsonSerializer.Serialize(f, o));
                fonts++;
            }
            int languages = 0;
            Directory.CreateDirectory(Path.Combine(ui, "text"));
            foreach (string lang in fs.ListDirectories("data/lang"))
            {
                string dir = "data/lang/" + Path.GetFileName(lang);
                foreach (string file in fs.ListFiles(dir))
                {
                    string n = Path.GetFileName(file).ToLowerInvariant();
                    if (!n.EndsWith("_panel.uni"))
                        continue;
                    Dictionary<string, string> table = TextTable.Read(fs.ReadAllBytes(dir + "/" + Path.GetFileName(file)));
                    File.WriteAllText(Path.Combine(ui, "text", Path.GetFileName(lang).ToLowerInvariant() + ".json"),
                        JsonSerializer.Serialize(table, new JsonSerializerOptions { WriteIndented = true }));
                    languages++;
                }
            }
            File.WriteAllText(Path.Combine(ui, "layout.json"), LayoutJson());
            job.Line("ui: {0} images, {1} fonts, {2} languages written to {3}", written, fonts, languages, ui);
            return 0;
        }

        // data/raw/<name>.b16 (A1R5G5B5) or .bin (RPG.PAL indices), 256x256 each: the item pictures that
        // gfx_tex_load_raw_with_fallback (0x62ffb8) loads by the template's 2D name (the .b16 preferred, as the
        // D3D path's 16-bit texture slots do).
        static int RawPictures(IFileSystem fs, Palette palette, string dir, ImportJob job)
        {
            List<string> files = fs.ListFiles("data/raw");
            if (files.Count == 0)
                return 0;
            Directory.CreateDirectory(dir);
            Dictionary<string, string> pick = new Dictionary<string, string>();
            foreach (string file in files)
            {
                string f = Path.GetFileName(file);
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".b16" && ext != ".bin")
                    continue;
                string name = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                string have;
                if (!pick.TryGetValue(name, out have) || ext == ".b16")
                    pick[name] = f;
            }
            int n = 0;
            foreach (KeyValuePair<string, string> e in pick)
            {
                byte[] data = fs.ReadAllBytes("data/raw/" + e.Value);
                byte[] rgba;
                if (e.Value.ToLowerInvariant().EndsWith(".b16"))
                {
                    if (data.Length < 256 * 256 * 2)
                        continue;
                    rgba = PixelDecoder.Decode1555(data, 0, 256, 256);
                }
                else
                {
                    if (data.Length < 256 * 256)
                        continue;
                    rgba = PixelDecoder.DecodeIndexed(data, 0, 256, 256, palette);
                }
                PngWriter.Write(Path.Combine(dir, e.Key + ".png"), 256, 256, rgba);
                n++;
            }
            return n;
        }

        // The travel map art (docs/mechanics/map.md): pages 1..12 of ea/el in rows of four, uihex (stone marker page),
        // maphrt (the heart top-middle frame page shown after mj_DEFEAT_GARGOS_2), tpage89 (the compass needle).
        static int MapArt(IFileSystem fs, List<TextureEntry> entries, Palette palette, string dir, ImportJob job)
        {
            Directory.CreateDirectory(dir);
            int n = 0;
            string[] sets = { "ea", "earth", "el", "elemental" };
            for (int s = 0; s < sets.Length; s += 2)
            {
                byte[] img = new byte[1024 * 768 * 4];
                bool ok = true;
                for (int i = 0; i < 12 && ok; i++)
                {
                    TextureEntry e = entries.Find(x => x.Name == sets[s] + (i + 1));
                    if (e == null || e.Width != 256 || e.Height != 256)
                    {
                        job.Line("{0}{1}: not found", sets[s], i + 1);
                        ok = false;
                        break;
                    }
                    byte[] page = TextureCatalog.DecodeRgba(fs, e, palette);
                    int ox = (i % 4) * 256, oy = (i / 4) * 256;
                    for (int y = 0; y < 256; y++)
                        Array.Copy(page, y * 256 * 4, img, ((oy + y) * 1024 + ox) * 4, 256 * 4);
                }
                if (!ok)
                    continue;
                PngWriter.Write(Path.Combine(dir, sets[s + 1] + ".png"), 1024, 768, img);
                n++;
            }
            n += Page(fs, entries, palette, "uihex", Path.Combine(dir, "uihex.png"), job);
            n += Page(fs, entries, palette, "maphrt", Path.Combine(dir, "maphrt.png"), job);
            n += Page(fs, entries, palette, "tpage89", Path.Combine(dir, "tpage89.png"), job);
            return n;
        }

        static int Page(IFileSystem fs, List<TextureEntry> entries, Palette palette, string name, string path, ImportJob job)
        {
            foreach (TextureEntry e in entries)
            {
                if (e.Name == name)
                {
                    PngWriter.Write(path, e.Width, e.Height, TextureCatalog.DecodeRgba(fs, e, palette));
                    return 1;
                }
            }
            job.Line("{0}: not found", name);
            return 0;
        }

        // The layouts the game uses, for modders and other tools (the game itself builds them from code).
        static string LayoutJson()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["space"] = "640x480 virtual; menu art 768x512 scaled x*640/768, y*480/512";
            List<Dictionary<string, object>> hud = new List<Dictionary<string, object>>();
            foreach (HudPiece p in HudLayout.Pieces())
                hud.Add(Entry(p.Name, p.Dst, p.Image, p.U, p.V, p.W, p.H, p.Command.ToString()));
            hud.Add(Entry("hp_bar", HudLayout.HpBar, HudLayout.Fills, HudLayout.HpFillU, HudLayout.HpFillV, HudLayout.FillW, HudLayout.FillH, "None"));
            hud.Add(Entry("mana_bar", HudLayout.ManaBar, HudLayout.Fills, HudLayout.ManaFillU, HudLayout.ManaFillV, HudLayout.FillW, HudLayout.FillH, "None"));
            hud.Add(Entry("target_bar", HudLayout.TargetBar, HudLayout.Fills, HudLayout.HpFillU, HudLayout.HpFillV, HudLayout.FillW, HudLayout.FillH, "None"));
            root["hud"] = hud;
            List<Dictionary<string, object>> fill = new List<Dictionary<string, object>>();
            foreach (HudFill f in HudLayout.Fillers())
            {
                Dictionary<string, object> e = new Dictionary<string, object>();
                e["name"] = f.Name;
                e["image"] = f.Image;
                e["src"] = new int[] { f.U, f.V, f.W, f.H };
                e["direction"] = f.Vertical ? "up" : "left";
                e["mode"] = f.Cap ? "cap" : "tile";
                e["cross"] = new float[] { f.Cross0, f.Cross1 };
                e["length"] = f.Length;
                fill.Add(e);
            }
            root["hud_fill"] = fill;
            Dictionary<string, object> menus = new Dictionary<string, object>();
            menus["title"] = Items(new TitleMenu());
            menus["options"] = Items(new OptionsMenu(new GameSettings(), true));
            menus["save"] = Items(new SaveLoadMenu(true, null));
            root["menus"] = menus;
            return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
        }

        static List<Dictionary<string, object>> Items(MenuScreen m)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            foreach (MenuItem i in m.Items)
            {
                Dictionary<string, object> e = Entry(i.Id, i.Rect, m.Background, 0, 0, 0, 0, i.Kind.ToString());
                e["label"] = i.Label;
                list.Add(e);
            }
            return list;
        }

        static Dictionary<string, object> Entry(string name, UiRect r, string image, int u, int v, int w, int h, string what)
        {
            Dictionary<string, object> e = new Dictionary<string, object>();
            e["name"] = name;
            e["rect"] = new float[] { r.X0, r.Y0, r.X1, r.Y1 };
            if (image != null)
            {
                e["image"] = image;
                if (w > 0)
                    e["src"] = new int[] { u, v, w, h };
            }
            e["kind"] = what;
            return e;
        }
    }
}
