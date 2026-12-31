// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Interaction;

namespace Soulbringer.World
{
    // Game-wide state that outlives a level: what a save game holds. Engine-free plain data with a stable text form
    // (Write/Read), docs/mechanics/save-state.md. Sections so far: doors.
    public class WorldState
    {
        public const int FormatVersion = 1;

        public DoorTable Doors = new DoorTable();
        public MineCarts MineCarts = new MineCarts();
        public Soulbringer.Fx.GlowFountains GlowFountains = new Soulbringer.Fx.GlowFountains();
        // The level scripts' flag table (gd_/gt_/mj_ ...), shared by the ScriptEngine. Not written by Write yet.
        public Soulbringer.Scripting.ScriptFlags Flags = new Soulbringer.Scripting.ScriptFlags();
        // The hero's belongings (GameObj "P": backpack, equipment, purse) and stats kept across levels.
        public Soulbringer.Items.Inventory Player = new Soulbringer.Items.Inventory();
        public int Hp = 100, HpMax = 100, Mana = 100, ManaMax = 100;
        public readonly float[] ElementShares = { 0.2f, 0.2f, 0.2f, 0.2f, 0.2f };
        public QuestLog Quests = new QuestLog();
        // The hex-stone travel network (AddHexStone / ActivateHexStone; s_script HEX_STONE_START). docs/mechanics/map.md
        public HexStoneList HexStones = new HexStoneList();
        public Soulbringer.Ui.Compass Compass = new Soulbringer.Ui.Compass();
        public List<Soulbringer.Formats.Save.SaveModelSwap> ModelSwaps = new List<Soulbringer.Formats.Save.SaveModelSwap>();
        // The hero's model stage as SetPCModel stored it (g_player_stage_name 0x1e4cfc8, s_script.sav header); null =
        // pcstage1 (new game, ClearPCModel). Character.HeroStage turns it into the model directory.
        public string HeroStage;
        // Loaded with the rebuild's sidecar (s_rebuild.sav): the persons' controllers came with the save.
        public bool HasControlRecords;
        // The cinfo profiles' identified / destiny flags (s_script CHAR_PROFMAN); empty for a new game (cinfo.dat values).
        // The hero's script flags (PersonPose bits): MakeInvisible is GameObj +0xa8 bit 1 in s_main; Lock / CannotBeHit
        // (the ai body, s_ai.sav in the original) ride in the sidecar's "pose - P" line.
        public int HeroFlags;
        public List<Soulbringer.Formats.Save.SaveProfile> Profiles = new List<Soulbringer.Formats.Save.SaveProfile>();

        public string PersonModel(string person, string original)
        {
            foreach (var swap in ModelSwaps)
                if (string.Equals(person, swap.Person, StringComparison.OrdinalIgnoreCase)) return swap.Model;
            return original;
        }
        // Items lying on any level (Item.Level, map position) and the nwobj.dat placement list with its enabled /
        // placed flags (docs/mechanics/world-items.md). MapFromBase: MapItems were read from Base (their SaveIndex
        // records are Base's map entities); false for a new game, whose first save replaces the template's items.
        public List<Soulbringer.Items.Item> MapItems = new List<Soulbringer.Items.Item>();
        public Soulbringer.Items.WorldObjectList WorldObjects = new Soulbringer.Items.WorldObjectList();
        public bool MapFromBase;
        public HashSet<int> MapKeepRaw = new HashSet<int>();   // Base map entities the rebuild could not decode: kept as they are
        // The hero's attributes live with the hero: Player.Stats (HeroStats, docs/mechanics/stats.md).
        // Effective strength (+0x22: base + equipment + timed modifiers), the carry limit's input.
        public int EffectiveStrength()
        {
            return Player.Stats.Effective(Soulbringer.Progress.HeroStats.Strength, Player);
        }

        // Experience (GameObj +0x34), level (+0x38) and unspent stat points (0x6b84b4, MACSTART):
        // docs/mechanics/experience.md, Soulbringer.Progress.Experience.
        public uint Experience;
        public int PlayerLevel = 1;
        public int StatPoints = Soulbringer.Progress.Experience.StartStatPoints;
        public uint RememberedExperience;
        // g_game_time (MISCSTART; the script engine's clock), the ten sequence slots (MACSTART, action ids) and the
        // HUD item selector (ADSTART): docs/formats/savegame.md 6.1, HeroSave.
        public double GameTime;
        public List<int>[] Combos = HeroSave.NewCombos();
        // The raw sequence records behind Combos (names, loop marks, source items): the combo screen edits them,
        // HeroSave writes them back (docs/mechanics/combo-screen.md). Use Book(), which binds Combos to it.
        public Soulbringer.Combat.ComboBook ComboBook;

        public Soulbringer.Combat.ComboBook Book()
        {
            if (ComboBook == null)
                ComboBook = Soulbringer.Combat.ComboBook.FromLists(Combos);
            ComboBook.Lists = Combos;
            return ComboBook;
        }
        // The ground point last clicked for a combo's spell and whether there is one (0x36710d8 x, 0x36710da y, 0x36710dc
        // flag: MISCSTART's first 6 bytes). Every later cursor row of a combo is cast there (combo-screen.md A5b).
        public ushort ComboPointX, ComboPointY, ComboPointSet;
        // The object-effect queue (poison / regeneration ticks) as MISCSTART stores it: 0x24-byte records
        // (CombatSystem.ExportObjectEffects). Null: never synced, the save's queue is left as it is.
        public List<byte[]> ObjectEffectQueue;
        // Persons' alignments by script name (s_script CHARINFO +0x18, g_npc_info_list 0x35565c4: 1 good, 0 bad), as
        // a loaded save had them or SetGoodBad changed them; a person not listed takes its cinfo archetype's.
        public Dictionary<string, bool> Alignments = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        // The timed stat modifiers of persons other than the hero (MISCSTART 0x35559a4 records not named "P"): after a
        // load the save's, after SyncWorld the current level's live ones. Null: unknown, the file's records stay.
        public List<Soulbringer.Progress.StatModifier> NpcModifiers;
        // A level was left (or the state is a new game) since Base was read or written: every level entry resets the
        // effect pool and drops other objects' modifiers (level_unload_objects_to_limbo 0x58eec0, fx_reset_state), so
        // Base's records of them are stale.
        public bool LeftLevelSinceBase = true;
        // EMSTART emitters the rebuild simulates (scripted fire / burn, daze sparks, vomit; Fx/FxEmitterSave.cs). Null:
        // never synced, the save's records are left as they are.
        public List<Soulbringer.Fx.SavedFxEmitter> FxEmitters;
        // The drunken camera roll (MISCSTART intensity / phase after the object-effect queue; CAMSTART dwords 12 / 13
        // roll and roll goal). HasShake: read from or synced for a save (else the file's values are kept).
        public bool HasShake;
        public float ShakeIntensity, ShakePhase, ShakeRoll, ShakeRollGoal;
        // Seconds left of the hero's mshrm_trippy confusion sequence (rebuild sidecar s_rebuild.sav "daze" line: the
        // original keeps it in s_ai.sav's actor record, priority slot +0x134, which the rebuild does not decode).
        public float HeroDazeSeconds;
        public Soulbringer.Items.HudItems HudItems = new Soulbringer.Items.HudItems();
        public HudLoad HudLoaded;
        // The merchants and their stock (SHOPSSTART; docs/mechanics/shops.md).
        public Soulbringer.Items.ShopTable Shops = Soulbringer.Items.ShopTable.Defaults();   // RememberEP's copy (0x1e786a0; the original saves it in its logic section)
        // Where the game is: level directory, the point / tele entry to start at, and an explicit position when a
        // save knows one (HasPosition).
        public string Level;
        public string EntryPoint;
        // 0x1e786a8: HideTeleportNames sets 1, ShowTeleportNames 0; saved in LASTTELE_START. Non-zero hides the
        // teleport banner (ui_message_set_current_by_key 0x54c434). The rebuild has no teleport banner yet.
        public int HideTeleportNames;
        public bool HasPosition;
        public float X, Y, Heading;
        // The original save files this state was loaded from (or will be written over): keeps every section the
        // rebuild does not model (AI state, NPCs, world items...) byte for byte. docs/formats/savegame.md 6.
        public Soulbringer.Formats.Save.SaveGameFiles Base;
        // Every level's persons as the save had them (s_main PSTART / LSTART, positions of the current level's
        // from s_ai.sav), kept up to date by the play session. LevelSlots: paths.dat order (LSTART group index).
        public SavedPersonList Persons = new SavedPersonList();
        public List<string> LevelSlots = new List<string>();

        // The level slot past paths.dat's levels (index = the level count, byte 0x34fac14): RemoveC parks a person
        // there (obj_send_to_limbo_by_name_current_level 0x4d92d4), no level entry restores it and PlaceC on any
        // level finds it (obj_place_or_spawn_by_name 0x5c9640). Its LSTART group loads as this name.
        public string LimboLevel()
        {
            return "#" + LevelSlots.Count;
        }
        // The current level's map size in cells (<map>.hed width / height; s_main IMID has one dword per cell). Set by
        // SaveService.Save; 0 = unknown (the files' array is kept).
        public int MapCellsWide, MapCellsHigh;
        // The game data the state was made from (level scripts for SaveService.ReadControls' legacy person check).
        public IFileSystem Files;

        // A new game: every level's doors as shipped.
        public static WorldState NewGame(IFileSystem fs)
        {
            WorldState w = new WorldState();
            w.Doors = DoorTable.Load(fs);
            w.LevelSlots = LevelSlotTable.Load(fs);
            w.Files = fs;
            w.WorldObjects = Soulbringer.Items.WorldObjectList.Load(fs);
            return w;
        }

        // A new game's hero: the cinfo.dat "P" profile's starting items (gold to the purse), as the original's
        // person creation does. was: char_profile_load_from_stream (0x644650) -> person creation
        public void GiveStartingItems(IFileSystem fs, Soulbringer.Items.ItemCatalog items)
        {
            if (items == null || !fs.Exists("data/cinfo.dat"))
                return;
            foreach (Soulbringer.Formats.Text.CharacterProfile p in Soulbringer.Formats.Text.CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat")))
            {
                if (p.Name != "P")
                    continue;
                foreach (Soulbringer.Formats.Text.CharacterItem ci in p.Items)
                {
                    Soulbringer.Formats.Items.ItemDef d = items.Find(ci.Name);
                    if (d != null)
                        Player.Give(Soulbringer.Items.Item.Create(d, "P", ci.Count));
                }
                return;
            }
        }

        public void Write(TextWriter o)
        {
            o.Write("SBWORLD " + FormatVersion + "\n");
            o.Write("DOORS " + Doors.Entries.Count + "\n");
            foreach (DoorEntry e in Doors.Entries)
            {
                o.Write("DOOR " + e.Level + " " + e.Name + " " + ((int)e.State).ToString(CultureInfo.InvariantCulture) + " " +
                    e.Flags.ToString(CultureInfo.InvariantCulture) + " " + e.Speed.ToString("R", CultureInfo.InvariantCulture) + " " +
                    e.Progress.ToString("R", CultureInfo.InvariantCulture) + "\n");
            }
            o.Write("END\n");
        }

        public string WriteToString()
        {
            StringWriter w = new StringWriter(CultureInfo.InvariantCulture);
            Write(w);
            return w.ToString();
        }

        public static WorldState Read(string text)
        {
            WorldState w = new WorldState();
            string[] lines = text.Split('\n');
            int i = 0;
            string[] f = Fields(lines, ref i);
            if (f.Length != 2 || f[0] != "SBWORLD")
                throw new FormatException("world state: expected SBWORLD header");
            int version = Int(f[1]);
            if (version != FormatVersion)
                throw new FormatException("world state: unsupported version " + version);
            while (true)
            {
                f = Fields(lines, ref i);
                if (f == null)
                    throw new FormatException("world state: missing END");
                if (f[0] == "END")
                    break;
                if (f[0] != "DOORS" || f.Length != 2)
                    throw new FormatException("world state: unknown section " + f[0]);
                int n = Int(f[1]);
                for (int k = 0; k < n; k++)
                {
                    f = Fields(lines, ref i);
                    if (f == null || f.Length != 7 || f[0] != "DOOR")
                        throw new FormatException("world state: bad door line " + k);
                    DoorEntry e = new DoorEntry();
                    e.Level = f[1];
                    e.Name = f[2];
                    e.State = (DoorState)Int(f[3]);
                    e.Flags = Int(f[4]);
                    e.Speed = float.Parse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture);
                    e.Progress = float.Parse(f[6], NumberStyles.Float, CultureInfo.InvariantCulture);
                    w.Doors.Entries.Add(e);
                }
            }
            return w;
        }

        // The next non-empty line's fields, or null at the end.
        static string[] Fields(string[] lines, ref int i)
        {
            while (i < lines.Length)
            {
                string[] f = lines[i++].Split(new char[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (f.Length > 0)
                    return f;
            }
            return null;
        }

        static int Int(string s)
        {
            return int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }
    }
}
