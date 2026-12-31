// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Magic;
using Soulbringer.Formats.Save;
using Soulbringer.Progress;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        public static bool UtilitySpellSupported(int id)
        {
            return id == 0x11b || id == 0x10c || id == 0x145 || id == 0x10d || id == 0x130 || id == 0x133 || id == 0x115 || id == 0x129 || id == 0x13c || id == 0x119 || id == 0x120 || id == 0x146;
        }

        int utilityLightningFlashes;
        public void ClearUtilityEffects()
        {
            UtilityEmitters.Clear(); WeaponEnchantments.Clear(); LeechMissiles.Clear();
            utilityLightningFlashes = 0;
            FoolsGoldPiles.Clear(); ActorFlashes.Clear();
            ClearSwarmSpells();
            if (Play != null) Play.Sparkles.EndSpot();
            if (Play != null && Play.SpellMeshes.Count > 0) { Play.SpellMeshes.Clear(); Play.ItemRevision++; }
            Hero.UtilityWaitSeconds = 0;
            foreach (Fighter f in Npcs) f.UtilityWaitSeconds = 0;
        }

        // ai +0x2b8 (ai_obj_replace_holder_134_if_not_handled, ai 0x1000c3d0): deletes the priority slot's object
        // (a daze / Pax / Secumind / Fools Gold sequence) and installs the deadline wait in its place.
        public void IdleWait(Fighter f, float seconds)
        {
            if (f.Actor != null && f.Actor.Override != null)
                f.Actor.EndOverride();
            f.UtilityWaitSeconds = seconds;
        }

        public class UtilityEmitter
        {
            public Fighter Owner, Target;
            public int Spell;
            public float Remaining = 165, Fraction;
        }
        public System.Collections.Generic.List<UtilityEmitter> UtilityEmitters = new System.Collections.Generic.List<UtilityEmitter>();

        Fighter DetectionTarget(int spell)
        {
            int count = Npcs.Count + 1;
            int start = (int)((long)Play.Rand.Next() * count / 32768);
            for (int k = 0; k < count; k++) {
                int i = (start + k) % count;
                Fighter f = i == 0 ? Hero : Npcs[i - 1];
                if (!f.Alive()) continue;
                if (Play.Level != null && Play.Level.RegionAt((int)f.Mover.X, (int)f.Mover.Y) != Play.CurrentRegion) continue;
                if (spell == 0x130 ? !ScrollTargetAllowed(SpellDef(spell), f) : f.Profile != null && f.Profile.Ints[7] != 0) continue;
                return f;
            }
            return null;
        }

        public class WeaponEnchantment
        {
            public Fighter Owner;
            public int Spell;
            public float Remaining = 1980;
        }
        public System.Collections.Generic.List<WeaponEnchantment> WeaponEnchantments = new System.Collections.Generic.List<WeaponEnchantment>();

        void RefreshWeaponEnchantment(Fighter caster, int spell)
        {
            foreach (WeaponEnchantment e in WeaponEnchantments)
                if (e.Owner == caster && e.Spell == spell) {
                    e.Remaining = 1980;
                    foreach (var emitter in Particles.ReleaseEmitters)
                        if (emitter.Owner == caster && emitter.Aura == (spell == 0x129 ? Soulbringer.Fx.ParticleSystem.FlamingWeaponSpark : Soulbringer.Fx.ParticleSystem.PoisonWeaponSpark))
                            emitter.Remaining = 1980;
                    return;
                }
            WeaponEnchantments.Add(new WeaponEnchantment { Owner = caster, Spell = spell });
            Particles.Release(spell, caster, caster);
        }

        void TickUtilitySpells(float dt)
        {
            TickLeech(dt);
            for (int i = UtilityEmitters.Count - 1; i >= 0; i--) {
                UtilityEmitter e = UtilityEmitters[i];
                if (e.Remaining - dt < 0) { UtilityEmitters.RemoveAt(i); continue; }
                e.Remaining -= dt; e.Fraction += dt * (e.Spell == 0x145 ? 0.1f : 0.2f);
                int count = (int)e.Fraction; e.Fraction -= count;
                for (int n = 0; n < count; n++) {
                    if (e.Spell == 0x145) { EmitLeech(e); continue; }
                    if (e.Spell == 0x10d) {
                        e.Owner.Anim.Pose(e.Owner.Mover.X, e.Owner.Mover.Y, e.Owner.Mover.Heading, Play.Ground);
                        Vec3 hand = e.Owner.Anim.World[Play.Rand.Next() % 2 == 0 ? 9 : 10];
                        var p = Particles.Spawn(Soulbringer.Fx.SpellFxTable.Casting[0], hand.X, hand.Z, hand.Y);
                        if (p != null) p.Size = 5 + (int)((long)Play.Rand.Next() * 10 / 32768);
                        utilityLightningFlashes++;
                        Particles.Lightning(new Vec3(hand.X + (int)((long)Play.Rand.Next() * 1024 / 32768) - 512,
                            hand.Z + (int)((long)Play.Rand.Next() * 1024 / 32768) - 512, hand.Y + 2000),
                            new Vec3(hand.X, hand.Z, hand.Y));
                    } else Particles.Detection(e.Owner, DetectionTarget(e.Spell), Hero, Play.Ground, e.Spell);
                }
            }
            for (int i = WeaponEnchantments.Count - 1; i >= 0; i--) {
                WeaponEnchantment e = WeaponEnchantments[i];
                e.Remaining -= dt;
                if (e.Remaining < 0) WeaponEnchantments.RemoveAt(i);
            }
        }

        void WeaponEnchantHit(Fighter attacker, Fighter target)
        {
            foreach (WeaponEnchantment e in WeaponEnchantments) {
                if (e.Owner != attacker) continue;
                if (e.Spell == 0x129)
                    ElementalBurst(target, SpellRules.Fire, 15, LastContact, target.Mover.X, target.Mover.Y, attacker, LastBlow);
                else if (ScrollTargetAllowed(SpellDef(0x13c), target)) QueueObjectEffect(target, 2, 330, 0);
            }
        }

        // was: fx_spawn_particles_on_random_visible_cell_entities (0x5b4c30); only with PlaySession.OriginalSpotItem.
        void SpotItems()
        {
            if (Play.Level == null) return;
            int range = NumberRangeCells;
            var b = Play.Camera.Target;
            var window = Soulbringer.Atmosphere.MapWindow.Around(b.X, b.Y, range, Play.Level.Map.Width, Play.Level.Map.Height);
            int width = window.MaxX - window.MinX, height = window.MaxY - window.MinY;
            for (int k = 0; k < 64; k++) {
                int cx = window.MinX + WeatherRoll(width), cy = window.MinY + WeatherRoll(height);
                Soulbringer.Items.Item found = null;
                for (int probe = 0; probe < width * height; probe++) {
                    // Map cell's last entity, including an unidentified item; this spell never identifies it.
                    foreach (var item in Play.World.MapItems)
                        if ((item.Flags & Soulbringer.Items.Item.FlagInContainer) == 0 &&
                            string.Equals(item.Level, Play.Level.Directory, StringComparison.OrdinalIgnoreCase) &&
                            (item.X >> 8) == cx && (item.Y >> 8) == cy) found = item;
                    cx = window.MinX + WeatherRoll(width); cy = window.MinY + WeatherRoll(height);
                    if (found != null) break;
                }
                if (found != null) Particles.SpotItem(found.X, found.Y, found.Height);
            }
        }

        public bool ReleaseUtilityForTest(Fighter caster, SpellCast cast) { return ReleaseUtilitySpell(caster, cast); }
        public void TickUtilityForTest(float dt) { TickUtilitySpells(dt); }
        public void WeaponEnchantHitForTest(Fighter caster, Fighter target) { WeaponEnchantHit(caster, target); }

        // was: fx_spawn_owned_particle_b8_spell_gated (0x40734c), the book spell's 0x407340 and wand_RIP's 0x403b10:
        // a target of spell 0x10c's classes that is not friendly stands idle (actor_apply_hit_feedback 0x4f4538, 30 *
        // 1.5 ai seconds), hears 0x2fd and gets the 0x4e5e30 marker (rate .2, 990 FX units).
        void RestInPeace(Fighter caster, Fighter victim, Soulbringer.Formats.Items.ActionDef spell)
        {
            if (victim != null && spell != null && ScrollTargetAllowed(spell, victim) && !victim.IsHero && !victim.Good) {
                IdleWait(victim, 45);
                victim.Casting = null; victim.Current = null; victim.Ranged = null; victim.Queue.Clear();
                Sound(victim, 0x2fd);
                Particles.RestInPeace(caster, victim);
            }
        }

        bool ReleaseUtilitySpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            if (!UtilitySpellSupported(id)) return false;
            if (id == 0x11b) {
                if (Play.OriginalSpotItem) SpotItems(); else Play.Sparkles.Spot();   // NF-045
                return true;
            }
            if (id == 0x10c) {
                RestInPeace(caster, cast.Target, cast.Action);
                return true;
            }
            if (id == 0x145) {
                if (cast.Target != null && UtilityEmitters.Count + Particles.Emitters.Count + Particles.ReleaseEmitters.Count < Soulbringer.Fx.ParticleSystem.EmitterLimit)
                    UtilityEmitters.Add(new UtilityEmitter { Owner = caster, Target = cast.Target, Spell = id, Remaining = 99 });
                return true;
            }
            if (id == 0x10d || id == 0x130 || id == 0x133) {
                if (UtilityEmitters.Count + Particles.Emitters.Count + Particles.ReleaseEmitters.Count < Soulbringer.Fx.ParticleSystem.EmitterLimit)
                    UtilityEmitters.Add(new UtilityEmitter { Owner = caster, Spell = id });
                if (id == 0x10d && Play.Script != null && Play.Script.Weather != null && Play.CurrentRegion < 8)
                    Play.Script.Weather.RegionEnabled[Play.CurrentRegion] = 2;
                return true;
            }
            Fighter target = cast.Target;
            if (target == null) return true;
            if (id == 0x115) {
                int[] elements = { SpellRules.Spirit, SpellRules.Fire, SpellRules.Earth, SpellRules.Water, SpellRules.Air };
                for (int n = 0; n < 5; n++) Particles.ElementalShield(caster, target, n, Resistance(caster, elements[n]));
            } else if (id != 0x129 && id != 0x13c) Particles.Release(id, caster, target);
            switch (id) {
                case 0x115: // Elemental Shield, 0x407160: snapshot a quarter of the CASTER's affinities.
                    var modifiers = target.IsHero ? Play.World.Player.Stats.Modifiers : target.SpellModifiers;
                    // The original scans the GLOBAL modifier list by tag only, not by target name.
                    StatModifier existing = null;
                    int modifierCount = Play.World.Player.Stats.Modifiers.Count;
                    foreach (StatModifier m in Play.World.Player.Stats.Modifiers)
                        if (SaveBytes.GetString(m.Raw, 0x38, 16) == "auto4") { existing = m; break; }
                    foreach (Fighter npc in Npcs) {
                        modifierCount += npc.SpellModifiers.Count;
                        foreach (StatModifier m in npc.SpellModifiers)
                            if (existing == null && SaveBytes.GetString(m.Raw, 0x38, 16) == "auto4") existing = m;
                    }
                    if (modifierCount >= 32) break;
                    if (existing != null) { BitConverter.TryWriteBytes(new Span<byte>(existing.Raw, 0x48, 4), 1980f); break; }
                    byte[] raw = new byte[StatModifier.Size];
                    SaveBytes.SetString(raw, 0, 16, target.Name); SaveBytes.SetString(raw, 0x38, 16, "auto4");
                    int[] order = { SpellRules.Fire, SpellRules.Spirit, SpellRules.Air, SpellRules.Earth, SpellRules.Water };
                    for (int n = 0; n < 5; n++)
                        BitConverter.TryWriteBytes(new Span<byte>(raw, 0x24 + n * 4, 4), Resistance(caster, order[n]) * 0.25f);
                    BitConverter.TryWriteBytes(new Span<byte>(raw, 0x48, 4), 1980f);
                    if (!target.IsHero && modifiers.Count == 0) { target.SpellBaseStrength = target.Strength; target.SpellBaseSpeed = target.Speed; }
                    modifiers.Add(new StatModifier(raw));
                    break;
                case 0x129: case 0x13c:
                    RefreshWeaponEnchantment(caster, id);
                    break;
                case 0x119: // Regenerate, 0x408760; queue -5, kind 0, 1980 FX units.
                    QueueObjectEffect(target, -5, 1980, 0);
                    break;
                case 0x120: // Cauterise, 0x4084f0: 50 Fire, then heal toward HALF maximum.
                    if (!ScrollTargetAllowed(cast.Action, target)) break;
                    ElementalBurst(target, SpellRules.Fire, 50, NumberPosition(target, 200), target.Mover.X, target.Mover.Y, caster);
                    int deficit = target.HpMax / 2 - target.Hp;
                    if (deficit > 0) QueueObjectEffect(target, (short)-(deficit / 15), 990, 0);
                    break;
                case 0x146: // Cure, 0x4083b0. Preserve the original's unconditional count decrement.
                    if (!ScrollTargetAllowed(cast.Action, target)) break;
                    CureObjectEffects(target);
                    break;
            }
            return true;
        }
    }
}
