// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Security.Cryptography;

namespace Soulbringer.Formats.IO
{
    // Identifies which release is installed from the SHA-1 of its executables. Only the digital re-release
    // (Steam/GOG, the one that was studied) is known so far; add rows as other releases turn up.
    public class GameVersion
    {
        public string Name;          // "Steam/GOG digital release", or "unknown"
        public bool Known;
        public int FilesChecked;     // known files present
        public int FilesMatched;     // of those, with the expected hash
        public string MainExeSha1;   // SoulbringeVC.exe, for reporting unknown releases

        // file name, sha1, release
        static readonly string[,] KnownFiles = new string[,]
        {
            { "SoulbringeVC.exe",      "0c211c57084f9c328bea967b3e78d470f88fcc7f", "Steam/GOG digital release" },
            { "SoulbringeVCnoeax.exe", "61fa2ad446c8e052e045f51323e54ca3b5758725", "Steam/GOG digital release" },
            { "Soulbringer.exe",       "ac7c110a62f8d31c895c40eacdb12585ef99d2e1", "Steam/GOG digital release" },
            { "SBLang.exe",            "04d7891a78bc9223026c5181e7933abbbd41590e", "Steam/GOG digital release" },
        };

        public static GameVersion Identify(IFileSystem fs)
        {
            GameVersion v = new GameVersion();
            v.Name = "unknown";
            string release = null;
            bool mismatch = false;
            for (int i = 0; i < KnownFiles.GetLength(0); i++)
            {
                string path = fs.Resolve(KnownFiles[i, 0]);
                if (path == null)
                    continue;
                string sha = Sha1Of(path);
                if (i == 0)
                    v.MainExeSha1 = sha;
                v.FilesChecked++;
                if (sha == KnownFiles[i, 1])
                {
                    v.FilesMatched++;
                    release = KnownFiles[i, 2];
                }
                else
                {
                    mismatch = true;
                }
            }
            if (release != null && !mismatch)
            {
                v.Name = release;
                v.Known = true;
            }
            return v;
        }

        public static string Sha1Of(string path)
        {
            using (FileStream s = File.OpenRead(path))
            using (SHA1 sha = SHA1.Create())
                return Convert.ToHexString(sha.ComputeHash(s)).ToLowerInvariant();
        }
    }
}
