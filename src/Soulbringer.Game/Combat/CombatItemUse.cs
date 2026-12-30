// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Save;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Progress;

namespace Soulbringer.Combat
{
    // The parts of the consumable handlers (food, potions, herbs, mushrooms) that need the combat world: timed stat
    // modifiers, object-effect queue entries (poison), cures, elemental damage, explosion and the sparks.
    // docs/mechanics/potions.md. Called by Items.ItemUse after the immediate HP/mana.
    public partial class CombatSystem
    {
        // Spark codes of ItemUse's FX strings: one kind-8 particle each (scale 0.5, +0x18 = 100), update callback
        // H 0x4f3150 heal, M 0x4f32e0 mana, C 0x4f2fc0, R 0x4f2e30 (cure), S 0x4f2b10 (haste).
        public void ItemSparks(Fighter target, string codes)
        {
            if (target == null || string.IsNullOrEmpty(codes))
                return;
            foreach (char c in codes)
            {
                ParticleDefinition d = c == 'H' ? ParticleSystem.HealSpark : c == 'M' ? ParticleSystem.ManaSpark :
                    c == 'C' ? ParticleSystem.CauteriseSpark : c == 'R' ? ParticleSystem.RecoverSpark :
                    ParticleSystem.HasteSpark;
                Particles.AddRelease(target, 8, 5, 0.5f, 100, d);
            }
        }

        // The inline modifier add of 0x4015c0 / 0x401720 / 0x403f60 / 0x404090 / 0x4041f0: nothing when the GLOBAL list
        // (0x35559a4, every object's records) is full (32); a record with the same tag - whoever it belongs to - only has
        // its timer reset; else a new record for the target with the given attribute adds and timer.
        // OB-010: with the fix only the target's own records are searched (OriginalBugFixes.ItemModifierGlobalLookup).
        // attrs: strength, speed, health, combat, magic (+0x10..+0x18).
        public bool OriginalItemModifierLookup; // OB-010 off: the original global tag lookup
        public void ItemModifier(Fighter target, string tag, short[] attrs, float duration)
        {
            List<StatModifier> heroList = Play != null && Play.World != null ? Play.World.Player.Stats.Modifiers : null;
            int count = heroList != null ? heroList.Count : 0;
            foreach (Fighter n in Npcs)
                count += n.SpellModifiers.Count;
            if (count >= 32)
                return;
            StatModifier existing;
            if (Soulbringer.World.OriginalBugFixes.ItemModifierGlobalLookup(OriginalItemModifierLookup))
            {
                existing = Find(heroList);
                foreach (Fighter n in Npcs)
                    existing = existing ?? Find(n.SpellModifiers);
            }
            else
                existing = Find(target.IsHero ? heroList : target.SpellModifiers);
            if (existing != null)
            {
                BitConverter.TryWriteBytes(new Span<byte>(existing.Raw, 0x48, 4), duration);
                return;
            }
            List<StatModifier> list = target.IsHero ? heroList : target.SpellModifiers;
            if (list == null)
                return;
            byte[] raw = new byte[StatModifier.Size];
            SaveBytes.SetString(raw, 0, 16, target.IsHero ? "P" : target.Name);
            SaveBytes.SetString(raw, 0x38, 16, tag);
            for (int i = 0; i < 5; i++)
                SaveBytes.SetUShort(raw, 0x10 + i * 2, attrs[i]);
            BitConverter.TryWriteBytes(new Span<byte>(raw, 0x48, 4), duration);
            if (!target.IsHero && list.Count == 0)
            {
                target.SpellBaseStrength = target.Strength;
                target.SpellBaseSpeed = target.Speed;
            }
            list.Add(new StatModifier(raw));

            StatModifier Find(List<StatModifier> l)
            {
                if (l == null)
                    return null;
                foreach (StatModifier m in l)
                {
                    if (string.Equals(SaveBytes.GetString(m.Raw, 0x38, 16), tag, StringComparison.OrdinalIgnoreCase))
                        return m;
                }
                return null;
            }
        }

        // fx_queue_object_effect_entry (0x41ac00) with b = 0 (no particle): the ptn_poison timer of 0x401a10.
        public static float PotionPoisonTimer(int rand)
        {
            return (int)((long)rand * 50 / 32768) * 33 + 363;
        }

        // combat_apply_damage_with_burst_effect_at_obj_e (0x459448): Water-affinity damage with the ring burst, number
        // at ground +200. Used by mshrm_acid (50) and mshrm_trippy (5).
        public void ItemWaterDamage(Fighter target, int amount)
        {
            if (target != null)
                AreaBurst(target, SpellRules.Water, amount, null);
        }

        // mshrm_boom 0x4044a0 -> fx_explosion_area_damage (0x4806d4) at the user's map position, height +250: r512,
        // d = h - size - 256 (clamped at 0), trunc((512-d)/512*50) Fire to every live object, 16 bolt debris, sound
        // 0x308. The source record's +0x44 size and +0x40 owner are uninitialised stack in the original; 0 / none here.
        public void ItemExplosion(Fighter user)
        {
            if (user == null)
                return;
            float x = (int)user.Mover.X, y = (int)user.Mover.Y;
            float height = GroundAt(x, y) + 250;
            List<double> h;
            List<Fighter> victims = InBlast(x, y, 512, out h);
            for (int k = 0; k < victims.Count; k++)
            {
                double d = h[k] - 0 - 256;
                if (0.0 > d) d = 0;
                AreaBurst(victims[k], SpellRules.Fire, (int)((512 - d) * 0.001953125 * 50), null);
            }
            Particles.ExplosionDebris(ParticleSystem.BoltDebris, x, y, height, 15);
            Soulbringer.Play.SoundRequest sound = new Soulbringer.Play.SoundRequest();
            sound.Index = 0x308;
            sound.X = (int)x;
            sound.Y = (int)y;
            Play.Sounds.Add(sound);
        }
    }
}
