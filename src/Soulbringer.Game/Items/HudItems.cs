// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Combat;
using Soulbringer.Interaction;
using Soulbringer.Scripting;

namespace Soulbringer.Items
{
    // One line of the HUD action column: an item action, a weapon move or a spell of the selected item.
    public class HudEntry
    {
        public ActionDef Action;
        public string Label;
        public bool Disabled;     // shown dimmed, a click does nothing (+0x206 in the original's menu entry)
        public bool Hidden;       // a move/spell above the hero's combat/magic: a blank, disabled row (the original clears the entry)
    }

    // The HUD's item selector: six category lists (the list icons), the selected item per list, its action
    // entries and the selected action slot. Spec: docs/mechanics/hud-actions.md.
    // was: inv_switch_list_mode (0x422ed4), hud_step_hovered_item, ui_build_hovered_item_spell_menu_entries (0x41ea30)
    public class HudItems
    {
        public const int Modes = 6;
        public const int Slots = 5;
        // List icon -> obj.dat kind (+0x32); mode 1 is the attuned spellbooks.
        public static readonly int[] ModeKind = { 4, -1, 5, 3, 2, 1 };
        public const int SpellbookMode = 1;
        // The 13 spellbooks (spellbook_init_table 0x68f1c0, spell_get_attuned_spellbooks 0x4201f4): flag f_ATTUNED_<SCHOOL>.
        public static readonly string[] Schools = {
            "arrows", "breaths", "cloaks", "corpses", "dreams", "fears", "glyphs", "knives", "manipulations",
            "medicines", "stones", "storms", "trinkets" };

        public int Mode = 3;                         // the HUD starts on melee weapons (hud_rebuild_base_gfx_cmds calls mode 3)
        public Item[] Selected = new Item[Modes];    // 0x357dbdc: the selected item per list
        public int[] Slot = new int[Modes];          // 0x357dbf4: the selected action slot per list
        public List<Item> List = new List<Item>();   // the current list
        public List<HudEntry> Entries = new List<HudEntry>();
        public int First;                            // 0x357e18c: first entry shown in the five slots

        public Item Current()
        {
            return Selected[Mode];
        }

        // Rebuilds the current list and keeps the selection when the item is still in it (else the last entry; the
        // first when nothing was selected; none for an empty list), then the entries.
        public void Refresh(Inventory inv, ItemCatalog cat, ScriptFlags flags)
        {
            List.Clear();
            if (inv != null && cat != null)
            {
                if (Mode == SpellbookMode)
                    Spellbooks(cat, flags, List);
                else
                    Collect(inv, ModeKind[Mode], List);
            }
            Item sel = Selected[Mode];
            if (List.Count == 0)
                sel = null;
            else if (sel == null)
                sel = List[0];
            else
            {
                int idx = IndexOf(sel);
                sel = idx >= 0 ? List[idx] : List[List.Count - 1];
            }
            Selected[Mode] = sel;
            BuildEntries(inv, cat);
        }

        // A spellbook in the list is a fresh item each refresh; compare by template for them.
        int IndexOf(Item sel)
        {
            for (int i = 0; i < List.Count; i++)
            {
                if (List[i] == sel || (Mode == SpellbookMode && List[i].Def == sel.Def))
                    return i;
            }
            return -1;
        }

        public void SwitchMode(int mode, Inventory inv, ItemCatalog cat, ScriptFlags flags)
        {
            if (mode < 0 || mode >= Modes)
                return;
            Mode = mode;
            First = 0;
            Refresh(inv, cat, flags);
        }

        // Prev / next arrows (and their keys): steps through the list, wrapping; the action slot goes back to 0.
        public void Step(int dir, Inventory inv, ItemCatalog cat, ScriptFlags flags)
        {
            Refresh(inv, cat, flags);
            Slot[Mode] = 0;
            First = 0;
            if (List.Count == 0)
                return;
            int i = IndexOf(Selected[Mode]);
            i = (i + dir + List.Count) % List.Count;
            Selected[Mode] = List[i];
            BuildEntries(inv, cat);
        }

        // Selects an item directly (from the inventory: its list becomes current).
        public void Select(Item it, Inventory inv, ItemCatalog cat, ScriptFlags flags)
        {
            for (int m = 0; m < Modes; m++)
            {
                if (m != SpellbookMode && it.Def.Kind == ModeKind[m])
                {
                    Mode = m;
                    Selected[m] = it;
                    Refresh(inv, cat, flags);
                    return;
                }
            }
        }

        // The entry in visible slot i (0..4), or null.
        public HudEntry EntryAt(int slot)
        {
            int i = First + slot;
            return i >= 0 && i < Entries.Count ? Entries[i] : null;
        }

        static void Collect(Inventory inv, int kind, List<Item> outList)
        {
            CollectFrom(inv.Equip, kind, outList);
            CollectFrom(inv.Backpack, kind, outList);
        }

        // The loose items of the slots come first, then what lies in the bags among them.
        // was: inv_refresh_list_selection (0x41ae30), inv_collect_container_items_for_mode
        static void CollectFrom(IList<Item> slots, int kind, List<Item> outList)
        {
            foreach (Item it in slots)
            {
                if (it != null && it.Def.Kind == kind && !outList.Contains(it))
                    outList.Add(it);
            }
            foreach (Item it in slots)
            {
                if (it != null && it.Contents != null)
                    CollectFrom(it.Contents, kind, outList);
            }
        }

        static void Spellbooks(ItemCatalog cat, ScriptFlags flags, List<Item> outList)
        {
            foreach (string school in Schools)
            {
                if (flags == null || !flags.Has("f_ATTUNED_" + school.ToUpperInvariant()))
                    continue;
                ItemDef d = cat.Find(school + "_book");
                if (d != null)
                    outList.Add(Item.Create(d, "", 1));
            }
        }

        // The spellbook school of a book template ("medicines_book" -> "medicines"), or null.
        public static string SchoolOf(Item it)
        {
            string n = it.Def.Name;
            return n.EndsWith("_book", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 5) : null;
        }

        // The action entries of an item: its actions.dat lines with a shown label ("#" labels are hidden moves).
        // Spells: those of the book's school. Disabled: a spell the hero lacks the mana for, an item action whose
        // item is no longer carried. Spells come in the book's registration order (ActionsDat.SpellRegistrationOrder).
        // Any record whose gate (+0xa = actions.dat +0x20) is above the hero's effective combat (attr[8] +0x28) or,
        // for records with a mana cost +0xe, magic (attr[9] +0x2a) stays as a blank, disabled row in its place
        // (weapon moves and spells alike; item actions gate at 0): 0x41ea30 clears that entry's name/id but keeps the index. Launcher ammo entries are built separately with inventory context.
        public static List<HudEntry> EntriesFor(Item it, ItemCatalog cat, int mana)
        {
            return EntriesFor(it, cat, mana, int.MaxValue, int.MaxValue);
        }

        public static List<HudEntry> EntriesFor(Item it, ItemCatalog cat, int mana, int combat)
        {
            return EntriesFor(it, cat, mana, combat, int.MaxValue);
        }

        public static List<HudEntry> EntriesFor(Item it, ItemCatalog cat, int mana, int combat, int magic)
        {
            List<HudEntry> l = new List<HudEntry>();
            if (it == null || cat == null)
                return l;
            string school = SchoolOf(it);
            List<ActionDef> defs = school != null ? cat.Actions.ForSchoolRegistered(school) : cat.Actions.ForItemAll(it.Def.Name);
            foreach (ActionDef a in defs)
            {
                // 0x41ea30: gate +0xa against attr[9] (magic) when the record costs mana (+0xe != 0), else attr[8]
                // for every listed record (item actions gate at 0, weapon moves/specials at combat, spells at magic)
                if (a.Word20 > (a.Cost != 0 ? magic : combat))
                {
                    HudEntry blank = new HudEntry();
                    blank.Action = a;
                    blank.Label = "";
                    blank.Disabled = true;
                    blank.Hidden = true;
                    l.Add(blank);
                    if (l.Count >= 16)
                        break;
                    continue;
                }
                string label = cat.ActionName(a);
                if (string.IsNullOrEmpty(label) || label == "#")
                    continue;
                HudEntry e = new HudEntry();
                e.Action = a;
                e.Label = label;
                e.Disabled = (school != null && (mana < a.Cost || !Soulbringer.Magic.SpellRules.Supported(a.Id))) || (RangedActions.IsRanged(a.Id) && !RangedActions.Supported(a.Id));
                l.Add(e);
                if (l.Count >= 16)
                    break;
            }
            return l;
        }

        void BuildEntries(Inventory inv, ItemCatalog cat)
        {
            int combat = inv != null ? inv.Stats.Effective(Soulbringer.Progress.HeroStats.Combat, inv) : int.MaxValue;
            int magic = inv != null ? inv.Stats.Effective(Soulbringer.Progress.HeroStats.Magic, inv) : int.MaxValue;
            Item selected = Selected[Mode];
            int first = RangedActions.First(selected);
            if (first >= 0)
            {
                Entries = new List<HudEntry>();
                for (int id = first; id < first + 5; id++)
                {
                    if (inv == null || RangedActions.Count(inv, RangedActions.Ammo[id - 220]) == 0)
                        continue;
                    ActionDef original = null;
                    foreach (ActionDef action in cat.Actions.All)
                    {
                        if (action.Id == id)
                            original = action;
                    }
                    if (original == null)
                        continue;
                    ActionDef bound = new ActionDef();
                    bound.Id = id;
                    bound.Item = selected.Def.Name; // launcher identity travels with the HUD action
                    bound.LabelKey = original.LabelKey;
                    HudEntry entry = new HudEntry();
                    entry.Action = bound;
                    entry.Label = cat.ActionName(original);
                    entry.Disabled = !RangedActions.Supported(id);
                    Entries.Add(entry);
                }
            }
            else
            {
                Entries = EntriesFor(selected, cat, int.MaxValue, combat, magic);
                // 0x41ea30: an action whose record +1 is set (a template with max charges: the wands) is greyed
                // unless the backpack holds a copy with charges left
                foreach (HudEntry e in Entries)
                {
                    if (e.Action != null && WandUse.Supported(e.Action.Id) && !e.Hidden && !WandUse.HasCharged(inv, e.Action.Item))
                        e.Disabled = true;
                }
            }
            // 5..14 = a selected sequence slot (ui_try_select_slot 0x422434), not an entry: kept across rebuilds
            if ((Slot[Mode] < Slots && Slot[Mode] >= Entries.Count) || Slot[Mode] >= Slots + 10)
                Slot[Mode] = 0;
        }

        // What an action does when chosen (ui_activate_menu_entry): the rebuild's grouping by id range.
        public static HudActionKind KindOf(ActionDef a)
        {
            if (ScrollUse.Supported(a.Id))
                return HudActionKind.Scroll;
            if (FluteUse.Supported(a.Id))
                return HudActionKind.Flute;
            if (WandUse.Supported(a.Id))
                return HudActionKind.Wand;
            if (RangedActions.IsRanged(a.Id))
                return HudActionKind.Ranged;
            if ((a.Id >= ActionsDat.SpellFirst && a.Id <= ActionsDat.SpellLast) || Soulbringer.Magic.ItemSpecials.Supported(a.Id))
                return HudActionKind.Spell;
            if (a.Id >= ActionsDat.SpecialFirst && a.Id <= ActionsDat.MoveLast)
                return HudActionKind.Move;
            if (KeyUse.DoorOf(a.Id) != null)
                return HudActionKind.Key;
            if (ItemUse.Supported(a))
                return HudActionKind.Consume;
            return HudActionKind.Other;
        }
    }

    public enum HudActionKind
    {
        Other = 0,       // bombs: listed, not usable yet
        Scroll,          // read at the animation release event
        Flute,           // a tune: Special clip and sound, the FLUTEn message at the release event (FluteUse)
        Wand,            // as a scroll, needs a charge; one charge per use, consumed at zero (WandUse)
        Consume,         // food, drink, potions, herbs (ItemUse)
        Key,             // needs a door target (KeyUse)
        Spell,           // combat phase
        Move,            // weapon attack / special move: combat phase
        Ranged,          // ammunition or thrown item: release at a Special clip event
    }
}
