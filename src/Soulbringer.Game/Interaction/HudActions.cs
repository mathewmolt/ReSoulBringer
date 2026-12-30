// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Play;

namespace Soulbringer.Interaction
{
    // Choosing a line of the HUD action column (or the item info screen). Spec: docs/mechanics/hud-actions.md A3.
    // was: ui_activate_menu_entry -> spell_use_by_index (0x4168cc) -> the Special animation -> spell_cast_from_str
    // (0x417fc0): cost, event sound, the per-action handler.
    public static class HudActions
    {
        // True when the action did something now (consumed, or armed and waiting for a target).
        public static bool Run(PlaySession s, ActionDef a)
        {
            if (a == null)
                return false;
            HudActionKind kind = HudItems.KindOf(a);
            if (s.Combat != null && kind != HudActionKind.Spell)
                s.Combat.PendingSpell = null;
            if (s.Combat != null && kind != HudActionKind.Ranged)
                s.Combat.PendingRanged = null;
            switch (kind)
            {
                case HudActionKind.Consume:
                    int oldHp = s.World.Hp;
                    if (!ItemUse.Use(s.World, a, s.Combat))
                        return false;
                    if (s.Combat != null && ItemUse.RestoresHp(a))
                        s.Combat.ShowNumber(s.Combat.Hero, s.World.Hp - oldHp,
                            s.Combat.NumberPosition(s.Combat.Hero, 250), true);
                    Sound(s, ItemUse.EventSound(a.Id));
                    s.PlayHeroSpecial(a.Anim);
                    return true;
                case HudActionKind.Key:
                    // spell_can_cast: the key must still be carried; then the targeting cursor until a door is used
                    if (a.Item == null || s.World.Player.Count(a.Item) <= 0)
                        return false;
                    s.ArmedAction = a;
                    return true;
                case HudActionKind.Ranged:
                    return s.Combat != null && s.Combat.HeroUseRanged(a);
                case HudActionKind.Move:
                    // weapon moves join the hero's attack queue (docs/mechanics/combat-melee.md B3)
                    return s.Combat != null && s.Combat.HeroUseMove(a);
                case HudActionKind.Scroll:
                    return s.Combat != null && s.Combat.HeroUseScroll(a);
                case HudActionKind.Flute:
                    return s.Combat != null && s.Combat.HeroUseFlute(a);
                case HudActionKind.Wand:
                    return s.Combat != null && s.Combat.HeroUseWand(a);
                case HudActionKind.Spell:
                    return s.Combat != null && s.Combat.HeroUseSpell(a);
            }
            return false;
        }

        public static void Sound(PlaySession s, int index)
        {
            if (index < 0)
                return;
            SoundRequest r = new SoundRequest();
            r.Index = index;
            r.X = (int)s.Hero.X;
            r.Y = (int)s.Hero.Y;
            s.Sounds.Add(r);
        }
    }
}
