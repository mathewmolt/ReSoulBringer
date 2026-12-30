// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Model;

namespace Soulbringer.World
{
    // Loads the .ob models a level places and keeps them by lower-case name. A level's own directory is searched first,
    // then data/ (global props and items), like the original's chdir to the level directory in model_load_datafile_list.
    // was: model_load_datafile_list (0x67d290), model_load_ob_file (0x55e4e4)
    public class ObModelCache
    {
        IFileSystem fs;
        string levelDir;
        Dictionary<string, ObModel> models = new Dictionary<string, ObModel>();

        // Off switch for runtime model corrections (OB-011, docs/original-bug-fixes.md): true keeps the shipped UVs.
        public bool OriginalModels;

        public ObModelCache(IFileSystem fs, string levelDir)
        {
            this.fs = fs;
            this.levelDir = levelDir;
        }

        // The model for a name without extension; null when no such file exists.
        public ObModel Get(string name)
        {
            string key = name.ToLowerInvariant();
            ObModel m;
            if (models.TryGetValue(key, out m))
                return m;
            string path = "levels/" + levelDir + "/" + name + ".ob";
            if (!fs.Exists(path))
                path = "data/" + name + ".ob";
            m = fs.Exists(path) ? ObModel.Parse(fs.ReadAllText(path), path) : null;
            if (m != null && !OriginalModels) OriginalBugFixes.GateHingeEdge(m);   // OB-011 (runtime copy only)
            models[key] = m;
            return m;
        }
    }
}
