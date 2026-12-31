// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        public List<Projectile> Projectiles = new List<Projectile>();
        public ActionDef PendingRanged;

        public bool HeroUseRanged(ActionDef action)
        {
            if (action == null || !RangedActions.Supported(action.Id) || !Hero.Alive() || Hero.Busy())
                return false;
            Item launcher = HeroItemForRanged(action.Item);
            if (launcher == null || (action.Id >= 220 && !RangedActions.Matches(launcher, action.Id)))
                return false;
            if (RangedActions.Count(Play.World.Player, RangedActions.AmmoName(action.Id, action)) == 0)
                return false;
            // Selecting a different item ends the melee stance before the Special clip takes over.
            Play.ArmedAction = null;
            Hero.Queue.Clear();
            HeroComboStop();
            TakeLauncher(launcher);
            if (Hero.Target == null || !Hero.Target.Alive())
            {
                PendingRanged = action;
                return true;
            }
            PendingRanged = null;
            return StartRanged(Hero, action.Id, Hero.Target, 0, 0);
        }

        void TakeLauncher(Item launcher)
        {
            Hero.Weapon = launcher;
            Hero.Set = "norm";
            Hero.Drawn = false;
            Hero.Anim.Stance = "norm";
        }

        Item HeroItemForRanged(string name)
        {
            Inventory inv = Play.World.Player;
            return RangedActions.Find(inv.Equip, name) ?? RangedActions.Find(inv.Backpack, name);
        }

        bool HeroOwns(Item item)
        {
            Inventory inv = Play.World.Player;
            return Owns(inv.Backpack, item) || Owns(inv.Equip, item);
        }

        static bool Owns(IList<Item> slots, Item wanted)
        {
            foreach (Item item in slots)
            {
                if (item == null)
                    continue;
                if (item == wanted || (item.Contents != null && Owns(item.Contents, wanted)))
                    return true;
            }
            return false;
        }

        // Target cursor entry point shared by a person click and a ground click.
        public bool HeroAimRanged(Fighter target, float x, float y)
        {
            ActionDef action = PendingRanged;
            PendingRanged = null;
            if (action == null || !Hero.Alive() || Hero.Busy())
                return false;
            if (target != null && !target.Alive())
                return false;
            return StartRanged(Hero, action.Id, target, x, y);
        }

        ActionDef RangedDef(int id)
        {
            if (Moves.Actions != null)
            {
                foreach (ActionDef action in Moves.Actions.All)
                {
                    if (action.Id == id)
                        return action;
                }
            }
            return null;
        }

        public static string RangedClip(int id, float distance)
        {
            if (id < 220) return "RNMEDK1";
            if (id >= 225 && id < 230) return "MCB_SLN1";
            return distance < 800 ? "MBW_SLN1" : distance < 1300 ? "MBW_SMN3" : "MBW_SHN1";
        }

        // was: gfx_obj_apply_spell_targeted_model (0x4179d0). Recovery/reload stays in the full capture.
        bool StartRanged(Fighter f, int id, Fighter target, float x, float y)
        {
            if (!f.Alive() || f.Busy() || f.Weapon == null || !RangedActions.Supported(id))
                return false;
            ActionDef action = RangedDef(id);
            if (action == null || (id >= 220 && !RangedActions.Matches(f.Weapon, id)))
                return false;
            string ammo = RangedActions.AmmoName(id, action);
            if (AmmoCount(f, ammo) == 0)
                return false;
            ItemDef ammoDef = Play.Items.Find(ammo);
            if (ammoDef == null)
                return false;
            if (target != null)
            {
                x = target.Mover.X;
                y = target.Mover.Y;
            }
            float dx = x - f.Mover.X, dy = y - f.Mover.Y;
            if (dx * dx + dy * dy < 1)
                return false;
            ClipRef clip = Motion.Special(RangedClip(id, (float)Math.Sqrt(dx * dx + dy * dy)));
            int release = id < 220 ? action.Word1C : id < 225 || id >= 230 ? 360 : 200;
            if (clip == null || clip.FrameCount <= release)
                return false;
            RangedAttack attack = new RangedAttack();
            attack.Action = action;
            attack.Ammo = ammoDef;
            attack.Launcher = f.Weapon.Def;
            attack.Target = target;
            attack.X = x;
            attack.Y = y;
            f.Ranged = attack;
            if (f.IsHero)
                Soulbringer.Play.PlayEvents.Emit("ranged", f.Weapon.Def.Name, ammo);   // playtest log: launcher, ammo
            f.Drawn = false;
            f.Set = "norm";
            f.Anim.Stance = "norm";
            f.Current = null;
            f.Drawing = f.Undrawing = f.Reacting = false;
            f.Mover.Heading = PlayerMover.HeadingOf(dx, dy);
            f.WeaponVisible = true;
            f.Anim.RootMotionClip = null;
            f.Anim.ActionRate = 0;
            f.Anim.PlayAction(clip, release, false);
            return true;
        }

        int AmmoCount(Fighter f, string name)
        {
            return f.IsHero ? RangedActions.Count(Play.World.Player, name) : RangedActions.Count(f.Carried, name);
        }

        // An archer's ability row: its launcher comes out of the backpack into the hand and it shoots at its target.
        // The row's item is the first launcher of the ammunition's kind it carries (npc_get_archetype_spell_entry
        // game 0x534280), put in hand by host +0x114 (obj_set_effect_from_inventory_ref 0x53534c); without a launcher
        // or ammunition the row is not eligible (spell_can_cast 0x418f18) and the melee macro goes on.
        // was: ai_task_pick_ability_healing_offensive_defensive (ai 0x1002bfb0), offensive pass
        bool NpcShoot(Fighter f, int id)
        {
            Item launcher = RangedActions.Matches(f.Weapon, id) ? f.Weapon : RangedActions.FindLauncher(f.Carried, id);
            if (launcher == null)
                return false;
            Item had = f.Weapon;
            f.Weapon = launcher;
            if (!StartRanged(f, id, f.Target, 0, 0))
            {
                f.Weapon = had;
                return false;
            }
            f.Queue.Clear();   // a melee move queued for the weapon just put away
            if (had != launcher)
            {
                if (had != null && !f.Carried.Contains(had))
                    f.Stowed = had;   // cinfo's held item is not listed in Carried: kept for TakeMacroWeapon, loot, saves
                f.Anim.Player.StaffWeapon = Moves.StaffLayout(launcher.Def);
                Log.Add(f.Name + " takes " + launcher.Def.Name + " in hand to shoot");
            }
            return true;
        }

        int NpcAmmo(Fighter f)
        {
            int first = RangedActions.First(f.Weapon);
            for (int id = first; first >= 0 && id < first + 5; id++)
            {
                if (RangedActions.Supported(id) && AmmoCount(f, RangedActions.Ammo[id - 220]) > 0)
                    return id;
            }
            return -1;
        }

        // was: spell_cast_from_str (0x417fc0) -> fx_fire_* (0x404b70..0x404ef0) / spell_fire_lobbed_* (0x401c00..0x401c90).
        void ReleaseRanged(Fighter f)
        {
            RangedAttack attack = f.Ranged;
            attack.Released = true; // eligibility failures cannot retry the same event
            // spell_can_cast (0x418f18) at the event: launcher kind and the ammo item, for any caster.
            if (!f.Alive() || f.Weapon == null || f.Weapon.Def != attack.Launcher)
                return;
            if (f.IsHero && !HeroOwns(f.Weapon))
                return;
            if (attack.Target != null)
            {
                if (!attack.Target.Alive())
                    return;
                attack.X = attack.Target.Mover.X;
                attack.Y = attack.Target.Mover.Y;
            }
            if (AmmoCount(f, attack.Ammo.Name) == 0)
                return;
            MissileSpec spec = RangedMissiles.Find(attack.Action.Id);
            if (spec == null)
                return;
            // Arrow handlers request the launch sound before spawning; bomb handlers have none.
            if (attack.Action.Id >= 220)
                Sound(f, 0x286 + (int)((long)Play.Rand.Next() * 9 / 32768));
            Projectile p = new Projectile();
            p.Owner = f;
            p.ActionId = attack.Action.Id;
            p.Spec = spec;
            p.Ammo = attack.Ammo;
            // 0x405d6c: renderer +0x230 = ai 0x10058e90, humanoid cached point 33 (spell-fx.md).
            if (f.Anim != null && f.Anim.Library != null && f.Anim.Library.IsHumanoid)
            {
                Soulbringer.Maths.Vec3 source = SpellSource(f, 33);
                p.X = source.X; p.Y = source.Z; p.Height = source.Y;
            }
            else
            {
                p.X = f.Mover.X; p.Y = f.Mover.Y; p.Height = f.Mover.Z + 150;
            }
            // Person and ground destinations both use terrain +100 (0x405d6c).
            float targetHeight = (int)GroundAt((int)attack.X, (int)attack.Y) + 100;
            bool aimed = p.Aim((int)attack.X, (int)attack.Y, targetHeight, !spec.Lob, spec.Lob ? Play.Rand.Next() : 0);
            bool consumed = f.IsHero ? RangedActions.Consume(Play.World.Player, p.Ammo.Name) : RangedActions.Consume(f.Carried, p.Ammo.Name);
            if (aimed && consumed && Projectiles.Count < 10000)
                Projectiles.Add(p); // original allocation failure still spends the ammunition
            Log.Add(f.Name + " fires " + p.Ammo.Name);
        }

        float GroundAt(float x, float y)
        {
            return Play.Ground != null ? Play.Ground.GroundHeight((int)x, (int)y) : 0;
        }

        // FX pool order (spell-fx.md): integrate (+0x50), hit test (+0x54), aux (+0x5c), then +0x60 on death.
        void TickProjectiles(float seconds)
        {
            float dt = seconds * Projectile.UnitsPerSecond;
            TickObjectEffects(seconds, dt);
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                Projectile p = Projectiles[i];
                if (p.Resting)
                {
                    p.Age += dt;
                    if (p.Age >= Projectile.RestTime)
                        Projectiles.RemoveAt(i);
                    continue;
                }
                MissileSpec spec = p.Spec ?? RangedMissiles.Find(p.ActionId);
                p.Step(dt);
                Fighter hit = null;
                bool dead;
                if (spec.Hit == MissileHit.None)
                    dead = (int)(p.Height - GroundAt(p.X, p.Y)) < 0; // 0x4f8610: no rollback
                else
                {
                    // Descending ids; the hero is the lowest in the rebuild's table.
                    for (int k = Npcs.Count - 1; k >= 0 && hit == null; k--)
                        if (p.Hits(Npcs[k], GroundAt(Npcs[k].Mover.X, Npcs[k].Mover.Y), dt))
                            hit = Npcs[k];
                    if (hit == null && p.Hits(Hero, GroundAt(Hero.Mover.X, Hero.Mover.Y), dt))
                        hit = Hero;
                    if (hit != null)
                        dead = true;
                    else
                    {
                        // 0x47d8c4: terrain (map features included) with a full-step rollback.
                        dead = (int)(p.Height - GroundAt(p.X, p.Y)) < 0;
                        if (dead)
                        {
                            p.X -= dt * p.Vx;
                            p.Y -= dt * p.Vy;
                            p.Height -= dt * p.Vz;
                        }
                    }
                }
                MissileEnd end = spec.End;
                if (hit != null)
                {
                    ProjectileHit(p, spec, hit);
                    if (spec.ClearsEndOnHit)
                        end = MissileEnd.None;
                }
                if (!dead)
                {
                    if (spec.Element >= 0)
                        Particles.ArrowTrail(p, spec.Element, dt);
                    if (p.Age > 4096) // rebuild bound: 0x58 is 0x468f40, a level-crossing bolt never dies
                        Projectiles.RemoveAt(i);
                    continue;
                }
                if (end == MissileEnd.Rest)
                {
                    // 0x570ab0: frozen copy at ground +50, timer 1024 (0x47c920).
                    p.Resting = true;
                    p.Height = GroundAt(p.X, p.Y) + 50;
                    p.Age = 0;
                    continue;
                }
                Projectiles.RemoveAt(i);
                MissileDeath(p, spec, end);
            }
        }

        void ProjectileHit(Projectile p, MissileSpec spec, Fighter target)
        {
            int relative = (int)(p.Height - GroundAt(p.X, p.Y));
            int zone = Projectile.Zone(p.Height, GroundAt(p.X, p.Y), relative >= 60 && relative <= 120 ? Play.Rand.Next() : 0);
            int kind = CombatMath.KindOfPart(zone);
            if (spec.GroundSound)
            {
                // 0x57fa34: 0x300 + trunc(rand*4/32768) at the missile.
                Soulbringer.Play.SoundRequest ground = new Soulbringer.Play.SoundRequest();
                ground.Index = 0x300 + (int)((long)Play.Rand.Next() * 4 / 32768);
                ground.X = (int)p.X; ground.Y = (int)p.Y;
                Play.Sounds.Add(ground);
            }
            else
            {
                // 0x580294's five impact sound sets, mapped to material here (original object-id switch is odd).
                int[] first = { 0x1f8, 0x1fe, 0x202, 0x209, 0x20f };
                int[] count = { 6, 4, 7, 6, 6 };
                int material = Math.Clamp(target.MaterialKind, 0, 4);
                Sound(target, first[material] + (int)((long)Play.Rand.Next() * count[material] / 32768));
            }
            Soulbringer.Maths.Vec3 position = new Soulbringer.Maths.Vec3(p.X, p.Y, p.Height);
            switch (spec.Hit)
            {
                case MissileHit.Elemental:
                    ElementalBurst(target, spec.Element, spec.Nominal, position, p.X, p.Y, p.Owner, new Blow(p.Vx, p.Vy, p.Vz));
                    return;
                case MissileHit.Poison:
                    // 0x41ac00(name, a=2, b=0, 330.0, ..., flag 0): 2 hp per 1000 ms gate for 330 FX units.
                    QueueObjectEffect(target, 2, 330, 0);
                    break;
            }
            int nominal = target.MaterialKind == 0 ? spec.NominalStone : spec.Nominal;
            ApplyProjectileDamage(p, target, kind, nominal, spec.A, spec.B);
        }

        void ApplyProjectileDamage(Projectile p, Fighter target, int kind, int nominal, float a, float b)
        {
            int level, afterSpeed;
            float r0, r1, r2;
            ArmourOf(target, kind, out level, out r0, out r1, out r2);
            int loss = CombatMath.RangedLoss(Play.Rand, nominal, target.Speed, level, r0, r1, r2, a, b, 0, out afterSpeed, BypassArmour);
            if (p.Owner.IsHero)
                WearWeapon(p.Owner.Weapon, Math.Abs(nominal) - Math.Abs(loss));
            if (target.IsHero)
                WearArmour(kind, Math.Abs(afterSpeed) - Math.Abs(loss));
            Log.Add(p.Owner.Name + " " + p.Ammo.Name + " hits " + target.Name + " for " + loss);
            Damage(target, loss, p.Owner, new Soulbringer.Maths.Vec3(p.X, p.Y, p.Height), false, new Blow(p.Vx, p.Vy, p.Vz));
        }

        static readonly int[] RingU = { 231, 237, 213, 225, 219 }; // 0x683ed0 page 91 strips, runtime element order

        // The elemental burst wrappers (0x41b2cc / 0x458c0c / 0x45902c / 0x45923c / 0x458e1c and their
        // at-object twins 0x480ce8 / 0x5b38f8 / 0x45a438 / 0x459c48 / 0x459448): affinity ramp, number,
        // 32 radial terrain strips, then the hp delta. blow: a missile's movement; the at-object twins have none.
        public void ElementalBurst(Fighter target, int element, int amount, Soulbringer.Maths.Vec3 number, float x, float y, Fighter from, Blow blow = null)
        {
            if (!target.Alive())
                return;
            int delta = BypassArmour ? -amount : SpellRules.ElementalDelta(amount, Resistance(target, element), Play.Rand.Next());
            for (int i = 0; i < 32; i++)
            {
                SpiderEffect ring = new SpiderEffect();
                ring.X = x; ring.Y = y; ring.RingU = RingU[element];
                ring.Angle = (float)(i * 0.1963287375);
                ring.Vx = (float)(Math.Sin(ring.Angle) * 50);
                ring.Vy = (float)(Math.Cos(ring.Angle) * 50);
                SpiderEffects.Add(ring);
            }
            Log.Add((from != null ? from.Name : "effect") + " element " + element + " hits " + target.Name + " for " + delta);
            if (delta < 0)
                Damage(target, -delta, from, number, from != null && from.IsHero, blow);
            else
            {
                ShowNumber(target, delta, number, false);
                target.Hp = Math.Min(target.HpMax, target.Hp + delta);
                if (target.IsHero) Play.World.Hp = target.Hp;
            }
        }

        void AreaBurst(Fighter target, int element, int amount, Fighter from)
        {
            ElementalBurst(target, element, amount, NumberPosition(target, 200), (int)target.Mover.X, (int)target.Mover.Y, from);
        }

        // Live objects within the radius, collected before any damage (ids descending: NPCs, then the hero).
        List<Fighter> InBlast(float x, float y, double radius, out List<double> distances)
        {
            List<Fighter> list = new List<Fighter>();
            List<double> found = new List<double>();
            distances = found;
            for (int k = Npcs.Count - 1; k >= 0; k--)
                Add(Npcs[k]);
            Add(Hero);
            return list;
            void Add(Fighter f)
            {
                if (f == null || !f.Alive()) return;
                double h = Hypot((double)x - (int)f.Mover.X, (double)y - (int)f.Mover.Y);
                if (!(h >= radius)) { list.Add(f); found.Add(h); }
            }
        }

        static double Hypot(double a, double b)
        {
            return Math.Sqrt(a * a + b * b);
        }

        // trunc((full - max(h - offset, 0)) * scale * factor + bias), float constants promoted to double.
        public static int BlastDamage(double h, float offset, float full, float scale, float factor, float bias)
        {
            double d = h - offset;
            if (0.0 > d) d = 0;
            return (int)((full - d) * scale * factor + bias);
        }

        void MissileDeath(Projectile p, MissileSpec spec, MissileEnd end)
        {
            List<double> h;
            List<Fighter> victims;
            float ground = GroundAt(p.X, p.Y);
            switch (end)
            {
                case MissileEnd.ExplodeArrow:
                case MissileEnd.ExplodeBolt:
                    ExplosionAt(p.X, p.Y, p.Height, spec.Size, end == MissileEnd.ExplodeBolt, p.Owner);
                    break;
                case MissileEnd.HurtBomb:
                    // 0x5ac570: r500, trunc((500-d)*0.002*80+20), Water wrapper 0x459448, sound per victim.
                    victims = InBlast(p.X, p.Y, 500, out h);
                    for (int k = 0; k < victims.Count; k++)
                    {
                        AreaBurst(victims[k], SpellRules.Water, BlastDamage(h[k], 256, 500, 0.002f, 80, 20), p.Owner);
                        GroundSound(p, 0x308);
                    }
                    GroundSound(p, 0x2d4); // fx_spawn_ground_fire_at_b (0x52a9c8)
                    Particles.Fire(p.X, p.Y, Play.Ground, 2, 40);
                    break;
                case MissileEnd.ExplodeBomb:
                    // 0x5ab000: r1000, trunc((1000-d)*0.001*150+25), Fire wrapper 0x480ce8, 32 debris.
                    victims = InBlast(p.X, p.Y, 1000, out h);
                    for (int k = 0; k < victims.Count; k++)
                    {
                        AreaBurst(victims[k], SpellRules.Fire, BlastDamage(h[k], 256, 1000, 0.001f, 150, 25), p.Owner);
                        GroundSound(p, 0x308);
                    }
                    if (Particles.BombDebris32(p.X, p.Y, (int)ground))
                        Particles.BombFlash(p.X, p.Y, p.Height, Soulbringer.Fx.ParticleSystem.RecoverSpark);
                    break;
                case MissileEnd.SkeletonBomb:
                    // 0x5aab30: r750, only archetypes with +0x3c set (cinfo Ints[7], the undead class of
                    // 0x4ece98), trunc((750-d)*(1/750)*200+50), Spirit wrapper 0x5b38f8. No summoning.
                    victims = InBlast(p.X, p.Y, 750, out h);
                    for (int k = 0; k < victims.Count; k++)
                    {
                        Fighter v = victims[k];
                        if (v.Profile == null || v.Profile.Ints[7] == 0)
                            continue;
                        Particles.AddRelease(v, 8, 5, 0.5f, 100, Soulbringer.Fx.ParticleSystem.ReadSpark);
                        AreaBurst(v, SpellRules.Spirit, BlastDamage(h[k], 256, 750, 0.0013333333190530539f, 200, 50), p.Owner);
                        GroundSound(p, 0x308);
                    }
                    Particles.BombFlash(p.X, p.Y, p.Height, Soulbringer.Fx.ParticleSystem.ReadSpark);
                    break;
                case MissileEnd.PoisonBomb:
                    // 0x5ac150: r500, every live object (thrower included) gets a=10, kind 1 (5000 ms gate),
                    // timer trunc(rand*50/32768)*33 + 363. No direct damage and no sound.
                    victims = InBlast(p.X, p.Y, 500, out h);
                    foreach (Fighter v in victims)
                    {
                        QueueObjectEffect(v, 10, (int)((long)Play.Rand.Next() * 50 / 32768) * 33 + 363, 1);
                        Particles.AddRelease(v, 8, 5, 0.5f, 100, Soulbringer.Fx.ParticleSystem.CauteriseSpark);
                        Particles.AddRelease(v, 8, 5, 0.5f, 100, Soulbringer.Fx.ParticleSystem.ManaSpark);
                    }
                    Particles.BombFlash(p.X, p.Y, p.Height, Soulbringer.Fx.ParticleSystem.HealSpark);
                    break;
            }
        }

        // 0x56f3a4 / 0x4806d4: r512, d = h - size - 256, (512-d)/512 * 25 or 50, Fire wrapper 0x480ce8; 16 debris
        // and the sound 0x308 / 0x309 at the missile. size = the missile's +0x44.
        // was: fx_explosion_area_damage_c (0x56f3a4) / its bolt twin (0x4806d4)
        void ExplosionAt(float x, float y, float height, float size, bool bolt, Fighter owner)
        {
            List<double> h;
            List<Fighter> victims = InBlast(x, y, 512, out h);
            for (int k = 0; k < victims.Count; k++)
            {
                double d = h[k] - size - 256;
                if (0.0 > d) d = 0;
                AreaBurst(victims[k], SpellRules.Fire, (int)((512 - d) * 0.001953125 * (bolt ? 50 : 25)), owner);
            }
            Particles.ExplosionDebris(bolt ? Soulbringer.Fx.ParticleSystem.BoltDebris : Soulbringer.Fx.ParticleSystem.ArrowDebris,
                x, y, height, bolt ? 15 : 10);
            SoundAt(x, y, bolt ? 0x309 : 0x308);
        }

        void GroundSound(Projectile p, int index)
        {
            SoundAt(p.X, p.Y, index);
        }

        void SoundAt(float x, float y, int index)
        {
            Soulbringer.Play.SoundRequest sound = new Soulbringer.Play.SoundRequest();
            sound.Index = index;
            sound.X = (int)x;
            sound.Y = (int)y;
            Play.Sounds.Add(sound);
        }
    }
}
