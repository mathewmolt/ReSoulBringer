// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Dialogue;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Text;
using Soulbringer.World;

namespace Soulbringer.Import
{
    // sbtool import dialogue | validate dialogue (docs/mechanics/dialogue.md):
    //   assets/dialogue/<language>.json   <l>_Stage1.uni speech + choice texts, <l>_qltext.uni, <l>_cinfo.uni
    //   assets/dialogue/speakers.json     cinfo.dat profiles (speech prefix, portrait) + chars.s AddCharacter list
    // Prints the entry counts per language and how many speech ids have a voice clip in data/wavs/vo/<language>.
    public static class DialogueImport
    {
        public static int Run(IFileSystem fs, bool write, ImportJob job)
        {
            string outDir = Path.Combine(LevelLoader.AssetsDir(), "dialogue");
            if (write)
                Directory.CreateDirectory(outDir);
            int languages = 0;
            foreach (string lang in fs.ListDirectories("data/lang"))
            {
                DialogueText t = ReadLanguage(fs, lang);
                if (t == null)
                    continue;
                int voiced = 0, clips = 0;
                List<string> vo = fs.ListFiles("data/wavs/vo/" + lang);
                HashSet<string> have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string f in vo)
                    have.Add(f);
                clips = have.Count;
                foreach (string id in t.Speech.Keys)
                {
                    if (have.Contains(id + "a.wav"))
                        voiced++;
                }
                job.Line("{0} ({1}): {2} speech, {3} quest log, {4} names; {5} voice clips, {6} lines voiced",
                    t.Language, t.Letter, t.Speech.Count, t.QuestLog.Count, t.Names.Count, clips, voiced);
                if (write)
                    t.Save(Path.Combine(outDir, t.Language + ".json"));
                languages++;
            }
            SpeakerTable s = ReadSpeakers(fs);
            job.Line("speakers: {0} profiles, {1} characters", s.Profiles.Count, s.Characters.Count);
            if (write)
            {
                s.Save(Path.Combine(outDir, SpeakerTable.FileName));
                job.Line("dialogue: {0} languages written to {1}", languages, outDir);
            }
            return languages > 0 ? 0 : 1;
        }

        // The key letter is the first letter of the language directory, as the files are named (lang.dat pairs
        // "English e"; the game reads only that one).
        public static DialogueText ReadLanguage(IFileSystem fs, string lang)
        {
            string name = Path.GetFileName(lang).ToLowerInvariant();
            char letter = name[0];
            string dir = "data/lang/" + Path.GetFileName(lang);
            if (!fs.Exists(dir + "/" + letter + "_stage1.uni"))
                return null;
            DialogueText t = new DialogueText();
            t.Language = name;
            t.Letter = letter.ToString();
            t.Speech = Table(fs, dir + "/" + letter + "_stage1.uni", letter);
            t.QuestLog = Table(fs, dir + "/" + letter + "_qltext.uni", letter);
            t.Names = Table(fs, dir + "/" + letter + "_cinfo.uni", letter);
            return t;
        }

        static Dictionary<string, string> Table(IFileSystem fs, string path, char letter)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            if (!fs.Exists(path))
                return d;
            LangText t = LangText.Read(fs.ReadAllBytes(path), letter);
            foreach (string k in t.Keys)
                d[k] = t.Table[k];
            return d;
        }

        public static SpeakerTable ReadSpeakers(IFileSystem fs)
        {
            SpeakerTable s = new SpeakerTable();
            if (fs.Exists("data/cinfo.dat"))
                s.Profiles = CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat"));
            if (fs.Exists("data/script/chars.s"))
            {
                foreach (string raw in fs.ReadAllText("data/script/chars.s").Split('\n'))
                {
                    string line = raw;
                    int c = line.IndexOf("//");
                    if (c >= 0)
                        line = line.Substring(0, c);
                    string[] w = line.Split(new char[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length == 3 && string.Equals(w[0], "AddCharacter", StringComparison.OrdinalIgnoreCase))
                        s.AddCharacter(w[1], w[2]);
                }
            }
            return s;
        }
    }
}
