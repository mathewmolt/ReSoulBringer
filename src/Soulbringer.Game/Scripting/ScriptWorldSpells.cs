// SPDX-License-Identifier: GPL-3.0-or-later

namespace Soulbringer.Scripting
{
    // DoAction SPELL CASTER TARGET: one person casts a spell at another (CombatSystem.ScriptCast).
    public partial class ScriptWorld
    {
        void BindSpells(ScriptCommandTable t)
        {
            // script_handler_world_fx_sound_commands (0x5beb90), exact argc 4
            t.Add("DoAction", 4, CmdDoAction);
        }

        // atoi(spell), then both persons by name (find_person: the first g_obj_table entry of that name, the dead
        // included; "P" is the hero), then gfx_obj_apply_spell_model_dispatch (0x41778c). The script does not wait.
        ScriptWait CmdDoAction(string[] w)
        {
            int spell = ScriptEngine.Atoi(w[1]);
            Soulbringer.Combat.Fighter caster = FindFighter(w[2]);
            Soulbringer.Combat.Fighter target = FindFighter(w[3]);
            if (caster == null || target == null)
            {
                Engine.NoteOnce("script: DoAction: person not in the level: " + (caster == null ? w[2] : w[3]));
                return null;
            }
            if (!Play.Combat.ScriptCast(spell, caster, target))
                Engine.NoteOnce("script: DoAction " + w[1] + ": not cast by " + w[2]);
            return null;
        }
    }
}
