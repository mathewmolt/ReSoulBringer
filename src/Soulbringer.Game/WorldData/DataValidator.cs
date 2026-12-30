// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Soulbringer.Formats.Audio;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Formats.Text;
using Soulbringer.Formats.Ui;
using Soulbringer.Scripting;

namespace Soulbringer.WorldData
{
    // `sbtool validate data`: runs the rebuild's reader over every file of each catalog row that names a
    // validator, and records what it could not account for. A file "fails" when the reader throws or finds
    // data it cannot place (script parse errors, a points file whose line count is not 3 per record, an
    // areas file that is not whole 0x128-byte records ...). Notes (unknown script words, leftover tables)
    // do not fail a file but are listed.
    public static class DataValidator
    {
        public const int MaxProblems = 12;

        public static void Run(IFileSystem fs, DataCatalog catalog)
        {
            foreach (CatalogEntry e in catalog.Entries)
            {
                if (e.Rule.Validator.Length == 0)
                    continue;
                foreach (string path in e.Files)
                {
                    string problem;
                    try
                    {
                        problem = Check(fs, e.Rule.Validator, path);
                    }
                    catch (Exception ex)
                    {
                        problem = "FAIL " + ex.GetType().Name + ": " + ex.Message;
                    }
                    if (problem != null && problem.StartsWith("FAIL", StringComparison.Ordinal))
                        e.Failed++;
                    else
                        e.Parsed++;
                    if (problem != null && e.Problems.Count < MaxProblems)
                        e.Problems.Add(path + ": " + problem);
                }
            }
        }

        // Null = clean; "FAIL ..." = the file was not understood; anything else = a note.
        static string Check(IFileSystem fs, string validator, string path)
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            switch (validator)
            {
                case "keyvalue":
                    foreach (string l in Lines(fs, path))
                    {
                        if (l.IndexOf('=') < 0)
                            return "FAIL line without '=': " + l;
                    }
                    return null;
                case "lines":
                    return Lines(fs, path).Count == 0 && fs.ReadAllBytes(path).Length > 0 ? "FAIL no text lines" : null;
                case "maps":
                    return Count(MapsDat.Parse(fs.ReadAllText(path)).Count, "levels");
                case "cinfo":
                    return Count(CharacterInfoFile.Read(fs.ReadAllText(path)).Count, "profiles");
                case "objdat":
                    return Count(ObjDat.Parse(fs.ReadAllText(path)).All.Count, "items");
                case "nwobj":
                    return Count(NwobjDat.Parse(fs.ReadAllText(path)).Count, "placements");
                case "actions":
                    ActionsDat.Parse(fs.ReadAllText(path));
                    return null;
                case "dam":
                    DamDat.Parse(fs.ReadAllText(path));
                    return null;
                case "doors":
                    DoorRecord.Parse(fs.ReadAllText(path), path);
                    return null;
                case "wavs":
                    return Count(SoundTable.Parse(fs.ReadAllText(path)).Count, "sounds");
                case "wsfx":
                    WorldSfxTable.Parse(fs.ReadAllText(path));
                    return null;
                case "proportions":
                    ProportionsDat.Parse(fs.ReadAllText(path));
                    return null;
                case "scaling":
                    ScalingDat.Parse(fs.ReadAllText(path));
                    return null;
                case "skirt":
                    SkirtDat.Parse(fs.ReadAllText(path));
                    return null;
                case "chardat":
                    if (name == "proportions.dat")
                        ProportionsDat.Parse(fs.ReadAllText(path));
                    else if (name == "scaling.dat")
                        ScalingDat.Parse(fs.ReadAllText(path));
                    else
                        return "not a character table (left unread)";
                    return null;
                case "fnt":
                    FontFile.Read(name, fs.ReadAllBytes(path));
                    return null;
                case "ty":
                    TyFile.Parse(fs.ReadAllText(path));
                    return null;
                case "ty9":
                    Ty9File.Parse(fs.ReadAllText(path));
                    return null;
                case "ob":
                    ObModel.Parse(fs.ReadAllText(path), name);
                    return null;
                case "col":
                    ColFile.Parse(fs.ReadAllText(path), name);
                    return null;
                case "hed":
                    HedFile.Parse(fs.ReadAllText(path));
                    return null;
                case "rtr":
                    RtrRecord.Parse(fs.ReadAllText(path));
                    return null;
                case "cam":
                    {
                        int lines = Lines(fs, path).Count;
                        int nodes = CamNode.Parse(fs.ReadAllText(path)).Count;
                        return nodes == lines ? null : "FAIL " + lines + " lines but " + nodes + " camera nodes";
                    }
                case "points":
                    {
                        int lines = Lines(fs, path).Count;
                        int records = PointRecord.Parse(fs.ReadAllText(path)).Count;
                        return records * 3 == lines ? null : "FAIL " + lines + " lines but " + records + " records";
                    }
                case "areas":
                    {
                        byte[] d = fs.ReadAllBytes(path);
                        if (d.Length % AreaRecord.RecordSize != 0)
                            return "FAIL size " + d.Length + " is not whole 0x128-byte records";
                        AreaRecord.ReadAll(d);
                        return null;
                    }
                case "uni":
                    {
                        LangText t = LangText.Read(fs.ReadAllBytes(path), name[0]);
                        return t.Duplicates > 0 ? t.Duplicates + " duplicate keys (first wins)" : null;
                    }
                case "ppu":
                    TextTable.Read(fs.ReadAllBytes(path));
                    return null;
                case "script":
                    return CheckScript(fs, path);
                case "objects":
                    {
                        string text = fs.ReadAllText(path);
                        if (!text.StartsWith("SJLRESOURCEFILEV1.0", StringComparison.Ordinal))
                            return "leftover table, not a placement list (the game reads only <map>.dat)";
                        ObjectsDat.Parse(text, path);
                        return null;
                    }
            }
            return "FAIL unknown validator " + validator;
        }

        static string CheckScript(IFileSystem fs, string path)
        {
            ScriptFile f = ScriptFile.Parse(fs.ReadAllBytes(path), Path.GetFileName(path));
            if (f.Errors.Count > 0)
                return "FAIL " + f.Errors[0];
            List<string> unknown = new List<string>();
            foreach (ScriptBlock b in f.Blocks)
            {
                foreach (ScriptLine l in b.Lines)
                {
                    string w = l.Word0();
                    if (ScriptFile.IsComment(w) || ScriptCoverage.IsStructure(w) || ScriptKeywords.IsKeyword(w))
                        continue;
                    if (!unknown.Contains(w))
                        unknown.Add(w);
                }
            }
            if (unknown.Count == 0)
                return null;
            return "words that are not keywords of the original (ignored by it too): " + string.Join(", ", unknown);
        }

        static string Count(int n, string what)
        {
            return n > 0 ? null : "FAIL no " + what;
        }

        static List<string> Lines(IFileSystem fs, string path)
        {
            List<string> lines = new List<string>();
            foreach (string raw in fs.ReadAllText(path).Split('\n'))
            {
                string l = raw.Trim().Trim((char)0x1a);
                if (l.Length > 0)
                    lines.Add(l);
            }
            return lines;
        }

        // Plain-text report: one line per catalog row, then the unclassified files and the problem notes.
        public static string Report(DataCatalog c)
        {
            StringBuilder sb = new StringBuilder();
            int files = 0, checkedFiles = 0, failed = 0, withReader = 0;
            long bytes = 0, readerBytes = 0;
            sb.AppendLine("files\tbytes\tstatus\tchecked\tfailed\tpattern\treader\twhat");
            foreach (CatalogEntry e in c.Entries)
            {
                if (e.Files.Count == 0)
                    continue;
                files += e.Files.Count;
                bytes += e.Bytes;
                if (e.Rule.Reader.Length > 0)
                {
                    withReader += e.Files.Count;
                    readerBytes += e.Bytes;
                }
                checkedFiles += e.Parsed + e.Failed;
                failed += e.Failed;
                sb.AppendLine(e.Files.Count + "\t" + e.Bytes + "\t" + e.Rule.Status + "\t" +
                    (e.Rule.Validator.Length == 0 ? "-" : (e.Parsed + e.Failed).ToString()) + "\t" + e.Failed + "\t" +
                    e.Rule.Pattern + "\t" + (e.Rule.Reader.Length == 0 ? "-" : e.Rule.Reader) + "\t" + e.Rule.What);
            }
            sb.AppendLine();
            sb.AppendLine("unclassified files: " + c.Unclassified.Count);
            foreach (string u in c.Unclassified)
                sb.AppendLine("  " + u);
            sb.AppendLine("problems and notes:");
            foreach (CatalogEntry e in c.Entries)
            {
                foreach (string p in e.Problems)
                    sb.AppendLine("  " + p);
            }
            sb.AppendLine(string.Format("total: {0} files, {1} MB; {2} files ({3:F1} % of bytes) have a rebuild reader; " +
                "{4} files checked by `validate data`, {5} failed",
                files, bytes / (1024 * 1024), withReader, bytes == 0 ? 0 : 100.0 * readerBytes / bytes, checkedFiles, failed));
            return sb.ToString();
        }
    }
}
