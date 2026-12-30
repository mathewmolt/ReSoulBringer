// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;

namespace Soulbringer.Combat
{
    // Move id -> clip, frames and damage for one character type (docs/mechanics/combat-melee.md A2).
    // was: spell_def_init_action_from_table (0x4162a4), spell_dispatch_matching_def (0x45ca8c)
    public class WeaponMoves
    {
        public static readonly string[] SetOfClass = { "norm", "comb1", "comb2", "staff" };

        public ActionsDat Actions;
        public DamDat Damage;
        public Dictionary<string, MotionInfo> Info = new Dictionary<string, MotionInfo>(StringComparer.OrdinalIgnoreCase);

        public DefenceKeywords Keywords = new DefenceKeywords();   // which blocks and dodges answer an attack word

        public static WeaponMoves Load(IFileSystem fs, ActionsDat actions, string type)
        {
            WeaponMoves w = new WeaponMoves();
            w.Actions = actions;
            w.Damage = fs.Exists("data/dam.dat") ? DamDat.Parse(fs.ReadAllText("data/dam.dat")) : new DamDat();
            if (fs.Exists("mcap/KEYWORDS.TXT"))
                w.Keywords = DefenceKeywords.Parse(fs.ReadAllText("mcap/KEYWORDS.TXT"));
            for (int i = 1; i < SetOfClass.Length; i++)
            {
                string path = "mcap/" + type + "/" + SetOfClass[i] + "/Info.txt";
                w.Info[SetOfClass[i]] = fs.Exists(path) ? MotionInfo.Parse(fs.ReadAllText(path)) : new MotionInfo();
            }
            return w;
        }

        public MeleeMove Find(int id)
        {
            if (id < ActionsDat.MoveFirst || id > ActionsDat.MoveLast || Actions == null)
                return null;
            foreach (ActionDef d in Actions.All)
            {
                if (d.Id != id)
                    continue;
                if (d.WeaponClass < 1 || d.WeaponClass > 3)
                    return null;
                MeleeMove m = new MeleeMove();
                m.Id = id;
                m.Def = d;
                m.Set = SetOfClass[d.WeaponClass];
                MotionInfo info;
                if (!Info.TryGetValue(m.Set, out info))
                    return null;
                m.Entry = info.ByStrike(d.Word16);
                m.Damage = Damage.ForMove(id);
                if (m.Entry == null || m.Damage == null)
                    return null;
                return m;
            }
            return null;
        }

        // The weapon's moves offered at a combat attribute of `combat` (actions.dat +0x20 is the gate, compared with the
        // effective combat attr +0x28; 9999 = NPC only),
        // in id order. was: ui_build_hovered_item_spell_menu_entries (0x41ea30)
        public List<MeleeMove> ForWeapon(string template, int combat)
        {
            List<MeleeMove> l = new List<MeleeMove>();
            if (Actions == null)
                return l;
            foreach (ActionDef d in Actions.ForItemAll(template))
            {
                if (d.Word20 > combat)
                    continue;
                MeleeMove m = Find(d.Id);
                if (m != null)
                    l.Add(m);
            }
            return l;
        }

        // game:0x532250 (host slot +0x120), consumed by ai:0x100531d0.
        // Use the maximum action class, with the original item-kind exclusions.
        public bool StaffLayout(ItemDef item)
        {
            if (item == null || item.Kind56 == 1 || item.Kind56 == 2 || item.Kind56 == 5 || Actions == null)
                return false;
            foreach (ActionDef action in Actions.ForItemAll(item.Name))
                if (action.WeaponClass == 3) return true;
            return false;
        }

        // The stance set a weapon draws into: the class of its first move (comb1 for unknown weapons).
        public string SetOf(string template)
        {
            if (Actions != null && template != null)
            {
                foreach (ActionDef d in Actions.ForItemAll(template))
                {
                    if (d.Id >= ActionsDat.MoveFirst && d.WeaponClass >= 1 && d.WeaponClass <= 3)
                        return SetOfClass[d.WeaponClass];
                }
            }
            return "comb1";
        }

        // Draw / undraw clip frames of a set: "draw draw 125" (the weapon reaches the hand), "undraw undraw 115 190".
        public int DrawFrame(string set, string clip)
        {
            MotionInfo info;
            if (!Info.TryGetValue(set, out info))
                return -1;
            MotionInfoEntry e = info.Find(clip);
            return e == null ? -1 : e.Start;
        }
    }
}
