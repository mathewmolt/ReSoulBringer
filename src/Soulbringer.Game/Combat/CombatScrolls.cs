// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        bool scrollLightningFlash;
        int scrollLightRevision = -1;
        public System.Collections.Generic.List<ScrollBanishEmitter> ScrollBanishEmitters = new System.Collections.Generic.List<ScrollBanishEmitter>();
        public void ClearScrollEffects()
        {
            ScrollBanishEmitters.Clear();
            scrollLightningFlash = false;
            scrollLightRevision = -1;
            for (int i = Particles.Emitters.Count - 1; i >= 0; i--) {
                var e = Particles.Emitters[i];
                if (e.GroundBox || e.IsPassage) Particles.Emitters.RemoveAt(i);
            }
            for (int i = Particles.Particles.Count - 1; i >= 0; i--) {
                uint address = Particles.Particles[i].Definition.Address;
                if (address == 0x4f2ca0 || address == 0x402540 || address == 0x4ea7e0 ||
                    address == 0x56ddf0 || address == 0x5bbcfc || address == 0x5b1e7c ||
                    address == 0x56ed94 || address == 0x4f6890) Particles.Particles.RemoveAt(i);
            }
            for (int i = MagicProjectiles.Count - 1; i >= 0; i--)
                if (MagicProjectiles[i].ActionId == 0x121) MagicProjectiles.RemoveAt(i);
            ClearSwarmSpells();
            FoolsGoldPiles.Clear(); ActorFlashes.Clear();   // the level-load pool reset also drops Fools Gold's pile
            if (Play != null && Play.SpellMeshes.Count > 0) { Play.SpellMeshes.Clear(); Play.ItemRevision++; }
        }

        // was: spell_use_by_index (0x4168cc). Item possession replaces book learning/mana gates.
        public bool HeroUseScroll(ActionDef action)
        {
            if (action == null || !ScrollUse.Supported(action.Id) || !CanCast(Hero, action) || Hero.Busy())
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

        // was: npc_archetype_allows_spell (0x4ece98). Priority: undead, demon, other, human.
        bool ScrollTargetAllowed(ActionDef action, Fighter target)
        {
            if (target.IsHero) return (action.Flags & 0x100) != 0;
            if (target.Profile == null) return false;
            int[] flags = target.Profile.Ints;
            uint mask = flags[7] != 0 ? 0x200u : flags[9] != 0 ? 0x400u : flags[10] != 0 ? 0x800u : 0x100u;
            return (action.Flags & mask) != 0;
        }

        // was: item handlers 0x402450..0x403d00. Called once at S_ (not on selection).
        void ReleaseScroll(Fighter caster, SpellCast cast)
        {
            ActionDef action = cast.Action;
            SpellSound(caster, action.Id, false);
            Particles.ScrollRead(caster);
            switch (action.Id)
            {
                case 65:
                    Play.World.Player.Remove(action.Item, 1);
                    Play.World.Flags.Add("gg_TELEPORT_TALEN", 0);
                    return;
                case 66:
                case 67:
                    if (Play.Script != null)
                        Play.Script.Engine.Messages.Post(action.Id == 66 ? "MORTAN_TEL_SCROLL" : "BART_SCROLL_ON_FAITHSTONE");
                    return; // the shipped scripts decide when to delete these
                case 48:
                case 51:
                case 53:
                case 54:
                    SpellModifiers.Apply(Play.World.Player.Stats.Modifiers, caster.Name, ScrollUse.Spell(action.Id));
                    // The helpers draw the spell's own release too, on a refresh as well: Shield's orbiter (0x406dec ->
                    // 0x5b444c), the rising sparks of Strength 0x40502c, Haste 0x406c7c and Rage 0x406b0c.
                    Particles.Release(ScrollUse.Spell(action.Id), caster, caster);
                    break;
                case 46:
                    LaunchScrollFireball(caster, cast);
                    break;
                case 49:
                    ScrollLightning(caster, cast);
                    break;
                case 45:
                    if (cast.Target != null && ScrollBanishEmitters.Count < 100)
                        ScrollBanishEmitters.Add(new ScrollBanishEmitter { Owner = caster, Target = cast.Target });
                    break;
                case 47:
                    Particles.Fireflies(caster, Play.Ground, Play.Level.Map.Width, Play.Level.Map.Height);
                    break;
                case 50:
                    Particles.Passage(caster, Play.Objects, Play.Level);
                    break;
                case 52:
                    Particles.RepelUndead(caster);
                    break;
            }
            Play.World.Player.Remove(action.Item, 1);
        }

        // was: fx_pool10k_spawn_straight_projectile_alt_v2 (0x5b696c): the scroll's / wand's fireball, speed 64 from
        // skeleton point 33 to the target (or the ground point) at terrain + 100.
        void LaunchScrollFireball(Fighter caster, SpellCast cast)
        {
            Vec3 source = SpellSource(caster, 33);
            MagicProjectile p = new MagicProjectile();
            p.Owner = caster; p.ActionId = 0x121;
            p.X = source.X; p.Y = source.Z; p.Height = source.Y;
            float x = cast.Target != null ? cast.Target.Mover.X : cast.X;
            float y = cast.Target != null ? cast.Target.Mover.Y : cast.Y;
            if (p.Aim(x, y, MagicGroundAt(x, y) + 100) && MagicProjectiles.Count < 10000)
                MagicProjectiles.Add(p);
        }

        void TickScrollEffects(float dt)
        {
            for (int i = ScrollBanishEmitters.Count - 1; i >= 0; i--) {
                ScrollBanishEmitter e = ScrollBanishEmitters[i];
                e.Fraction += dt * 0.1f;
                while (e.Fraction >= 1) {
                    e.Fraction -= 1;
                    if (!e.Target.Alive()) continue;
                    Vec3 source = SpellSource(e.Owner, 33);
                    Particles.Lightning(new Vec3(source.X, source.Z, source.Y),
                        new Vec3(e.Target.Mover.X, e.Target.Mover.Y, MagicGroundAt(e.Target.Mover.X, e.Target.Mover.Y) + 100), true);
                    ActionDef banish = SpellDef(0x144);
                    if (banish != null && ScrollTargetAllowed(banish, e.Target)) ScrollDamage(e.Owner, e.Target, 50, SpellRules.Earth);
                }
                e.Remaining -= dt;
                if (e.Remaining < 0) ScrollBanishEmitters.RemoveAt(i);
            }
            for (int i = Particles.Particles.Count - 1; i >= 0; i--) {
                var p = Particles.Particles[i];
                if (p.Definition.Address != 0x56ddf0 || p.Owner == null) continue;
                ActionDef repel = SpellDef(0x124);
                if (repel == null) continue;
                foreach (Fighter target in Npcs) {
                    if (target == p.Owner || !target.Alive()) continue;
                    float dx = p.X - target.Mover.X, dy = p.Y - target.Mover.Y;
                    if (Math.Abs(dx) >= 150 || Math.Abs(dy) >= 150 || dx * dx + dy * dy > 2500 ||
                        p.Height >= MagicGroundAt(target.Mover.X, target.Mover.Y) + 250) continue;
                    if (!ScrollTargetAllowed(repel, target)) break;
                    // 0x57c2a0 deliberately checks 0x124, whose shipped mask is human despite
                    // this scroll's name. 0x4f4408 ignores friends; ai +0x2bc installs RunAwayFromPlayer.
                    if (!target.Good) {
                        target.ScrollFearSeconds = 45;
                        Sound(target, 0x2fe);
                    }
                    Particles.Particles.RemoveAt(i);
                    break;
                }
            }
        }

        public void LightScrollEffects()
        {
            bool refreshed = Play.Lights.Revision != scrollLightRevision;
            if (scrollLightningFlash) {
                for (int i = 0; i < Play.Lights.Shade.Length; i++) Play.Lights.Shade[i] = 127;
                Play.Lights.Revision++;
                scrollLightningFlash = false;
                refreshed = true;
            }
            if (!refreshed) return;
            scrollLightRevision = Play.Lights.Revision;
            foreach (var p in Particles.Particles) {
                if (p.Definition.Address == 0x402540) Play.Lights.Add((int)p.X, (int)p.Y, (int)p.Height, 30);
            }
        }

        void ScrollDamage(Fighter caster, Fighter target, int amount, int element)
        {
            int delta = BypassArmour ? -amount : SpellRules.ElementalDelta(amount, Resistance(target, element), Play.Rand.Next());
            Vec3 position = NumberPosition(target, 200);
            if (delta < 0) Damage(target, -delta, caster, position);
            else
            {
                ShowNumber(target, delta, position, false);
                target.Hp = Math.Min(target.HpMax, target.Hp + delta);
                if (target.IsHero) Play.World.Hp = target.Hp;
            }
        }

        // was: fx_pool10k_spawn_lightning_bolt_to_target (0x5bbcfc): ground gets FX/sound,
        // object target additionally receives 250 Air damage (GameObj +0x98).
        void ScrollLightning(Fighter caster, SpellCast cast)
        {
            scrollLightningFlash = true;
            float x = cast.Target != null ? cast.Target.Mover.X : cast.X;
            float y = cast.Target != null ? cast.Target.Mover.Y : cast.Y;
            Vec3 source = SpellSource(caster, 33);
            Particles.Lightning(new Vec3(source.X, source.Z, source.Y), new Vec3(x, y, MagicGroundAt(x, y) + 100));
            Play.Sounds.Add(new Soulbringer.Play.SoundRequest { Index = 0x12, X = x, Y = y });
            if (cast.Target != null && cast.Target.Alive()) ScrollDamage(caster, cast.Target, 250, SpellRules.Air);
        }

        // was: 0x57e184: named corpses set story flags even though they do not stop the missile.
        Fighter ScrollFireballHit(MagicProjectile p, float dt)
        {
            if (ScrollFireballTouches(p, Hero, dt)) return Hero;
            foreach (Fighter f in Npcs) if (ScrollFireballTouches(p, f, dt)) return f;
            return null;
        }

        bool ScrollFireballTouches(MagicProjectile p, Fighter f, float dt)
        {
            if (Math.Abs((int)p.X - (int)f.Mover.X) >= 100 || Math.Abs((int)p.Y - (int)f.Mover.Y) >= 100 ||
                !p.Hits(f, MagicGroundAt(f.Mover.X, f.Mover.Y), dt, true)) return false;
            MarkBurnt(f);
            return f.Hp > 0;
        }

        // was: fx_missile_find_hit_obj_mark_burnt (0x57e184): a fire missile touching ELSBETH_BODY or BKSTAT_1..8
        // adds <name>_BURNT (ravint1 BurnElsbeth, the bookstand statues). Its callers are the fire hit callbacks:
        // Fire Bolt 0x57cc60, the Fire element stream 0x5bacb0 and the fireball/magma explosion 0x4f8580.
        void MarkBurnt(Fighter f)
        {
            if (string.Equals(f.Name, "ELSBETH_BODY", StringComparison.OrdinalIgnoreCase))
                Play.World.Flags.Add("ELSBETH_BURNT", 0);
            for (int i = 1; i <= 8; i++) {
                string name = "BKSTAT_" + i;
                if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) Play.World.Flags.Add(name + "_BURNT", 0);
            }
        }

        static bool BurnsOnHit(MagicProjectile p)
        {
            return p.ActionId == 0x122 || (p.ActionId == 0x104 && p.Element == SpellRules.Fire);
        }

        // was: fx_explosion_area_damage_b (0x56ed94), includes the caster and all living people.
        void ScrollFireballImpact(MagicProjectile p)
        {
            ScrollExplosionTarget(p, Hero);
            for (int i = Npcs.Count - 1; i >= 0; i--) ScrollExplosionTarget(p, Npcs[i]);
            Particles.FireballImpact(p);
            Play.Sounds.Add(new Soulbringer.Play.SoundRequest { Index = 0x309, X = p.X, Y = p.Y });
        }

        void ScrollExplosionTarget(MagicProjectile p, Fighter target)
        {
            if (!target.Alive()) return;
            double dx = p.X - (int)target.Mover.X, dy = p.Y - (int)target.Mover.Y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance >= 512) return;
            int amount = (int)((512 - Math.Max(0, distance - (p.ExplosionSize > 0 ? p.ExplosionSize : 40) - 256)) * (1.0 / 512) * 100);
            ScrollDamage(p.Owner, target, amount, SpellRules.Fire);
        }
    }
}
