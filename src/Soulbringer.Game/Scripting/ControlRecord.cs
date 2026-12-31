// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Soulbringer.Scripting
{
    // One script command that built (part of) a person's controller, with where the person stood when it ran
    // (WanderNotFar / RestrictedWander* centre their leash on that spot).
    public class ControlLine
    {
        public string[] Words;
        public float X, Y;
        public bool Assumed;    // from the level's SETUP, run for a person of an original save whose orders are not known
    }

    // A person's controller in saved form. REBUILD CHOICE (docs/mechanics/person-control.md G): the original keeps
    // the controller object graph in s_ai.sav. PersonOrders writes that for the original; for itself the rebuild
    // records the script lines that built the slot since it was last replaced
    // (Lines) and replays them on load, then puts back the progress the replay cannot know (State: sequence
    // index, switch branch, filter timers; Done: the slot had completed).
    public class ControlRecord
    {
        public List<ControlLine> Lines = new List<ControlLine>();
        public List<float> State = new List<float>();
        public bool Done;       // with no Lines: a script took its orders away (StopC)

        // What the file says about the person is right, not these lines (ControlLine.Assumed).
        public bool Assumed { get { return Lines.Count > 0 && Lines.TrueForAll(l => l.Assumed); } }
    }

    // A person the original files have no record for (s_rebuild.sav "body" line; SaveService.WriteControls).
    public class PersonBody
    {
        public string Level, Name;
        public float X, Y, Heading;
        public int Hp, HpMax;
        public int ExperienceValue;
        public bool HasExperienceValue;
        public bool Removed;
        // its backpack (GameObj +0x100 in the original's record): "carry" lines after the body line
        public List<PersonBodyItem> Items = new List<PersonBodyItem>();
    }

    // One item a "body" person carries (an AwardOb item such as Kaldarath's flute, its rolled loot): the MapEntity
    // fields the rebuild keeps (Items.Item). Container contents are not kept.
    public class PersonBodyItem
    {
        public string Template, Label = "";
        public int Quantity = 1, Condition, Charges, Flags;
    }

    // A person's FreezeC mask and its PlaceC ... mcap capture playhead (s_rebuild.sav "pose" line). The original keeps
    // both in s_ai.sav's actor record (render mask, motion playback: ai_actor_load_from_file 0x10051a60).
    public class PersonPose
    {
        public string Level, Name;
        public bool Frozen;
        public float McapTime = -1;
        // Lock (ai body +0x58 bit 0), CannotBeHit (ai body +0x30 bit 2): s_ai.sav in the original; MakeInvisible
        // (GameObj +0xa8 bit 1): s_main.sav in the original. Optional sixth column of the "pose" line.
        public const int Locked = 1, CannotBeHit = 2, Invisible = 4;
        public const int Runs = 8;   // SetWalkType person run (ai actor +0x44): s_ai.sav in the original
        public int Flags;
    }

    // s_rebuild.sav beside the original three files of a slot: the persons' controllers. A sidecar, so the original
    // files stay exactly what the original writes (an unmodified load + save is byte-identical) and the original
    // ignores it. Text: "SBCONTROL 1", per person "person <level> <name> <done> [assumed]", "state f...",
    // "line x y w...", "end";
    // "body <level> <name> x y heading hp hpmax removed [xp]" for persons the original files cannot hold, each followed by
    // "carry <level> <name> template quantity condition charges flags label" per item it carries;
    // "pose <level> <name> frozen mcaptime [flags]": a person still frozen (FreezeC), in its mcap capture, or with
    // Lock / CannotBeHit / MakeInvisible flags (PersonPose.Flags; absent in older files);
    // "pstart <level>": the level the files' PSTART persons belong to when it is not the header's
    // (SaveGameFiles.PersonsLevel; only written by rebuild saves of 2026-10-26, before PSTART/LSTART moves; still read);
    // "pheader": they do belong to the header's level (written since 2026-12-30). A sidecar with neither line is an
    // older one, for which OriginalSave.InferPersonsLevel looks at the names;
    // "aistale": s_ai.sav's actor records no longer match the persons (SaveGameFiles.AiMatchesPersons), so the
    // PSTART persons' positions are in "body" lines;
    // "daze <seconds>": what is left of the hero's mshrm_trippy confusion sequence (the original keeps it in s_ai.sav);
    // "hero <level> <x> <y> <heading>": where the hero stood, written when the original files cannot say it (their
    // camera focus names another g_obj_table index, e.g. an aistale save; OriginalSave.FocusHolds).
    public static class ControlSaveFile
    {
        public const string Name = "s_rebuild.sav";
        const string Magic = "SBCONTROL 1";

        public static string Write(IEnumerable<KeyValuePair<string[], ControlRecord>> persons)
        {
            return Write(persons, null);
        }

        public static string Write(IEnumerable<KeyValuePair<string[], ControlRecord>> persons, IEnumerable<PersonBody> bodies)
        {
            return Write(persons, bodies, null);
        }

        public static string Write(IEnumerable<KeyValuePair<string[], ControlRecord>> persons, IEnumerable<PersonBody> bodies,
            string personsLevel)
        {
            return Write(persons, bodies, personsLevel, false);
        }

        public static string Write(IEnumerable<KeyValuePair<string[], ControlRecord>> persons, IEnumerable<PersonBody> bodies,
            string personsLevel, bool aiStale)
        {
            return Write(persons, bodies, personsLevel, aiStale, null);
        }

        public static string Write(IEnumerable<KeyValuePair<string[], ControlRecord>> persons, IEnumerable<PersonBody> bodies,
            string personsLevel, bool aiStale, IEnumerable<PersonPose> poses)
        {
            StringBuilder b = new StringBuilder();
            b.Append(Magic).Append('\n');
            if (personsLevel != null)
                b.Append("pstart\t").Append(personsLevel).Append('\n');
            else
                b.Append(HeaderLevelLine).Append('\n');
            if (aiStale)
                b.Append("aistale\n");
            if (bodies != null)
                foreach (PersonBody p in bodies)
                {
                    b.Append("body\t").Append(p.Level).Append('\t').Append(p.Name).Append('\t').Append(F(p.X)).Append('\t')
                        .Append(F(p.Y)).Append('\t').Append(F(p.Heading)).Append('\t').Append(p.Hp).Append('\t')
                        .Append(p.HpMax).Append('\t').Append(p.Removed ? 1 : 0);
                    if (p.HasExperienceValue)
                        b.Append('\t').Append(p.ExperienceValue);
                    b.Append('\n');
                    foreach (PersonBodyItem it in p.Items)
                        b.Append("carry\t").Append(p.Level).Append('\t').Append(p.Name).Append('\t').Append(it.Template).Append('\t')
                            .Append(it.Quantity).Append('\t').Append(it.Condition).Append('\t').Append(it.Charges).Append('\t')
                            .Append(it.Flags).Append('\t').Append(it.Label).Append('\n');
                }
            if (poses != null)
                foreach (PersonPose p in poses)
                    b.Append("pose\t").Append(p.Level).Append('\t').Append(p.Name).Append('\t').Append(p.Frozen ? 1 : 0)
                        .Append('\t').Append(F(p.McapTime)).Append('\t').Append(p.Flags).Append('\n');
            foreach (KeyValuePair<string[], ControlRecord> p in persons)
            {
                ControlRecord c = p.Value;
                b.Append("person\t").Append(p.Key[0]).Append('\t').Append(p.Key[1]).Append('\t').Append(c.Done ? 1 : 0)
                    .Append(c.Assumed ? "\tassumed\n" : "\n");
                b.Append("state");
                foreach (float f in c.State)
                    b.Append('\t').Append(f.ToString("R", CultureInfo.InvariantCulture));
                b.Append('\n');
                foreach (ControlLine l in c.Lines)
                {
                    b.Append("line\t").Append(l.X.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(l.Y.ToString("R", CultureInfo.InvariantCulture));
                    foreach (string w in l.Words)
                        b.Append('\t').Append(w);
                    b.Append('\n');
                }
                b.Append("end\n");
            }
            return b.ToString();
        }

        static string F(float f) { return f.ToString("R", CultureInfo.InvariantCulture); }

        const string HeaderLevelLine = "pheader";

        // The sidecar says that the PSTART persons are the header level's.
        public static bool PersonsOnHeaderLevel(string text)
        {
            return text != null && Array.Exists(text.Split('\n'), l => l.TrimEnd('\r') == HeaderLevelLine);
        }

        // The "pstart" level, or null (none written: PSTART is the header's level, or an older sidecar).
        public static string ReadPersonsLevel(string text)
        {
            if (text == null)
                return null;
            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].TrimEnd('\r') != Magic)
                return null;
            foreach (string raw in lines)
            {
                string[] t = raw.TrimEnd('\r').Split('\t');
                if (t[0] == "pstart" && t.Length >= 2 && t[1].Length > 0)
                    return t[1];
            }
            return null;
        }

        // The text with a "daze" line added (seconds <= 0: unchanged).
        public static string WithDaze(string text, float seconds)
        {
            if (seconds <= 0)
                return text;
            return text + "daze\t" + F(seconds) + "\n";
        }

        // The text with a "hero" line added.
        public static string WithHero(string text, string level, float x, float y, float heading)
        {
            return text + "hero\t" + level + "\t" + F(x) + "\t" + F(y) + "\t" + F(heading) + "\n";
        }

        // The "hero" line: level and x, y, heading; false when there is none.
        public static bool ReadHero(string text, out string level, out float x, out float y, out float heading)
        {
            level = null;
            x = y = heading = 0;
            if (text == null)
                return false;
            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].TrimEnd('\r') != Magic)
                return false;
            foreach (string raw in lines)
            {
                string[] t = raw.TrimEnd('\r').Split('\t');
                if (t[0] == "hero" && t.Length >= 5 && t[1].Length > 0
                    && float.TryParse(t[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    && float.TryParse(t[3], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                    && float.TryParse(t[4], NumberStyles.Float, CultureInfo.InvariantCulture, out heading))
                {
                    level = t[1];
                    return true;
                }
            }
            return false;
        }

        // The "daze" seconds, 0 when none.
        public static float ReadDaze(string text)
        {
            if (text == null)
                return 0;
            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].TrimEnd('\r') != Magic)
                return 0;
            foreach (string raw in lines)
            {
                string[] t = raw.TrimEnd('\r').Split('\t');
                float v;
                if (t[0] == "daze" && t.Length >= 2 && float.TryParse(t[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0)
                    return v;
            }
            return 0;
        }

        // The "aistale" line.
        public static bool ReadAiStale(string text)
        {
            if (text == null)
                return false;
            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].TrimEnd('\r') != Magic)
                return false;
            foreach (string raw in lines)
                if (raw.TrimEnd('\r') == "aistale")
                    return true;
            return false;
        }

        public static List<PersonPose> ReadPoses(string text)
        {
            List<PersonPose> list = new List<PersonPose>();
            if (text == null)
                return list;
            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].TrimEnd('\r') != Magic)
                return list;
            foreach (string raw in lines)
            {
                string[] t = raw.TrimEnd('\r').Split('\t');
                if (t[0] != "pose" || t.Length < 5)
                    continue;
                PersonPose p = new PersonPose();
                p.Level = t[1];
                p.Name = t[2];
                p.Frozen = t[3] == "1";
                p.McapTime = float.Parse(t[4], CultureInfo.InvariantCulture);
                if (t.Length > 5)
                    p.Flags = int.Parse(t[5], CultureInfo.InvariantCulture);
                list.Add(p);
            }
            return list;
        }

        public static List<PersonBody> ReadBodies(string text)
        {
            List<PersonBody> list = new List<PersonBody>();
            if (text == null)
                return list;
            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].TrimEnd('\r') != Magic)
                return list;
            foreach (string raw in lines)
            {
                string[] t = raw.TrimEnd('\r').Split('\t');
                if (t[0] == "carry" && t.Length >= 9)
                {
                    PersonBody owner = list.Count > 0 ? list[list.Count - 1] : null;
                    if (owner == null || owner.Level != t[1] || owner.Name != t[2])
                        continue;
                    PersonBodyItem it = new PersonBodyItem();
                    it.Template = t[3];
                    it.Quantity = int.Parse(t[4], CultureInfo.InvariantCulture);
                    it.Condition = int.Parse(t[5], CultureInfo.InvariantCulture);
                    it.Charges = int.Parse(t[6], CultureInfo.InvariantCulture);
                    it.Flags = int.Parse(t[7], CultureInfo.InvariantCulture);
                    it.Label = t[8];
                    owner.Items.Add(it);
                    continue;
                }
                if (t[0] != "body" || t.Length < 9)
                    continue;
                PersonBody p = new PersonBody();
                p.Level = t[1];
                p.Name = t[2];
                p.X = float.Parse(t[3], CultureInfo.InvariantCulture);
                p.Y = float.Parse(t[4], CultureInfo.InvariantCulture);
                p.Heading = float.Parse(t[5], CultureInfo.InvariantCulture);
                p.Hp = int.Parse(t[6], CultureInfo.InvariantCulture);
                p.HpMax = int.Parse(t[7], CultureInfo.InvariantCulture);
                p.Removed = t[8] == "1";
                if (t.Length > 9)
                {
                    p.ExperienceValue = int.Parse(t[9], CultureInfo.InvariantCulture);
                    p.HasExperienceValue = true;
                }
                list.Add(p);
            }
            return list;
        }

        // (level, name) -> record; empty for a missing or foreign file.
        public static List<KeyValuePair<string[], ControlRecord>> Read(string text)
        {
            List<KeyValuePair<string[], ControlRecord>> list = new List<KeyValuePair<string[], ControlRecord>>();
            if (text == null)
                return list;
            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].TrimEnd('\r') != Magic)
                return list;
            ControlRecord cur = null;
            bool assumed = false;
            foreach (string raw in lines)
            {
                string[] t = raw.TrimEnd('\r').Split('\t');
                switch (t[0])
                {
                    case "person":
                        if (t.Length < 4)
                            break;
                        cur = new ControlRecord();
                        cur.Done = t[3] == "1";
                        assumed = t.Length > 4 && t[4] == "assumed";
                        list.Add(new KeyValuePair<string[], ControlRecord>(new[] { t[1], t[2] }, cur));
                        break;
                    case "state":
                        if (cur != null)
                            for (int i = 1; i < t.Length; i++)
                                cur.State.Add(float.Parse(t[i], CultureInfo.InvariantCulture));
                        break;
                    case "line":
                        if (cur != null && t.Length >= 4)
                        {
                            ControlLine l = new ControlLine();
                            l.Assumed = assumed;
                            l.X = float.Parse(t[1], CultureInfo.InvariantCulture);
                            l.Y = float.Parse(t[2], CultureInfo.InvariantCulture);
                            l.Words = new string[t.Length - 3];
                            Array.Copy(t, 3, l.Words, 0, l.Words.Length);
                            cur.Lines.Add(l);
                        }
                        break;
                    case "end":
                        cur = null;
                        break;
                }
            }
            return list;
        }
    }
}
