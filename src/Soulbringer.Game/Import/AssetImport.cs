// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Soulbringer.Formats.IO;
using Soulbringer.World;

namespace Soulbringer.Import
{
    // The one-time conversion of the player's own game files into LevelLoader.AssetsDir() (docs/asset-pipeline.md),
    // run by the first-start screen and by `sbtool import all`. import.json is written last: without it, or with
    // another Version in it, the conversion counts as not done and starts again.
    public class AssetImport
    {
        public const int Version = 1;   // raise it when an importer writes something else than before
        public const string StampName = "import.json";
        public const long NeededBytes = 2L << 30;   // about 1.3 GB are written

        public static readonly string[] Parts = { "terrain", "textures", "characters", "ui", "audio", "dialogue" };
        // each part's share of the time, for the progress bar
        static readonly float[] Shares = { 0.27f, 0.33f, 0.25f, 0.08f, 0.06f, 0.01f };

        public volatile string Current;
        volatile int index = -1;
        ImportJob running;

        public class Stamp
        {
            public int Version { get; set; }
            public string GameDir { get; set; }
            public int Failures { get; set; }
        }

        // 0..1 of the whole conversion.
        public float Progress()
        {
            float sum = 0;
            for (int i = 0; i < index && i < Shares.Length; i++)
                sum += Shares[i];
            if (index >= 0 && index < Shares.Length && running != null)
                sum += Shares[index] * running.Fraction();
            return Math.Min(1f, sum);
        }

        // Everything, then the stamp. True when every file was converted. A disk fault (IOException) or a cancelled
        // job (OperationCanceledException) comes out as it is, with no stamp written.
        public bool Run(GameFileSystem fs, ImportJob job)
        {
            string dir = LevelLoader.AssetsDir();
            string stamp = Path.Combine(dir, StampName);
            if (File.Exists(stamp))
                File.Delete(stamp);
            Directory.CreateDirectory(dir);
            running = job;
            int failures = 0;
            for (int i = 0; i < Parts.Length; i++)
            {
                job.Begin(0);
                Current = Parts[i];
                index = i;
                failures += Part(fs, Parts[i], new List<string>(), job);
            }
            index = Parts.Length;
            Stamp s = new Stamp { Version = Version, GameDir = fs.GameDir, Failures = failures };
            File.WriteAllText(stamp, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
            return failures == 0;
        }

        // One part; names limits terrain and characters to those. 0 = no failures.
        public static int Part(GameFileSystem fs, string part, List<string> names, ImportJob job)
        {
            switch (part)
            {
                case "terrain": return TerrainImport.Run(fs, names, job);
                case "textures": return TextureImport.Run(fs, job);
                case "characters": return CharacterImport.Run(fs, names, job);
                case "ui": return UiImport.Run(fs, job);
                case "audio": return AudioImport.Run(fs, true, job);
                case "dialogue": return DialogueImport.Run(fs, true, job);
            }
            throw new ArgumentException("no such part: " + part);
        }

        // The player's own conversion is finished and of this version. A folder that a developer chose (SB_ASSETS_DIR,
        // ./assets) counts as finished: its parts are imported one by one.
        public static bool Finished()
        {
            string dir = LevelLoader.AssetsDir();
            return dir != LevelLoader.PlayerAssetsDir() ? Directory.Exists(dir) : Finished(dir);
        }

        public static bool Finished(string dir)
        {
            string stamp = Path.Combine(dir, StampName);
            if (!File.Exists(stamp))
                return false;
            try
            {
                Stamp s = JsonSerializer.Deserialize<Stamp>(File.ReadAllText(stamp));
                return s != null && s.Version == Version;
            }
            catch (Exception e) when (e is JsonException || e is IOException)
            {
                return false;
            }
        }
    }
}
