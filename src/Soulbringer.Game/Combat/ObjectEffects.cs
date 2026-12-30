// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Combat
{
    // One 0x24-byte entry of the object-effect queue at 0x2092f68 (count 0x20933e8, 32 slots).
    public class ObjectEffect
    {
        public Fighter Target;   // +0 object name (matched by name at each gated tick in the original); null: OwnerName
        public short Amount;     // +0x10: > 0 damage per gate, < 0 restore
        public float Timer;      // +0x20, FX units, decremented by g_frame_dt
        public byte Kind;        // +0x1c: 0 = 1000 ms gate, 1 = 5000 ms, 2 = 10000 ms
        // The entry's 0x24 bytes as loaded from a save (MISCSTART), so the fields the rebuild does not use (+0x12..+0x1a,
        // +0x1d..+0x1f and the bytes after the name's NUL) are written back unchanged. Null for a new entry.
        public byte[] Raw;
        // A loaded entry's saved owner name (+0, not "P") while no person of that name is bound: before the level's
        // persons are back, or for as long as no object of that name is on the level. Written back as saved; Target
        // is null meanwhile.
        public string OwnerName;
        public const int Size = 0x24;
    }

    public partial class CombatSystem
    {
        public const int ObjectEffectLimit = 32;
        public List<ObjectEffect> ObjectEffects = new List<ObjectEffect>();
        // script_update_timers_and_run_triggers (0x58ac70): timeGetTime accumulators for the per-kind gates.
        float gateMsFraction;
        int gate1000, gate5000, gate10000;
        // OB-008 (docs/original-bug-fixes.md): true restores the original queue behaviour.
        public bool OriginalCureEmptiesQueue;

        // was: fx_queue_object_effect_entry (0x41ac00), only the +0x10 channel used by ranged items.
        public void QueueObjectEffect(Fighter target, short amount, float timer, byte kind)
        {
            if (ObjectEffects.Count == ObjectEffectLimit)
                return;
            if (target.IsHero && amount > 0)
                Play.Post(Play.PanelString("pan202") ?? "Poisoned"); // ui_post_message_by_id_long(0xca)
            ObjectEffects.Add(new ObjectEffect { Target = target, Amount = amount, Timer = timer, Kind = kind });
        }

        // Every entry for one object with a positive amount (poison), the shared loop of Cure 0x4083b0 and the curing
        // items 0x401880 / 0x401e30. The original decrements the queue count on EVERY iteration, not only after a
        // match, and re-examines the same index, so the loop empties the whole queue (every object's poison and
        // healing). OB-008: with the fix only the matching entries are removed (OriginalBugFixes.CureRemovesAll).
        public void CureObjectEffects(Fighter target)
        {
            if (!Soulbringer.World.OriginalBugFixes.CureRemovesAll(OriginalCureEmptiesQueue))
            {
                for (int k = 0; k < ObjectEffects.Count; k++)
                {
                    ObjectEffect e = ObjectEffects[k];
                    string owner = e.Target != null ? e.Target.Name : e.OwnerName;   // the entry's +0 name
                    if (owner == null || target == null || e.Amount <= 0 ||
                        !string.Equals(owner, target.Name, System.StringComparison.OrdinalIgnoreCase))
                        continue;
                    int last = ObjectEffects.Count - 1;
                    ObjectEffects[k] = ObjectEffects[last];
                    ObjectEffects.RemoveAt(last);
                    k--;
                }
                return;
            }
            int i = 0;
            while (i < ObjectEffects.Count)
            {
                ObjectEffect e = ObjectEffects[i];
                int last = ObjectEffects.Count - 1;
                if (e.Target != null && target != null &&
                    string.Equals(e.Target.Name, target.Name, System.StringComparison.OrdinalIgnoreCase) && e.Amount > 0)
                    ObjectEffects[i] = ObjectEffects[last];
                ObjectEffects.RemoveAt(last);
                if (i == last)
                    i++;
            }
        }

        // level_unload_objects_to_limbo (0x58eec0) / level_unload_objects_and_models (0x465bc0): leaving a level drops
        // every entry whose name is not "P" (swap with the last), so only the hero's effects cross levels. A loaded
        // entry whose owner was never found on the level (OwnerName) is not "P" either and goes too. A load does not
        // run this: there 0x465bc0 empties the queue of the game being left, and the loaded queue replaces it whole.
        public void DropNpcObjectEffects()
        {
            for (int i = 0; i < ObjectEffects.Count; i++)
            {
                if (ObjectEffects[i].Target != null && ObjectEffects[i].Target.IsHero)
                    continue;

                int last = ObjectEffects.Count - 1;
                ObjectEffects[i] = ObjectEffects[last];
                ObjectEffects.RemoveAt(last);
                if (i != last)
                    i--;
            }
        }

        // The queue as save_write_misc (0x59bc70) writes it: count, then count x 0x24 bytes. The name field gets the
        // target's name by strcpy (bytes after the NUL kept), +0x10 amount, +0x1c kind, +0x20 timer.
        public System.Collections.Generic.List<byte[]> ExportObjectEffects()
        {
            var list = new System.Collections.Generic.List<byte[]>();
            foreach (ObjectEffect e in ObjectEffects)
            {
                byte[] raw = e.Raw != null ? (byte[])e.Raw.Clone() : new byte[ObjectEffect.Size];
                string name = e.Target == null ? (e.OwnerName ?? "P") : e.Target.IsHero ? "P" : e.Target.Name ?? "";
                if (!string.Equals(Soulbringer.Formats.Save.SaveBytes.GetString(raw, 0, 16), name, System.StringComparison.Ordinal))
                {
                    byte[] b = System.Text.Encoding.Latin1.GetBytes(name);
                    int n = System.Math.Min(b.Length, 15);
                    System.Array.Copy(b, raw, n);
                    raw[n] = 0;
                }
                if (Soulbringer.Formats.Save.SaveBytes.GetShort(raw, 0x10) != e.Amount)
                    Soulbringer.Formats.Save.SaveBytes.SetUShort(raw, 0x10, e.Amount);
                raw[0x1c] = e.Kind;
                if (System.BitConverter.ToSingle(raw, 0x20) != e.Timer)
                    System.BitConverter.TryWriteBytes(new System.Span<byte>(raw, 0x20, 4), e.Timer);
                list.Add(raw);
            }
            return list;
        }

        // A loaded queue (save_read_misc_section 0x59bad0, called by save_load_world_sections 0x5998a0). Every entry
        // keeps its saved owner name. save_read_game_file 0x598190 calls level_load_cam_invis_models 0x598bf0, whose
        // strcpy-"P" loops rename the queue of the game being left, *before* 0x5998a0 reads the saved queue over it,
        // and nothing after the read renames an entry (level_finish_load_and_init 0x58f810 does not run on a load).
        // "P" is the hero's; any other name waits as OwnerName for ResolveLoadedObjectEffects and the tick.
        public void ImportObjectEffects(System.Collections.Generic.List<byte[]> records)
        {
            ObjectEffects.Clear();
            gateMsFraction = 0;
            if (records == null)
                return;
            foreach (byte[] r in records)
            {
                if (r == null || r.Length < ObjectEffect.Size || ObjectEffects.Count == ObjectEffectLimit)
                    continue;
                byte[] raw = (byte[])r.Clone();
                string owner = Soulbringer.Formats.Save.SaveBytes.GetString(raw, 0, 16);
                bool hero = string.Equals(owner, Hero.Name, System.StringComparison.OrdinalIgnoreCase);   // "P", stricmp
                ObjectEffects.Add(new ObjectEffect {
                    Target = hero ? Hero : null, OwnerName = hero ? null : owner, Raw = raw,
                    Amount = Soulbringer.Formats.Save.SaveBytes.GetShort(raw, 0x10),
                    Kind = raw[0x1c],
                    Timer = System.BitConverter.ToSingle(raw, 0x20) });
            }
        }

        // After a load's level arrives (its persons in Npcs): each loaded entry goes to the person of its saved name
        // (stricmp, as the tick 0x5839d0 matches names). An entry whose owner is not on the level stays as it was saved,
        // named and applied to no one: the tick removes it at its kind's first open gate, where the original's name
        // lookup finds no object (TickObjectEffects), and a level change before that drops it (0x58eec0).
        public void ResolveLoadedObjectEffects()
        {
            foreach (ObjectEffect e in ObjectEffects)
            {
                if (e.OwnerName == null)
                    continue;
                e.Target = Find(e.OwnerName);
                if (e.Target != null)
                    e.OwnerName = null;
            }
        }

        // was: fx_tick_object_effect_entries (0x5839d0).
        void TickObjectEffects(float seconds, float dt)
        {
            gateMsFraction += seconds * 1000;
            int delta = (int)gateMsFraction;
            gateMsFraction -= delta;
            gate1000 += delta; gate5000 += delta; gate10000 += delta;
            bool g0 = false, g1 = false, g2 = false;
            if (gate1000 > 1000) { g0 = true; gate1000 = 0; }
            if (gate10000 > 10000) { g2 = true; gate10000 = 0; }
            if (gate5000 > 5000) { g1 = true; gate5000 = 0; }
            for (int i = 0; i < ObjectEffects.Count; i++)
            {
                ObjectEffect e = ObjectEffects[i];
                e.Timer = e.Timer - dt;
                if (!(0.0f >= e.Timer))
                {
                    if ((e.Kind == 0 && !g0) || (e.Kind == 1 && !g1) || (e.Kind == 2 && !g2))
                        continue;
                    // The original finds the owner here, by name (stricmp over g_obj_table). A loaded entry not bound
                    // yet takes the person of that name if one is on the level now; with no such object it falls
                    // through to the removal below, as in the original.
                    if (e.Target == null && e.OwnerName != null)
                    {
                        e.Target = Find(e.OwnerName);
                        if (e.Target != null)
                            e.OwnerName = null;
                    }
                    if (e.Target != null && e.Target.Alive())
                    {
                        // combat_apply_damage_at_obj (0x45b3f8): no resistance, number at ground +200;
                        // 0x3557b1c credits the player for any other victim.
                        if (e.Amount > 0)
                            Damage(e.Target, e.Amount, null, NumberPosition(e.Target, 200), !e.Target.IsHero);
                        else if (e.Amount < 0) {
                            int heal = System.Math.Min(-e.Amount, e.Target.HpMax - e.Target.Hp);
                            ShowNumber(e.Target, heal, NumberPosition(e.Target, 250), true);
                            e.Target.Hp += heal;
                            if (e.Target.IsHero) Play.World.Hp = e.Target.Hp;
                        }
                        continue;
                    }
                }
                // Expired, dead, or no object of the entry's name. The original's "worn off" message (pan203) counts
                // the expiring hero entry itself among the other active ones, so it can never be posted; it is omitted.
                ObjectEffects[i] = ObjectEffects[ObjectEffects.Count - 1];
                ObjectEffects.RemoveAt(ObjectEffects.Count - 1);
                if (i != ObjectEffects.Count)
                    i--;
            }
        }
    }
}
