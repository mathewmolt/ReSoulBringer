// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Save;
using Soulbringer.Items;

namespace Soulbringer.World
{
    // The hero's state beyond the GameObj fields OriginalSave reads itself (docs/formats/savegame.md 6.1):
    // heading (s_ai snapshot), the held item's render slot (+0x178), g_game_time (MISCSTART), RememberEP's copy
    // (s_script header dword 0x1e786a0), the ten sequence slots (MACSTART), the HUD selection (ADSTART).
    // Every write is skipped when the value is the one the file already has, so an unmodified load + save
    // stays byte-identical.
    public static class HeroSave
    {
        // MACSTART: 16 x 0x208 action slots, then 10 x 0x2b0 sequence records (+0x204 count, +0x208 int ids[15]).
        public const int SequenceBase = 16 * 0x208, SequenceSize = 0x2b0, SequenceCount = 10, SequenceMax = 15;
        // s_script: "GREG_LOGIC_START\0", dword version, dword 0x1e786a0 (RememberEP).
        const int RememberOffset = 17 + 4;
        // ADSTART: hovered item, list mode, 6 x (selected item, slot), selected action slot (save_write_world_state 0x59a0a0).
        const int AdWords = 15;

        public static void Load(SaveGameFiles s, ItemCatalog items, WorldState world)
        {
            SaveMainFile m = s.Main;
            world.GameTime = 0;
            int gt = GameTimeOffset(m);
            if (gt >= 0)
                world.GameTime = BitConverter.ToDouble(m.Misc, gt);
            world.ObjectEffectQueue = ReadObjectEffects(m);
            ReadShake(m, world);
            ReadComboPoint(m, world);
            if (s.Script.Head != null && s.Script.Head.Length >= RememberOffset + 4)
                world.RememberedExperience = (uint)SaveBytes.GetInt(s.Script.Head, RememberOffset);
            world.Combos = ReadCombos(m);
            world.ComboBook = Soulbringer.Combat.ComboBook.FromMacros(m.Macros, SequenceBase);
            world.HudItems = new HudItems();
            world.HudLoaded = null;
            if (m.Ad != null && m.Ad.Length >= AdWords * 4)
                LoadHud(m, items, world);

            // Heading: the hero's actor snapshot in s_ai.sav (the position itself comes from the camera focus).
            PersonRecord p = m.Player();
            world.HeroFlags = p != null && (p.Flags & 2) != 0 ? Soulbringer.Scripting.PersonPose.Invisible : 0;
            if (p != null)
            {
                for (int i = 0; i < 5; i++)
                    world.ElementShares[i] = BitConverter.ToSingle(p.Raw, Soulbringer.Magic.SpellRules.SaveOffset[i]);
                int pi = m.Persons.IndexOf(p);
                List<AiActorPosition> at = OriginalSave.CurrentActorPositions(s);
                if (at != null && pi < at.Count)
                    world.Heading = at[pi].Heading;
            }
        }

        public static void Apply(WorldState world, SaveGameFiles s)
        {
            Soulbringer.Magic.MagicSave.Apply(world, s.Main);
            SaveMainFile m = s.Main;
            int gt = GameTimeOffset(m);
            if (gt >= 0 && BitConverter.ToDouble(m.Misc, gt) != world.GameTime)
                BitConverter.TryWriteBytes(new Span<byte>(m.Misc, gt, 8), world.GameTime);
            if (s.Script.Head != null && s.Script.Head.Length >= RememberOffset + 4 &&
                (uint)SaveBytes.GetInt(s.Script.Head, RememberOffset) != world.RememberedExperience)
                SaveBytes.SetInt(s.Script.Head, RememberOffset, (int)world.RememberedExperience);
            if (world.ComboBook != null)
                world.ComboBook.WriteTo(m.Macros, SequenceBase);
            WriteCombos(m, world.Combos);
            WriteObjectEffects(m, world.ObjectEffectQueue);
            WriteShake(m, world);
            WriteComboPoint(m, world);

            PersonRecord p = m.Player();
            if (p == null)
                return;
            for (int i = 0; i < 5; i++)
            {
                int offset = Soulbringer.Magic.SpellRules.SaveOffset[i];
                if (BitConverter.ToSingle(p.Raw, offset) != world.ElementShares[i])
                    BitConverter.TryWriteBytes(new Span<byte>(p.Raw, offset, 4), world.ElementShares[i]);
            }
            // MakeInvisible P: GameObj +0xa8 bit 1 (objmgr_set_named_object_flag_2 0x582164)
            int heroFlags = (p.Flags & ~2) | ((world.HeroFlags & Soulbringer.Scripting.PersonPose.Invisible) != 0 ? 2 : 0);
            if (heroFlags != p.Flags)
                p.Flags = heroFlags;
            // The held item's render slot follows the held item (+0x178 = +0x174 in every sample).
            if (SaveBytes.GetInt(p.Raw, 0x178) != p.HeldItem)
                SaveBytes.SetInt(p.Raw, 0x178, p.HeldItem);
            ShowHands(p);
            if (m.Ad != null && m.Ad.Length >= AdWords * 4)
                WriteHud(m, world);

            // Heading only (a move is written by OriginalSave.ApplyPersons).
            int pi = m.Persons.IndexOf(p);
            List<AiActorPosition> at = OriginalSave.CurrentActorPositions(s);
            if (at != null && pi < at.Count && world.HasPosition && Math.Abs(Wrap(at[pi].Heading) - Wrap(world.Heading)) > 1e-4f)
            {
                SaveAiFile ai = SaveAiFile.Read(s.Ai);
                ai.SetPosition(at[pi], at[pi].X, at[pi].Y, world.Heading);
            }
        }

        public const int FirstHandPart = 12, LastHandPart = 13;   // of the 14 parts of a human model

        // The model parts that draw the items of the render slots +0x178 and +0x17c are shown exactly when there is an
        // item (all 6549 human persons of the original saves). A shown part without an item stops the original as soon as
        // the hero is drawn (gfx_draw_actor_held_item_model 0x41c91c); an item without its part cannot be seen.
        // was: obj_set_first_render_slot (0x583644), obj_clear_first_render_slot (0x5835a4) and _last_ (0x41bb44)
        public static void ShowHands(PersonRecord p)
        {
            if (p.SlotEnabled == null || p.SlotEnabled.Length != (LastHandPart + 1) * 4)
                return;
            SaveBytes.SetInt(p.SlotEnabled, FirstHandPart * 4, SaveBytes.GetInt(p.Raw, 0x178) >= 0 ? 1 : 0);
            SaveBytes.SetInt(p.SlotEnabled, LastHandPart * 4, SaveBytes.GetInt(p.Raw, 0x17c) >= 0 ? 1 : 0);
        }

        static float Wrap(float h)
        {
            double t = h % (2 * Math.PI);
            if (t < 0)
                t += 2 * Math.PI;
            return (float)t;
        }

        // MISCSTART: 6 bytes, target id, u32 n, n x 0x4c stat modifiers, then the double g_game_time.
        public static int GameTimeOffset(SaveMainFile m)
        {
            if (m.Misc == null || m.Misc.Length < 14)
                return -1;
            int at = 14 + SaveBytes.GetInt(m.Misc, 10) * 0x4c;
            return at >= 14 && at + 8 <= m.Misc.Length ? at : -1;
        }

        // MISCSTART after the game time: 4 compass dwords, 2 bytes, a dword, u32 doves + n x 0x54, the serial counter,
        // then u32 n + n x 0x24 object-effect entries (save_write_misc 0x59bc70). Offset of that count, or -1.
        public static int ObjectEffectOffset(SaveMainFile m)
        {
            int p = GameTimeOffset(m);
            if (p < 0)
                return -1;
            p += 8 + 16 + 2 + 4;
            if (p + 4 > m.Misc.Length)
                return -1;
            int doves = SaveBytes.GetInt(m.Misc, p);
            if (doves < 0)
                return -1;
            p += 4 + doves * 0x54 + 4;
            if (p + 4 > m.Misc.Length)
                return -1;
            int n = SaveBytes.GetInt(m.Misc, p);
            return n >= 0 && p + 4 + n * 0x24 <= m.Misc.Length ? p : -1;
        }

        // MISCSTART after the object-effect queue: float g_camera_shake_intensity 0x3575f40, float phase 0x3575f8c
        // (save_write_misc 0x59bc70 / save_read_misc_section 0x59bad0). Offset of the intensity, or -1.
        public static int ShakeOffset(SaveMainFile m)
        {
            int p = ObjectEffectOffset(m);
            if (p < 0)
                return -1;
            p += 4 + SaveBytes.GetInt(m.Misc, p) * 0x24;
            return p + 8 <= m.Misc.Length ? p : -1;
        }

        // MISCSTART +0: the point clicked for a combo's spell (save_read_misc_section 0x59bad0, save_write_misc 0x59bc70).
        static void ReadComboPoint(SaveMainFile m, WorldState world)
        {
            world.ComboPointX = world.ComboPointY = world.ComboPointSet = 0;
            if (m.Misc == null || m.Misc.Length < 6)
                return;
            world.ComboPointX = SaveBytes.GetUShort(m.Misc, 0);
            world.ComboPointY = SaveBytes.GetUShort(m.Misc, 2);
            world.ComboPointSet = SaveBytes.GetUShort(m.Misc, 4);
        }

        static void WriteComboPoint(SaveMainFile m, WorldState world)
        {
            if (m.Misc == null || m.Misc.Length < 6)
                return;
            SaveBytes.SetUShort(m.Misc, 0, world.ComboPointX);
            SaveBytes.SetUShort(m.Misc, 2, world.ComboPointY);
            SaveBytes.SetUShort(m.Misc, 4, world.ComboPointSet);
        }

        // CAMSTART dwords 12 / 13: the roll 0x3575f7c and its goal 0x3575f80 (save_read_camera_section 0x59bff0).
        const int RollDword = 12, RollGoalDword = 13;

        static void ReadShake(SaveMainFile m, WorldState world)
        {
            world.HasShake = false;
            world.ShakeIntensity = world.ShakePhase = world.ShakeRoll = world.ShakeRollGoal = 0;
            int p = ShakeOffset(m);
            if (p < 0)
                return;
            world.HasShake = true;
            world.ShakeIntensity = SaveBytes.GetFloat(m.Misc, p);
            world.ShakePhase = SaveBytes.GetFloat(m.Misc, p + 4);
            if (m.Camera != null && m.Camera.Length >= (RollGoalDword + 1) * 4)
            {
                world.ShakeRoll = m.CameraFloat(RollDword);
                world.ShakeRollGoal = m.CameraFloat(RollGoalDword);
            }
        }

        // Each value only when it changed (an unmodified load + save stays byte-identical).
        static void WriteShake(SaveMainFile m, WorldState world)
        {
            int p = ShakeOffset(m);
            if (!world.HasShake || p < 0)
                return;
            SetFloat(m.Misc, p, world.ShakeIntensity);
            SetFloat(m.Misc, p + 4, world.ShakePhase);
            if (m.Camera != null && m.Camera.Length >= (RollGoalDword + 1) * 4)
            {
                SetFloat(m.Camera, RollDword * 4, world.ShakeRoll);
                SetFloat(m.Camera, RollGoalDword * 4, world.ShakeRollGoal);
            }
        }

        static void SetFloat(byte[] b, int offset, float v)
        {
            if (SaveBytes.GetFloat(b, offset) != v)
                SaveBytes.SetFloat(b, offset, v);
        }

        public static List<byte[]> ReadObjectEffects(SaveMainFile m)
        {
            List<byte[]> list = new List<byte[]>();
            int p = ObjectEffectOffset(m);
            if (p < 0)
                return list;
            int n = SaveBytes.GetInt(m.Misc, p);
            for (int i = 0; i < n; i++)
            {
                byte[] r = new byte[0x24];
                Array.Copy(m.Misc, p + 4 + i * 0x24, r, 0, 0x24);
                list.Add(r);
            }
            return list;
        }

        // Rewrites the queue only when it differs from the file's (an unmodified load + save stays byte-identical).
        public static void WriteObjectEffects(SaveMainFile m, List<byte[]> queue)
        {
            int p = ObjectEffectOffset(m);
            if (queue == null || p < 0)
                return;
            int n = SaveBytes.GetInt(m.Misc, p);
            bool same = n == queue.Count;
            for (int i = 0; same && i < n; i++)
            {
                for (int k = 0; k < 0x24; k++)
                {
                    if (m.Misc[p + 4 + i * 0x24 + k] != queue[i][k]) { same = false; break; }
                }
            }
            if (same)
                return;
            int tail = p + 4 + n * 0x24;
            byte[] data = new byte[p + 4 + queue.Count * 0x24 + m.Misc.Length - tail];
            Array.Copy(m.Misc, data, p);
            SaveBytes.SetInt(data, p, queue.Count);
            for (int i = 0; i < queue.Count; i++)
                Array.Copy(queue[i], 0, data, p + 4 + i * 0x24, 0x24);
            Array.Copy(m.Misc, tail, data, p + 4 + queue.Count * 0x24, m.Misc.Length - tail);
            m.Misc = data;
        }

        public static List<int>[] NewCombos()
        {
            List<int>[] c = new List<int>[SequenceCount];
            for (int i = 0; i < c.Length; i++)
                c[i] = new List<int>();
            return c;
        }

        static List<int>[] ReadCombos(SaveMainFile m)
        {
            List<int>[] c = NewCombos();
            if (m.Macros == null || m.Macros.Length < SequenceBase + SequenceCount * SequenceSize)
                return c;
            for (int k = 0; k < SequenceCount; k++)
            {
                int b = SequenceBase + k * SequenceSize;
                int n = Math.Min(Math.Max(SaveBytes.GetInt(m.Macros, b + 0x204), 0), SequenceMax);
                for (int j = 0; j < n; j++)
                    c[k].Add(SaveBytes.GetInt(m.Macros, b + 0x208 + j * 4));
            }
            return c;
        }

        static void WriteCombos(SaveMainFile m, List<int>[] combos)
        {
            if (combos == null || m.Macros == null || m.Macros.Length < SequenceBase + SequenceCount * SequenceSize)
                return;
            List<int>[] old = ReadCombos(m);
            for (int k = 0; k < SequenceCount && k < combos.Length; k++)
            {
                List<int> now = combos[k] ?? new List<int>();
                if (Same(old[k], now))
                    continue;
                int b = SequenceBase + k * SequenceSize;
                int n = Math.Min(now.Count, SequenceMax);
                SaveBytes.SetInt(m.Macros, b + 0x204, n);
                for (int j = 0; j < SequenceMax; j++)
                    SaveBytes.SetInt(m.Macros, b + 0x208 + j * 4, j < n ? now[j] : 0);
            }
        }

        static bool Same(List<int> a, List<int> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        // ---- HUD selection (ADSTART) ----

        static void LoadHud(SaveMainFile m, ItemCatalog items, WorldState world)
        {
            HudItems h = world.HudItems;
            int[] raw = new int[AdWords];
            for (int i = 0; i < AdWords; i++)
                raw[i] = SaveBytes.GetInt(m.Ad, i * 4);
            int mode = raw[1];
            if (mode >= 0 && mode < HudItems.Modes)
                h.Mode = mode;
            for (int i = 0; i < HudItems.Modes; i++)
            {
                h.Selected[i] = Resolve(m, items, world.Player, raw[2 + i * 2], i == HudItems.SpellbookMode);
                h.Slot[i] = raw[3 + i * 2];
            }
            HudLoad l = new HudLoad();
            l.Raw = raw;
            l.Mode = h.Mode;
            l.Selected = (Item[])h.Selected.Clone();
            l.Slot = (int[])h.Slot.Clone();
            world.HudLoaded = l;
        }

        // An entity index -> the hero's item with that record (spellbooks: a fresh item of the template, as the
        // HUD's spellbook list builds them).
        static Item Resolve(SaveMainFile m, ItemCatalog items, Inventory inv, int index, bool spellbook)
        {
            if (index < 0 || index >= m.Entities.Count)
                return null;
            Item it = Find(inv.Backpack, index);
            if (it == null)
                it = Find(inv.Equip, index);
            if (it != null || !spellbook || items == null)
                return it;
            MapEntityRecord e = m.Entities[index];
            if (e.IsFree())
                return null;
            Soulbringer.Formats.Items.ItemDef d = items.Defs.Get(e.Group, e.Record);
            return d != null ? Item.Create(d, "", 1) : null;
        }

        static Item Find(IList<Item> slots, int index)
        {
            foreach (Item it in slots)
            {
                if (it == null)
                    continue;
                if (it.SaveIndex == index)
                    return it;
                if (it.Contents != null)
                {
                    Item r = Find(it.Contents, index);
                    if (r != null)
                        return r;
                }
            }
            return null;
        }

        static void WriteHud(SaveMainFile m, WorldState world)
        {
            HudItems h = world.HudItems;
            if (h == null)
                return;
            HudLoad l = world.HudLoaded;
            int[] w = new int[AdWords];
            for (int i = 0; i < AdWords; i++)
                w[i] = SaveBytes.GetInt(m.Ad, i * 4);
            int mode = Math.Max(0, Math.Min(HudItems.Modes - 1, h.Mode));
            w[1] = l != null && l.Mode == mode ? l.Raw[1] : mode;
            for (int i = 0; i < HudItems.Modes; i++)
            {
                Item it = h.Selected[i];
                if (l != null && SameSelection(l.Selected[i], it))
                    w[2 + i * 2] = l.Raw[2 + i * 2];
                else
                    w[2 + i * 2] = it != null && it.SaveIndex >= 0 ? it.SaveIndex : -1;
                w[3 + i * 2] = l != null && l.Slot[i] == h.Slot[i] ? l.Raw[3 + i * 2] : h.Slot[i];
            }
            bool same = l != null && l.Mode == mode && SameSelection(l.Selected[mode], h.Selected[mode]);
            w[0] = same ? l.Raw[0] : w[2 + mode * 2];
            w[14] = l != null && l.Slot[mode] == h.Slot[mode] && l.Mode == mode ? l.Raw[14] : h.Slot[mode];
            for (int i = 0; i < AdWords; i++)
            {
                if (SaveBytes.GetInt(m.Ad, i * 4) != w[i])
                    SaveBytes.SetInt(m.Ad, i * 4, w[i]);
            }
        }

        // The same item, or (spellbooks are rebuilt each HUD refresh) one of the same template without a record.
        static bool SameSelection(Item a, Item b)
        {
            if (a == b)
                return true;
            return a != null && b != null && a.SaveIndex < 0 && b.SaveIndex < 0 && a.Def == b.Def;
        }
    }

    // ADSTART as loaded, so unchanged words are written back as they were.
    public class HudLoad
    {
        public int[] Raw;
        public int Mode;
        public Item[] Selected;
        public int[] Slot;
    }
}
