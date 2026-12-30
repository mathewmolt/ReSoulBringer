// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;

namespace Soulbringer.Formats.Character
{
    // Finds the texture pages of a character directory and decodes them to RGBA:
    //   levels/<level>/<state>/<Name>/  -> levels/<level>/<state>/b16s.b16 or bins.bin (story-state pack,
    //                                     pages 0x1c and up), then levels/<level>/ pack
    //   data/PCStageN/PCStageN/         -> data/PCStageN/tpageNN.b16 / .bin (pages 0x37..0x3b)
    //   anything else                   -> the nearest parent pack or tpageNN files, then data/tpageNN
    // 16-bit pages are preferred when present (no palette needed).
    // was: gfx_tex_load_level_page_pack (0x4c40d4), model_reload_stage_model_and_tpages (0x5949a0),
    //      gfx_tex_try_load_tpage (0x594c40)
    public class CharacterPageSource
    {
        IFileSystem fs;
        List<string> searchDirs = new List<string>();
        Dictionary<string, PagePack> packs = new Dictionary<string, PagePack>();
        Palette palette;

        public CharacterPageSource(IFileSystem fs, string characterDir)
        {
            this.fs = fs;
            string d = characterDir.TrimEnd('/');
            while (true)
            {
                int slash = d.LastIndexOf('/');
                if (slash < 0)
                    break;
                d = d.Substring(0, slash);
                searchDirs.Add(d);
            }
            if (!searchDirs.Contains("data"))
                searchDirs.Add("data");
        }

        Palette Pal()
        {
            if (palette == null)
                palette = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
            return palette;
        }

        PagePack Pack(string dir, bool is16)
        {
            string key = dir + (is16 ? "|16" : "|8");
            if (packs.ContainsKey(key))
                return packs[key];
            string file = dir + (is16 ? "/b16s.b16" : "/bins.bin");
            PagePack p = fs.Exists(file) ? PagePack.Read(fs.ReadAllBytes(file), is16) : null;
            packs[key] = p;
            return p;
        }

        // 256x256 RGBA of a page, or null when no source has it. `source` names where it came from.
        public byte[] Decode(int page, out string source)
        {
            foreach (string dir in searchDirs)
            {
                string b16 = dir + "/tpage" + page + ".b16";
                if (fs.Exists(b16))
                {
                    source = b16;
                    return DecodeRaw(fs.ReadAllBytes(b16), true);
                }
                string bin = dir + "/tpage" + page + ".bin";
                if (fs.Exists(bin))
                {
                    source = bin;
                    return DecodeRaw(fs.ReadAllBytes(bin), false);
                }
                PagePack p16 = Pack(dir, true);
                if (p16 != null && p16.HasPage(page))
                {
                    source = dir + "/b16s.b16";
                    return p16.DecodeRgba(page, null);
                }
                PagePack p8 = Pack(dir, false);
                if (p8 != null && p8.HasPage(page))
                {
                    source = dir + "/bins.bin";
                    return p8.DecodeRgba(page, Pal());
                }
            }
            source = null;
            return null;
        }

        byte[] DecodeRaw(byte[] d, bool is16)
        {
            // A single page file is a pack without the 0x81-byte header.
            byte[] packed = new byte[PagePack.DataOffset + d.Length];
            packed[PagePack.SlotTableOffset] = 0;
            for (int i = 1; i < PagePack.SlotTableSize; i++)
                packed[PagePack.SlotTableOffset + i] = 0xff;
            d.CopyTo(packed, PagePack.DataOffset);
            PagePack p = PagePack.Read(packed, is16);
            return p.DecodeRgba(0, is16 ? null : Pal());
        }
    }
}
