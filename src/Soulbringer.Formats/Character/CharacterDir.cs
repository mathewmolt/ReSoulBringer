// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;

namespace Soulbringer.Formats.Character
{
    // A character model directory: levels/<level>/<state>/<Name>/ or data/PCStageN/PCStageN/ (the hero).
    // Holds <limb>.ty7 per body part, scaling.dat, proportions.dat (level characters), optional type.dat,
    // skirt.ty9 / wing.ty9 cloth parts and wng0/wng1.ty7 wing view sets.
    // was: model_load_level_model_dirs (0x594cb0), model_record_ctor (0x595410), actor_ctor (0x534750)
    public class CharacterDir
    {
        public string Path;                 // game-relative directory
        public string Name;                 // directory name = model name
        public int TypeOverride = -1;       // type.dat byte: mcap/ctypes.txt index (0 male, 1 female, 2 spider ...)
        public List<CharacterPart> Parts = new List<CharacterPart>();
        public Dictionary<string, TyFile> ExtraViews = new Dictionary<string, TyFile>(StringComparer.OrdinalIgnoreCase);   // .ty7 not named by the skeleton
        public ScalingDat Scaling;
        public ProportionsDat Proportions;
        public Ty9File Skirt;
        public SkirtDat SkirtShape;         // skirt.dat, else the defaults (only read with skirt.ty9)
        public Ty9File Wing;
        public WingDat WingShape = new WingDat();

        // Loads every file of the directory. With a skeleton the parts follow its limb order (the
        // original's order); without one, every .ty7 becomes a part in file name order.
        public static CharacterDir Load(IFileSystem fs, string dir, LimbSkeleton skeleton)
        {
            CharacterDir c = new CharacterDir();
            c.Path = dir;
            int slash = dir.TrimEnd('/').LastIndexOf('/');
            c.Name = slash < 0 ? dir : dir.Substring(slash + 1).TrimEnd('/');
            List<string> files = fs.ListFiles(dir);
            files.Sort(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> tyByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                string lower = f.ToLowerInvariant();
                string full = dir + "/" + f;
                if (lower.EndsWith(".ty7"))
                    tyByName[f.Substring(0, f.Length - 4)] = f;
                else if (lower == "scaling.dat")
                    c.Scaling = ScalingDat.Parse(fs.ReadAllText(full));
                else if (lower == "proportions.dat")
                    c.Proportions = ProportionsDat.Parse(fs.ReadAllText(full));
                else if (lower == "skirt.ty9")
                    c.Skirt = Ty9File.Parse(fs.ReadAllText(full));
                else if (lower == "skirt.dat")
                    c.SkirtShape = SkirtDat.Parse(fs.ReadAllText(full));
                else if (lower == "wing.ty9")
                    c.Wing = Ty9File.Parse(fs.ReadAllText(full));
                else if (lower == "wing.dat")
                    c.WingShape = WingDat.Parse(fs.ReadAllText(full));
                else if (lower == "type.dat")
                {
                    byte[] t = fs.ReadAllBytes(full);
                    if (t.Length > 0)
                        c.TypeOverride = t[0];
                }
            }
            if (c.Proportions == null)
                c.Proportions = new ProportionsDat();
            if (c.Skirt != null && c.SkirtShape == null)
                c.SkirtShape = new SkirtDat();

            Dictionary<string, TyFile> loaded = new Dictionary<string, TyFile>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> e in tyByName)
            {
                try
                {
                    loaded[e.Key] = TyFile.Parse(fs.ReadAllText(dir + "/" + e.Value));
                }
                catch (FormatException ex)
                {
                    throw new FormatException(dir + "/" + e.Value + ": " + ex.Message);
                }
            }

            List<string> used = new List<string>();
            if (skeleton != null)
            {
                foreach (Limb l in skeleton.Limbs)
                {
                    CharacterPart p = new CharacterPart();
                    p.Name = l.Name;
                    if (loaded.ContainsKey(l.Name))
                    {
                        p.FileName = tyByName[l.Name];
                        p.Views = loaded[l.Name];
                        used.Add(l.Name.ToLowerInvariant());
                    }
                    c.Parts.Add(p);
                }
            }
            else
            {
                foreach (KeyValuePair<string, string> e in tyByName)
                {
                    CharacterPart p = new CharacterPart();
                    p.Name = e.Key;
                    p.FileName = e.Value;
                    p.Views = loaded[e.Key];
                    c.Parts.Add(p);
                    used.Add(e.Key.ToLowerInvariant());
                }
            }
            foreach (KeyValuePair<string, TyFile> e in loaded)
            {
                if (!used.Contains(e.Key.ToLowerInvariant()))
                    c.ExtraViews[e.Key] = e.Value;
            }
            // scaling.dat line i -> part i (only the first 12 are read by the original).
            if (c.Scaling != null)
            {
                for (int i = 0; i < c.Parts.Count && i < ScalingDat.PartsRead && i < c.Scaling.AxisScale.Count; i++)
                {
                    c.Parts[i].AxisScale = c.Scaling.AxisScale[i];
                    c.Parts[i].CentreFraction = c.Scaling.CentreFraction[i];
                }
            }
            return c;
        }

        // Every texture page id the views use.
        public List<int> PagesUsed()
        {
            List<int> pages = new List<int>();
            foreach (CharacterPart p in Parts)
            {
                if (p.Views == null)
                    continue;
                foreach (TyRender r in p.Views.Renders)
                {
                    if (!pages.Contains(r.Page))
                        pages.Add(r.Page);
                }
            }
            if (Skirt != null && !pages.Contains(Skirt.Page))
                pages.Add(Skirt.Page);
            if (Wing != null)
            {
                if (!pages.Contains(Wing.Page)) pages.Add(Wing.Page);
                for (int i = 0; i < 2; i++)
                {
                    TyFile bone;
                    if (!ExtraViews.TryGetValue("wng" + i, out bone)) continue;
                    foreach (TyRender r in bone.Renders)
                        if (!pages.Contains(r.Page)) pages.Add(r.Page);
                }
            }
            pages.Sort();
            return pages;
        }

        // True when the directory holds character data (any .ty7 file).
        public static bool IsCharacterDir(IFileSystem fs, string dir)
        {
            foreach (string f in fs.ListFiles(dir))
            {
                if (f.EndsWith(".ty7", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
