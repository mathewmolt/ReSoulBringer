// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        // was: spell_use_by_index (0x4168cc), target mode 0: the Special clip on the hero, no target.
        // spell_can_cast (0x418f18): a living hero carrying the flute; no mana, no learning.
        public bool HeroUseFlute(ActionDef action)
        {
            if (action == null || !FluteUse.Supported(action.Id) || !CanCast(Hero, action) || Hero.Busy())
                return false;
            PendingSpell = null;
            Play.ArmedAction = null;
            Hero.Queue.Clear();
            HeroComboStop();
            return StartSpell(Hero, action, Hero, 0, 0);
        }

        // was: the flute handlers 0x4023d0, 0x403b60, 0x403b70..0x403c00 called by spell_cast_from_str (0x417fc0)
        // at the clip's release. The tune itself played at the start (StartSpell -> SpellSound begin).
        void ReleaseFlute(SpellCast cast)
        {
            string message = FluteUse.Message(cast.Action.Id);
            if (message != null && Play.Script != null)
                Play.Script.Engine.Messages.Post(message);
        }
    }
}
