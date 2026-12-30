// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Magic;
using Soulbringer.World;

namespace Soulbringer.Combat
{
    // Point lights of moving spell and missile effects (docs/mechanics/lighting.md A5, A9). In the original these are
    // g_fx_pool10k callbacks that call map_add_point_light_shade (0x5d6e1c) every frame at the entry's truncated
    // position, between the shade restore and the projection, so the light moves with the effect and stops when the
    // entry is removed. The rebuild adds them after each light-grid pass (LightGrid.Update), like the scroll lights.
    public partial class CombatSystem
    {
        public const int FlareLightIntensity = 0x40;        // fx_pool10k_draw_shade_light_at_entry_pos_intensity64 (0x5b6850)
        public const float FlareMarkerLifetime = 1000.0f;   // marker +0x48, misc_float_timer_tick_expired (0x47c920)
        public const int ArrowTrailLightIntensity = 0x20;
        public const int SecuboltTrailLightIntensity = 0x20; // Secubolt trail callbacks 0x572124 / 0x5726a4 / 0x5711f4 / 0x571ba4 / 0x572c24
        public const int SwordLightIntensity = 0x40;        // light-source table entry "P", fx_update_frame_effects (0x4dd420)
        public const int SwordSparkLightIntensity = 2;      // fx_pool10k_draw_shade_light_at_entry_pos_intensity2 (0x4e6d20)   // elemental arrow trails 0x5747b0 / 0x574230 / 0x573cb0 / 0x5731b0 / 0x573730
        int effectLightRevision = -1;

        // Flare 0x10b: the flying entry (spawner 0x5b647c) and its stationary marker (0x5b6640) both have +0x58 =
        // 0x5b6850, intensity 64 at the entry's own position (no flicker). The marker sits where the flare died.
        public static bool FlareLight(MagicProjectile p, out int x, out int y, out int z)
        {
            x = (int)p.X;
            y = (int)p.Y;
            z = (int)(p.Resting ? p.LightHeight : p.Height);
            return p.ActionId == 0x10b;
        }

        public void LightEffects()
        {
            if (Play.Lights.Revision == effectLightRevision) return;
            effectLightRevision = Play.Lights.Revision;
            if (utilityLightningFlashes > 0) {
                for (int i = 0; i < Play.Lights.Shade.Length; i++)
                    Play.Lights.Shade[i] = (sbyte)System.Math.Min(127, Play.Lights.Shade[i] + utilityLightningFlashes * 10);
                utilityLightningFlashes = 0;
            }
            // Flaming Sword registers its person's name in the light-source table (0x407c0c); only the entry named "P"
            // (the player) gets a light: flickering 0x40 on the ground under the hero, before the fx pools run.
            foreach (var e in WeaponEnchantments)
                if (e.Spell == 0x129 && e.Owner.IsHero)
                {
                    Play.Lights.AddFlicker((int)e.Owner.Mover.X, (int)e.Owner.Mover.Y, (int)MagicGroundAt(e.Owner.Mover.X, e.Owner.Mover.Y), SwordLightIntensity);
                    break;
                }
            // Its sparks (0x455410) light with the 3x3 variant (map_add_point_light_shade_b 0x4f8c9c), intensity 2.
            foreach (var p in Particles.Particles)
                if (p.Definition.Address == 0x455410) Play.Lights.Add3x3((int)p.X, (int)p.Y, (int)p.Height, SwordSparkLightIntensity);
            // Flare fountain sparks leave a pulsing light where they hit the ground (0x4f5bd0 -> 0x575630).
            foreach (var l in Particles.PulseLights)
                Play.Lights.Add(l.X, l.Y, l.Z, Soulbringer.Fx.ParticleSystem.PulseIntensity(l.Timer));
            ScriptFxLights();   // CombatScriptFx.cs
            for (int i = 0; i < MagicProjectiles.Count; i++)
            {
                int x, y, z;
                if (FlareLight(MagicProjectiles[i], out x, out y, out z))
                    Play.Lights.Add(x, y, z, FlareLightIntensity);
                // Secubolt 0x104: every element's head trail callback (steered by 0x52e430..0x52e570) adds 0x20 at the head.
                else if (MagicProjectiles[i].ActionId == 0x104 && !MagicProjectiles[i].Resting)
                    Play.Lights.Add((int)MagicProjectiles[i].X, (int)MagicProjectiles[i].Y, (int)MagicProjectiles[i].Height, SecuboltTrailLightIntensity);
                // DoAction 331 / 332: the arrow trail callbacks 0x573730 / 0x5731b0 light 0x20 at the bolt.
                else if (MagicProjectiles[i].ActionId == 0x14b || MagicProjectiles[i].ActionId == 0x14c)
                    Play.Lights.Add((int)MagicProjectiles[i].X, (int)MagicProjectiles[i].Y, (int)MagicProjectiles[i].Height, ArrowTrailLightIntensity);
            }
            // The kraken's ring (0x149): its +0x5c 0x575410 lights 0x20 at the missile each update.
            for (int i = 0; i < KrakenMissiles.Count; i++)
                if (KrakenMissiles[i].ActionId == KrakenRingSpell)
                    Play.Lights.Add((int)KrakenMissiles[i].X, (int)KrakenMissiles[i].Y, (int)KrakenMissiles[i].Height, KrakenRingLight);
            // The elemental arrows' trail callbacks light the terrain under the arrow while it flies (not at rest).
            for (int i = 0; i < Projectiles.Count; i++)
            {
                Projectile p = Projectiles[i];
                MissileSpec spec = p.Spec ?? RangedMissiles.Find(p.ActionId);
                if (!p.Resting && spec != null && spec.Element >= 0)
                    Play.Lights.Add((int)p.X, (int)p.Y, (int)p.Height, ArrowTrailLightIntensity);
            }
        }
    }
}
