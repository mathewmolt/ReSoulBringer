// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Items;

namespace Soulbringer.World
{
    // The weapon in the hero's actor record of s_ai.sav (docs/formats/savegame.md 5.3): group, number and stance class
    // twice (+0x70..+0x78 and +0x7c..+0x84). In every original save it is the held item of s_main (GameObj +0x174). What
    // is drawn in the hand is s_main's (HeroSave.ShowHands).
    public static class AiHeldWeapon
    {
        public const uint None = 0xffffffff;
        const float BowAngle = -185.0f, BowDistance = 265.0f, Distance = 160.0f;

        // was: objmgr_item_max_spell_kind_stdcall (0x532250), the host's answer to ai:0x100531d0
        public static uint StanceClass(ActionsDat actions, ItemDef item)
        {
            uint result = 1;
            if (item == null || item.Kind56 == 1 || item.Kind56 == 2 || item.Kind56 == 5)
                return result;
            foreach (ActionDef a in actions.ForItemAll(item.Name))
                if (a.WeaponClass > result)
                    result = (uint)a.WeaponClass;
            return result;
        }

        public static bool Matches(AiRecord actor, SaveMainFile m, int held)
        {
            if (held < 0 || held >= m.Entities.Count)
                return actor.U32("+0x70") == None;
            return actor.U32("+0x70") == Group(m, held) && actor.U32("+0x74") == Number(m, held);
        }

        static uint Group(SaveMainFile m, int entity)
        {
            return m.Entities[entity].Raw[0x10];
        }

        static uint Number(SaveMainFile m, int entity)
        {
            return SaveBytes.GetUShort(m.Entities[entity].Raw, 0x12);
        }

        // was: ai_obj_init_anim_slots_and_rebuild_pathfind (ai:0x100531d0)
        public static void Draw(AiRecord actor, uint group, uint number, uint stanceClass)
        {
            Set(actor, group, number, stanceClass);
            actor.Set("+0x20", Bits(stanceClass == 3 ? BowAngle : 0));
            actor.Set("+0x24", Bits(stanceClass == 3 ? BowDistance : Distance));
        }

        // was: ai_obj_reset_anim_slots (ai:0x10053190). It clears +0x84, but in the saves of a hero who put a weapon
        // away it is 1, the host's class of no item; angle and distance stay as they were.
        public static void Sheathe(AiRecord actor)
        {
            Set(actor, None, None, None);
            actor.Set("+0x84", 1);
        }

        static void Set(AiRecord actor, uint group, uint number, uint stanceClass)
        {
            actor.Set("+0x70", group);
            actor.Set("+0x74", number);
            actor.Set("+0x78", stanceClass);
            actor.Set("+0x7c", group);
            actor.Set("+0x80", number);
            actor.Set("+0x84", stanceClass);
            actor.Set("+0x88", None);
            actor.Set("+0x8c", None);
            actor.Set("+0x90", None);
        }

        static uint Bits(float f)
        {
            return System.BitConverter.SingleToUInt32Bits(f);
        }

        // After the held item went into s_main. Only a file written for these persons, and only when the two differ.
        public static void Apply(WorldState world, SaveGameFiles s)
        {
            PersonRecord p = s.Main.Player();
            if (p == null || p.Hp <= 0 || s.Ai == null || !OriginalSave.AiWriter || !s.AiMatchesPersons())
                return;
            AiSaveFile f = OriginalSave.ParseAi(s);
            if (f == null)
                return;
            AiRecord actor = f.Actors[s.Main.Persons.IndexOf(p)].Actor;
            if (Matches(actor, s.Main, p.HeldItem))
                return;
            Item held = world.Player.Held;
            if (p.HeldItem < 0 || p.HeldItem >= s.Main.Entities.Count)
                Sheathe(actor);
            else if (held != null && held.SaveIndex == p.HeldItem && world.Files != null && world.Files.Exists("data/actions.dat"))
                Draw(actor, Group(s.Main, p.HeldItem), Number(s.Main, p.HeldItem),
                    StanceClass(ActionsDat.Parse(world.Files.ReadAllText("data/actions.dat")), held.Def));
            else
                return;
            s.Ai = AiSaveWriter.Write(f);
        }
    }
}
