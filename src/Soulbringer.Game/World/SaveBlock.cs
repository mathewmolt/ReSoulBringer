// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Play;

namespace Soulbringer.World
{
    // NF-037: no saving in a fight (decided 2026-11-03; the original saves anywhere its in-game menu opens,
    // hud_process_button_and_hotkey_input 0x4204f0 / ui_run_ingame_screen_loop 0x4248c4 have no combat check).
    // Blocked while a living enemy fights the hero (CombatSystem.EngagedWithHero) or a living boss of Bosses stands
    // within BossRadius, and while the hero is dead (decided 2026-12-13; no enemy is engaged with a dead hero).
    // The in-game Save button is dimmed and F6 is refused, both showing Reason.
    public static class SaveBlock
    {
        public const float BossRadius = 2500.0f;
        public const string HeroDead = "You cannot save while dead";
        public const string GameIsOver = "You cannot save: the game is over";
        public const string InFight = "You cannot save during a fight";
        public const string NearBoss = "You cannot save with a powerful enemy near";

        // Script person names of the bosses (BISHOP is Mortan). Strongest unique non-good persons of the levels'
        // scripts; ordinary enemies are covered by the fight rule.
        public static readonly string[] Bosses =
        {
            "BISHOP", "ASHATAR", "ASMODEUS", "NECRONOM", "LILITH", "SKORN", "SKORNHMN", "GARGOMON", "GARGOS",
            "HS_MAHORAZ", "HS_KALDARATH", "LORDCRUX",
        };

        // Why saving is refused now, or null when it is allowed.
        public static string Reason(PlaySession play)
        {
            CombatSystem c = play != null ? play.Combat : null;
            if (c == null || play.Hero == null)
                return null;
            if (c.Hero != null && !c.Hero.Alive())
                return HeroDead;
            if (play.Script != null && play.Script.DeathScreen != 0)
                return GameIsOver;
            foreach (Fighter f in c.Npcs)
            {
                if (c.EngagedWithHero(f))
                    return InFight;
            }
            foreach (Fighter f in c.Npcs)
            {
                if (f == null || !f.Alive() || f.Good || Array.IndexOf(Bosses, f.Name) < 0)
                    continue;
                if (f.Mover == null)
                    continue;
                float dx = f.Mover.X - play.Hero.X, dy = f.Mover.Y - play.Hero.Y;
                if (dx * dx + dy * dy <= BossRadius * BossRadius)
                    return NearBoss;
            }
            return null;
        }
    }
}
