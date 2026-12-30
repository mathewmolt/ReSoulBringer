// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;

namespace Soulbringer.Scripting
{
    // was: spiderattack / AggressiveSpider (ai 0x10007e50). Kept in the controller journal for save restoration.
    public class SpiderAttackControl : ScriptControl
    {
        public override bool Tick(ScriptWorld world, ScriptActor actor, float dt)
        {
            Fighter f = actor.Fighter;
            if (f == null || !f.Alive()) return true;
            f.SpiderAggressive = true;
            f.Hostile = true;
            f.Ai = FighterAi.Attack;
            return false;
        }
        public override string Describe() { return "SpiderAttack"; }
    }
}
