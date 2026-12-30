// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    // The wands (actions 55..59, Items.WandUse). Spec: docs/mechanics/scrolls.md, "Wands".
    public partial class CombatSystem
    {
        // Item actions that cast through the Special clip with the scrolls' targeting (0x4168cc, 0x417354).
        static bool IsItemCast(int id)
        {
            return ScrollUse.Supported(id) || WandUse.Supported(id);
        }

        // was: spell_use_by_index (0x4168cc). As a scroll: self (none of the wands), a valid selected person at once,
        // else the targeting cursor; selection spends nothing.
        public bool HeroUseWand(ActionDef action)
        {
            if (action == null || !WandUse.Supported(action.Id) || !CanCast(Hero, action) || Hero.Busy())
                return false;
            PendingSpell = null;
            Play.ArmedAction = null;
            Hero.Queue.Clear();
            HeroComboStop();
            if (action.TargetMode == 0)
                return StartSpell(Hero, action, Hero, 0, 0);
            if (Hero.Target != null && Hero.Target.Alive() && ScrollTargetAllowed(action, Hero.Target))
                return StartSpell(Hero, action, Hero.Target, 0, 0);
            PendingSpell = action;
            return true;
        }

        // was: the wand handlers 0x4039d0 / 0x403a20 / 0x403a70 / 0x403ac0 / 0x403b10, called by spell_cast_from_str
        // (0x417fc0) at the clip's release once spell_can_cast passed again (cost 0, no school XP; no release sound:
        // 0x41a878 stops at id 0x31). Each one: the 0x4f2fc0 sparks on the caster (behaviour 8, rate .5 from
        // 0x3676480..0x36764a0, 100 FX units), one charge off the wand in hand (consumed at zero), then the effect
        // routine its scroll / book spell uses.
        void ReleaseWand(Fighter caster, SpellCast cast)
        {
            ActionDef action = cast.Action;
            SpellSound(caster, action.Id, false);
            Particles.AddRelease(caster, 8, 5, 0.5f, 100, Soulbringer.Fx.ParticleSystem.CauteriseSpark);
            WandUse.SpendCharge(Play.World.Player, cast.InHand, action.Item);
            if (caster.IsHero)
                Soulbringer.Play.PlayEvents.Emit("wand", action.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), action.Item);
            switch (action.Id)
            {
                case 55:   // 0x5b696c, the Fireball scroll's missile
                    LaunchScrollFireball(caster, cast);
                    break;
                case 56:   // 0x5bb5bc, Shards: eight jittered speed-32 bolts, Earth 20 each
                {
                    SpellCast shards = new SpellCast();
                    shards.Action = SpellDef(0x110);
                    shards.Target = cast.Target;
                    shards.X = cast.X;
                    shards.Y = cast.Y;
                    if (shards.Action != null)
                        LaunchBolts(caster, shards);
                    break;
                }
                case 57:   // 0x4073fc, the Banish scroll's emitter (the target id rides in the first argument)
                    if (cast.Target != null && ScrollBanishEmitters.Count < 100)
                        ScrollBanishEmitters.Add(new ScrollBanishEmitter { Owner = caster, Target = cast.Target });
                    break;
                case 58:   // 0x5bbcfc, the Lightning scroll's bolt
                    ScrollLightning(caster, cast);
                    break;
                case 59:   // 0x40734c, Rest in Peace (only an object target; a ground point has no person)
                    RestInPeace(caster, cast.Target, SpellDef(0x10c));
                    break;
            }
        }
    }
}
