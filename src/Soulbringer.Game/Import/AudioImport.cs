// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Audio;
using Soulbringer.Formats.Audio;
using Soulbringer.Formats.IO;
using Soulbringer.World;

namespace Soulbringer.Import
{
    // sbtool import audio | validate audio (docs/formats/audio.md): every WAV under data/wavs is read and
    // (import) written as a canonical PCM WAV to assets/audio/<path lower case>, plus assets/audio/audio.json
    // with the sound tables. The shipped files are already PCM, so they stay WAV (lossless, loaded directly).
    public static class AudioImport
    {
        public static int Run(IFileSystem fs, bool write, ImportJob job)
        {
            string outDir = Path.Combine(LevelLoader.AssetsDir(), "audio");
            AudioIndex index = new AudioIndex();
            int failures = 0;
            long bytes = 0;
            List<string> files = new List<string>();
            Collect(fs, "data/wavs", "", files);
            HashSet<string> names = new HashSet<string>();
            job.Begin(files.Count);
            foreach (string rel in files)
            {
                string name = rel.ToLowerInvariant();
                try
                {
                    byte[] data = fs.ReadAllBytes("data/wavs/" + rel);
                    WavFile w = WavFile.Parse(data);
                    AudioFileInfo f = new AudioFileInfo();
                    f.Name = name;
                    f.Channels = w.Channels;
                    f.Rate = w.SampleRate;
                    f.Bits = w.BitsPerSample;
                    f.Frames = w.Frames;
                    f.Truncated = w.Truncated;
                    index.Files.Add(f);
                    names.Add(name);
                    bytes += w.DataLength;
                    if (w.Truncated)
                        job.Say("truncated data chunk: " + rel);
                    if (write)
                    {
                        string path = Path.Combine(outDir, name.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllBytes(path, w.ToCanonical(data));
                    }
                }
                catch (Exception e)
                {
                    job.Line("FAILED {0}: {1}", rel, e.Message);
                    failures++;
                }
                job.Step();
            }
            index.Sounds = SoundTable.Parse(fs.ReadAllText("data/wavs.dat"));
            index.WorldSfx = WorldSfxTable.Parse(fs.ReadAllText("data/wsfx.dat"));
            index.Places = PlaceSoundTable.Parse(fs.ReadAllText("data/tnames.dat"));
            foreach (SoundTableEntry e in index.Sounds)
                CheckMissing(index, names, e.File);
            foreach (WorldSfxRecord r in index.WorldSfx)
                CheckMissing(index, names, r.Wav);
            foreach (string f in FootstepSounds.Table)
                CheckMissing(index, names, f);
            foreach (string m in ScriptMusic(fs))
                CheckMissing(index, names, "music/" + m);
            int mono = 0, stereo = 0;
            double seconds = 0;
            foreach (AudioFileInfo f in index.Files)
            {
                if (f.Channels == 1) mono++; else stereo++;
                seconds += f.Rate == 0 ? 0 : (double)f.Frames / f.Rate;
            }
            if (write)
            {
                Directory.CreateDirectory(outDir);
                index.Save(Path.Combine(outDir, AudioIndex.FileName));
            }
            job.Line("wavs {0} ({1} mono, {2} stereo, {3:F0} s, {4} MB), wavs.dat {5}, wsfx.dat {6}, tnames.dat {7}, failures {8}",
                index.Files.Count, mono, stereo, seconds, bytes >> 20, index.Sounds.Count, index.WorldSfx.Count,
                index.Places.Count, failures);
            job.Line("missing ({0}): {1}", index.Missing.Count, string.Join(", ", index.Missing));
            if (write)
                job.Say("wrote " + outDir);
            return failures == 0 ? 0 : 1;
        }

        static void CheckMissing(AudioIndex index, HashSet<string> names, string file)
        {
            string n = file.ToLowerInvariant();
            if (n == "none" || n == "music/none" || n == "music/stop!" || names.Contains(n) || index.Missing.Contains(n))
                return;
            index.Missing.Add(n);
        }

        static void Collect(IFileSystem fs, string dir, string prefix, List<string> files)
        {
            foreach (string f in fs.ListFiles(dir))
            {
                if (f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    files.Add(prefix + f);
            }
            foreach (string d in fs.ListDirectories(dir))
                Collect(fs, dir + "/" + d, prefix + d + "/", files);
        }

        // Track names of every PlayMusic command in data/script/*.s.
        public static List<string> ScriptMusic(IFileSystem fs)
        {
            List<string> list = new List<string>();
            foreach (string f in fs.ListFiles("data/script"))
            {
                if (!f.EndsWith(".s", StringComparison.OrdinalIgnoreCase))
                    continue;
                string[] lines = fs.ReadAllText("data/script/" + f).Split('\n');
                foreach (string line in lines)
                {
                    string[] t = line.Split(new char[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    if (t.Length >= 2 && string.Equals(t[0], "playmusic", StringComparison.OrdinalIgnoreCase))
                    {
                        string n = t[1].ToLowerInvariant();
                        if (!list.Contains(n))
                            list.Add(n);
                    }
                }
            }
            return list;
        }
    }
}
