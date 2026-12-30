// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;

namespace Soulbringer.World
{
    // The save/load menu's slots in the original layout: <dir>/save.dat (five headers) and <dir>/save<N>/s_main.sav,
    // s_script.sav, s_ai.sav. Saves go to SaveDir (SB_SAVE_DIR, default PlayerFolder save; use
    // a writable copy of data/save for shared original-format slots). Reading falls back to the install's data/save
    // when SaveDir has no save.dat yet; the install is never written. docs/formats/savegame.md 6.
    public class SaveService
    {
        public const string DirVariable = "SB_SAVE_DIR";
        public string SaveDir;
        public string FallbackDir;      // read-only: the install's data/save (templates, original AI bases)
        // The load menu lists the original game's own saves (slots 0-4 of OriginalListDir, else FallbackDir) while
        // SaveDir has no save.dat. The game turns this on only with --original-saves [DIR] / SB_ORIGINAL_SAVES.
        public bool ShowOriginalSaves = true;
        public string OriginalListDir;
        public static bool OriginalSavesOption;
        public static string OriginalSavesDirOption;
        public const string OriginalSavesVariable = "SB_ORIGINAL_SAVES";

        string ListFallback()
        {
            return ShowOriginalSaves ? (OriginalListDir ?? FallbackDir) : null;
        }

        public static SaveService FromEnvironment(IFileSystem fs)
        {
            SaveService s = new SaveService();
            OriginalSave.UseFiles(fs);
            s.SaveDir = Environment.GetEnvironmentVariable(DirVariable);
            if (string.IsNullOrEmpty(s.SaveDir))
                s.SaveDir = Soulbringer.Formats.IO.PlayerFolder.File("save");
            GameFileSystem g = fs as GameFileSystem;
            if (g != null)
                s.FallbackDir = Path.Combine(g.GameDir, "data", "save");
            string env = Environment.GetEnvironmentVariable(OriginalSavesVariable);
            s.ShowOriginalSaves = OriginalSavesOption || !string.IsNullOrEmpty(env);
            s.OriginalListDir = !string.IsNullOrEmpty(OriginalSavesDirOption) ? OriginalSavesDirOption :
                (!string.IsNullOrEmpty(env) && env != "1" ? env : null);
            return s;
        }

        // The directory the menu lists: SaveDir once it has a save.dat, else (when shown) the original saves'.
        public string ReadDir()
        {
            string f = ListFallback();
            if (File.Exists(Path.Combine(SaveDir, "save.dat")) || f == null || !File.Exists(Path.Combine(f, "save.dat")))
                return SaveDir;
            return f;
        }

        public SaveSlotIndex ReadIndex()
        {
            string f = Path.Combine(ReadDir(), "save.dat");
            if (!File.Exists(f))
                return new SaveSlotIndex();
            try
            {
                return SaveSlotIndex.Read(File.ReadAllBytes(f));
            }
            catch (FormatException)
            {
                return new SaveSlotIndex();
            }
        }

        static readonly JsonSerializerOptions MetadataOptions = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };

        public List<SaveEntry> ReadEntries()
        {
            List<SaveEntry> entries = new List<SaveEntry>();
            SaveSlotIndex index = ReadIndex();
            for (int i = 0; i < SaveSlotIndex.SlotCount; i++)
            {
                SaveSlotHeader h = index.Slots[i];
                entries.Add(new SaveEntry { Id = i, Name = h.IsEmpty() ? "Empty" : h.Name,
                    PlayerLevel = h.PlayerLevel, Time = (uint)h.Time, Provenance = h.IsEmpty() ? "" : SlotProvenance(i),
                    Incomplete = h.IsEmpty() ? null : SlotIncomplete(i) });
            }
            if (Directory.Exists(SaveDir))
            {
                foreach (string dir in Directory.GetDirectories(SaveDir, "save*"))
                {
                    int id;
                    if (!int.TryParse(Path.GetFileName(dir).Substring(4), out id) || id < 5 ||
                        !File.Exists(Path.Combine(dir, SaveGameFiles.MainName))) continue;
                    string meta = Path.Combine(dir, "entry.json");
                    SaveEntry e = File.Exists(meta) ? JsonSerializer.Deserialize<SaveEntry>(File.ReadAllText(meta), MetadataOptions) : null;
                    if (e == null) e = new SaveEntry { Name = "Save " + id };
                    e.Id = id;
                    e.Provenance = SaveProvenance.Infer(e);
                    entries.Add(e);
                }
            }
            entries.Sort();
            return entries;
        }

        System.Collections.Generic.List<string> SlotIncomplete(int slot)
        {
            string local = Path.Combine(SaveDir, SaveSlotIndex.SlotDirectory(slot));
            if (!File.Exists(Path.Combine(local, SaveGameFiles.MainName)))
                return null;
            SaveEntry e = ReadEntry(local);
            return e != null ? e.Incomplete : null;
        }

        // Slots 0-4: written by the rebuild when SaveDir has the files (entry.json may say otherwise), else the
        // install's own data/save, which only the original exe writes.
        string SlotProvenance(int slot)
        {
            string local = Path.Combine(SaveDir, SaveSlotIndex.SlotDirectory(slot));
            if (!File.Exists(Path.Combine(local, SaveGameFiles.MainName)))
                return ReadDir() != SaveDir ? SaveProvenance.Original : "";
            SaveEntry e = ReadEntry(local);
            return e != null && !string.IsNullOrEmpty(e.Provenance) ? e.Provenance : SaveProvenance.Rebuild;
        }

        public static SaveEntry ReadEntry(string dir)
        {
            string meta = Path.Combine(dir, "entry.json");
            if (!File.Exists(meta)) return null;
            try
            {
                return JsonSerializer.Deserialize<SaveEntry>(File.ReadAllText(meta), MetadataOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public int NextSlot()
        {
            int id = 5;
            while (Directory.Exists(Path.Combine(SaveDir, SaveSlotIndex.SlotDirectory(id)))) id++;
            return id;
        }

        string SlotPath(int slot)
        {
            string local = Path.Combine(SaveDir, SaveSlotIndex.SlotDirectory(slot));
            if (slot >= 5 || File.Exists(Path.Combine(local, SaveGameFiles.MainName))) return local;
            return Path.Combine(ListFallback() ?? FallbackDir ?? SaveDir, SaveSlotIndex.SlotDirectory(slot));
        }

        public static void WriteEntry(string dir, SaveEntry entry)
        {
            File.WriteAllText(Path.Combine(dir, "entry.json"), JsonSerializer.Serialize(entry, MetadataOptions));
        }

        // library: the save library being imported from, or null.
        void CheckWritable(string library)
        {
            string target = Path.GetFullPath(SaveDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (Inside(target, FallbackDir) || Inside(target, library))
                throw new IOException("Save destination must be outside the original installation and the save library: both are only read.");
        }

        static bool Inside(string target, string dir)
        {
            return dir != null &&
                target.StartsWith(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        // Copies only the selected folder. The library is always read-only, including its index.
        public List<SaveEntry> ImportLibrary(string library)
        {
            CheckWritable(library);
            library = Path.TrimEndingDirectorySeparator(Path.GetFullPath(library));
            List<SaveEntry> imported = new List<SaveEntry>();
            HashSet<string> sources = new HashSet<string>(StringComparer.Ordinal);
            foreach (SaveEntry entry in ReadEntries())
                if (!string.IsNullOrEmpty(entry.Source)) sources.Add(entry.Source);
            string[] dirs = File.Exists(Path.Combine(library, "meta.json")) ? new[] { library } : Directory.GetDirectories(library);
            Array.Sort(dirs, StringComparer.Ordinal);
            foreach (string dir in dirs)
            {
                string meta = Path.Combine(dir, "meta.json");
                if (!File.Exists(meta) || sources.Contains(Path.GetFileName(dir))) continue;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(meta)))
                {
                    JsonElement root = doc.RootElement;
                    string slot = root.GetProperty("slot").GetString();
                    int number;
                    if (slot == null || !slot.StartsWith("save", StringComparison.Ordinal) || !int.TryParse(slot.Substring(4), out number))
                        throw new FormatException("Invalid library slot: " + slot);
                    string source = Path.Combine(dir, "save", slot);
                    SaveGameFiles files = SaveGameFiles.ReadDirectory(source); // validate before copying
                    SaveEntry e = new SaveEntry();
                    e.Id = NextSlot();
                    e.Name = root.GetProperty("display_name").GetString();
                    JsonElement value;
                    if (root.TryGetProperty("note", out value)) e.Note = value.GetString();
                    if (root.TryGetProperty("saved_at", out value) && value.ValueKind == JsonValueKind.Number) e.Time = value.GetInt64();
                    e.Library = true;
                    e.Source = Path.GetFileName(dir);
                    e.Provenance = SaveProvenance.FromLibraryMeta(root);
                    PersonRecord player = files.Main.Player();
                    e.PlayerLevel = player != null ? player.Level : (short)1;
                    string target = Path.Combine(SaveDir, SaveSlotIndex.SlotDirectory(e.Id));
                    Directory.CreateDirectory(target);
                    foreach (string file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)), false);
                    WriteEntry(target, e);
                    imported.Add(e);
                    sources.Add(e.Source);
                }
            }
            return imported;
        }

        // `sbtool savelib classify`: the provenance every slot directory in SaveDir should have. A library entry keeps
        // its library class only while its three files still equal the library's (else the rebuild re-saved it);
        // a library entry whose source is gone is untrusted (decompile); everything else was written by the rebuild.
        public List<SaveClassification> Classify(string library)
        {
            List<SaveClassification> result = new List<SaveClassification>();
            if (!Directory.Exists(SaveDir)) return result;
            string[] dirs = Directory.GetDirectories(SaveDir, "save*");
            Array.Sort(dirs, StringComparer.Ordinal);
            foreach (string dir in dirs)
            {
                int id;
                if (!int.TryParse(Path.GetFileName(dir).Substring(4), out id) || !File.Exists(Path.Combine(dir, SaveGameFiles.MainName))) continue;
                SaveClassification c = new SaveClassification();
                c.Id = id;
                c.Dir = dir;
                c.Entry = ReadEntry(dir);
                c.Current = c.Entry != null ? c.Entry.Provenance : "";
                if (c.Entry == null || !c.Entry.Library || string.IsNullOrEmpty(c.Entry.Source))
                {
                    c.Proposed = SaveProvenance.Rebuild;
                    c.Reason = "written by the rebuild";
                }
                else
                {
                    string source = library != null ? Path.Combine(library, c.Entry.Source) : null;
                    string files = source != null ? LibrarySlotDir(source) : null;
                    if (files == null)
                    {
                        c.Proposed = SaveProvenance.Decompile;
                        c.Reason = "library source " + c.Entry.Source + " not found: untrusted";
                    }
                    else if (!SameFiles(files, dir))
                    {
                        c.Proposed = SaveProvenance.Rebuild;
                        c.Reason = "re-saved by the rebuild over library " + c.Entry.Source;
                    }
                    else
                    {
                        c.Proposed = SaveProvenance.FromLibraryDir(source);
                        c.Reason = "library " + c.Entry.Source + (c.Proposed == SaveProvenance.Original ? " (pristine Steam save)" : " (decompile playtest)");
                    }
                }
                result.Add(c);
            }
            return result;
        }

        static string LibrarySlotDir(string source)
        {
            string meta = Path.Combine(source, "meta.json");
            if (!File.Exists(meta)) return null;
            using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(meta)))
            {
                JsonElement slot;
                if (!doc.RootElement.TryGetProperty("slot", out slot) || slot.ValueKind != JsonValueKind.String) return null;
                string d = Path.Combine(source, "save", slot.GetString());
                return File.Exists(Path.Combine(d, SaveGameFiles.MainName)) ? d : null;
            }
        }

        static bool SameFiles(string a, string b)
        {
            string[] names = { SaveGameFiles.MainName, SaveGameFiles.ScriptName, SaveGameFiles.AiName };
            foreach (string n in names)
            {
                string fa = Path.Combine(a, n), fb = Path.Combine(b, n);
                if (File.Exists(fa) != File.Exists(fb)) return false;
                if (File.Exists(fa) && !File.ReadAllBytes(fa).AsSpan().SequenceEqual(File.ReadAllBytes(fb))) return false;
            }
            return !File.Exists(Path.Combine(b, Soulbringer.Scripting.ControlSaveFile.Name));
        }

        public bool SlotExists(int slot)
        {
            return File.Exists(Path.Combine(SlotPath(slot), SaveGameFiles.MainName));
        }

        // Loads slot into a new WorldState (doors from the save, flags, quests, hero), or null with an error.
        public WorldState Load(IFileSystem fs, ItemCatalog items, int slot, out string error)
        {
            string dir = SlotPath(slot);
            WorldState w = LoadDirectory(fs, items, dir, out error);
            if (w != null)
            {
                SaveEntry entry = ReadEntry(dir);
                Soulbringer.Play.PlayEvents.Emit("load", slot.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    entry != null ? (string.IsNullOrEmpty(entry.Provenance) ? entry.Source : entry.Provenance) : null);
            }
            return w;
        }

        // Loads one slot directory (its files, entry.json and sidecar; nothing is written), or null with an error.
        public static WorldState LoadDirectory(IFileSystem fs, ItemCatalog items, string dir, out string error)
        {
            error = null;
            OriginalSave.UseFiles(fs);
            try
            {
                SaveGameFiles files = SaveGameFiles.ReadDirectory(dir);
                WorldState w = WorldState.NewGame(fs);
                OriginalSave.Load(files, items, w);
                ReadControls(dir, w, items);
                return w;
            }
            catch (Exception e)
            {
                error = "Cannot load " + dir + ": " + e.Message;
                return null;
            }
        }

        // Saves the session into slot: the live state is written over the files it was loaded from or, for a game
        // started in the rebuild, over a template (another existing save, preferring one of the same level).
        public bool Save(PlaySession play, int slot, string name, out string error)
        {
            bool quick = IsQuickSlot(slot);
            bool ok = Save(play, slot, name, quick, out error);
            if (ok) Soulbringer.Play.PlayEvents.Emit("save", slot.ToString(System.Globalization.CultureInfo.InvariantCulture), quick ? "quick" : null);
            return ok;
        }

        // The quicksave slot: a normal save<N> directory (N >= 5, original files) whose entry.json has Quick; -1 = none.
        public int QuickSlot()
        {
            foreach (SaveEntry e in ReadEntries())
                if (e.Quick) return e.Id;
            return -1;
        }

        bool IsQuickSlot(int slot)
        {
            if (slot < SaveSlotIndex.SlotCount) return false;
            string meta = Path.Combine(SaveDir, SaveSlotIndex.SlotDirectory(slot), "entry.json");
            if (!File.Exists(meta)) return false;
            try
            {
                SaveEntry e = JsonSerializer.Deserialize<SaveEntry>(File.ReadAllText(meta), MetadataOptions);
                return e != null && e.Quick;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        // F6: overwrites the quicksave slot (created at the next free slot the first time) without a prompt.
        public bool QuickSave(PlaySession play, out string error)
        {
            int slot = QuickSlot();
            if (slot < 0) slot = NextSlot();
            bool ok = Save(play, slot, QuickSaveName, true, out error);
            if (ok) Soulbringer.Play.PlayEvents.Emit("save", slot.ToString(System.Globalization.CultureInfo.InvariantCulture), "quick");
            return ok;
        }

        public const string QuickSaveName = "Quicksave";

        bool Save(PlaySession play, int slot, string name, bool quick, out string error)
        {
            if (slot < SaveSlotIndex.SlotCount) quick = false;
            name = SaveSlotIndex.LimitName(name, SaveSlotIndex.NameChars - 1);
            error = null;
            WorldState w = play.World;
            play.SyncWorld();
            SaveGameFiles files = w.Base;
            if (files == null)
            {
                files = FindTemplate(w.Level);
                if (files == null)
                {
                    error = "No original save to base the files on (put one in " + SaveDir + ")";
                    return false;
                }
            }
            string mapFile = null;
            if (play.Files != null && play.Files.Exists("data/maps.dat"))
            {
                MapsDatEntry e = MapsDat.FindByDirectory(MapsDat.Parse(play.Files.ReadAllText("data/maps.dat")), w.Level);
                if (e != null)
                    mapFile = e.MapFile;
            }
            if (play.Files != null)
            {
                try
                {
                    LevelObjects lo = LevelObjects.Load(play.Files, w.Level, null);
                    w.MapCellsWide = lo.Width;
                    w.MapCellsHigh = lo.Height;
                }
                catch (Exception)
                {
                    w.MapCellsWide = w.MapCellsHigh = 0;
                }
            }
            OriginalSave.Apply(w, files, mapFile, OriginalSave.AiWriter ? OriginalSaveDirs() : null);
            if (files.HeroPlaced != null)
                OriginalSave.SetCameraFocus(files.Main, files.HeroPlaced[0], files.HeroPlaced[1]);   // NF-031 placement
            else
                OriginalSave.SetCameraFocus(files.Main, w.X, w.Y);
            w.Base = files;
            w.LeftLevelSinceBase = false;   // the files now hold this level's effect pool and modifiers
            string target = Path.Combine(SaveDir, SaveSlotIndex.SlotDirectory(slot));
            SaveSlotIndex index = ReadIndex();
            try
            {
                CheckWritable(null);
                files.WriteDirectory(target);
                WriteControls(target, w, OriginalSave.NotInFiles(w, files));
                PersonRecord p = files.Main.Player();
                short level = p != null ? p.Level : (short)1;
                int time = (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (slot < SaveSlotIndex.SlotCount)
                {
                    SaveSlotHeader h = index.Slots[slot];
                    h.Slot = (short)slot;
                    h.Name = name;
                    h.PlayerLevel = level;
                    h.Time = time;
                    File.WriteAllBytes(Path.Combine(SaveDir, "save.dat"), index.Write());
                }
                WriteEntry(target, new SaveEntry { Id = slot, Name = name, PlayerLevel = level, Time = (uint)time, Quick = quick,
                    Provenance = SaveProvenance.Rebuild,
                    Incomplete = files.Incomplete != null && files.Incomplete.Count > 0 ? new System.Collections.Generic.List<string>(files.Incomplete) : null });
            }
            catch (Exception e)
            {
                error = "Cannot save to " + target + ": " + e.Message;
                return false;
            }
            return true;
        }

        // The persons' controllers (rebuild choice, ControlSaveFile): s_rebuild.sav next to the original files, which
        // stay as the original writes them. `bodies`: persons the original files have no record for
        // (OriginalSave.NotInFiles), kept as "body" lines. A slot with neither has no sidecar (an old one is removed).
        public static void WriteControls(string dir, WorldState w)
        {
            WriteControls(dir, w, null);
        }

        public static void WriteControls(string dir, WorldState w, System.Collections.Generic.List<SavedPerson> bodies)
        {
            var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string[], Soulbringer.Scripting.ControlRecord>>();
            foreach (SavedPerson p in w.Persons.Persons)
            {
                if (p.Control != null && !p.Dead && !p.Removed)
                    list.Add(new System.Collections.Generic.KeyValuePair<string[], Soulbringer.Scripting.ControlRecord>(new[] { p.Level, p.Name }, p.Control));
            }
            var body = new System.Collections.Generic.List<Soulbringer.Scripting.PersonBody>();
            if (bodies != null)
                foreach (SavedPerson p in bodies)
                {
                    Soulbringer.Scripting.PersonBody b = new Soulbringer.Scripting.PersonBody();
                    b.Level = p.Level;
                    b.Name = p.Name;
                    b.X = p.X;
                    b.Y = p.Y;
                    b.Heading = p.Heading;
                    b.Hp = p.Hp;
                    b.HpMax = p.HpMax;
                    b.ExperienceValue = p.ExperienceValue;
                    b.HasExperienceValue = p.HasExperienceValue;
                    b.Removed = p.Removed;
                    foreach (Soulbringer.Items.Item it in p.Carried)
                    {
                        if (it == null)
                            continue;
                        Soulbringer.Scripting.PersonBodyItem c = new Soulbringer.Scripting.PersonBodyItem();
                        c.Template = it.Def.Name;
                        c.Label = it.Label ?? "";
                        c.Quantity = it.Quantity;
                        c.Condition = it.Condition;
                        c.Charges = it.Charges;
                        c.Flags = it.Flags;
                        b.Items.Add(c);
                    }
                    body.Add(b);
                }
            var poses = new System.Collections.Generic.List<Soulbringer.Scripting.PersonPose>();
            foreach (SavedPerson p in w.Persons.Persons)
            {
                if (p.Removed || (!p.Frozen && p.McapTime < 0 && p.ScriptFlags == 0))
                    continue;
                Soulbringer.Scripting.PersonPose pose = new Soulbringer.Scripting.PersonPose();
                pose.Level = p.Level;
                pose.Name = p.Name;
                pose.Frozen = p.Frozen;
                pose.Flags = p.ScriptFlags;
                pose.McapTime = p.McapTime;
                poses.Add(pose);
            }
            int heroAi = w.HeroFlags & ~Soulbringer.Scripting.PersonPose.Invisible;
            if (heroAi != 0)
                poses.Add(new Soulbringer.Scripting.PersonPose { Level = HeroPoseLevel, Name = "P", Flags = heroAi });
            string f = Path.Combine(dir, Soulbringer.Scripting.ControlSaveFile.Name);
            string personsLevel = w.Base != null ? w.Base.PersonsLevel : null;
            bool aiStale = w.Base != null && !OriginalSave.AiHoldsPersons(w.Base);
            // the hero's spot, when the files' camera focus does not give it back (OriginalSave.FocusHolds)
            bool hero = w.HasPosition && w.Level != null && w.Base != null && w.Base.Main != null
                && !OriginalSave.FocusHolds(w.Base.Main, w.X, w.Y);
            if (list.Count == 0 && body.Count == 0 && poses.Count == 0 && personsLevel == null && !aiStale && w.HeroDazeSeconds <= 0 && !hero)
            {
                if (File.Exists(f))
                    File.Delete(f);
                return;
            }
            string text = Soulbringer.Scripting.ControlSaveFile.WithDaze(
                Soulbringer.Scripting.ControlSaveFile.Write(list, body, personsLevel, aiStale, poses), w.HeroDazeSeconds);
            if (hero)
                text = Soulbringer.Scripting.ControlSaveFile.WithHero(text, w.Level, w.X, w.Y, w.Heading);
            File.WriteAllText(f, text);
        }

        public const string HeroPoseLevel = "-";   // the hero's Lock / CannotBeHit: "pose - P 0 -1 flags"

        public static void ReadControls(string dir, WorldState w)
        {
            ReadControls(dir, w, null);
        }

        // items: resolves the "carry" lines of body persons (null: they come back without their items).
        public static void ReadControls(string dir, WorldState w, ItemCatalog items)
        {
            string f = Path.Combine(dir, Soulbringer.Scripting.ControlSaveFile.Name);
            if (!File.Exists(f))
                return;
            string text = File.ReadAllText(f);
            w.HasControlRecords = true;
            w.HeroDazeSeconds = Soulbringer.Scripting.ControlSaveFile.ReadDaze(text);
            string heroLevel;
            float hx, hy, hh;
            if (Soulbringer.Scripting.ControlSaveFile.ReadHero(text, out heroLevel, out hx, out hy, out hh)
                && string.Equals(heroLevel, w.Level, StringComparison.OrdinalIgnoreCase))
            {
                w.X = hx;
                w.Y = hy;
                w.Heading = hh;
                w.HasPosition = true;
            }
            // the level of the files' PSTART persons (written since 2026-10-26; older rebuild saves: inferred)
            HashSet<string> pstart = null;
            string legacy = null;
            bool aiStale = w.Base != null && Soulbringer.Scripting.ControlSaveFile.ReadAiStale(text);
            if (aiStale)
            {
                // s_ai.sav does not match the persons: drop what LoadPersons may have read from it; the body
                // lines below carry the PSTART persons' positions
                w.Base.MarkAiStale();
                foreach (PersonRecord r in w.Base.Main.Persons)
                {
                    SavedPerson sp = r.IsPlayer() ? null : w.Persons.Find(w.Base.PersonsLevelName(), r.Name);
                    if (sp != null)
                        sp.HasPosition = false;
                }
            }
            if (w.Base != null)
            {
                string level = Soulbringer.Scripting.ControlSaveFile.ReadPersonsLevel(text);
                if (level == null && !Soulbringer.Scripting.ControlSaveFile.PersonsOnHeaderLevel(text))
                    level = legacy = OriginalSave.InferPersonsLevel(w.Base, w.LevelSlots, w.Files);
                if (level != null && !string.Equals(level, w.Base.Main.LevelName(), StringComparison.OrdinalIgnoreCase))
                    pstart = OriginalSave.MovePersonsToLevel(w, level);
            }
            // persons the original files could not carry first (only those the files really lack: a slot the
            // original rewrote since keeps its own records), then the controllers
            foreach (Soulbringer.Scripting.PersonBody b in Soulbringer.Scripting.ControlSaveFile.ReadBodies(text))
            {
                SavedPerson have = w.Persons.Find(b.Level, b.Name);
                if (have != null)
                {
                    if (aiStale && !have.HasPosition)
                    {
                        have.X = b.X;
                        have.Y = b.Y;
                        have.Heading = b.Heading;
                        have.HasPosition = true;
                    }
                    continue;
                }
                // an older save copied the PSTART level's persons onto every level it was saved on: drop the copies
                if (legacy != null && pstart != null && pstart.Contains(b.Name)
                    && !string.Equals(b.Level, legacy, StringComparison.OrdinalIgnoreCase))
                    continue;
                SavedPerson p = w.Persons.Get(b.Level, b.Name);
                p.X = b.X;
                p.Y = b.Y;
                p.Heading = b.Heading;
                p.HasPosition = true;
                p.Hp = b.Hp;
                p.HpMax = b.HpMax;
                p.ExperienceValue = b.ExperienceValue;
                p.HasExperienceValue = b.HasExperienceValue;
                p.Removed = b.Removed;
                p.Carried.Clear();
                foreach (Soulbringer.Scripting.PersonBodyItem c in b.Items)
                {
                    Soulbringer.Formats.Items.ItemDef def = items != null ? items.Find(c.Template) : null;
                    if (def == null)
                        continue;
                    Soulbringer.Items.Item it = Soulbringer.Items.Item.Create(def, c.Label, c.Quantity);
                    it.Condition = c.Condition;
                    it.Charges = c.Charges;
                    it.Flags = c.Flags;
                    p.Carried.Add(it);
                }
            }
            foreach (var e in Soulbringer.Scripting.ControlSaveFile.Read(text))
            {
                SavedPerson p = w.Persons.Find(e.Key[0], e.Key[1]);
                if (p != null)
                    p.Control = e.Value;
            }
            foreach (Soulbringer.Scripting.PersonPose e in Soulbringer.Scripting.ControlSaveFile.ReadPoses(text))
            {
                if (e.Level == HeroPoseLevel && e.Name == "P")
                {
                    w.HeroFlags = (w.HeroFlags & Soulbringer.Scripting.PersonPose.Invisible) | (e.Flags & ~Soulbringer.Scripting.PersonPose.Invisible);
                    continue;
                }
                SavedPerson p = w.Persons.Find(e.Level, e.Name);
                if (p != null)
                {
                    p.Frozen = e.Frozen;
                    p.McapTime = e.McapTime;
                    p.ScriptFlags = e.Flags;
                }
            }
        }

        // The slot directories whose files the unmodified original wrote (docs/save-provenance.md): SaveDir slots whose
        // entry.json says original, and the install's own slots (save0..save4, the save-1 / save-2 autosaves).
        public List<string> OriginalSaveDirs()
        {
            List<string> list = new List<string>();
            if (Directory.Exists(SaveDir))
            {
                foreach (string d in Directory.GetDirectories(SaveDir, "save*"))
                {
                    SaveEntry e = ReadEntry(d);
                    if (e != null && e.Provenance == SaveProvenance.Original && File.Exists(Path.Combine(d, SaveGameFiles.AiName)))
                        list.Add(d);
                }
            }
            if (FallbackDir != null && Directory.Exists(FallbackDir))
            {
                foreach (string n in new[] { "save0", "save1", "save2", "save3", "save4", "save-1", "save-2" })
                {
                    string d = Path.Combine(FallbackDir, n);
                    if (File.Exists(Path.Combine(d, SaveGameFiles.AiName)))
                        list.Add(d);
                }
            }
            return list;
        }

        // The files a game begun in the rebuild is first saved over (it has none of its own). Their unchanged parts
        // (other levels' persons, world objects, the hero's armour ...) go into the new save as they are, so they must be
        // a save the original itself wrote (docs/save-provenance.md "Templates"): an original-provenance slot
        // (OriginalSaveDirs: the install's data/save, imported originals), the save level's first and of those the least
        // advanced (earliest game time), e.g. the install's new-game autosave save-1 on eriv. Only when there is no
        // original save at all, another slot whose files are complete (TemplateComplete). A slot marked incomplete or
        // whose s_ai.sav does not give its persons back is never a template: broken saves are removed, not worked around.
        SaveGameFiles FindTemplate(string level)
        {
            string dir = TemplateDir(level);
            return dir != null ? SaveGameFiles.ReadDirectory(dir) : null;
        }

        // The slot directory FindTemplate takes for a new game saved on `level`, or null.
        public string TemplateDir(string level)
        {
            string dir = BestTemplate(OriginalSaveDirs(), level, false);
            if (dir != null)
                return dir;
            List<string> other = new List<string>();
            if (Directory.Exists(SaveDir))
                other.AddRange(Directory.GetDirectories(SaveDir, "save*"));
            other.Sort(StringComparer.Ordinal);
            return BestTemplate(other, level, true);
        }

        // The save level's slots before the others, earliest game time first; `check`: complete ones only.
        static string BestTemplate(List<string> dirs, string level, bool check)
        {
            List<string> left = new List<string>();
            List<bool> same = new List<bool>();
            List<double> time = new List<double>();
            foreach (string d in dirs)
            {
                if (!File.Exists(Path.Combine(d, SaveGameFiles.MainName)) || !File.Exists(Path.Combine(d, SaveGameFiles.AiName)))
                    continue;
                if (check && !MarkedComplete(d))
                    continue;
                try
                {
                    SaveMainFile m = SaveMainFile.Read(File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName)));
                    bool sameLevel = string.Equals(m.LevelName(), level, StringComparison.OrdinalIgnoreCase);
                    double t = m.GameTime();
                    left.Add(d);
                    same.Add(sameLevel);
                    time.Add(t);
                }
                catch (Exception)
                {
                }
            }
            while (left.Count > 0)
            {
                int b = 0;
                for (int i = 1; i < left.Count; i++)
                    if ((same[i] && !same[b]) || (same[i] == same[b] && time[i] < time[b]))
                        b = i;
                if (!check || TemplateComplete(left[b]))
                    return left[b];
                left.RemoveAt(b);
                same.RemoveAt(b);
                time.RemoveAt(b);
            }
            return null;
        }

        // No marker of an incomplete save: no NF-032 reasons in entry.json, no sidecar aistale or pstart line (s_ai.sav
        // or PSTART not matching the persons).
        static bool MarkedComplete(string dir)
        {
            SaveEntry e = ReadEntry(dir);
            if (e != null && e.IsIncomplete)
                return false;
            string side = Path.Combine(dir, Soulbringer.Scripting.ControlSaveFile.Name);
            if (!File.Exists(side))
                return true;
            string text = File.ReadAllText(side);
            return !Soulbringer.Scripting.ControlSaveFile.ReadAiStale(text) && Soulbringer.Scripting.ControlSaveFile.ReadPersonsLevel(text) == null;
        }

        // A slot whose files are complete on their own: unmarked, and its s_ai.sav gives the PSTART persons back
        // (OriginalSave.AiHoldsPersons; needs OriginalSave.UseFiles for the parser).
        public static bool TemplateComplete(string dir)
        {
            if (!MarkedComplete(dir))
                return false;
            try
            {
                return OriginalSave.AiHoldsPersons(SaveGameFiles.ReadDirectory(dir));
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public class SaveClassification
    {
        public int Id;
        public string Dir;
        public SaveEntry Entry;       // null: no entry.json
        public string Current;
        public string Proposed;
        public string Reason;
    }
}
