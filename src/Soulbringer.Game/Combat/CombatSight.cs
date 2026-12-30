// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Actors;
using Soulbringer.Play;
using Soulbringer.Scripting;

namespace Soulbringer.Combat
{
    // Whom a person sees (docs/mechanics/person-control.md C).
    public partial class CombatSystem
    {
        // was: gfx_get_obj_view_range_params (0x5343f0); the 3000/1500 pair of its software renderer is not used
        public const float SightRange = 2000.0f;        // ahead
        public const float SightNear = 1000.0f;         // all round
        public const float SightHalfAngle = 1.57063f;
        public const float KrakenSightRange = 3000.0f;  // character type 4, all round
        public const float SightMemory = 15.0f;         // s a person still knows where the other is (ai 0x1007e0e0)
        public const float PickRange = 2500.0f;         // a MeleeAttack* person looks for a foe this near (ai 0x1004ea70)

        // Sees `to` at this moment: near enough, ahead or close by, and no high terrain between.
        // was: ai_obj_target_in_range_fov_and_unobstructed (ai 0x1005a010)
        public static bool SeesNow(PlaySession play, PlayerMover from, PlayerMover to, bool kraken)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y;
            float d2 = dx * dx + dy * dy;
            float range = kraken ? KrakenSightRange : SightRange, near = kraken ? KrakenSightRange : SightNear;
            if (d2 > range * range)
                return false;
            float diff = PlayerMover.AngleDiff(PlayerMover.HeadingOf(dx, dy), from.Heading);
            if (Math.Abs(diff) > SightHalfAngle && d2 > near * near)
                return false;
            return play.Sight == null || play.Sight.Clear(from.X, from.Y, to.X, to.Y);
        }

        // Sees `foe`, or did in the last SightMemory seconds.
        // was: ai_obj_accept_entry_with_recent_cache (ai 0x1005a4e0)
        public bool Sees(Fighter f, Fighter foe)
        {
            if (foe == null || !foe.Alive())
                return false;
            if (foe.IsHero)
                return ScriptWorld.Sees(Play, ScriptWorld.ActorOf(f));
            if (SeesNow(Play, f.Mover, foe.Mover, f.Anim.Library.IsKraken))
            {
                f.FoeSeen = foe;
                f.FoeSeenSeconds = SightMemory;
            }
            return f.FoeSeen == foe && f.FoeSeenSeconds > 0;
        }
    }
}
