// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Fx;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.Play;

namespace Soulbringer.Combat
{
    // The streaks behind the weapons that swing (docs/mechanics/combat-melee.md A9), one for each playing attack.
    public partial class CombatSystem
    {
        public List<WeaponTrail> Trails = new List<WeaponTrail>();
        public double TrailClock;     // game seconds. was: g_game_time (0x709bf0)

        // An attack, or a blade chain's special, begins. ai.dll puts a "B<action>" event at the start of every weapon move and an "E<action>" at its end
        // (ai 0x1002b140); the game's handler (0x530b10) turns them into this and ai_entry_remove_by_id (0x68a330).
        // was: spell_play_cast_effects_from_str (0x4180c0) -> fx_actor_enable_weapon_trail (0x41baa4),
        // fx_get_weapon_effect_params (0x56250c), ai_array_add (0x5624ac)
        void StartTrail(Fighter f)
        {
            for (int i = Trails.Count - 1; i >= 0; i--)
                if (Trails[i].Owner == f)
                    Trails.RemoveAt(i);
            int art = WeaponTrail.BareHands;
            float near = 0, far = 1;
            if (f.Weapon != null)
            {
                art = f.Weapon.Def.IntEC;
                near = f.Weapon.Def.FloatF0;
                far = f.Weapon.Def.FloatF4;
            }
            if (art >= WeaponTrail.FirstChain)
            {
                f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, Play.Ground);
                Particles.ThrowBladeChain(f, art > WeaponTrail.FirstChain);
            }
            if (art == WeaponTrail.NoTrail || (near == 0 && far == 0) || Trails.Count >= WeaponTrail.Limit)
                return;
            Trails.Add(new WeaponTrail { Owner = f, Move = f.Current, Cast = f.Casting, Art = art, Near = near, Far = far });
        }

        // After everyone has moved: the trails of ended attacks go, the others get the blade's new place.
        // was: fx_weapon_trail_update_all (0x4df360), each frame after the particle pools
        void TickTrails()
        {
            TrailClock += PlaySession.TickSeconds * PlaySession.GameTimeScale;
            for (int i = Trails.Count - 1; i >= 0; i--)
            {
                WeaponTrail t = Trails[i];
                Fighter f = t.Owner;
                if (f.Current != t.Move || f.Casting != t.Cast || !f.Alive() || (f != Hero && !Npcs.Contains(f)) || f.Anim.World.Length <= WeaponGripPoint)
                {
                    Trails.RemoveAt(i);
                    continue;
                }
                f.Anim.Pose(f.Mover.X, f.Mover.Y, f.Mover.Heading, Play.Ground);
                Vec3[] w = f.Anim.World;
                t.Sample(w[WeaponTipPoint], w[WeaponGripPoint], TrailClock);
            }
        }
    }
}
