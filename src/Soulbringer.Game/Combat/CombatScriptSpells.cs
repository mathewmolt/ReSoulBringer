// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Animation;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    // The script command DoAction SPELL CASTER TARGET and the three spells only scripts cast with it (actions.dat
    // 330..332: no book, no name, cost 0, Special MSP_2HB1 released at frame 400). gthor: Ashatar fells Laen (330)
    // and the hero (330), Lilith kills Ashatar (331); faith: Barth kills Renya (332). docs/mechanics/scripting-coverage.md.
    public partial class CombatSystem
    {
        public static bool ScriptSpellSupported(int id)
        {
            return id == 0x14a || id == 0x14b || id == 0x14c;
        }

        // DoAction: the caster plays the spell's Special clip in place (no turn, no range or target test, no cost); its
        // S_ marker releases the spell at the target through ReleaseSpell, like any cast. Both persons must exist
        // (the original indexes g_obj_table with find_person's -1 otherwise) and the caster must be alive
        // (spell_can_cast 0x418f18 at the B_ and S_ markers); the target may be dead.
        // was: gfx_obj_apply_spell_model_dispatch (0x41778c): spell_init_def_runtime (0x416664) gives every
        // spell record kind 0x10, so it takes gfx_obj_apply_spell_special_model (0x417810) with the target as the
        // markers' argument and -1 as their value.
        public bool ScriptCast(int spellId, Fighter caster, Fighter target)
        {
            if (caster == null || target == null || !caster.Alive())
                return false;
            ActionDef action = SpellDef(spellId);
            if (!SpellRules.IsSpell(action))
                return false;
            ClipRef clip = Motion.Special(action.Anim);
            if (clip == null || action.Word1C < 0 || action.Word1C >= clip.FrameCount)
                return false;
            SpellCast cast = new SpellCast();
            cast.Action = action;
            cast.Target = target;
            cast.X = target.Mover.X;
            cast.Y = target.Mover.Y;
            PlaySpellModel(caster, cast, clip);
            return true;
        }

        // The S_ handlers (record +0x18, spell_init_all_defs 0x68f430), called (caster, target, -1.0).
        bool ReleaseScriptSpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            if (!ScriptSpellSupported(id))
                return false;
            Fighter target = cast.Target;
            if (target == null)
                return true;
            switch (id)
            {
                case 0x14a:
                {
                    // 0x409dd0: sparks on both persons, a gather at the target. No damage or other effect.
                    Particles.AddRelease(caster, 8, 5, 0.5f, 100, ParticleSystem.CauteriseSpark);   // 0x4f2fc0, rate 0x3676ab8
                    Particles.AddRelease(target, 8, 5, 0.5f, 100, ParticleSystem.CauteriseSpark);   // rate 0x3676ac0
                    int x = (int)target.Mover.X, y = (int)target.Mover.Y;
                    Particles.SpellGlow(x, y, (int)MagicGroundAt(x, y) + 250);
                    break;
                }
                case 0x14b:
                    // 0x40a530: mana sparks (0x4f32e0, rate 0x3676ad0) on the caster, then the bolt.
                    Particles.AddRelease(caster, 8, 5, 0.5f, 100, ParticleSystem.ManaSpark);
                    LaunchBolts(caster, cast);
                    break;
                case 0x14c:
                    // 0x40a710: the scroll-read sparks (0x4f2ca0, rate 0x3676afc) on the caster, then the bolt.
                    Particles.AddRelease(caster, 8, 5, 0.5f, 100, ParticleSystem.ReadSpark);
                    LaunchBolts(caster, cast);
                    break;
            }
            return true;
        }

        static readonly int[] ScriptBoltElements = { SpellRules.Fire, SpellRules.Earth, SpellRules.Water, SpellRules.Air, SpellRules.Spirit };

        // The bolts' body hit: the five at-object bursts of 1000 each, Fire, Earth, Water, Air, Spirit (each does
        // nothing once the body's hp is 0), then the arrow explosion around the bolt (r512, Fire, its size 40).
        // fx_missile_pick_hit_zone_by_height (0x47d258) runs first: its zone is unused, but it rolls rand in the band.
        // was: fx_pool10k_cb54_missile_hit_five_burst_effects_amount1000_then_area_damage (0x56a3e0)
        void ScriptBoltHit(MagicProjectile p, Fighter target)
        {
            int above = (int)(p.Height - (int)MagicGroundAt((int)p.X, (int)p.Y));
            if (above >= 60 && above <= 120)
                Play.Rand.Next();
            for (int i = 0; i < ScriptBoltElements.Length; i++)
                AtObjectBurst(target, ScriptBoltElements[i], 1000, p.Owner);
            ExplosionAt(p.X, p.Y, p.Height, 40, false, p.Owner);
        }
    }
}
