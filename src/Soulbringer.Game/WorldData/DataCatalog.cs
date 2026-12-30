// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;

namespace Soulbringer.WorldData
{
    // Every file of the install, sorted into catalog rows (docs/formats/data-map.md section 1). The rule list is
    // ordered: the first matching pattern wins; a file no rule matches is "unclassified" (WorldDataTests keeps
    // that at zero, so a new file type cannot slip through unnoticed).
    public class DataCatalog
    {
        public List<CatalogEntry> Entries = new List<CatalogEntry>();
        public List<string> Unclassified = new List<string>();

        public static readonly CatalogRule[] Rules = {
            // ---- root ----
            // A played copy (the study's test game/) also holds files the original's debug code and the
            // decompile's hook write at run time; none ship with the game.
            new CatalogRule("sb_*", "decompile hook output (call counts, logs, diff tests)", "-", "", "runtime", ""),
            new CatalogRule("data/stiisft8dump*.tga", "screen dumps written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/script/wsfx_report.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/allsorts.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/dodgydr.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/doorcheck.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/doorreport.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/nwobj_report.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/portsbymap.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/posidscharsareas.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/sb_people.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/stassert.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/telecheck.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/teleports.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/testing_time.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("data/unicode_check.txt", "debug report written by the original at run time", "-", "", "runtime", ""),
            new CatalogRule("soulbringer.exe", "game executable (Intel C, the study's `game`)", "-", "", "foreign", ""),
            new CatalogRule("**.exe", "launcher / language tool / uninstaller / VC builds of the exe", "-", "", "foreign", ""),
            new CatalogRule("**.dll", "runtime libraries (ai.dll = AI/motion/pathfinding, D3d7Lib, Bink, Stealth, CPU-specific)", "-", "", "foreign", ""),
            new CatalogRule("**.dll_org", "backup of a replaced dll", "-", "", "foreign", ""),
            new CatalogRule("flags.dat", "engine switches KEY=value (EDITOR, FRONTEND ...)", "sys_load_flags_dat 0x58c4f0", "", "none", "keyvalue"),
            new CatalogRule("manual.pdf", "printed manual", "-", "", "foreign", ""),
            new CatalogRule("*.txt", "licence text", "-", "", "foreign", ""),
            new CatalogRule("*.ini", "ddraw wrapper settings", "-", "", "foreign", ""),
            new CatalogRule("unins000.*", "uninstaller data", "-", "", "foreign", ""),
            new CatalogRule("*.lnk", "shortcut", "-", "", "foreign", ""),
            new CatalogRule("**.ico", "icon", "-", "", "foreign", ""),
            new CatalogRule("**vssver.scc", "Visual SourceSafe leftovers", "-", "", "foreign", ""),
            new CatalogRule("**.scc", "Visual SourceSafe leftovers", "-", "", "foreign", ""),

            // ---- data: global tables ----
            new CatalogRule("data/maps.dat", "level list: code, directory, map file, start point", "file_level_list_load_file", "Formats.Level.MapsDat", "parsed", "maps"),
            new CatalogRule("data/oldmaps.dat", "older level list (cut levels: guildhq, lake ...)", "-", "", "unused", ""),
            new CatalogRule("data/paths.dat", "count + level directory list (data search paths)", "sys_init_data_paths 0x6871a0", "", "none", "lines"),
            new CatalogRule("data/cinfo.dat", "character archetypes (profiles): name/title ids, model, speech prefix, portrait, hp, held item, loot, macro, skills, armour", "char_profile_load_from_stream 0x644650", "Formats.Text.CharacterInfoFile", "parsed", "cinfo"),
            new CatalogRule("data/obj.dat", "item archetypes (8 groups): text ids, models, weight, value, flags, armour", "objmgr_load_obj_dat 0x5e52b0", "Formats.Items.ObjDat", "parsed", "objdat"),
            new CatalogRule("data/nwobj.dat", "world item placements per level (label, template, x/y, auto-place, container children)", "world_obj_list_load_nwobj_dat 0x600120", "Formats.Items.NwobjDat", "parsed", "nwobj"),
            new CatalogRule("data/iobjs.dat", "interactive object model list (map entities)", "map_entity_models_load_iobjs_dat 0x540e40", "Game.Play.PlaySession", "partial", "lines"),
            new CatalogRule("data/globalob.dat", "global .ob model list (weapons and items drawn in hand / on the ground)", "(name built at run time; not located)", "", "none", "lines"),
            new CatalogRule("data/swobj.dat", "special world object (anvil of Horath, BarrowIn)", "(not located)", "", "none", "lines"),
            new CatalogRule("data/actions.dat", "item / weapon actions (START n ... animation and move table)", "action_list_load 0x40d8d0", "Formats.Items.ActionsDat", "parsed", "actions"),
            new CatalogRule("data/dam.dat", "damage tables", "combat_load_dam_dat 0x691480", "Formats.Items.DamDat", "parsed", "dam"),
            new CatalogRule("data/vigmcap.dat", "script capture names -> mcap/SPECIAL clip (cM_POINT -> RNFEba3)", "vig_mcap_list_load_file 0x5f9fb0", "Game.Animation.MotionLibrary", "parsed", ""),
            new CatalogRule("data/tnames.dat", "teleport / place names: point -> tnames.uni key, map icon, flags", "misc_tnames_create_and_load 0x674220", "Game.World.PlaceNames", "parsed", "lines"),
            new CatalogRule("data/fig.dat", "character screen figure rectangles", "ui_char_screen_load_fig_dat 0x664010", "Game.Ui.PaperDoll", "parsed", "lines"),
            new CatalogRule("data/icrot.dat", "inventory icon rotations (binary)", "misc_icrot_dat_save 0x4c7390 (+ loader)", "Game.Ui.ItemIcons", "parsed", ""),
            new CatalogRule("data/doors.dat", "binary dump of the global door table (count + 0xe0-byte records); the game builds the table from levels/*/doors.dat (door_load_all_levels 0x482290), no reader of this file found", "-", "", "unused", ""),
            new CatalogRule("data/lostdoors.dat", "doors lost at run time (empty as shipped)", "door_load_all_levels", "Game.World.DoorTable", "parsed", ""),
            new CatalogRule("data/doorsfx.dat", "door -> sound kind", "door sound setup", "Game.Interaction.KeyUse", "parsed", "lines"),
            new CatalogRule("data/wavs.dat", "sound id table", "snd tables", "Formats.Audio.SoundTable", "parsed", "wavs"),
            new CatalogRule("data/wsfx.dat", "world ambient sound records", "snd world sfx", "Formats.Audio.WorldSfxTable", "parsed", "wsfx"),
            new CatalogRule("data/eax*.dat", "EAX reverb presets per place", "snd eax", "Formats.Audio.PlaceSoundTable", "parsed", ""),
            new CatalogRule("data/custeax.dat", "custom EAX preset (binary floats)", "snd eax", "", "none", ""),
            new CatalogRule("data/proportions.dat", "hero body proportions", "ai_obj_load_*", "Formats.Character.ProportionsDat", "parsed", "proportions"),
            new CatalogRule("data/gmats.dat", "editor material grid leftover", "-", "", "unused", ""),
            new CatalogRule("data/grmats.dat", "editor material grid leftover", "-", "", "unused", ""),
            new CatalogRule("data/cloud.dat", "cloud shadow texture (64 KB)", "(not located)", "", "none", ""),
            new CatalogRule("data/save.dat", "save slot index (UTF-16 names)", "save slot index", "Formats.Save.SaveSlotIndex", "parsed", ""),
            new CatalogRule("data/soul.opt", "options file", "options load", "Game.Ui.GameSettings", "parsed", ""),
            new CatalogRule("data/devopt.ini", "developer options", "dev options", "Game.DevTools.DevOptions", "parsed", ""),
            new CatalogRule("data/pos.txt", "camera debug position", "gfx_camera_save_pos_txt 0x4c4e90", "", "unused", ""),
            new CatalogRule("data/font.dat", "bitmap font data", "gfx_font_load_font_bin 0x518500", "", "none", ""),
            new CatalogRule("data/font.tab", "bitmap font table", "gfx_font_load_font_bin", "", "none", ""),
            new CatalogRule("data/font.wid", "bitmap font widths", "gfx_font_load_font_bin", "", "none", ""),
            new CatalogRule("data/font.bin", "bitmap font page", "gfx_font_load_font_bin", "", "none", ""),
            new CatalogRule("data/*.fnt", "UI bitmap fonts", "font_load_file 0x628394", "Formats.Ui.FontFile", "parsed", "fnt"),
            new CatalogRule("data/rpg.pal", "the 8-bit palette", "gfx_load_rpg_palette_and_build_tables 0x511c60", "Formats.Gfx.Palette", "parsed", ""),
            new CatalogRule("data/alpha*.tab", "blend lookup tables", "file_load_alpha_tables 0x593cb0", "Formats.Gfx.AlphaTables", "parsed", ""),
            new CatalogRule("data/t?.tab", "translucency tables", "file_load_alpha_tables", "", "none", ""),
            new CatalogRule("data/intro.bik", "intro movie (Bink 1)", "video_bink_play_intro 0x58b1a0", "", "none", ""),
            new CatalogRule("data/logo.bmp", "logo bitmap", "-", "", "none", ""),
            new CatalogRule("data/*.ty7", "global billboard models (dove, wing, body)", "gfx_level_load_dove_models 0x478820", "Formats.Character.TyFile", "parsed", "ty"),
            new CatalogRule("data/*.ob", "item / held-object models (SJLOBFILEV1.0)", "model_load_ob_file 0x55e4e4", "Formats.Model.ObModel", "parsed", "ob"),
            new CatalogRule("data/create.bin", "character creation screen", "ui", "Formats.Gfx.TextureCatalog", "parsed", ""),
            new CatalogRule("data/tpage*.b16", "texture pages, 16-bit", "gfx_tex_load_b16 0x492868", "Formats.Gfx.TextureCatalog", "parsed", ""),
            new CatalogRule("data/tpage*.bin", "texture pages, 8-bit paletted", "gfx_tex_load_bin 0x4929b8", "Formats.Gfx.TextureCatalog", "parsed", ""),
            new CatalogRule("data/*.b16", "UI screens / panels, 16-bit", "gfx_tex_load_b16", "Formats.Gfx.TextureCatalog", "parsed", ""),
            new CatalogRule("data/*.bin", "UI screens, panels, portraits, map pieces, logos (8-bit)", "gfx_tex_load_bin", "Formats.Gfx.TextureCatalog", "parsed", ""),
            new CatalogRule("data/ports/*", "dialogue portraits (cinfo +0x1c, `Say key FILE.BIN`)", "gfx_tex_load_bin", "Formats.Gfx.TextureCatalog", "parsed", ""),
            new CatalogRule("data/raw/*", "inventory / paper-doll item images", "gfx_tex_load_raw_with_fallback", "Formats.Gfx.TextureCatalog", "parsed", ""),
            new CatalogRule("data/pcstage*/**.ty7", "hero model per chapter (armour stage)", "ai.dll character load", "Formats.Character.CharacterDir", "parsed", "ty"),
            new CatalogRule("data/pcstage*/**.dat", "hero proportions / scaling per chapter", "ai.dll character load", "Formats.Character.CharacterDir", "parsed", "chardat"),
            new CatalogRule("data/pcstage*/**", "hero texture pages per chapter", "gfx_tex_load_*", "Formats.Character.CharacterPageSource", "parsed", ""),
            new CatalogRule("data/stealth/**", "copy protection", "-", "", "foreign", ""),
            new CatalogRule("data/steam_autocloud.vdf", "Steam cloud config", "-", "", "foreign", ""),
            new CatalogRule("data/save/**.sav", "shipped save games", "save_read_game_file 0x598190", "Formats.Save.SaveMainFile", "parsed", ""),
            new CatalogRule("data/save/save.dat", "save slot index", "save slot index", "Formats.Save.SaveSlotIndex", "parsed", ""),

            // ---- data: scripts and text ----
            new CatalogRule("data/script/*.s", "level scripts (SETUP / VIG blocks): placement, behaviour, dialogue, cutscenes, quests", "script_load_file 0x603840", "Game.Scripting.ScriptFile", "parsed", "script"),
            new CatalogRule("data/script/*.ser", "binary dump of scripts written by dev tools", "-", "", "unused", ""),
            new CatalogRule("data/lang/*/?_stage1.uni", "spoken / subtitle lines (key -> UTF-16 text)", "script_lang_text_load_index 0x618214", "Formats.Text.LangText", "parsed", "uni"),
            new CatalogRule("data/lang/*/*.uni", "language text tables (cinfo names, obj names, quest log, panel, tnames, credits, hwdialog)", "str_table_load_wide_string_by_key", "Formats.Text.LangText", "parsed", "uni"),
            new CatalogRule("data/lang/*/*.ppu", "UI string tables", "text_table_read_wide_string_by_name", "Formats.Ui.TextTable", "parsed", "ppu"),
            new CatalogRule("data/lang/*/?_credit.dat", "credits layout (key, style)", "credits", "Game.Ui", "partial", "lines"),
            new CatalogRule("data/lang/*/*", "language misc", "-", "", "none", ""),
            new CatalogRule("data/lang.dat", "language list (name, key letter)", "sys_load_lang_dat 0x686c00", "", "partial", "lines"),
            new CatalogRule("data/wavs/**.wav", "sound effects, voice-over (vo/<lang>/<key>a.wav) and streamed music", "snd_channel_load_wav 0x698eb0", "Formats.Audio.WavFile", "parsed", ""),
            new CatalogRule("data/wavs/**", "sound misc", "-", "", "none", ""),

            // ---- levels ----
            new CatalogRule("levels/*/*.hed", "map header: name, size, version", "map_load_header 0x4c4ba0", "Formats.Map.HedFile", "parsed", "hed"),
            new CatalogRule("levels/*/*.map", "terrain cells (heights, textures, features)", "map_load_level_files 0x4c2a00", "Formats.Map.MapFile", "parsed", ""),
            new CatalogRule("levels/*/*.spt", "terrain cell features", "map_load_features 0x4c3f30", "Formats.Map.FeatureFile", "parsed", ""),
            new CatalogRule("levels/*/*.spg", "terrain feature face UVs", "map_load_features", "Formats.Map.FeatureFile", "parsed", ""),
            new CatalogRule("levels/*/*.rom", "per-cell region / room table", "misc_load_rom_tables_or_reset_defaults 0x4c4d40", "Formats.Map.RomFile", "parsed", ""),
            new CatalogRule("levels/*/bins.bin", "level texture page pack", "gfx_tex_load_level_page_pack 0x4c40d4", "Formats.Gfx.PagePack", "parsed", ""),
            new CatalogRule("levels/*/*.ob", "level object models", "model_load_ob_file 0x55e4e4", "Formats.Model.ObModel", "parsed", "ob"),
            new CatalogRule("levels/*/*.col", "object collision shapes", "xform_load_collision_shapes_file 0x67e8a0", "Formats.Model.ColFile", "parsed", "col"),
            new CatalogRule("levels/*/*.coln", "stray collision file", "-", "", "unused", ""),
            new CatalogRule("levels/*/rtr.dat", "object ids / click messages (containers, signs)", "xform_set_message_and_id_by_pos_and_model_name 0x49ea2c", "Formats.Level.RtrRecord", "parsed", "rtr"),
            new CatalogRule("levels/*/tele.dat", "teleport points and trigger rectangles (m_ / t_ messages)", "map_load_tele_spos_hexstone 0x4a2700", "Formats.Level.PointRecord", "parsed", "points"),
            new CatalogRule("levels/*/spos.dat", "script positions (pNAME) used by PlaceC / MoveC", "map_load_tele_spos_hexstone 0x4a2700", "Formats.Level.PointRecord", "parsed", "points"),
            new CatalogRule("levels/*/hexstone.dat", "hex stone points", "map_load_tele_spos_hexstone 0x4a2700", "Formats.Level.PointRecord", "parsed", "points"),
            new CatalogRule("levels/*/areas.dat", "named areas (rectangle unions): INAREA- conditions, water, area sounds", "area_load_table_from_file 0x688d60", "Formats.Level.AreaRecord", "parsed", "areas"),
            new CatalogRule("levels/*/cam.dat", "named static cameras for cutscenes (CamCut / CamPan)", "level_load_cam_invis_models 0x598bf0", "Formats.Level.CamNode", "parsed", "cam"),
            new CatalogRule("levels/*/doors.dat", "doors of the level (parts, poses, state)", "door_table_read_records_from_stream 0x4824b0", "Formats.Level.DoorRecord", "parsed", "doors"),
            new CatalogRule("levels/*/hcoll.dat", "hand-flagged collision cells", "FUN_0049f040", "Formats.Level.CellTable", "parsed", ""),
            new CatalogRule("levels/*/invis.dat", "invisible walls per cell", "level_load_cam_invis_models", "Formats.Level.CellTable", "parsed", ""),
            new CatalogRule("levels/*/gmats.dat", "editor material grid (no reader in any binary)", "-", "Formats.Level.LevelObjects (raw)", "unused", ""),
            new CatalogRule("levels/*/pathfind.tyy", "path-finding visibility graph", "ai_pathfind_load_or_build_for_map 0x10003d30 (ai.dll)", "", "none", ""),
            new CatalogRule("levels/*/pathfind.tyz", "path-finding graph links", "ai_pathfind_load_or_build_for_map 0x10003d30 (ai.dll)", "", "none", ""),
            new CatalogRule("levels/*/*.txt", "editor notes (name.txt / pos.txt / opt_summary.txt)", "-", "", "unused", ""),
            new CatalogRule("levels/*/*.dat", "placement table <map>.dat (MODELS + O=..) or leftover tables (hexy, lost, passe ...)", "map_dat_load_object_placements 0x55dc34", "Formats.Level.ObjectsDat", "parsed", "objects"),
            new CatalogRule("levels/*/*/**.ty7", "character model views (billboards per body part)", "ai.dll character load", "Formats.Character.TyFile", "parsed", "ty"),
            new CatalogRule("levels/*/*/**.ty9", "character skirt / cloth model", "fx_skirt_*", "Formats.Character.Ty9File", "parsed", "ty9"),
            new CatalogRule("levels/*/*/**proportions.dat", "character proportions", "ai_obj_load_*", "Formats.Character.ProportionsDat", "parsed", "proportions"),
            new CatalogRule("levels/*/*/**scaling.dat", "character limb scaling", "ai_obj_load_*", "Formats.Character.ScalingDat", "parsed", "scaling"),
            new CatalogRule("levels/*/*/**skirt.dat", "skirt shape", "fx_skirt_*", "Formats.Character.SkirtDat", "parsed", "skirt"),
            new CatalogRule("levels/*/*/**type.dat", "character type override (mcap/ctypes.txt index)", "ai_load_character_type_data 0x1003e3f0", "Formats.Character.CharacterDir", "parsed", ""),
            new CatalogRule("levels/*/*/**", "character texture pages / misc in a character directory", "gfx_tex_load_*", "Formats.Character.CharacterPageSource", "parsed", ""),

            // ---- motion capture ----
            new CatalogRule("mcap/*.txt", "capture types list, version, log", "ai_load_keywords 0x1001d340", "", "partial", ""),
            new CatalogRule("mcap/*/*.ty8", "skeleton per capture type", "ai_load_character_type_data 0x1003e3f0", "Formats.Character.LimbSkeleton", "parsed", ""),
            new CatalogRule("mcap/**.txt", "motion info (Info.txt / Derive.txt / ctype.txt)", "ai_motion_*", "Formats.Character.MotionInfo", "parsed", ""),
            new CatalogRule("mcap/**.cc0", "keyframed capture clip", "ai_load_capture_by_name 0x100391b0", "Formats.Character.MotionClip", "parsed", ""),
            new CatalogRule("mcap/**.rft", "capture distance table", "ai_motion_load_resource_and_distance_table 0x1003eb20", "Formats.Character.MotionDistanceTable", "parsed", ""),
            new CatalogRule("mcap/**.mpb", "raw capture frames", "ai_construct_mapped_mpb_trk_resource 0x10044380", "Formats.Character.MotionClip", "parsed", ""),
            new CatalogRule("mcap/**.trk", "raw capture root track", "ai_construct_mapped_mpb_trk_resource 0x10044380", "Formats.Character.MotionClip", "parsed", ""),
        };

        // was: (no original counterpart: an inventory of the install for the rebuild)
        public static DataCatalog Scan(IFileSystem fs)
        {
            DataCatalog c = new DataCatalog();
            Dictionary<CatalogRule, CatalogEntry> byRule = new Dictionary<CatalogRule, CatalogEntry>();
            foreach (CatalogRule r in Rules)
            {
                CatalogEntry e = new CatalogEntry();
                e.Rule = r;
                c.Entries.Add(e);
                byRule[r] = e;
            }
            List<string> files = new List<string>();
            ListRecursive(fs, "", files);
            foreach (string path in files)
            {
                CatalogRule r = Match(path);
                if (r == null)
                {
                    c.Unclassified.Add(path);
                    continue;
                }
                CatalogEntry e = byRule[r];
                e.Files.Add(path);
                string full = fs.Resolve(path);
                if (full != null)
                    e.Bytes += new FileInfo(full).Length;
            }
            return c;
        }

        static void ListRecursive(IFileSystem fs, string dir, List<string> output)
        {
            string prefix = dir.Length == 0 ? "" : dir + "/";
            foreach (string f in fs.ListFiles(dir))
                output.Add(prefix + f);
            foreach (string d in fs.ListDirectories(dir))
                ListRecursive(fs, prefix + d, output);
        }

        public static CatalogRule Match(string path)
        {
            string p = path.ToLowerInvariant();
            foreach (CatalogRule r in Rules)
            {
                if (Glob(r.Pattern, 0, p, 0))
                    return r;
            }
            return null;
        }

        // '*' any run of characters except '/', '?' one such character, '**' anything including '/'.
        public static bool Glob(string pat, int pi, string s, int si)
        {
            while (pi < pat.Length)
            {
                char c = pat[pi];
                if (c == '*')
                {
                    bool deep = pi + 1 < pat.Length && pat[pi + 1] == '*';
                    int next = deep ? pi + 2 : pi + 1;
                    for (int k = si; k <= s.Length; k++)
                    {
                        if (Glob(pat, next, s, k))
                            return true;
                        if (k < s.Length && s[k] == '/' && !deep)
                            return false;
                    }
                    return false;
                }
                if (si >= s.Length)
                    return false;
                if (c != '?' && c != s[si])
                    return false;
                if (c == '?' && s[si] == '/')
                    return false;
                pi++;
                si++;
            }
            return si == s.Length;
        }

        public CatalogEntry Find(string pattern)
        {
            foreach (CatalogEntry e in Entries)
            {
                if (e.Rule.Pattern == pattern)
                    return e;
            }
            return null;
        }
    }
}
