// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Progress;

namespace Soulbringer.World
{
    // Bridge between the original save files (Soulbringer.Formats.Save) and the rebuild's WorldState.
    // Load decodes what the rebuild models; Apply writes it back over the same files, leaving every other byte
    // as it was. docs/formats/savegame.md 6.
    public static class OriginalSave
    {
        // Door record fields in the save's DBODY copy of g_door_table (doors.dat layout).
        const int DoorState = 0x91, DoorFlags = 0x92, DoorName = 0x94, DoorSpeed = 0xb4, DoorProgress = 0xb8, DoorLevel = 0xbd;

        // world: a new-game state (door table from doors.dat) that the save's values are copied into.
        // MACSTART: 16 x 0x208 action slots, 10 x 0x2b0 sequence slots, then the u16 stat points 0x6b84b4.
        public const int StatPointsOffset = 16 * 0x208 + 10 * 0x2b0;

        public const int ShopCount = 0xfcc;

        public static void Load(SaveGameFiles s, ItemCatalog items, WorldState world)
        {
            world.Base = s;
            world.Compass.Names = s.Script.CompassNames();
            world.ModelSwaps = s.Script.ModelSwaps();
            world.HeroStage = s.Script.StageName();   // the hero's outfit reloads with the save (save_read_game_file 0x598190)
            world.Profiles = s.Script.Profiles();
            LoadCompass(s.Main, world.Compass);
            SaveMainFile m = s.Main;
            world.GlowFountains.Load(m.Particles);
            world.MineCarts.LoadEffects(m.Particles);
            world.FxEmitters = Soulbringer.Fx.FxEmitterSave.Load(m);
            world.HeroDazeSeconds = Soulbringer.Fx.FxEmitterSave.InferHeroDaze(world.FxEmitters);   // a sidecar replaces it
            world.MineCarts.Saved = m.Mines == null ? null : (byte[])m.Mines.Clone();
            world.MineCarts.SavedLevel = m.LevelName();   // its transform tail is the header level's (0x5998a0)
            world.Level = m.LevelName();
            world.EntryPoint = m.LastTele;
            world.HideTeleportNames = m.LastTeleFlag;   // HideTeleportNames / ShowTeleportNames (0x1e786a8)

            // Flags
            world.Flags.Values.Clear();
            for (int i = 0; i < s.Script.Flags.Count; i++)
                world.Flags.Values[s.Script.Flags[i].Name] = s.Script.Flags[i].Value;

            // Quest log
            world.Quests.Entries.Clear();
            for (int i = 0; i < s.Script.Quests.Count; i++)
            {
                SaveQuest q = s.Script.Quests[i];
                QuestEntry e = new QuestEntry();
                e.Id = q.Id;
                e.Title = q.Title;
                e.Body = q.Body;
                e.Active = q.State;
                e.Extra = q.Extra;
                world.Quests.Entries.Add(e);
            }

            // Hex stones (file order = the original's list order)
            world.HexStones.Stones.Clear();
            for (int i = 0; i < s.Script.HexStones.Count; i++)
            {
                SaveHexStone h = s.Script.HexStones[i];
                HexStone e = new HexStone();
                e.Name = h.Name;
                e.Level = h.Level;
                e.Kind = h.Kind;
                e.X = h.X;
                e.Y = h.Y;
                e.Text = h.Text;
                e.Active = h.Active != 0;
                e.Point = h.Point;
                world.HexStones.Stones.Add(e);
            }

            // Doors: the saved table replaces the shipped one.
            world.Doors.Entries.Clear();
            for (int i = 0; i < m.Doors.Count; i++)
            {
                byte[] d = m.Doors[i];
                DoorEntry e = new DoorEntry();
                e.Level = SaveBytes.GetString(d, DoorLevel, 0xe0 - DoorLevel);
                e.Name = SaveBytes.GetString(d, DoorName, 0x20);
                e.State = (Soulbringer.Interaction.DoorState)d[DoorState];
                e.Flags = d[DoorFlags];
                e.Speed = SaveBytes.GetFloat(d, DoorSpeed);
                e.Progress = SaveBytes.GetFloat(d, DoorProgress);
                world.Doors.Entries.Add(e);
            }

            // The hero
            int playerIndex = -1;
            for (int i = 0; i < m.Persons.Count; i++)
            {
                if (m.Persons[i].IsPlayer())
                    playerIndex = i;
            }
            PersonRecord p = playerIndex >= 0 ? m.Persons[playerIndex] : null;
            world.Player = new Inventory();
            if (p != null)
            {
                world.Player.Gold = p.Gold;
                world.Hp = p.Hp;
                world.HpMax = p.HpMax;
                world.Mana = p.Mana;
                world.ManaMax = p.ManaMax;
                for (int i = 0; i < Inventory.BackpackSlots && i < p.ItemCapacity; i++)
                    world.Player.Backpack[i] = ToItem(m, items, p.Item(i), 0);
                for (int i = 0; i < Inventory.EquipSlots; i++)
                {
                    Item worn = ToItem(m, items, p.Equip(i), 0);
                    // Old rebuild saves can retain an equipment index after its record was reused.
                    // Apply the original drop handler's body-slot rules before restoring equipment.
                    if (worn == null || Inventory.FitsEquipmentSlot(worn, i, world.Player.Equip))
                        world.Player.Equip[i] = worn;
                }
                world.Player.Held = FindBySaveIndex(world.Player, p.HeldItem);
            }

            if (p != null)
            {
                LoadStats(world.Player, p, m);
                world.Experience = (uint)p.Experience;
                world.PlayerLevel = p.Level;
            }
            if (m.Macros != null && m.Macros.Length >= StatPointsOffset + 2)
                world.StatPoints = SaveBytes.GetUShort(m.Macros, StatPointsOffset);

            // Shops: the records and their stock entities.
            world.Shops = new ShopTable();
            foreach (byte[] raw in m.Shops)
            {
                Shop sh = new Shop(SaveBytes.GetString(raw, 0, 0x20));
                sh.Raw = raw;
                sh.Byte20 = raw[0x20];
                sh.Flags21 = raw[0x21];
                sh.Flags22 = raw[0x22];
                sh.SellMult = SaveBytes.GetFloat(raw, 0x24);
                sh.BuyMult = SaveBytes.GetFloat(raw, 0x28);
                int count = Math.Min(SaveBytes.GetInt(raw, ShopCount), Shop.MaxItems);
                for (int i = 0; i < count; i++)
                {
                    int idx = SaveBytes.GetInt(raw, 0x2c + i * 4);
                    Item it = items != null && idx >= 0 && idx < m.Entities.Count ? ToItem(m, items, idx, 0) : null;
                    if (it != null)
                        sh.Items.Add(it);
                    else
                        sh.Unreadable = true;   // kept raw, never rewritten
                }
                world.Shops.Shops.Add(sh);
            }

            // World items: every map entity lying on a level (MapEntities), and the nwobj.dat flags.
            world.MapItems.Clear();
            world.MapKeepRaw.Clear();
            foreach (KeyValuePair<int, string> kv in MapEntities(m))
            {
                Item it = items != null ? ToItem(m, items, kv.Key, 0) : null;
                if (it == null)
                {
                    world.MapKeepRaw.Add(kv.Key);
                    continue;
                }
                MapEntityRecord e = m.Entities[kv.Key];
                it.X = e.X;
                it.Height = e.Height;
                it.Y = e.Y;
                it.Level = kv.Value;
                world.MapItems.Add(it);
            }
            world.MapFromBase = true;
            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (SaveWorldObject so in s.Script.WorldObjects)
            {
                WorldObject o = world.WorldObjects.Find(so.Template, so.Label, Occurrence(seen, so));
                if (o != null)
                {
                    o.Enabled = so.Enabled;
                    o.Placed = so.Placed;
                }
            }

            // Position: s_main does not hold person positions (they are in ai.dll's s_ai.sav). The camera's B goal is
            // the followed person's map x/y (gfx_camera_set_b_goal_to_target); use it when the camera follows the hero.
            world.HasPosition = false;
            if (playerIndex >= 0 && m.CameraTarget() == playerIndex)
            {
                float x = m.CameraFloat(9), y = m.CameraFloat(10);
                if (x > 0 && y > 0 && x < 65536 && y < 65536)
                {
                    world.X = x;
                    world.Y = y;
                    world.HasPosition = true;
                }
            }

            LoadPersons(s, items, world);
            HeroSave.Load(s, items, world);

            // The persons' alignment (SetGoodBad) is a g_npc_info_list field keyed by name, saved in s_script CHARINFO.
            world.Alignments.Clear();
            foreach (SaveCharInfo c in s.Script.CharInfos())
            {
                if (!string.IsNullOrEmpty(c.Name))
                    world.Alignments[c.Name] = c.Good != 0;
            }
            // Other objects' timed stat modifiers (MISCSTART 0x35559a4): the original's load keeps their owners'
            // names (the "P" rename of level_load_cam_invis_models 0x598bf0 runs before save_load_world_sections
            // 0x5998a0 reads them), so they go back on the persons of the save's level.
            world.NpcModifiers = new List<StatModifier>();
            foreach (StatModifier mod in Modifiers(m))
            {
                if (Stricmp(mod.Name, "P") != 0)
                    world.NpcModifiers.Add(mod);
            }
            world.LeftLevelSinceBase = false;
        }

        // ---- persons (docs/formats/savegame.md 3.3, 3.4, 5.2) ----

        // Every person of the save: the current level's g_obj_table (PSTART, positions from s_ai.sav when they can
        // be located) and every level's limbo records (LSTART, positions in the record).
        static void LoadPersons(SaveGameFiles s, ItemCatalog items, WorldState world)
        {
            SaveMainFile m = s.Main;
            world.Persons = new SavedPersonList();
            string level = s.PersonsLevelName();   // PSTART's level (the header's, unless a rebuild save moved on)
            List<AiActorPosition> at = CurrentActorPositions(s);
            for (int i = 0; i < m.Persons.Count; i++)
            {
                PersonRecord r = m.Persons[i];
                if (r.IsPlayer())
                    continue;
                SavedPerson p = world.Persons.Get(level, r.Name);
                p.ExperienceValue = r.Experience;
                p.HasExperienceValue = true;
                p.Hp = r.Hp;
                p.HpMax = r.HpMax;
                p.Mana = r.Mana;
                p.ManaMax = r.ManaMax;
                if (at != null)
                {
                    p.X = at[i].X;
                    p.Y = at[i].Y;
                    p.Heading = at[i].Heading;
                    p.HasPosition = true;
                }
                LoadKit(m, items, p, r.Raw);
            }
            for (int g = 0; g < m.LevelLimbo.Count; g++)
            {
                string lv = g < world.LevelSlots.Count ? world.LevelSlots[g] : "#" + g;
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                {
                    LimboPersonRecord r = m.Limbo(g, i);
                    SavedPerson p = world.Persons.Get(lv, r.Name);
                    p.ExperienceValue = SaveBytes.GetInt(r.Raw, 0x34);
                    p.HasExperienceValue = true;
                    p.Hp = r.Hp;
                    p.HpMax = r.HpMax;
                    p.Mana = r.Mana;
                    p.ManaMax = r.ManaMax;
                    p.X = r.MapX;
                    p.Y = r.MapY;
                    p.Heading = r.Heading;
                    p.HasPosition = true;
                    LoadKit(m, items, p, r.Raw);
                }
            }
            LoadFalls(s, world, level);
        }

        // Which fall each dead person lies in: its actor's motion in s_ai.sav.
        static void LoadFalls(SaveGameFiles s, WorldState world, string level)
        {
            if (!s.AiMatchesPersons() || !world.Persons.Persons.Exists(p => p.Dead))
                return;
            SaveMainFile m = s.Main;
            AiSaveFile f = ParseAi(s);
            if (f == null || f.Actors.Count != AiSaveLayout.ActorsOf(m))
                return;
            int k = 0;
            foreach (PersonRecord r in m.Persons)
                SetFall(world.Persons.Find(level, r.Name), f, f.Actors[k++]);
            for (int g = 0; g < m.LevelLimbo.Count; g++)
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                    SetFall(world.Persons.Find(g < world.LevelSlots.Count ? world.LevelSlots[g] : "#" + g, m.Limbo(g, i).Name), f, f.Actors[k++]);
        }

        static void SetFall(SavedPerson p, AiSaveFile f, AiActorEntry a)
        {
            if (p != null && p.Dead)
                p.Fall = NewPersons.FallOf(f, a);
        }

        // The person's held item and backpack (GameObj +0x174, +0x100 with count +0x164) as items.
        static void LoadKit(SaveMainFile m, ItemCatalog items, SavedPerson p, byte[] raw)
        {
            if (items == null)
                return;
            int held = SaveBytes.GetInt(raw, 0x174);
            p.Weapon = ToItem(m, items, held, 0);
            int n = Math.Min((int)raw[0x164], PersonRecord.BackpackSlots);
            for (int i = 0; i < n; i++)
            {
                int idx = SaveBytes.GetInt(raw, 0x100 + i * 4);
                if (idx < 0 || idx == held)
                    continue;
                Item it = ToItem(m, items, idx, 0);
                if (it != null)
                    p.Carried.Add(it);
            }
        }

        // The person's backpack back into its record (GameObj +0x100, PSTART or limbo): an item given by AwardOb lives
        // there (game_obj_checked_template_action 0x53b3dc -> inv_give_item_to_person), so it goes with the record
        // through RemoveC / PlaceC and saves. Written only when the carried items differ from the record's (an unchanged
        // person keeps its bytes): the record's items the person no longer has are freed and their slots emptied,
        // items new to it take a new entity record (+0x48 = its slot) in the first empty slot. The held item (+0x174)
        // and entries the rebuild does not read stay; `died`: the person died in the rebuild, which drops the held
        // item too (obj_on_death_drop_items_and_play_anim 0x455f4c: obj_set_held_item NULL, inv_drop_all_items_at_person;
        // the dropped items are written as map items).
        static void WriteKit(SaveMainFile m, byte[] raw, SavedPerson p, bool died)
        {
            int held = SaveBytes.GetInt(raw, 0x174);
            int n = Math.Min((int)raw[0x164], PersonRecord.BackpackSlots);
            List<int> had = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int idx = SaveBytes.GetInt(raw, 0x100 + i * 4);
                if (idx >= 0 && idx != held && idx < m.Entities.Count && !m.Entities[idx].IsFree())
                    had.Add(idx);
            }
            bool same = had.Count == p.Carried.Count && !(died && held >= 0 && p.Weapon == null);
            for (int i = 0; same && i < had.Count; i++)
                same = p.Carried[i] != null && p.Carried[i].SaveIndex == had[i];
            if (same)
            {
                // a stack used up in part (a person's arrows, CombatRanged)
                for (int i = 0; i < had.Count; i++)
                    if (m.Entities[had[i]].Quantity != p.Carried[i].Quantity)
                        m.Entities[had[i]].Quantity = (ushort)p.Carried[i].Quantity;
                for (int i = 0; i < had.Count; i++)
                    RewriteChangedContainer(m, p.Carried[i]);
                return;
            }
            HashSet<int> keep = new HashSet<int>();
            foreach (Item it in p.Carried)
                if (it != null && had.Contains(it.SaveIndex))
                    keep.Add(it.SaveIndex);
            HashSet<int> free = new HashSet<int>();
            if (died && held >= 0 && p.Weapon == null)
            {
                CollectEntities(m, held, free, 0);
                SaveBytes.SetInt(raw, 0x174, -1);
                if (SaveBytes.GetInt(raw, 0x178) == held)
                    SaveBytes.SetInt(raw, 0x178, -1);   // obj_clear_first_render_slot
                SaveBytes.SetInt(raw, 0x17c, -1);       // obj_clear_last_render_slot
            }
            for (int i = 0; i < n; i++)
            {
                int idx = SaveBytes.GetInt(raw, 0x100 + i * 4);
                if (had.Contains(idx) && !keep.Contains(idx))
                    CollectEntities(m, idx, free, 0);
                if (free.Contains(idx))
                    SaveBytes.SetInt(raw, 0x100 + i * 4, -1);
            }
            foreach (int idx in free)
                m.Entities[idx].Group = MapEntityRecord.FreeGroup;
            foreach (Item it in p.Carried)
            {
                if (it != null && keep.Contains(it.SaveIndex))
                    RewriteChangedContainer(m, it);
            }
            foreach (Item it in p.Carried)
            {
                if (it == null || keep.Contains(it.SaveIndex))
                    continue;
                if (n == 0)
                    raw[0x164] = (byte)(n = PersonRecord.BackpackSlots);   // the capacity every sample has
                int slot = 0;
                while (slot < n && SaveBytes.GetInt(raw, 0x100 + slot * 4) >= 0)
                    slot++;
                if (slot >= n)
                    break;   // a full backpack: the original's inv_give_item_to_person has no room either
                // a record of its own (nothing owned to reuse), never one another owner still points at
                SaveBytes.SetInt(raw, 0x100 + slot * 4, WriteItem(m, it, slot, new HashSet<int>()));
            }
        }

        // Gate for the sequential s_ai.sav parser (docs/formats/savegame.md 5.3): when set, CurrentActorPositions takes
        // the parsed actor records and falls back to the locator (5.2) only when the parse fails. UseFiles turns it on
        // for the game's file system (SaveService, PlaySession); LocatorOnly = true keeps the locator alone.
        public static Func<SaveGameFiles, AiSaveFile> AiParser;
        public static bool LocatorOnly;

        // NF-031 switch: true = a same-level save writes the persons' moves into s_ai.sav through the parsed model
        // (AiActorPlacement: collision link, +0xe0/+0xe2, +0x16c, snapshots, capture points), which the original
        // reads; false = the old in-place snapshot patch (SaveAiFile.SetPosition). SB_AI_WRITER=0 turns it off.
        public static bool AiWriter = Environment.GetEnvironmentVariable("SB_AI_WRITER") != "0";

        internal static AiSaveFile ParseAi(SaveGameFiles s)
        {
            if (AiParser == null)
                return null;
            try
            {
                AiSaveFile f = AiParser(s);
                return f != null && f.Actors.Count >= s.Main.Persons.Count ? f : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        static float Wrap(float h)
        {
            return AiActorPlacement.Wrap(h);
        }

        public static void UseFiles(IFileSystem fs)
        {
            if (LocatorOnly || fs == null)
                AiParser = null;
            else
                EnableAiParser(fs);
        }

        public static void EnableAiParser(IFileSystem fs)
        {
            AiParser = s =>
            {
                string err;
                return AiSaveReader.TryRead(s.Ai, AiSaveLayout.FromGameData(fs, s.Main), out err);
            };
        }

        // Whether s_ai.sav gives the PSTART persons' positions back on load: written for this person order and located
        // (parsed, or found by the locator). When it does not (e.g. another level's file in the same person order), the
        // sidecar must carry them (aistale, body lines), or a load leaves the save level's persons off the map (playtest
        // 2026-12-10: a new game written over a broken template lost eriv's first brigand, Allis and the spider). Such a
        // slot is never a template (SaveService.TemplateComplete).
        public static bool AiHoldsPersons(SaveGameFiles s)
        {
            return s.AiMatchesPersons() && CurrentActorPositions(s) != null;
        }

        // The current level's actor positions in s_ai.sav by PSTART index (null when they cannot be matched).
        public static List<AiActorPosition> CurrentActorPositions(SaveGameFiles s)
        {
            if (s.Ai == null || !s.AiMatchesPersons())
                return null;
            if (AiParser != null)
            {
                AiSaveFile f = null;
                try
                {
                    f = AiParser(s);
                }
                catch (Exception)
                {
                }
                if (f != null && f.Actors.Count >= s.Main.Persons.Count)
                    return ParsedActorPositions(s, f);
            }
            SaveMainFile m = s.Main;
            HashSet<long> parked = new HashSet<long>();
            for (int g = 0; g < m.LevelLimbo.Count; g++)
            {
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                {
                    LimboPersonRecord r = m.Limbo(g, i);
                    parked.Add(SaveAiFile.Spot(r.MapX, r.MapY));
                }
            }
            PersonRecord pl = m.Player();
            int pi = pl != null ? m.Persons.IndexOf(pl) : -1;
            bool focus = pi >= 0 && m.CameraTarget() == pi;
            SaveAiFile ai = SaveAiFile.Read(s.Ai);
            return ai.CurrentPersons(m.Persons.Count, pi, focus, focus ? m.CameraFloat(9) : 0, focus ? m.CameraFloat(10) : 0, parked);
        }

        // The current level's persons (the first PSTART-count actor records) as located positions: the offsets are those
        // of the snapshots in s.Ai, so SaveAiFile.SetPosition moves them in place.
        public static List<AiActorPosition> ParsedActorPositions(SaveGameFiles s, AiSaveFile f)
        {
            List<AiActorPosition> list = new List<AiActorPosition>();
            for (int i = 0; i < s.Main.Persons.Count && i < f.Actors.Count; i++)
            {
                AiRecord pos = f.Actors[i].Position, goal = f.Actors[i].Goal;
                AiActorPosition p = new AiActorPosition();
                p.Offset = f.Actors[i].Actor.Find("+0x28").Offset;
                p.PosOffset = pos.Find("+0x20").Offset;
                p.GoalOffset = goal.Find("+0x20").Offset;
                p.Cell = (int)pos.U32("+0x20");
                p.Heading = pos.F32("+0x24");
                p.X = (int)pos.U32("+0x28");
                p.Y = (int)pos.U32("+0x2a");
                list.Add(p);
            }
            return list;
        }

        // Writes the persons back over their records (matched by level + name): hp, the dead state, positions
        // (limbo records; the current level's actors in s_ai.sav, the hero's too). Only changed values are written,
        // so an unmodified load + save stays byte-identical. Persons the file does not have are added first (AddPlaced).
        static void ApplyPersons(WorldState world, SaveGameFiles s, IList<string> originals)
        {
            SaveMainFile m = s.Main;
            string level = s.PersonsLevelName();
            NewPersons made = AiWriter && NewPersons.HasData(world.Files) ? new NewPersons(world, s) : null;
            Dictionary<string, string> notAdded = made != null ? AddPlaced(world, s, made) : new Dictionary<string, string>();
            List<AiActorPosition> at = CurrentActorPositions(s);
            // NF-031: on the level s_ai.sav describes, the moves go through the parsed model (WriteAiPersons) so the
            // original loads the persons where they are; else (switch off, parse failed) the snapshots are patched in
            // place as before 2026-10-27 (the original ignores those).
            AiSaveFile model = at != null && AiWriter && s.PersonsLevel == null ? ParseAi(s) : null;
            Dictionary<int, float[]> want = new Dictionary<int, float[]>();
            SaveAiFile ai = at != null && model == null ? SaveAiFile.Read(s.Ai) : null;
            int hero = -1;
            for (int i = 0; i < m.Persons.Count; i++)
            {
                PersonRecord r = m.Persons[i];
                if (r.IsPlayer())
                {
                    hero = i;
                    // the hero's position comes from the camera focus, which can sit off the actor: written only
                    // when the hero is no longer where the file's focus is
                    bool moved = Math.Abs(m.CameraFloat(9) - world.X) >= 1 || Math.Abs(m.CameraFloat(10) - world.Y) >= 1;
                    if (at != null && world.HasPosition && moved && Moved(at[i], world.X, world.Y))
                    {
                        if (ai != null)
                            ai.SetPosition(at[i], world.X, world.Y, world.Heading);
                        want[i] = new[] { world.X, world.Y, world.Heading };
                    }
                    else if (model != null && world.HasPosition && Math.Abs(Wrap(at[i].Heading) - Wrap(world.Heading)) > 1e-4f)
                        want[i] = new[] { (float)at[i].X, (float)at[i].Y, world.Heading };   // turned only (HeroSave.Apply)
                    continue;
                }
                SavedPerson p = world.Persons.Find(level, r.Name);
                if (p == null)
                    continue;
                WriteKit(m, r.Raw, p, r.Hp > 0 && p.Dead);
                if (r.Hp > 0 && p.Dead)
                {
                    r.Hp = 0;
                    r.ActorExtra = 1;   // obj_on_death_drop_items_and_play_anim sets ActualCharacter +0x40
                    // NF-032: the living actor becomes a dead body, its own or one of an original save (savegame.md 5.7)
                    if (model != null && i < model.Actors.Count)
                    {
                        AiActorEntry was = model.Actors[i];
                        string why;
                        if (AiLevelAssembler.MakeDead(model, i, made != null ? made.Actor(p, out why) : null)
                            || AiLevelAssembler.MakeDead(model, i, AiDeadBodySample.Pick(OriginalAiLibrary.Bodies(originals, world.LevelSlots), r.Name, level, was.CharacterType, was.PointCount)))
                        {
                            want[i] = p.HasPosition ? new[] { p.X, p.Y, p.Heading } : new[] { (float)at[i].X, (float)at[i].Y, at[i].Heading };
                            continue;
                        }
                    }
                }
                else if (r.Hp != p.Hp)
                    r.Hp = (short)p.Hp;
                if (at != null && p.HasPosition && Moved(at[i], p.X, p.Y))
                {
                    if (ai != null)
                        ai.SetPosition(at[i], p.X, p.Y, p.Heading);
                    want[i] = new[] { p.X, p.Y, p.Heading };
                }
            }
            s.HeroPlaced = null;
            bool renewed = model != null && made != null && RenewOrders(world, s, model, made, want);
            if (model != null && (want.Count > 0 || renewed))
            {
                Dictionary<int, float[]> done = AiActorPlacement.Place(model, want, hero);
                s.Ai = AiSaveWriter.Write(model);
                // the hero may have been placed beside a collider or kept at the file's place: the camera focus
                // (where the rebuild reloads him) must say the same as the link (where the original does)
                float[] got;
                if (hero >= 0 && want.ContainsKey(hero))
                    s.HeroPlaced = done.TryGetValue(hero, out got) ? new[] { got[0], got[1] }
                        : new[] { (float)AiActorPlacement.MapX(model.Actors[hero]), (float)AiActorPlacement.MapY(model.Actors[hero]) };
            }
            for (int g = 0; g < m.LevelLimbo.Count; g++)
            {
                string lv = g < world.LevelSlots.Count ? world.LevelSlots[g] : "#" + g;
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                {
                    LimboPersonRecord r = m.Limbo(g, i);
                    SavedPerson p = world.Persons.Find(lv, r.Name);
                    if (p == null)
                        continue;
                    WriteKit(m, r.Raw, p, r.Hp > 0 && p.Dead);
                    if (r.Hp > 0 && p.Dead)
                    {
                        r.Hp = 0;
                        r.ActorExtra = 1;
                    }
                    else if (r.Hp != p.Hp)
                        r.Hp = (short)p.Hp;
                    if (p.HasPosition && (Math.Abs(r.MapX - p.X) >= 1 || Math.Abs(r.MapY - p.Y) >= 1))
                    {
                        r.MapX = (int)p.X;
                        r.MapY = (int)p.Y;
                        r.Heading = p.Heading;
                    }
                }
            }
            if (AiWriter && !s.AiMatchesPersons())
                RebuildAi(world, s, originals, made);
            if (s.Incomplete != null)
            {
                Revalidate(world, s);
                foreach (SavedPerson p in NotInFiles(world, s))
                {
                    string why;
                    notAdded.TryGetValue(p.Level + "\n" + p.Name, out why);
                    Incomplete(s, p.Level + "/" + p.Name + ": no record in the files (s_rebuild.sav only)" + (why != null ? ": " + why : ""));
                }
            }
        }

        // The living persons whose orders changed since s_ai.sav was written, on the level it was written for: a new actor
        // each (AiNewActor), as the original would go on with the old orders. want: where the level's persons go.
        static bool RenewOrders(WorldState world, SaveGameFiles s, AiSaveFile f, NewPersons made, Dictionary<int, float[]> want)
        {
            SaveMainFile m = s.Main;
            string level = m.LevelName();
            if (!s.AiMatchesPersons() || f.Actors.Count != AiSaveLayout.ActorsOf(m))
                return false;
            made.Clock = f.Time;
            bool any = false;
            for (int k = 0; k < f.Actors.Count; k++)
            {
                int g = -1, i = 0;
                if (k >= m.Persons.Count)
                    LimboAt(m, k - m.Persons.Count, out g, out i);
                string name = g < 0 ? m.Persons[k].Name : m.Limbo(g, i).Name;
                if ((g < 0 && m.Persons[k].IsPlayer()) || g >= world.LevelSlots.Count)
                    continue;
                SavedPerson p = world.Persons.Find(g < 0 ? level : world.LevelSlots[g], name);
                string why = null;
                if (p != null && p.HasPosition && made.OrdersChanged(f, f.Actors[k], p, out why)
                    && AiLevelAssembler.Renew(f, k, made.Actor(p, out why), g))
                {
                    any = true;
                    if (g < 0)
                        want[k] = new[] { p.X, p.Y, p.Heading };
                }
                if (why != null)
                    NoOrders(s, p, why);
            }
            return any;
        }

        // Records for the persons the files do not have: those a script first placed in the rebuild (savegame.md 5.9).
        // One on the current level goes to the end of g_obj_table, one elsewhere to the end of its level's limbo store;
        // RebuildAi then makes their actors. Returns why a person could not be added, by level and name. Nobody is added
        // when s_ai.sav could not follow (its persons' records are not known): the persons stay in s_rebuild.sav.
        static Dictionary<string, string> AddPlaced(WorldState world, SaveGameFiles s, NewPersons made)
        {
            SaveMainFile m = s.Main;
            Dictionary<string, string> problems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string level = s.PersonsLevelName();
            List<SavedPerson> add = NotInFiles(world, s).FindAll(p => string.Equals(p.Level, level, StringComparison.OrdinalIgnoreCase)
                ? SaveLimbo.TableIndexOf(m, p.Name) < 0 : SaveLimbo.IndexInGroup(m, SlotOf(world, p.Level), p.Name) < 0);
            if (add.Count == 0 || s.PersonsLevel != null || (s.AiOrder != null && s.AiSource == null))
                return problems;
            KeepAiOrder(s);
            if (s.AiSource == null)
            {
                s.AiOrder = null;
                s.AiLevel = null;
                return problems;
            }
            HashSet<string> spawned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SavedPerson p in add)
            {
                string why = null;
                bool here = string.Equals(p.Level, level, StringComparison.OrdinalIgnoreCase);
                int slot = here ? -1 : SlotOf(world, p.Level);
                if (SaveLimbo.TableIndexOf(m, p.Name) >= 0 || SaveLimbo.GroupOf(m, p.Name) >= 0)
                    why = "the files have a person of that name on another level";
                else if (!here && slot < 0)
                    why = "unknown level";
                else if (here ? m.Persons.Count >= NewPersons.MaxOnLevel : slot < m.LevelLimbo.Count && m.LevelLimbo[slot].Count >= NewPersons.MaxInLimbo)
                    why = "the original has no room for more persons there";
                PersonRecord r = why == null && made.Actor(p, out why) != null ? made.Record(p, m.ObjectSerial, out why) : null;
                if (r == null)
                {
                    problems[p.Level + "\n" + p.Name] = why;
                    continue;
                }
                m.ObjectSerial++;
                WriteKit(m, r.Raw, p, false);
                HoldWeapon(m, r, p);
                spawned.Add(p.Name);
                if (here)
                    m.Persons.Add(r);
                else
                {
                    SaveLimbo.EnsureSlots(m, slot + 1);
                    m.LevelLimbo[slot].Add(SaveLimbo.Park(r, slot, (int)p.X, (int)p.Y, p.Heading, SaveLimbo.ParkTime(world.GameTime)).Raw);
                }
            }
            s.Script.SetCharSpawned(spawned);
            if (spawned.Count == 0)
            {
                // as it was: the persons still are the ones s_ai.sav was written for
                if (s.AiMatchesPersons())
                {
                    s.AiOrder = null;
                    s.AiLevel = null;
                    s.AiSource = null;
                }
            }
            return problems;
        }

        static void NoOrders(SaveGameFiles s, SavedPerson p, string why)
        {
            Incomplete(s, p.Level + "/" + p.Name + ": its orders are not in the files (s_rebuild.sav only): " + why);
        }

        // The held item of a new record: in the hand and, as the original keeps it, in the backpack too.
        static void HoldWeapon(SaveMainFile m, PersonRecord r, SavedPerson p)
        {
            if (p.Dead || p.Weapon == null)
                return;
            int at = p.Carried.Contains(p.Weapon) ? p.Weapon.SaveIndex : -1;
            for (int i = 0; at < 0 && i < r.ItemCapacity; i++)
                if (r.Item(i) < 0)
                    r.SetItem(i, at = WriteItem(m, p.Weapon, i, new HashSet<int>()));
            if (at >= 0)
                PersonRecordBuilder.Hold(r, at);
        }

        // Reasons that follow from the files as written, checked on every save (so a later save keeps them until the
        // condition is gone): dead persons (s_main hp <= 0) whose actor record is still a living one (current level: not
        // the dead-body form; other levels: with an AI task).
        static void Revalidate(WorldState world, SaveGameFiles s)
        {
            if (!s.AiMatchesPersons())
                return;
            AiSaveFile f = ParseAi(s);
            SaveMainFile m = s.Main;
            if (AiParser != null && (f == null || !AiFitsPersons(m, f)))
                Incomplete(s, "s_ai.sav: written for another level or other persons (a save from before 2026-12-30)");
            if (f == null || f.Actors.Count != AiSaveLayout.ActorsOf(m))
                return;
            int k = 0;
            foreach (PersonRecord r in m.Persons)
            {
                AiActorEntry a = f.Actors[k++];
                if (r.Hp <= 0 && !r.IsPlayer() && !AiActorForm.IsDeadBody(a))
                    Incomplete(s, DeadReason(m.LevelName(), r.Name, a));
            }
            for (int g = 0; g < m.LevelLimbo.Count; g++)
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                {
                    AiActorEntry a = f.Actors[k++];
                    LimboPersonRecord r = m.Limbo(g, i);
                    if (r.Hp <= 0 && AiActorForm.HasTask(a))
                        Incomplete(s, DeadReason(g < world.LevelSlots.Count ? world.LevelSlots[g] : "#" + g, r.Name, a));
                }
        }

        static string DeadReason(string level, string name, AiActorEntry a)
        {
            return level + "/" + name + ": dead, but its s_ai.sav record is a living actor (no original dead body of character type " + a.CharacterType + ")";
        }

        static void Incomplete(SaveGameFiles s, string why)
        {
            if (s.Incomplete != null && !s.Incomplete.Contains(why))
                s.Incomplete.Add(why);
        }

        // NF-032 (savegame.md 5.7): the persons' level or order is no longer the one s_ai.sav was written for. Section 3
        // is rebuilt in the s_main order from the persons' own records (s.AiSource, kept since the first level change)
        // over the current level's sections, built from its data files (AiLevelBuilder); on success s_ai.sav matches the
        // persons again. Else s_ai.sav stays as it was (aistale, as before) and the save is marked incomplete.
        static void RebuildAi(WorldState world, SaveGameFiles s, IList<string> originals, NewPersons made)
        {
            SaveMainFile m = s.Main;
            string level = m.LevelName();
            AiSaveSource src = s.AiSource;
            if (src == null || src.File == null)
            {
                Incomplete(s, "s_ai.sav: the persons' records are not known (aistale): the original loads the old level's persons");
                return;
            }
            AiSaveFile levelFile = world.Files != null ? AiLevelBuilder.Build(world.Files, level, src.File, m.Doors) : null;
            if (levelFile == null)
            {
                Incomplete(s, "s_ai.sav: no data files of level " + level + " to rebuild it from (aistale)");
                return;
            }
            List<string> now = SaveLimbo.PersonOrder(m);
            List<int> from = MatchOrder(src.Order, now);
            List<AiPersonSlot> slots = new List<AiPersonSlot>();
            int hero = -1;
            double clock = src.File.Time + Math.Max(0, world.GameTime - src.GameTime);
            if (made != null)
                made.Clock = clock;
            for (int k = 0; k < now.Count; k++)
            {
                AiPersonSlot a = new AiPersonSlot();
                SavedPerson saved = null;
                a.Source = from[k];
                a.WasDead = a.Source >= 0 && a.Source < src.Dead.Count && src.Dead[a.Source];
                if (k < m.Persons.Count)
                {
                    PersonRecord r = m.Persons[k];
                    a.Name = r.Name;
                    a.Level = level;
                    a.Current = true;
                    a.LevelSlot = LevelSlot(world, level);
                    a.Dead = r.Hp <= 0;
                    if (r.IsPlayer())
                    {
                        hero = k;
                        if (world.HasPosition)
                            Place(a, world.X, world.Y, world.Heading);
                    }
                    else
                    {
                        saved = world.Persons.Find(level, r.Name);
                        if (saved != null && saved.HasPosition)
                            Place(a, saved.X, saved.Y, saved.Heading);
                    }
                }
                else
                {
                    int g, i;
                    LimboAt(m, k - m.Persons.Count, out g, out i);
                    LimboPersonRecord r = m.Limbo(g, i);
                    a.Name = r.Name;
                    a.Level = g < world.LevelSlots.Count ? world.LevelSlots[g] : "#" + g;
                    a.LevelSlot = g < world.LevelSlots.Count ? g : -1;
                    a.Dead = r.Hp <= 0;
                    Place(a, r.MapX, r.MapY, r.Heading);
                    saved = world.Persons.Find(a.Level, r.Name);
                }
                string why = null;
                if (made != null && saved != null && (a.Source < 0 || (a.Dead && !a.WasDead)
                    || made.OrdersChanged(src.File, src.File.Actors[a.Source], saved, out why)))
                    a.New = made.Actor(saved, out why);
                if (why != null)
                    NoOrders(s, saved, why);
                slots.Add(a);
            }
            AiLevelAssembler.Result res = AiLevelAssembler.Assemble(levelFile, src.File, slots, hero,
                OriginalAiLibrary.Bodies(originals, world.LevelSlots), clock);
            byte[] bytes = res.File != null ? AiSaveWriter.Write(res.File) : null;
            // the written file must read back as the persons' file
            if (bytes != null && AiParser != null)
            {
                SaveGameFiles check = new SaveGameFiles { Main = m, Script = s.Script, Ai = bytes };
                AiSaveFile back = ParseAi(check);
                if (back == null || back.Actors.Count != now.Count)
                    res.Failure = "the rebuilt s_ai.sav does not read back";
            }
            if (res.Failure != null || bytes == null)
            {
                Incomplete(s, "s_ai.sav not rebuilt (aistale): " + (res.Failure ?? "no file"));
                return;
            }
            s.Ai = bytes;
            s.AiOrder = null;
            s.AiLevel = null;
            s.AiSource = null;
            s.PersonsLevel = null;
            foreach (string why in res.Incomplete)
                Incomplete(s, why);
            if (hero >= 0)
            {
                // the camera follows the hero by g_obj_table index (CAMSTART dword 14), which the level change moved
                SaveBytes.SetInt(m.Camera, 14 * 4, hero);
                float[] got;
                s.HeroPlaced = res.Placed.TryGetValue(hero, out got) ? new[] { got[0], got[1] }
                    : new[] { (float)AiActorPlacement.MapX(res.File.Actors[hero]), (float)AiActorPlacement.MapY(res.File.Actors[hero]) };
            }
        }

        static void Place(AiPersonSlot a, float x, float y, float h)
        {
            a.HasPlace = true;
            a.X = x;
            a.Y = y;
            a.Heading = h;
        }

        static void LimboAt(SaveMainFile m, int n, out int g, out int i)
        {
            for (g = 0; g < m.LevelLimbo.Count; g++)
            {
                if (n < m.LevelLimbo[g].Count)
                {
                    i = n;
                    return;
                }
                n -= m.LevelLimbo[g].Count;
            }
            throw new ArgumentOutOfRangeException(nameof(n));
        }

        // For each entry of `now` (SaveLimbo.PersonOrder keys), the index of the same person in `was`: the same key
        // first (an LSTART record that stayed in its slot), then the same name (a person parked or restored); -1 none.
        public static List<int> MatchOrder(List<string> was, List<string> now)
        {
            List<int> map = new List<int>();
            bool[] used = new bool[was.Count];
            for (int k = 0; k < now.Count; k++)
            {
                int f = was.IndexOf(now[k]);
                while (f >= 0 && used[f])
                    f = was.IndexOf(now[k], f + 1);
                if (f >= 0)
                    used[f] = true;
                map.Add(f);
            }
            for (int k = 0; k < now.Count; k++)
            {
                if (map[k] >= 0)
                    continue;
                string name = BareName(now[k]);
                for (int f = 0; f < was.Count; f++)
                {
                    if (!used[f] && string.Equals(BareName(was[f]), name, StringComparison.OrdinalIgnoreCase))
                    {
                        used[f] = true;
                        map[k] = f;
                        break;
                    }
                }
            }
            return map;
        }

        static string BareName(string key)
        {
            int c = key.IndexOf(':');
            return c >= 0 && c < key.Length - 1 && char.IsDigit(key[0]) ? key.Substring(c + 1) : key;
        }


        // The persons World.Persons knows that the files have no record for (ApplyPersons cannot add records): a
        // person first placed by a script after the template save was made (the south square's and the north
        // forest's brigands in a game started in the rebuild), or one of the current level when the files' level
        // is another. SaveService keeps them in the sidecar (ControlSaveFile "body" lines) so a load brings them back.
        public static List<SavedPerson> NotInFiles(WorldState world, SaveGameFiles s)
        {
            SaveMainFile m = s.Main;
            string level = s.PersonsLevelName();
            HashSet<string> have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // PSTART persons' positions live in s_ai.sav only; once it does not give them back (persons moved between
            // PSTART and LSTART, or another level's file) they are kept as body lines too
            bool aiOk = AiHoldsPersons(s);
            for (int i = 0; i < m.Persons.Count; i++)
            {
                if (aiOk && !m.Persons[i].IsPlayer())
                    have.Add(level + "\n" + m.Persons[i].Name);
            }
            for (int g = 0; g < m.LevelLimbo.Count; g++)
            {
                string lv = g < world.LevelSlots.Count ? world.LevelSlots[g] : "#" + g;
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                    have.Add(lv + "\n" + m.Limbo(g, i).Name);
            }
            List<SavedPerson> list = new List<SavedPerson>();
            foreach (SavedPerson p in world.Persons.Persons)
            {
                // a person taken off its level (RemoveC to limbo, PlaceC elsewhere, KillC) that the files do not hold
                // there any more is not a missing record: its record moved with it or was deleted
                if (p.HasPosition && !p.Removed && !have.Contains(p.Level + "\n" + p.Name))
                    list.Add(p);
            }
            return list;
        }

        // A level change on the file model, as the original makes it (SaveLimbo): PSTART (s.PersonsLevelName()) is
        // parked in its level's LSTART slot with the persons' current positions (World.Persons, the hero's
        // World.X/Y; else s_ai.sav's), the slot of `to` is restored into PSTART and the hero appended from limbo.
        // now: the game clock (g_game_time) at the change. False (nothing done) without the level slot table.
        public static bool MovePersons(WorldState world, SaveGameFiles s, string to, double now)
        {
            if (s == null || to == null)
                return false;
            SaveMainFile m = s.Main;
            string from = s.PersonsLevelName();
            int fromSlot = LevelSlot(world, from), toSlot = LevelSlot(world, to);
            if (fromSlot < 0 || toSlot < 0)
                return false;
            List<AiActorPosition> at = CurrentActorPositions(s);
            KeepAiOrder(s);
            SaveLimbo.ParkAll(m, fromSlot, now, i =>
            {
                PersonRecord r = m.Persons[i];
                if (r.IsPlayer() && world.HasPosition)
                    return Tuple.Create((int)world.X, (int)world.Y, world.Heading);
                SavedPerson p = r.IsPlayer() ? null : world.Persons.Find(from, r.Name);
                if (p != null && p.HasPosition)
                    return Tuple.Create((int)p.X, (int)p.Y, p.Heading);
                if (at != null && i < at.Count)
                    return Tuple.Create(at[i].X, at[i].Y, at[i].Heading);
                return Tuple.Create(0, 0, 0f);
            });
            SaveLimbo.EnsureSlots(m, toSlot + 1);
            SaveLimbo.RestoreLevel(m, toSlot, now);
            SaveLimbo.PlaceFromLimbo(m, SaveLimbo.Hero);
            s.PersonsLevel = string.Equals(to, m.LevelName(), StringComparison.OrdinalIgnoreCase) ? null : to;
            return true;
        }

        // Before the files' persons first move between PSTART and LSTART: the order s_ai.sav was written in, and its
        // parse, kept to rebuild s_ai.sav at the next save (NF-032).
        static void KeepAiOrder(SaveGameFiles s)
        {
            if (s.AiOrder != null)
                return;
            s.AiOrder = SaveLimbo.PersonOrder(s.Main);
            s.AiLevel = s.PersonsLevelName();
            s.AiSource = AiWriter ? Source(s) : null;
        }

        // The LSTART group of a level name (paths.dat order; "#n" for a group past the named ones, such as the limbo
        // slot WorldState.LimboLevel); -1 when unknown.
        static int SlotOf(WorldState world, string level)
        {
            int g = LevelSlot(world, level);
            if (g >= 0 || level == null || level.Length < 2 || level[0] != '#')
                return g;
            int n;
            return int.TryParse(level.Substring(1), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out n) ? n : -1;
        }

        // RemoveC / KillC on the file model: the record of `name` leaves PSTART (when PSTART is `level`, the level it
        // left) for the limbo slot past the levels; with `otherLevels` (KillC) a record parked in another slot is
        // moved there instead. False when the files have no such record (a person the rebuild spawned).
        // was: obj_send_to_limbo_by_name_current_level (0x4d92d4)
        public static bool SendToLimbo(WorldState world, SaveGameFiles s, string level, string name, bool otherLevels, double now)
        {
            if (s == null || name == null)
                return false;
            int limbo = world.LevelSlots.Count;
            if (string.Equals(level, s.PersonsLevelName(), StringComparison.OrdinalIgnoreCase) && SaveLimbo.TableIndexOf(s.Main, name) >= 0)
            {
                KeepAiOrder(s);
                return SaveLimbo.SendToLimbo(s.Main, name, limbo, now);
            }
            int g = SaveLimbo.GroupOf(s.Main, name);
            if (!otherLevels || g < 0 || g == limbo)
                return false;
            KeepAiOrder(s);
            return SaveLimbo.MoveToLimbo(s.Main, name, limbo);
        }

        // A person of PSTART's level `from` that walked out through a level exit (MoveC_1tel through a `t_` record): its
        // record leaves PSTART for the end of `to`'s LSTART group (x/y follow from World.Persons when the files are
        // written). False when the files hold no such PSTART person. was: misc_rect_records_run_triggers_for_objs_inside
        // (0x6804d0) -> obj_destroy_if_in_rect (0x54912c): obj_send_to_limbo_at_rect (0x5491d8) appends the GameObj
        // copy to the exit's level slot, then obj_destroy (0x54aedc)
        public static bool SendToLevel(WorldState world, SaveGameFiles s, string from, string to, string name, double now)
        {
            if (s == null || name == null || !string.Equals(from, s.PersonsLevelName(), StringComparison.OrdinalIgnoreCase))
                return false;
            int g = SlotOf(world, to);
            if (g < 0 || SaveLimbo.TableIndexOf(s.Main, name) < 0)
                return false;
            KeepAiOrder(s);
            return SaveLimbo.SendToLimbo(s.Main, name, g, now);
        }

        // PlaceC of a person parked on level `from` (PlaySession.TakeParkedPerson): its record goes to the end of
        // PSTART when PSTART is the current level `to`. was: obj_place_or_spawn_by_name (0x5c9640)
        public static bool TakeParked(WorldState world, SaveGameFiles s, string from, string to, string name)
        {
            if (s == null || name == null || !string.Equals(to, s.PersonsLevelName(), StringComparison.OrdinalIgnoreCase))
                return false;
            int g = SlotOf(world, from);
            if (SaveLimbo.IndexInGroup(s.Main, g, name) < 0)
                return false;
            KeepAiOrder(s);
            return SaveLimbo.TakeFromSlot(s.Main, g, name);
        }

        // ResetStats / KillC on the file model: the record of `name` on `level` (PSTART when that is PSTART's level) is
        // deleted. was: person_remove_by_name (0x5f5d24)
        public static bool DeletePerson(WorldState world, SaveGameFiles s, string level, string name)
        {
            if (s == null || name == null)
                return false;
            bool pstart = string.Equals(level, s.PersonsLevelName(), StringComparison.OrdinalIgnoreCase);
            int g = pstart ? -1 : SlotOf(world, level);
            if (pstart ? SaveLimbo.TableIndexOf(s.Main, name) < 0 : SaveLimbo.IndexInGroup(s.Main, g, name) < 0)
                return false;
            KeepAiOrder(s);
            return SaveLimbo.Delete(s.Main, g, name);
        }

        // The files' s_ai.sav, parsed, with the person order and dead flags it was written for (null: no parse).
        static AiSaveSource Source(SaveGameFiles s)
        {
            AiSaveFile f = ParseAi(s);
            if (f == null)
                return null;
            SaveMainFile m = s.Main;
            AiSaveSource src = new AiSaveSource { File = f, Order = SaveLimbo.PersonOrder(m), Dead = new List<bool>(), Level = m.LevelName() };
            foreach (PersonRecord r in m.Persons)
                src.Dead.Add(r.Hp <= 0);
            for (int g = 0; g < m.LevelLimbo.Count; g++)
                for (int i = 0; i < m.LevelLimbo[g].Count; i++)
                    src.Dead.Add(m.Limbo(g, i).Hp <= 0);
            int gt = HeroSave.GameTimeOffset(m);
            src.GameTime = gt >= 0 ? BitConverter.ToDouble(m.Misc, gt) : 0;
            return AiFitsPersons(m, f) ? src : null;
        }

        // One actor per person, on the map (a link or a list node) exactly for the PSTART persons: so in every original
        // save. The files of some rebuild saves of 2026-10 have the persons moved in s_main only.
        static bool AiFitsPersons(SaveMainFile m, AiSaveFile f)
        {
            if (f.Actors.Count != AiSaveLayout.ActorsOf(m))
                return false;
            for (int i = 0; i < f.Actors.Count; i++)
                if ((f.Actors[i].Link.Key != 0 || f.Actors[i].ListNode != 0) != (i < m.Persons.Count))
                    return false;
            return true;
        }

        static int LevelSlot(WorldState world, string level)
        {
            for (int i = 0; i < world.LevelSlots.Count; i++)
                if (string.Equals(world.LevelSlots[i], level, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }

        // The files' PSTART persons (loaded under the header's level) moved to `level`, where they really are
        // (SaveGameFiles.PersonsLevel). Returns their names. The original never needs this: its PSTART is always the
        // header's level (save_load_pstart_section 0x59ce40 fills g_obj_table; level_unload_objects_to_limbo 0x58eec0
        // parks every g_obj_table person in the left level's limbo slot, obj_restore_saved_level_persons 0x545d40
        // brings back only the entered level's slot).
        public static HashSet<string> MovePersonsToLevel(WorldState world, string level)
        {
            SaveGameFiles s = world.Base;
            string header = s.Main.LevelName();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PersonRecord r in s.Main.Persons)
            {
                if (r.IsPlayer())
                    continue;
                names.Add(r.Name);
                SavedPerson p = world.Persons.Find(header, r.Name);
                if (p != null && world.Persons.Find(level, r.Name) == null)
                    p.Level = level;
            }
            s.PersonsLevel = level;
            return names;
        }

        // A rebuild save from before the sidecar said it ("pstart", "pheader"; only those are asked about) whose header level is not its PSTART level: none of
        // the PSTART persons is named by the header level's script (data/script/<level>.s) and exactly one other
        // level's script names them all. Null: the header's level (always so for files the original wrote).
        public static string InferPersonsLevel(SaveGameFiles s, List<string> levels, Soulbringer.Formats.IO.IFileSystem fs)
        {
            if (fs == null || levels == null)
                return null;
            List<string> names = new List<string>();
            foreach (PersonRecord r in s.Main.Persons)
                if (!r.IsPlayer())
                    names.Add(r.Name);
            if (names.Count == 0)
                return null;
            string header = s.Main.LevelName();
            string own = LevelScript(fs, header);
            if (own == null)
                return null;
            foreach (string n in names)
                if (NamesWord(own, n))
                    return null;
            string found = null;
            foreach (string lv in levels)
            {
                if (string.Equals(lv, header, StringComparison.OrdinalIgnoreCase))
                    continue;
                string text = LevelScript(fs, lv);
                if (text == null || !names.TrueForAll(n => NamesWord(text, n)))
                    continue;
                if (found != null)
                    return null;
                found = lv;
            }
            return found;
        }

        static string LevelScript(Soulbringer.Formats.IO.IFileSystem fs, string level)
        {
            string path = "data/script/" + level + ".s";
            return fs.Exists(path) ? fs.ReadAllText(path) : null;
        }

        static bool NamesWord(string text, string name)
        {
            int i = 0;
            while ((i = text.IndexOf(name, i, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                int e = i + name.Length;
                bool before = i == 0 || !(char.IsLetterOrDigit(text[i - 1]) || text[i - 1] == '_');
                bool after = e >= text.Length || !(char.IsLetterOrDigit(text[e]) || text[e] == '_');
                if (before && after)
                    return true;
                i = e;
            }
            return false;
        }

        static bool Moved(AiActorPosition a, float x, float y)
        {
            return Math.Abs(a.X - x) >= 1 || Math.Abs(a.Y - y) >= 1;
        }

        // How many earlier entries had this template + label.
        static int Occurrence(Dictionary<string, int> seen, SaveWorldObject so)
        {
            string key = so.Template + "\n" + so.Label;
            int n;
            seen.TryGetValue(key, out n);
            seen[key] = n + 1;
            return n;
        }

        // The entities lying on a level, by index, with that level's directory: on the file's own level the
        // IMID cell chains (exactly what the game had linked), on other levels every unreferenced live entity
        // whose level field (+0x38) is a level name or the "DN" + name the cell linker writes into the
        // non-head entries of a chain (map_cell_link_entity 0x53bd1c). docs/mechanics/world-items.md A7.
        // The hero's base attributes (+0x18..+0x20) and the timed modifiers named "P" (MISCSTART records); the
        // effective values the save holds (+0x22..+0x2a) are recomputed from them (docs/mechanics/stats.md).
        public static void LoadStats(Inventory inv, PersonRecord p, SaveMainFile m)
        {
            HeroStats st = inv.Stats;
            for (int i = 0; i < HeroStats.Count; i++)
                st.Base[i] = p.Attr(i);
            st.Modifiers.Clear();
            foreach (StatModifier mod in Modifiers(m))
            {
                if (Stricmp(mod.Name, p.Name) == 0)
                    st.Modifiers.Add(mod);
            }
            st.SavedEffective = Effective(inv);
        }

        // The MISCSTART stat modifier records (u32 count at +10, records from +14).
        public static List<StatModifier> Modifiers(SaveMainFile m)
        {
            List<StatModifier> list = new List<StatModifier>();
            if (m.Misc == null || m.Misc.Length < 14)
                return list;
            int n = SaveBytes.GetInt(m.Misc, 10);
            for (int i = 0; i < n && 14 + (i + 1) * StatModifier.Size <= m.Misc.Length; i++)
            {
                byte[] raw = new byte[StatModifier.Size];
                Array.Copy(m.Misc, 14 + i * StatModifier.Size, raw, 0, raw.Length);
                list.Add(new StatModifier(raw));
            }
            return list;
        }

        static short[] Effective(Inventory inv)
        {
            // The values the original stores and recomputes: without the OB-025 gauntlets bonus.
            Armour a = Armour.Compute(inv, true);
            short[] e = new short[HeroStats.Count];
            for (int i = 0; i < HeroStats.Count; i++)
                e[i] = inv.Stats.Effective(i, a);
            return e;
        }

        // Writes the base attributes, and the effective ones only when they changed since the load (unchanged
        // state keeps the file byte-identical, whatever the original stored mid-frame).
        static void ApplyStats(Inventory inv, PersonRecord p)
        {
            HeroStats st = inv.Stats;
            for (int i = 0; i < HeroStats.Count; i++)
                p.SetAttr(i, st.Base[i]);
            short[] e = Effective(inv);
            bool changed = st.SavedEffective == null;
            for (int i = 0; i < HeroStats.Count && !changed; i++)
                changed = e[i] != st.SavedEffective[i];
            if (!changed)
                return;
            for (int i = 0; i < HeroStats.Count; i++)
                p.SetAttr(5 + i, e[i]);
        }

        public static SortedDictionary<int, string> MapEntities(SaveMainFile m)
        {
            return MapEntities(m, m.LevelName());
        }

        // level: the level the file's IMID chains belong to (the header's, before Apply changes it).
        static SortedDictionary<int, string> MapEntities(SaveMainFile m, string level)
        {
            SortedDictionary<int, string> map = new SortedDictionary<int, string>();
            HashSet<int> children = new HashSet<int>();
            for (int i = 0; i < m.Entities.Count; i++)
            {
                MapEntityRecord e = m.Entities[i];
                if (e.IsFree())
                    continue;
                for (int k = 0; k < e.ChildCount && k < MapEntityRecord.MaxChildren; k++)
                    children.Add(e.Child(k));
            }
            if (m.CellHeads != null)
            {
                for (int c = 0; c + 4 <= m.CellHeads.Length; c += 4)
                {
                    int idx = SaveBytes.GetInt(m.CellHeads, c);
                    int guard = 0;
                    while (idx >= 0 && idx < m.Entities.Count && guard++ < 10000)
                    {
                        if (!m.Entities[idx].IsFree() && !map.ContainsKey(idx))
                            map[idx] = level;
                        idx = m.Entities[idx].CellNext;
                    }
                }
            }
            for (int i = 0; i < m.Entities.Count; i++)
            {
                MapEntityRecord e = m.Entities[i];
                if (e.IsFree() || map.ContainsKey(i) || children.Contains(i) || (e.X == 0 && e.Y == 0))
                    continue;
                string l = e.Level;
                if (l.StartsWith("DN", StringComparison.Ordinal))
                    l = l.Substring(2);
                if (l.Length == 0 || string.Equals(l, "Someone", StringComparison.Ordinal) || string.Equals(l, "new", StringComparison.Ordinal))
                    continue;
                if (string.Equals(l, ShopTable.HexStore, StringComparison.OrdinalIgnoreCase))
                    continue;   // sent to the Hex from the inventory: in the store, not on a map
                if (string.Equals(l, level, StringComparison.OrdinalIgnoreCase))
                    continue;   // the file's level: only what the cell chains hold is on the map
                map[i] = l;
            }
            return map;
        }

        static Item ToItem(SaveMainFile m, ItemCatalog items, int index, int depth)
        {
            if (index < 0 || index >= m.Entities.Count || depth > 8)
                return null;
            MapEntityRecord e = m.Entities[index];
            if (e.IsFree())
                return null;
            ItemDef def = items.Defs.Get(e.Group, e.Record);
            if (def == null)
                return null;
            Item it = new Item();
            it.Def = def;
            it.Quantity = e.Quantity;
            it.Condition = e.Condition;
            it.Charges = e.Charges;
            it.Label = e.Label;
            it.Level = e.Level;
            it.Flags = e.Flags;
            it.Model = e.Model;
            it.SaveIndex = index;
            if (def.IsContainer())
            {
                it.Contents = new List<Item>();
                for (int i = 0; i < e.ChildCount && i < MapEntityRecord.MaxChildren; i++)
                    it.Contents.Add(ToItem(m, items, e.Child(i), depth + 1));
            }
            return it;
        }

        static Item FindBySaveIndex(Inventory inv, int index)
        {
            if (index < 0)
                return null;
            Item r = FindBySaveIndex(inv.Backpack, index);
            return r != null ? r : FindBySaveIndex(inv.Equip, index);
        }

        static Item FindBySaveIndex(IList<Item> slots, int index)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item it = slots[i];
                if (it == null)
                    continue;
                if (it.SaveIndex == index)
                    return it;
                if (it.Contents != null)
                {
                    Item r = FindBySaveIndex(it.Contents, index);
                    if (r != null)
                        return r;
                }
            }
            return null;
        }

        static int CompassOffset(SaveMainFile m)
        {
            if (m.Misc == null || m.Misc.Length < 14) return -1;
            int offset = 22 + SaveBytes.GetInt(m.Misc, 10) * 0x4c;
            return offset >= 22 && offset + 17 <= m.Misc.Length ? offset : -1;
        }

        static void LoadCompass(SaveMainFile m, Soulbringer.Ui.Compass compass)
        {
            int p = CompassOffset(m);
            if (p < 0) return;
            compass.HexAngle = SaveBytes.GetFloat(m.Misc, p);
            compass.HexVelocity = SaveBytes.GetFloat(m.Misc, p + 4);
            compass.Angle = SaveBytes.GetFloat(m.Misc, p + 8);
            compass.Velocity = SaveBytes.GetFloat(m.Misc, p + 12);
            compass.Jammed = m.Misc[p + 16] != 0;
        }

        static void StoreCompass(SaveMainFile m, Soulbringer.Ui.Compass compass)
        {
            int p = CompassOffset(m);
            if (p < 0) return;
            SaveBytes.SetFloat(m.Misc, p, compass.HexAngle);
            SaveBytes.SetFloat(m.Misc, p + 4, compass.HexVelocity);
            SaveBytes.SetFloat(m.Misc, p + 8, compass.Angle);
            SaveBytes.SetFloat(m.Misc, p + 12, compass.Velocity);
            m.Misc[p + 16] = (byte)(compass.Jammed ? 1 : 0);
        }

        // Writes the world over s (normally world.Base): flags, quest log, doors, the hero's purse, stats and items,
        // and the header's level / last teleport. mapFile: the level's map file name for the header (null = keep).
        public static void Apply(WorldState world, SaveGameFiles s, string mapFile)
        {
            Apply(world, s, mapFile, null);
        }

        // originals: the slot directories of original-provenance saves (SaveService.OriginalSaveDirs), the bases and
        // dead-body samples s_ai.sav is rebuilt from when the persons' level or order changed (savegame.md 5.7).
        public static void Apply(WorldState world, SaveGameFiles s, string mapFile, IList<string> originals)
        {
            SaveMainFile m = s.Main;
            s.Incomplete = AiWriter ? new List<string>() : null;
            if (world.LeftLevelSinceBase)
                DropStaleEmitters(m);
            world.GlowFountains.Store(m.Particles);
            s.Script.SetCharAlignments(world.Alignments);
            string fileLevel = m.LevelName();   // the level the IMID cell chains belong to
            s.Script.SetCompassNames(world.Compass.Names);
            s.Script.SetModelSwaps(world.ModelSwaps);
            if (!string.Equals(s.Script.StageName(), string.IsNullOrEmpty(world.HeroStage) ? null : world.HeroStage, StringComparison.Ordinal))
                s.Script.SetStageName(world.HeroStage);
            s.Script.SetProfileFlags(world.Profiles);
            s.Script.SetProfilePortraits(world.Profiles);   // ChangeProfilePortrait (the hero's PC2..PC5)
            StoreCompass(m, world.Compass);

            // Flags, sorted like the original's table (crt_stricmp: lower-cased bytes, so '_' sorts before letters).
            List<string> names = new List<string>(world.Flags.Values.Keys);
            names.Sort(Stricmp);
            s.Script.Flags.Clear();
            for (int i = 0; i < names.Count; i++)
            {
                SaveFlag f = new SaveFlag();
                f.Name = names[i];
                f.Value = world.Flags.Values[names[i]];
                s.Script.Flags.Add(f);
            }

            s.Script.Quests.Clear();
            for (int i = 0; i < world.Quests.Entries.Count; i++)
            {
                QuestEntry e = world.Quests.Entries[i];
                SaveQuest q = new SaveQuest();
                q.Id = e.Id;
                q.Title = e.Title;
                q.Body = e.Body;
                q.State = e.Active;
                q.Extra = e.Extra;
                s.Script.Quests.Add(q);
            }

            // Hex stones: written in list order when the file has the section.
            if (s.Script.Gap3 != null)
            {
                s.Script.HexStones.Clear();
                for (int i = 0; i < world.HexStones.Stones.Count; i++)
                {
                    HexStone e = world.HexStones.Stones[i];
                    SaveHexStone h = new SaveHexStone();
                    h.Name = e.Name;
                    h.Level = e.Level;
                    h.Kind = e.Kind;
                    h.X = (short)e.X;
                    h.Y = (short)e.Y;
                    h.Text = e.Text;
                    h.Active = e.Active ? 1 : 0;
                    h.Point = e.Point;
                    s.Script.HexStones.Add(h);
                }
            }

            // Doors: matched by level + name.
            for (int i = 0; i < m.Doors.Count; i++)
            {
                byte[] d = m.Doors[i];
                DoorEntry e = world.Doors.Get(SaveBytes.GetString(d, DoorLevel, 0xe0 - DoorLevel), SaveBytes.GetString(d, DoorName, 0x20));
                if (e == null)
                    continue;
                d[DoorState] = (byte)e.State;
                d[DoorFlags] = (byte)e.Flags;
                SaveBytes.SetFloat(d, DoorSpeed, e.Speed);
                SaveBytes.SetFloat(d, DoorProgress, e.Progress);
            }

            // Persons: PSTART must hold the hero's level. Files whose PSTART is another level's (a template, or a
            // rebuild save from before limbo moves) get the level change the original makes (MovePersons).
            if (world.Level != null && !string.Equals(world.Level, s.PersonsLevelName(), StringComparison.OrdinalIgnoreCase))
                MovePersons(world, s, world.Level, world.GameTime);
            // Header.
            if (world.Level != null && !string.Equals(world.Level, m.LevelName(), StringComparison.OrdinalIgnoreCase))
            {
                if (s.PersonsLevel == null)
                    s.PersonsLevel = m.LevelName();   // no level slot table: PSTART stays the old level's
                m.SetLevelName(world.Level);
                if (mapFile != null)
                {
                    Array.Clear(m.MapFile, 0, m.MapFile.Length);
                    SaveBytes.SetString(m.MapFile, 0, m.MapFile.Length, mapFile);
                }
                m.LastTele = world.EntryPoint;
                if (string.Equals(s.PersonsLevel, world.Level, StringComparison.OrdinalIgnoreCase))
                    s.PersonsLevel = null;
            }
            s.Script.SetLevelScript(m.LevelName());
            m.LastTeleFlag = world.HideTeleportNames;

            ApplyPersons(world, s, originals);

            PersonRecord p = m.Player();
            if (p == null)
                return;
            p.Gold = world.Player.Gold;
            p.Hp = (short)world.Hp;
            p.HpMax = (short)world.HpMax;
            p.Mana = (short)world.Mana;
            p.ManaMax = (short)world.ManaMax;
            p.Experience = (int)world.Experience;
            p.Level = (sbyte)world.PlayerLevel;
            ApplyStats(world.Player, p);
            if (m.Macros != null && m.Macros.Length >= StatPointsOffset + 2)
                SaveBytes.SetUShort(m.Macros, StatPointsOffset, (ushort)world.StatPoints);

            // World objects' enabled / placed flags (only the changed ones are written).
            Dictionary<string, int> seenW = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (SaveWorldObject so in s.Script.WorldObjects)
            {
                WorldObject o = world.WorldObjects.Find(so.Template, so.Label, Occurrence(seenW, so));
                if (o == null)
                    continue;
                if (so.Enabled != o.Enabled)
                    so.Enabled = o.Enabled;
                if (so.Placed != o.Placed)
                    so.Placed = o.Placed;
            }

            // Items: free the entities the hero had, then write every carried item into its old record (or a
            // free / new one).
            HashSet<int> old = new HashSet<int>();
            // Map entities of this file: those picked up in the rebuild may move into the hero's records; those gone
            // from the world (picked up, merged into a stack, or the template's items of a new game) are freed below.
            SortedDictionary<int, string> fileMap = MapEntities(m, fileLevel);
            HashSet<int> mapKeep = new HashSet<int>();
            if (world.MapFromBase)
            {
                foreach (Item it in world.MapItems)
                {
                    // picked up and put down elsewhere: written again below, over its own record
                    if (it.SaveIndex >= 0 && !MovedOnMap(m, it, fileMap))
                        mapKeep.Add(it.SaveIndex);
                }
                foreach (int idx in world.MapKeepRaw)
                    mapKeep.Add(idx);
            }
            List<int> mapGone = new List<int>();
            foreach (int idx in fileMap.Keys)
            {
                if (mapKeep.Contains(idx))
                    continue;
                mapGone.Add(idx);
                if (world.MapFromBase)
                    CollectEntities(m, idx, old, 0);   // a picked-up item keeps its record (a bag its children's); the rest is freed with the hero's leftovers
                else
                    m.Entities[idx].Group = MapEntityRecord.FreeGroup;
            }
            // Out of the cell chains while their records are whole: a freed record may be taken by a new item, and the
            // rest of its cell's items hang on its +0x14.
            if (string.Equals(fileLevel, m.LevelName(), StringComparison.OrdinalIgnoreCase))
                UnlinkAll(m, mapGone);
            for (int i = 0; i < p.ItemCapacity && i < PersonRecord.BackpackSlots; i++)
                CollectEntities(m, p.Item(i), old, 0);
            for (int i = 0; i < PersonRecord.EquipSlots; i++)
                CollectEntities(m, p.Equip(i), old, 0);
            // Shop stock records are part of the pool too: a bought item may take its record to the hero and a sold one
            // the other way. Unchanged shops keep theirs as they are.
            foreach (byte[] raw in m.Shops)
            {
                Shop now = world.Shops.Find(SaveBytes.GetString(raw, 0, 0x20));
                if (now != null && now.Unreadable)
                    continue;   // its records stay as they are
                int count = Math.Min(SaveBytes.GetInt(raw, ShopCount), Shop.MaxItems);
                for (int i = 0; i < count; i++)
                    CollectEntities(m, SaveBytes.GetInt(raw, 0x2c + i * 4), old, 0);
            }
            HashSet<int> keep = new HashSet<int>();
            CollectKept(world.Player.Backpack, keep);
            CollectKept(world.Player.Equip, keep);
            CollectKept(world.MapItems, keep);   // dropped by the hero: a new item must not get its record
            foreach (Shop sh in world.Shops.Shops)
                CollectKept(sh.Items, keep);
            int scriptedHeld = SaveBytes.GetInt(p.Raw, 0x17c);
            if (scriptedHeld >= 0 && old.Contains(scriptedHeld) && !keep.Contains(scriptedHeld))
                SaveBytes.SetInt(p.Raw, 0x17c, -1);
            foreach (int idx in old)
            {
                if (!keep.Contains(idx))
                    m.Entities[idx].Group = MapEntityRecord.FreeGroup;
            }
            HashSet<int> pool = new HashSet<int>(old);   // the records still to be had: each goes to one item only
            // A save written before 2026-12-29 can have one record for two items: the one that stays where it is (on the
            // ground, in a shop without trade) keeps it.
            HashSet<int> inPlace = new HashSet<int>();
            foreach (int idx in fileMap.Keys)
                if (mapKeep.Contains(idx))
                    CollectEntities(m, idx, inPlace, 0);
            foreach (Shop sh in world.Shops.Shops)
                if (sh.Raw != null && !sh.Dirty)
                    foreach (Item it in sh.Items)
                        CollectEntities(m, it.SaveIndex, inPlace, 0);
            pool.ExceptWith(inPlace);
            foreach (int idx in mapGone)
                if (inPlace.Contains(idx))
                    m.Entities[idx].Level = "Someone";   // the shop's now: no longer on a map (map_cell_unlink_entity)
            for (int i = 0; i < PersonRecord.BackpackSlots; i++)
                p.SetItem(i, WriteItem(m, world.Player.Backpack[i], i, pool));
            for (int i = 0; i < PersonRecord.EquipSlots; i++)
                p.SetEquip(i, WriteItem(m, world.Player.Equip[i], -1, pool));   // +0x48 is not the equip slot: kept
            if (world.Player.Held != null)
                p.HeldItem = world.Player.Held.SaveIndex;
            else if (p.HeldItem >= 0 && old.Contains(p.HeldItem))
                p.HeldItem = -1;   // sheathed, or the held item was dropped / removed in the rebuild

            WriteShops(world, m, pool);
            WriteMapItems(world, m, fileMap, mapGone, pool, !string.Equals(fileLevel, m.LevelName(), StringComparison.OrdinalIgnoreCase));
            world.MapFromBase = true;
            s.Main.Mines = world.MineCarts.Save(s.Main.Mines);
            world.MineCarts.StoreEffects(s.Main.Particles);
            Soulbringer.Fx.FxEmitterSave.Store(s.Main, world.FxEmitters);   // after the persons: owners are PSTART indices
            AiHeldWeapon.Apply(world, s);
            HeroSave.Apply(world, s);
        }

        // EMSTART records the rebuild does not simulate (spell emitters, script FX...) describe the effect pool of the
        // level Base was saved on. Every level entry clears that pool (level_finish_load_and_init 0x58f810 ->
        // fx_reset_state), so once a level was left they are dropped: the original would otherwise restore them on
        // the new level (save_load_world_sections 0x5998a0). The emitters the rebuild does simulate (glow fountains,
        // mine carts, fires, daze, vomit, puzzle jets, lock-door glows) are written from the live state after this.
        public static void DropStaleEmitters(SaveMainFile m)
        {
            for (int i = m.Particles.Count - 1; i >= 0; i--)
            {
                byte[] b = m.Particles[i];
                if (Soulbringer.Fx.GlowFountains.IsGlow(b) || MineCarts.IsCartEmitter(b) || Soulbringer.Fx.FxEmitterSave.Handled(b))
                    continue;
                m.Particles.RemoveAt(i);
            }
        }

        // SHOPSSTART: changed shops get their stock written (records reused from the owned pool); unchanged shops keep
        // their bytes. A shop table built in the rebuild (new game) replaces the template's.
        static void WriteShops(WorldState world, SaveMainFile m, HashSet<int> owned)
        {
            List<byte[]> outShops = new List<byte[]>();
            foreach (Shop sh in world.Shops.Shops)
            {
                byte[] raw = sh.Raw;
                if (raw != null && (!sh.Dirty || sh.Unreadable))
                {
                    outShops.Add(raw);
                    continue;
                }
                if (raw == null)
                {
                    raw = new byte[SaveMainFile.ShopSize];
                    SaveBytes.SetString(raw, 0, 0x20, sh.Name);
                }
                raw[0x20] = (byte)sh.Byte20;
                raw[0x21] = (byte)sh.Flags21;
                raw[0x22] = (byte)sh.Flags22;
                SaveBytes.SetFloat(raw, 0x24, sh.SellMult);
                SaveBytes.SetFloat(raw, 0x28, sh.BuyMult);
                int oldCount = Math.Min(SaveBytes.GetInt(raw, ShopCount), Shop.MaxItems);
                for (int i = 0; i < Math.Max(oldCount, sh.Items.Count); i++)
                    SaveBytes.SetInt(raw, 0x2c + i * 4, i < sh.Items.Count ? WriteItem(m, sh.Items[i], -1, owned) : 0);
                SaveBytes.SetInt(raw, ShopCount, sh.Items.Count);
                sh.Raw = raw;
                sh.Dirty = false;
                outShops.Add(raw);
            }
            m.Shops = outShops;
        }

        // Map items: new ones (spawned or dropped in the rebuild) get records; a changed stack size is written; the
        // file level's IMID cell chains lose the gone entities and gain the new ones at their head (rebuilt whole
        // when the save's level changed). Untouched items are not rewritten, so an unmodified game saves identical.
        static void WriteMapItems(WorldState world, SaveMainFile m, SortedDictionary<int, string> fileMap, List<int> gone, HashSet<int> owned, bool levelChanged)
        {
            string level = m.LevelName();
            HashSet<int> left = new HashSet<int>(gone);
            List<Item> added = new List<Item>();
            foreach (Item it in world.MapItems)
            {
                bool inFile = world.MapFromBase && it.SaveIndex >= 0 && fileMap.ContainsKey(it.SaveIndex) && !left.Contains(it.SaveIndex);
                if (inFile)
                {
                    MapEntityRecord e = m.Entities[it.SaveIndex];
                    if (e.Quantity != it.Quantity)
                        e.Quantity = (ushort)it.Quantity;
                    continue;
                }
                int idx = WriteItem(m, it, -1, owned);
                MapEntityRecord r = m.Entities[idx];
                r.X = (ushort)it.X;
                r.Height = (ushort)it.Height;
                r.Y = (ushort)it.Y;
                r.CellNext = -1;
                added.Add(it);
            }
            if (m.CellHeads == null)
                return;
            int cells = m.CellHeads.Length / 4;
            // the row length is the level's width in cells (ravint1 is 128 x 256): with another one, items in the south
            // fall outside the array and are lost. Only a caller that does not know the size gets a square.
            bool sized = world.MapCellsWide > 0 && world.MapCellsHigh > 0;
            int width = sized ? world.MapCellsWide : (int)Math.Round(Math.Sqrt(cells));
            if (levelChanged)
            {
                // IMID holds one head per map cell of the HEADER level: the original reads width * height dwords of the
                // level it loads (save_load_world_sections), so the old level's array would shift every later section
                // (PSTART read as garbage: no hero, g_player_obj_id = -1)
                if (sized && world.MapCellsWide * world.MapCellsHigh != cells)
                {
                    cells = world.MapCellsWide * world.MapCellsHigh;
                    m.CellHeads = new byte[cells * 4];
                }
                for (int c = 0; c < cells; c++)
                    SaveBytes.SetInt(m.CellHeads, c * 4, -1);
                foreach (Item it in world.MapItems)
                {
                    if (string.Equals(it.Level, level, StringComparison.OrdinalIgnoreCase))
                        Link(m, width, it.SaveIndex);
                }
                return;
            }
            foreach (Item it in added)
            {
                if (string.Equals(it.Level, level, StringComparison.OrdinalIgnoreCase))
                    Link(m, width, it.SaveIndex);
            }
        }

        static int CellOf(MapEntityRecord e, int width)
        {
            return e.Y / 256 * width + e.X / 256;
        }

        static void Link(SaveMainFile m, int width, int idx)
        {
            MapEntityRecord e = m.Entities[idx];
            int c = CellOf(e, width);
            if (c < 0 || c * 4 + 4 > m.CellHeads.Length)
                return;
            e.CellNext = SaveBytes.GetInt(m.CellHeads, c * 4);
            SaveBytes.SetInt(m.CellHeads, c * 4, idx);
        }

        // A ground item that no longer lies as its record has it: picked up in the rebuild and put down again. A stack
        // size alone is written in place (WriteMapItems).
        static bool MovedOnMap(SaveMainFile m, Item it, SortedDictionary<int, string> fileMap)
        {
            string level;
            if (!fileMap.TryGetValue(it.SaveIndex, out level))
                return false;
            MapEntityRecord e = m.Entities[it.SaveIndex];
            return e.X != (ushort)it.X || e.Y != (ushort)it.Y || !string.Equals(level, it.Level, StringComparison.OrdinalIgnoreCase);
        }

        static void UnlinkAll(SaveMainFile m, List<int> gone)
        {
            if (m.CellHeads == null || gone.Count == 0)
                return;
            HashSet<int> chained = new HashSet<int>();
            for (int c = 0; c * 4 + 4 <= m.CellHeads.Length; c++)
            {
                int idx = SaveBytes.GetInt(m.CellHeads, c * 4);
                while (idx >= 0 && idx < m.Entities.Count && chained.Add(idx))
                    idx = m.Entities[idx].CellNext;
            }
            foreach (int idx in gone)
            {
                if (chained.Contains(idx))
                    Unlink(m, idx);
            }
        }

        static void Unlink(SaveMainFile m, int idx)
        {
            for (int c = 0; c * 4 + 4 <= m.CellHeads.Length; c++)
            {
                int head = SaveBytes.GetInt(m.CellHeads, c * 4);
                if (head == idx)
                {
                    SaveBytes.SetInt(m.CellHeads, c * 4, m.Entities[idx].CellNext);
                    m.Entities[idx].CellNext = -1;
                    return;
                }
                int prev = head, guard = 0;
                while (prev >= 0 && prev < m.Entities.Count && guard++ < 10000)
                {
                    int next = m.Entities[prev].CellNext;
                    if (next == idx)
                    {
                        m.Entities[prev].CellNext = m.Entities[idx].CellNext;
                        m.Entities[idx].CellNext = -1;
                        return;
                    }
                    prev = next;
                }
            }
        }

        // Points the camera's B vector (current and goal: the followed person's map x/y) at the hero, so a reload in
        // the rebuild finds him there; the original re-aims its camera every frame anyway.
        public static void SetCameraFocus(SaveMainFile m, float x, float y)
        {
            PersonRecord p = m.Player();
            int pi = p != null ? m.Persons.IndexOf(p) : -1;
            if (pi < 0 || m.CameraTarget() != pi || (x == 0 && y == 0))
                return;
            SaveBytes.SetFloat(m.Camera, 6 * 4, x);
            SaveBytes.SetFloat(m.Camera, 7 * 4, y);
            SaveBytes.SetFloat(m.Camera, 9 * 4, x);
            SaveBytes.SetFloat(m.Camera, 10 * 4, y);
        }

        // True when a load finds the hero at (x, y) from the camera focus (Load reads it only when the camera follows
        // the hero's PSTART index). A save whose persons were not rebuilt (aistale) keeps the template's camera, which
        // follows another index: the position then goes into s_rebuild.sav ("hero" line; playtest 2026-11-03).
        public static bool FocusHolds(SaveMainFile m, float x, float y)
        {
            PersonRecord p = m.Player();
            int pi = p != null ? m.Persons.IndexOf(p) : -1;
            return pi >= 0 && m.CameraTarget() == pi && Math.Abs(m.CameraFloat(9) - x) < 1 && Math.Abs(m.CameraFloat(10) - y) < 1;
        }

        // crt_stricmp order.
        public static int Stricmp(string a, string b)
        {
            int n = Math.Min(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                int x = char.ToLowerInvariant(a[i]), y = char.ToLowerInvariant(b[i]);
                if (x != y)
                    return x - y;
            }
            return a.Length - b.Length;
        }

        // A person's kept container whose contents changed in the rebuild (AwardObjToContainerInBackpack puts ingots
        // into a brigand's sack): the container and its children are written again over their own records, new
        // children take new records and children it no longer holds are freed. An unchanged container keeps its bytes.
        static void RewriteChangedContainer(SaveMainFile m, Item it)
        {
            if (it == null || it.Contents == null || it.SaveIndex < 0 || it.SaveIndex >= m.Entities.Count)
                return;
            if (!ContentsChanged(m, it, 0))
                return;
            HashSet<int> owned = new HashSet<int>();
            CollectEntities(m, it.SaveIndex, owned, 0);
            HashSet<int> old = new HashSet<int>(owned);
            WriteItem(m, it, -1, owned);
            HashSet<int> kept = new HashSet<int>();
            kept.Add(it.SaveIndex);
            CollectKept(it.Contents, kept);
            foreach (int idx in old)
                if (!kept.Contains(idx))
                    m.Entities[idx].Group = MapEntityRecord.FreeGroup;
        }

        // True when a container item's children differ from its record's (child records, quantities, nested).
        static bool ContentsChanged(SaveMainFile m, Item it, int depth)
        {
            if (depth > 8)
                return false;
            MapEntityRecord e = m.Entities[it.SaveIndex];
            int records = Math.Min((int)e.ChildCount, MapEntityRecord.MaxChildren);
            int n = Math.Max(records, it.Contents.Count);
            for (int i = 0; i < n; i++)
            {
                int idx = i < records ? e.Child(i) : -1;
                if (idx >= m.Entities.Count || (idx >= 0 && m.Entities[idx].IsFree()))
                    idx = -1;
                Item c = i < it.Contents.Count ? it.Contents[i] : null;
                if (c == null)
                {
                    if (idx >= 0)
                        return true;
                    continue;
                }
                if (c.SaveIndex < 0 || c.SaveIndex != idx || m.Entities[idx].Quantity != (ushort)c.Quantity)
                    return true;
                if (c.Contents != null && ContentsChanged(m, c, depth + 1))
                    return true;
            }
            return false;
        }

        static void CollectEntities(SaveMainFile m, int index, HashSet<int> into, int depth)
        {
            if (index < 0 || index >= m.Entities.Count || depth > 8 || !into.Add(index))
                return;
            MapEntityRecord e = m.Entities[index];
            for (int i = 0; i < e.ChildCount && i < MapEntityRecord.MaxChildren; i++)
                CollectEntities(m, e.Child(i), into, depth + 1);
        }

        static void CollectKept(IList<Item> slots, HashSet<int> into)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item it = slots[i];
                if (it == null)
                    continue;
                if (it.SaveIndex >= 0)
                    into.Add(it.SaveIndex);
                if (it.Contents != null)
                    CollectKept(it.Contents, into);
            }
        }

        // slot: backpack / container position for +0x48, -1 = leave it. owned: entity indices that belonged to the hero in
        // this file (an item may reuse its record only then). A record taken leaves owned: an item with a stale index must
        // not write over the one that has it now (a dropped herb came back in place of a new sword).
        static int WriteItem(SaveMainFile m, Item it, int slot, HashSet<int> owned)
        {
            if (it == null)
                return -1;
            int idx = it.SaveIndex;
            bool reuse = idx >= 0 && idx < m.Entities.Count && owned.Contains(idx);
            if (!reuse)
            {
                idx = m.AllocEntity();
                m.Entities[idx] = MapEntityRecord.NewFree();
            }
            owned.Remove(idx);
            MapEntityRecord e = m.Entities[idx];
            e.Group = (byte)it.Def.Group;
            e.Record = (ushort)it.Def.Record;
            e.Quantity = (ushort)it.Quantity;
            e.Condition = (ushort)it.Condition;
            e.Charges = (ushort)it.Charges;
            e.Label = it.Label;
            e.Level = it.Level;
            e.Flags = (byte)it.Flags;
            if (!reuse && slot >= 0)
                e.SlotIndex = (byte)slot;   // reused records keep theirs (a container child's +0x48 need not be its index)
            e.Model = ModelOf(it);
            it.Model = e.Model;
            it.SaveIndex = idx;
            if (it.Contents != null)
            {
                // Only the counted children are pointers; bytes past the count are left alone on a reused record.
                int count = reuse ? Math.Max((int)e.ChildCount, it.Contents.Count) : Math.Max(it.Def.ContainerSlots, it.Contents.Count);
                count = Math.Min(count, MapEntityRecord.MaxChildren);
                e.ChildCount = (byte)count;
                for (int i = 0; i < count; i++)
                    e.SetChild(i, i < it.Contents.Count ? WriteItem(m, it.Contents[i], i, owned) : -1);
            }
            return idx;
        }

        // Record +0x8: the item's model by its place in iobjs.dat, as the original looks it up. It draws a gold pile as one
        // of three models by its amount and leaves that number in the record (0x53d63c, 0x505fa8): a gold record keeps it.
        public static int ModelOf(Item it)
        {
            bool gold = string.Equals(it.Def.Name, Inventory.GoldName, StringComparison.OrdinalIgnoreCase);
            if (it.Def.ModelIndex < 0 || (gold && it.Model > 0))
                return Math.Max(it.Model, 0);
            return it.Def.ModelIndex;
        }
    }
}
