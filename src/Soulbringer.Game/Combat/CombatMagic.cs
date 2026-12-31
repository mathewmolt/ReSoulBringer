// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Animation;
using Soulbringer.Formats.Items;
using Soulbringer.Items;
using Soulbringer.Magic;
using Soulbringer.Progress;

namespace Soulbringer.Combat
{
    public partial class CombatSystem
    {
        public System.Collections.Generic.List<SpiderEffect> SpiderEffects = new System.Collections.Generic.List<SpiderEffect>();
        public Soulbringer.Fx.ParticleSystem Particles = new Soulbringer.Fx.ParticleSystem();
        // The ai clock the ability chooser reads (ai 0x1002bfb0: NOW = [ai 0x10085524]+0x10, advanced by the ai world
        // tick's dt, ai 0x10002da0), which is game time: sys_update_frame_timing (0x589de0) hands ai.dll 1.5 x the
        // frame seconds (docs/mechanics/movement.md). A cinfo reuse delay (Lilith's 35) is in these units.
        double magicClock;
        public ActionDef PendingSpell;
        public bool OriginalLivingRecollection; // OB-014 off: Death's Recollection may be cast on a living person
        public System.Collections.Generic.List<MagicProjectile> MagicProjectiles = new System.Collections.Generic.List<MagicProjectile>();

        // was: spell_can_cast (0x418f18). Learning gates the player's HUD as well as direct use.
        public bool CanCast(Fighter caster, ActionDef action)
        {
            // an item special casting its spell (ItemSpecials): spell_can_cast's item gate only
            if (action != null && action.SpecialId != 0)
                return caster != null && caster.IsHero && caster.Alive() && Play.World.Hp > 0 && action.Item != null
                    && Play.World.Player.Count(action.Item) > 0 && Play.World.Mana >= (ushort)action.Cost;
            // scrolls and flutes (item actions of kind 2): a living caster carrying the item
            if (caster != null && caster.IsHero && action != null && (ScrollUse.Supported(action.Id) || FluteUse.Supported(action.Id)))
                return caster.Alive() && Play.World.Hp > 0 && action.Item != null && Play.World.Player.Count(action.Item) > 0;
            // wands: the template has max charges (record +1), so a carried copy with charges left
            // (spell_item_requirement_met 0x4194b8); no mana, no attribute gate
            if (caster != null && caster.IsHero && action != null && WandUse.Supported(action.Id))
                return caster.Alive() && Play.World.Hp > 0 && WandUse.HasCharged(Play.World.Player, action.Item);
            // DoAction's script-only spells (330..332, CombatScriptSpells) are castable by any living person.
            if (caster == null || !caster.Alive() || !SpellRules.IsSpell(action) ||
                !(SpellRules.Supported(action.Id) || ScriptSpellSupported(action.Id)))
                return false;
            if (!caster.IsHero)
                return true;
            if (action.Group28 == null || !Play.World.Flags.Has("f_ATTUNED_" + action.Group28.ToUpperInvariant()))
                return false;
            return Play.World.Mana >= (ushort)action.Cost &&
                Play.World.Player.Stats.Effective(HeroStats.Magic, Play.World.Player) >= (ushort)action.Word20;
        }

        public bool HeroUseSpell(ActionDef action)
        {
            if (action != null && Soulbringer.Magic.ItemSpecials.Supported(action.Id))
                action = Soulbringer.Magic.ItemSpecials.AsSpell(action);   // a weapon's own special
            if (!CanCast(Hero, action) || Hero.Busy())
                return false;
            PendingSpell = null;
            Play.ArmedAction = null;
            Hero.Queue.Clear();
            HeroComboStop();
            if (action.TargetMode == 0)
                return StartSpell(Hero, action, Hero, 0, 0);
            if (Hero.Target != null && Hero.Target.Alive() && RecollectionTargetAllowed(action, Hero.Target))
                return StartSpell(Hero, action, action.TargetMode == 1 || action.TargetMode == 7 ? Hero : Hero.Target, 0, 0);
            PendingSpell = action; // OB-014: a living selected target leaves Death's Recollection armed on the cursor
            return true;
        }

        // was: spell_pending_action_on_object (0x417354). Invalid targets leave the cursor armed.
        public bool HeroAimSpell(Fighter target, float x, float y)
        {
            ActionDef action = PendingSpell;
            if (action == null || (action.TargetMode < 7 && target == null))
                return false;
            if (IsItemCast(action.Id) && target != null && !ScrollTargetAllowed(action, target))
                return false;
            // 0x417354: a cursor-aimed mode 7/8/9 person click becomes a ground snapshot.
            // An already selected person in 0x4168cc retains the object argument (-1 sentinel).
            if (IsItemCast(action.Id) && action.TargetMode >= 7 && target != null) {
                x = target.Mover.X; y = target.Mover.Y; target = null;
            }
            if (heroComboAims && action.TargetMode >= 7)
                return ComboTakesPoint(target, x, y);
            if (!StartSpell(Hero, action, target, x, y))
                return false;
            PendingSpell = null;
            if (HeroComboOn)
                HeroDropOrders();   // a clicked cast is an order of its own (0x417354 -> 0x4175cc) and replaces the combo
            return true;
        }

        // The waiting spell can be clicked onto the hero. Not Death's Recollection: OB-014 refuses it there, so the own
        // figure must not stand in the way of the body to be questioned.
        public bool HeroTakesPendingSpell()
        {
            return PendingSpell != null && Hero.Alive() && RecollectionTargetAllowed(PendingSpell, Hero);
        }

        // OB-014: a living person (other than OB-004's Elsbeth body) is not a Death's Recollection target.
        bool RecollectionTargetAllowed(ActionDef action, Fighter target)
        {
            return action == null || action.Id != 0x12d ||
                Soulbringer.World.OriginalBugFixes.RecollectionTargetAllowed(OriginalLivingRecollection, target);
        }

        // was: gfx_obj_apply_spell_model (0x417810). No synthetic animation or fallback wind-up.
        public bool StartSpell(Fighter caster, ActionDef action, Fighter target, float x, float y)
        {
            if (!CanCast(caster, action) || caster.Busy() || (target != null && !target.Alive() && action.Id != 0x12d) || (target == null && action.TargetMode < 7))
                return false;
            if (!RecollectionTargetAllowed(action, target))
                return false; // OB-014: refused like any invalid target; the armed cursor stays (0x417354)
            if (caster.IsHero && action.SpecialId != 0 && PreparesCastRow(action, null))
            {
                if (HeroComboOn)
                    caster.Queue.Clear();
                HeroComboStop();   // a clicked special is an order of its own; a combo's row comes here prepared
                heroSpecial = new SpellCast { Action = action, Target = target, X = x, Y = y };
                return true;
            }
            ClipRef clip = Motion.Special(action.Anim);
            if (clip == null || action.Word1C < 0 || action.Word1C >= clip.FrameCount)
                return false;
            SpellCast cast = new SpellCast();
            cast.Action = action;
            cast.Target = action.TargetMode >= 7 && !IsItemCast(action.Id) ? null : target;
            if (WandUse.Supported(action.Id) && caster.IsHero)
                cast.InHand = WandUse.FindFirst(Play.World.Player, action.Item);   // 0x4180c0 -> 0x41bbec at B_
            cast.X = target != null ? target.Mover.X : x;
            cast.Y = target != null ? target.Mover.Y : y;
            if (target != caster)
                caster.Mover.Heading = Soulbringer.Actors.PlayerMover.HeadingOf(cast.X - caster.Mover.X, cast.Y - caster.Mover.Y);
            PlaySpellModel(caster, cast, clip);
            return true;
        }

        // The caster's Special clip with its B_ (frame 0), S_ (the action's +0x1c frame, ReleaseSpell) and E_ markers.
        // B_ is spell_play_cast_effects_from_str (0x4180c0): the begin sound and the school's hand particles.
        // was: gfx_obj_apply_spell_special_model (0x417810)
        void PlaySpellModel(Fighter caster, SpellCast cast, ClipRef clip)
        {
            caster.Casting = cast;
            caster.Current = null;
            caster.Drawing = caster.Undrawing = caster.Reacting = false;
            caster.Anim.RootMotionClip = null;
            // game:0x613ff0 copies cinfo +0xa8 to Speed; ai:0x10053f00 scales capture playback.
            caster.Anim.ActionRate = !caster.IsHero && caster.Profile != null ?
                Soulbringer.Formats.Character.GaitMeasure.Rate(caster.Profile.Skills[2], 1) : 0;
            caster.Anim.PlayAction(clip, cast.Action.Word1C, false);
            SpellSound(caster, ItemSpecials.SoundId(cast.Action), true);
            if (cast.Action.SpecialId >= ItemSpecials.BlueChain)
                StartTrail(caster);   // 0x4180c0: ids above 0x199, so the chains swing their ball once before the throw
            TakeInHand(caster, cast);
            Particles.BeginCast(caster, cast);
        }

        // The cast whose item the hero holds in the second render slot (GameObj +0x17c, ScriptActor.LeftHand).
        SpellCast heldCast;

        // B_ of an item action (kind-2 record, bit 0x02 of +0: ids 0..0x51, the flute, scrolls, wands): the first
        // carried copy of the action's template goes to +0x17c and render slot 1 is enabled, so the hero holds it
        // on points 32..34 while the Special clip plays (the slot SetObjInLeftHand uses). The rebuild keeps the hero's
        // only; an NPC's search would be its own inventory.
        // was: spell_play_cast_effects_from_str (0x4180c0) -> obj_find_item_and_enable_render_slot (0x41bbec)
        void TakeInHand(Fighter caster, SpellCast cast)
        {
            ActionDef action = cast.Action;
            if (!caster.IsHero || action.Id >= ActionsDat.ItemActionLimit || action.Item == null)
                return;
            if (cast.InHand == null)
                cast.InHand = WandUse.FindFirst(Play.World.Player, action.Item);
            if (Play.Script == null)
                return;
            Play.Script.Actor("P").LeftHand = cast.InHand;   // the hero's script side, made on first use
            heldCast = cast;
        }

        // E_ at frame 4000 never comes during the clip: the motion's end flushes it (ai_actor_reset_and_notify_child
        // ai 0x100541a0) and spell_set_current_from_str (0x418060) clears the slot, at the clip's end or when it is
        // cut short. Detaching the held item (a scroll used up at S_) clears it too (inv_actor_detach_item 0x48a9e8).
        // was: obj_clear_last_render_slot (0x41bb44)
        void SyncHeldItem()
        {
            if (heldCast == null)
                return;
            bool carried = heldCast.InHand != null && Holds(Play.World.Player.Backpack, heldCast.InHand);
            if (Hero.Casting == heldCast && carried)
                return;
            if (Play.Script != null && Play.Script.Hero != null)
                Play.Script.Hero.LeftHand = null;
            heldCast = null;
        }

        // `item` itself in a slot or inside a carried container.
        static bool Holds(System.Collections.Generic.IList<Item> slots, Item item)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Item s = slots[i];
                if (s == null)
                    continue;
                if (s == item || (s.Contents != null && Holds(s.Contents, item)))
                    return true;
            }
            return false;
        }

        // was: spell_cast_from_str (0x417fc0). Payment occurs exactly once at S_, never on selection.
        void ReleaseSpell(Fighter caster)
        {
            SpellCast cast = caster.Casting;
            cast.Released = true;
            if (!CanCast(caster, cast.Action))
                return;
            ActionDef action = cast.Action;
            if (ScrollUse.Supported(action.Id)) { ReleaseScroll(caster, cast); return; }
            if (WandUse.Supported(action.Id)) { ReleaseWand(caster, cast); return; }
            if (FluteUse.Supported(action.Id)) { ReleaseFlute(cast); return; }
            if (caster.IsHero)
            {
                Play.World.Mana -= (ushort)action.Cost;
                SpellRules.Award(Play.World.ElementShares, action.Flags & 31, (ushort)action.Cost);
            }
            if (caster.IsHero)
                Soulbringer.Play.PlayEvents.Emit("spell", action.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), action.Group28);
            if (!caster.IsHero && Hero != null && Hero.Alive())
                Soulbringer.Play.PlayEvents.Emit("npc_spell", action.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), caster.Name);
            SpellSound(caster, ItemSpecials.SoundId(action), false);
            if (ReleaseSharedSpell(caster, cast))
                return;
            if (action.Id == 0x113 || action.Id == 0x104)
            {
                ReleaseProjectileSpell(caster, cast);
                return;
            }
            if (action.Id == 0x122 || action.Id == 0x10b)
            {
                LaunchSpellProjectile(caster, cast);
                return;
            }
            Fighter target = cast.Target;
            if (target == null || (!target.Alive() && action.Id != 0x12d))
                return; // the original does not refund a paid spell that has no effect
            if (action.Id == 0x12d)
            {
                Particles.Recollect(caster, target);
                if (caster.IsHero)
                    Soulbringer.Play.PlayEvents.Emit("recollection", target.Name, target.Hp <= 0 ? "dead" : "living");
                if ((target.Hp <= 0 || Soulbringer.World.OriginalBugFixes.LivingRecollection(target.Name, target.Profile)) &&
                    target.Profile != null && Play.Script != null)
                {
                    string reaction = target.Profile != null ? target.Profile.DeadReaction : null;
                    if (reaction == null)
                        reaction = target.Profile != null && target.Profile.Ints[7] != 0 ? "DR_UNDEAD_FAIL" : "DR_GENERIC_FAIL";
                    Play.Script.Engine.Messages.Post("i_" + reaction);
                }
                return;
            }
            Particles.Release(action.Id, caster, target);
            if (SpellModifiers.Supported(action.Id))
            {
                if (!target.IsHero && target.SpellModifiers.Count == 0)
                {
                    target.SpellBaseStrength = target.Strength;
                    target.SpellBaseSpeed = target.Speed;
                }
                SpellModifiers.Apply(target.IsHero ? Play.World.Player.Stats.Modifiers : target.SpellModifiers, target.Name, action.Id);
                return;
            }
            int heal = action.Id == 0x140 ? 25 : action.Id == 0x142 ? 120 : action.Id == 0x143 ? 250 : target.HpMax / 4;
            ShowNumber(target, Math.Min(heal, target.HpMax - target.Hp), NumberPosition(target, 250), true);
            target.Hp = Math.Min(target.HpMax, target.Hp + heal);
            if (target.IsHero)
                Play.World.Hp = target.Hp;
            Log.Add(caster.Name + " casts " + action.Id + " on " + target.Name);
        }

        float MagicGroundAt(float x, float y)
        {
            return Play.Ground != null ? Play.Ground.GroundHeight(x, y) : 0;
        }

        void LaunchSpellProjectile(Fighter caster, SpellCast cast)
        {
            MagicProjectile p = new MagicProjectile();
            p.Owner = caster;
            p.ActionId = cast.Action.Id;
            Soulbringer.Maths.Vec3 source = SpellSource(caster, 33);
            p.X = source.X;
            p.Y = source.Z;
            p.Height = source.Y;
            float x = cast.Target != null ? cast.Target.Mover.X : cast.X;
            float y = cast.Target != null ? cast.Target.Mover.Y : cast.Y;
            float height = MagicGroundAt(x, y) + 100;
            if (p.ActionId == 0x10b)
            {
                if (!p.AimLob(x, y, height, Play.Rand.Next())) return;
            }
            else if (!p.Aim(x, y, height))
                return;
            if (MagicProjectiles.Count < 10000)
                MagicProjectiles.Add(p);
        }

        void TickMagic(float seconds)
        {
            magicClock += seconds * Soulbringer.Play.PlaySession.GameTimeScale;
            TickSpellSounds(seconds);
            float dt = seconds * MagicProjectile.UnitsPerSecond;
            ScriptFxContext();
            Particles.Update(dt, Play.Ground);
            TickScriptFx(dt);
            TickScrollEffects(dt);
            TickSpellEmitters(dt);
            TickAreaSpells(dt); TickGlyphSpells(dt); TickWeatherSpells(dt); TickUtilitySpells(dt); TickGroundSpells(dt); TickControlSpells(dt); TickSwarmSpells(dt);
            for (int i = SpiderEffects.Count - 1; i >= 0; i--)
                if (SpiderEffects[i].Step(dt)) SpiderEffects.RemoveAt(i);
            TickKrakenMissiles(dt);
            TickThrownChains(dt);
            SpellModifiers.Tick(Play.World.Player.Stats.Modifiers, dt);
            foreach (Fighter f in Npcs)
            {
                if (f.SpellModifiers.Count == 0)
                    continue;
                SpellModifiers.Tick(f.SpellModifiers, dt);
                ApplyModifierStats(f);
            }
            for (int i = MagicProjectiles.Count - 1; i >= 0; i--)
            {
                MagicProjectile p = MagicProjectiles[i];
                if (p.Resting)
                {
                    p.Age += dt;
                    if (p.Age >= 1000) MagicProjectiles.RemoveAt(i);
                    continue;
                }
                float x = p.X, y = p.Y;
                p.Step(dt);
                Particles.Trail(p, dt);
                float t, nx, ny;
                bool wall = Play.Collision != null && Play.Collision.Sweep(x, y, 0.1f, p.X - x, p.Y - y, out t, out nx, out ny);
                Fighter hit = null;
                if (!wall && p.ActionId == 0x121)
                    hit = ScrollFireballHit(p, dt);
                else if (!wall && p.ActionId != 0x10b)
                {
                    for (int k = Npcs.Count - 1; k >= 0; k--)
                    {
                        Fighter body = Npcs[k];
                        if (p.Hits(body, MagicGroundAt(body.Mover.X, body.Mover.Y), dt))
                        {
                            if (BurnsOnHit(p)) MarkBurnt(body);
                            hit = body;
                            break;
                        }
                    }
                    if (hit == null && p.Hits(Hero, MagicGroundAt(Hero.Mover.X, Hero.Mover.Y), dt))
                        hit = Hero;
                    // Archetype-gated callbacks fall back to the ground test for a refused body.
                    if (hit != null && !BoltAccepts(p, hit))
                        hit = null;
                }
                bool groundHit = wall || p.Height < MagicGroundAt(p.X, p.Y);
                if (groundHit || hit != null || p.Age > p.Lifetime)
                {
                    if (p.ActionId == 0x10b && p.Age <= 4096)
                    {
                        p.Resting = true;
                        p.LightHeight = p.Height;
                        Particles.FlareFountain(p.X, p.Y, p.Height); // 0x5b6640 at the death position
                        p.Height = MagicGroundAt(p.X, p.Y) + 10;
                        p.Age = 0;
                        continue;
                    }
                    if (p.NaturalDamage > 0 && p.Age <= 4096)
                    {
                        SpiderEffect splat = new SpiderEffect();
                        splat.Decal = true; splat.X = p.X; splat.Y = p.Y; splat.Damage = p.NaturalDamage;
                        SpiderEffect.Art(p.NaturalDamage, out int page, out int u, out int v, out int w, out int h, out float size);
                        splat.Size = size * 1.5f;
                        SpiderEffects.Add(splat);
                    }
                    if (p.ActionId == 0x121 && (groundHit || hit != null))
                    {
                        ScrollFireballImpact(p);
                        MagicProjectiles.RemoveAt(i);
                        continue;
                    }
                    if (groundHit || hit != null) Particles.Impact(p);
                    if (IsBoltSpell(p.ActionId))
                    {
                        if (hit != null) BoltHit(p, hit);
                        // Boulder's +0x60 (0x4e9ae0) also runs after a body hit.
                        if (p.ActionId == 0x11e) Particles.BoulderSplit(p.X, p.Y, p.Vx, p.Vy, p.Vz, p.Magnitude, Play.Ground);
                        MagicProjectiles.RemoveAt(i);
                        continue;
                    }
                    if (hit != null) SpellProjectileHit(p, hit);
                    else if (p.ActionId != 0x113 && p.NaturalDamage == 0 && (p.ActionId != 0x104 || groundHit)) ProjectileSound(p);
                    MagicProjectiles.RemoveAt(i);
                }
            }
        }

        // Effective affinity copies the base wheel then adds the equipped elemental bonuses (0x689790).
        float Resistance(Fighter target, int element)
        {
            // cinfo.dat lists earth, air, fire, water, spirit (the five Gdemon_Warlock_* rows; the original's saved
            // persons hold them at +0x9c, +0x98, +0x90, +0xa0, +0x94). Indexed by Air, Earth, Spirit, Water, Fire.
            int[] profileIndex = { 1, 0, 4, 3, 2 };
            float modifierBonus = 0;
            var modifiers = target.IsHero ? Play.World.Player.Stats.Modifiers : target.SpellModifiers;
            int[] modifierIndex = { 2, 3, 1, 4, 0 };
            foreach (StatModifier modifier in modifiers)
                modifierBonus += BitConverter.ToSingle(modifier.Raw, 0x24 + modifierIndex[element] * 4);
            if (!target.IsHero)
                return (target.Profile != null ? target.Profile.Elements[profileIndex[element]] : 0.2f) + modifierBonus;
            Armour armour = Armour.Compute(Play.World.Player);
            float value = Play.World.ElementShares[element] + modifierBonus;
            if (element == SpellRules.Fire) value += armour.Bonus90[0];
            if (element == SpellRules.Spirit) value += armour.Bonus90[1];
            if (element == SpellRules.Air) value += armour.Bonus90[2];
            if (element == SpellRules.Water) value += armour.BonusA0;
            return value;
        }

        void SpellProjectileHit(MagicProjectile p, Fighter target)
        {
            if (p.NaturalDamage > 0)
            {
                for (int i = 0; i < 32; i++)
                {
                    SpiderEffect ring = new SpiderEffect();
                    ring.X = target.Mover.X; ring.Y = target.Mover.Y;
                    ring.Angle = (float)(i * 0.1963287375);
                    ring.Vx = (float)(Math.Sin(i * 0.1963287375) * 50);
                    ring.Vy = (float)(Math.Cos(i * 0.1963287375) * 50);
                    SpiderEffects.Add(ring);
                }
            }
            int amount = p.NaturalDamage > 0 ? p.NaturalDamage : p.ActionId == 0x113 ? 15 : p.ActionId == 0x104 ? p.Damage : 25;
            int element = p.NaturalDamage > 0 ? SpellRules.Water : p.ActionId == 0x113 ? SpellRules.Spirit : p.ActionId == 0x104 ? p.Element : SpellRules.Fire; // game 0x459448: obj +0xa0
            if (p.ActionId == 0x113 || p.ActionId == 0x104)
            {
                // game:0x458c0c and the elemental wrappers: 32 original terrain-following strips.
                int[] u = { 231, 237, 213, 225, 219 };
                for (int i = 0; i < 32; i++)
                {
                    SpiderEffect ring = new SpiderEffect();
                    ring.X = p.X; ring.Y = p.Y; ring.RingU = u[element];
                    ring.Angle = (float)(i * 0.1963287375);
                    ring.Vx = (float)(Math.Sin(ring.Angle) * 50);
                    ring.Vy = (float)(Math.Cos(ring.Angle) * 50);
                    SpiderEffects.Add(ring);
                }
            }
            int delta = BypassArmour ? -amount : SpellRules.ElementalDelta(amount, Resistance(target, element), Play.Rand.Next());
            // Spider callbacks 0x5a90d0 / 0x5a8d30 / 0x5a8f00 use the at-object Water wrapper
            // (0x459448); spell missiles use their explicit impact point (e.g. 0x5bacb0).
            Soulbringer.Maths.Vec3 position = p.NaturalDamage > 0 ? NumberPosition(target, 200) :
                new Soulbringer.Maths.Vec3(p.X, p.Y, p.Height);
            if (delta < 0)
                Damage(target, -delta, p.Owner, position, false, p.NaturalDamage > 0 ? null : new Blow(p.Vx, p.Vy, p.Vz));
            else
            {
                ShowNumber(target, delta, position, false);
                target.Hp = Math.Min(target.HpMax, target.Hp + delta);
                if (target.IsHero) Play.World.Hp = target.Hp;
            }
            if (p.NaturalDamage == 0) ProjectileSound(p);
        }

        void ProjectileSound(MagicProjectile p)
        {
            Soulbringer.Play.SoundRequest sound = new Soulbringer.Play.SoundRequest();
            sound.Index = p.ActionId == 0x113 || p.ActionId == 0x110 || p.ActionId == 0x117 ? 0x304 + (int)((long)Play.Rand.Next() * 4 / 32768) : 0x308;
            sound.X = (int)p.X; sound.Y = (int)p.Y;
            Play.Sounds.Add(sound);
        }

        ActionDef SpellDef(int id)
        {
            if (Play.Items == null)
                return null;
            foreach (ActionDef action in Play.Items.Actions.All)
                if (action.Id == id) return action;
            return null;
        }

        // The last cinfo token is a script condition, checked by host +0x170 (game:0x533d20),
        // separate from the optional item resource (game:0x534280, +0x114/+0x118).
        bool AbilityCondition(string condition)
        {
            if (condition == null)
                return true;
            if (Play.Script == null)
                return false;
            string error;
            var words = new System.Collections.Generic.List<string>();
            words.Add(condition);
            Soulbringer.Scripting.ScriptExpr expr = Soulbringer.Scripting.ScriptExpr.Parse(words, 0, out error);
            return expr != null && error == null && expr.Eval(Play.Script.Engine);
        }

        // was: ai ability selection (ai:0x1002bfb0).
        bool NpcSpell(Fighter caster, float distance)
        {
            if (caster.Profile == null || caster.Busy())
                return false;
            string[] passes = { "Healing", "Offensive", "Defensive" };
            for (int pass = 0; pass < passes.Length; pass++)
            {
                if (pass == 0 && caster.Hp >= 0.6 * caster.HpMax)
                    continue;
                // game:0x644650 prepends cinfo entries; game:0x534280 enumerates that list.
                for (int i = Math.Min(caster.Profile.Abilities.Count, caster.AbilityNext.Length) - 1; i >= 0; i--)
                {
                    Soulbringer.Formats.Text.CharacterAbility ability = caster.Profile.Abilities[i];
                    if (!string.Equals(ability.Kind, passes[pass], StringComparison.OrdinalIgnoreCase) || !AbilityCondition(ability.Condition) ||
                        magicClock < caster.AbilityNext[i] || distance < ability.Near || distance > ability.Far)
                        continue;
                    if (ability.Id >= 220 && RangedActions.IsRanged(ability.Id))
                    {
                        // an archer's row (220 arrow, 225 bolt, 227 ap_bolt): the same list, range and delay as a spell
                        if (pass != 1 || !NpcShoot(caster, ability.Id))
                            continue;
                        caster.AbilityNext[i] = magicClock + ability.Delay;
                        return true;
                    }
                    ActionDef action = SpellDef(ability.Id);
                    if (action == null || !SpellRules.Supported(action.Id))
                        continue;
                    Fighter target = pass == 1 ? caster.Target : caster;
                    if (StartSpell(caster, action, target, 0, 0))
                    {
                        caster.AbilityNext[i] = magicClock + ability.Delay;
                        return true;
                    }
                }
            }
            return false;
        }
        // A person's strength / speed / combat: the base it had before its first modifier plus every record's adds.
        // was: obj_stat_modifiers_tick_and_apply (0x46aa80) / obj_recompute_stats_with_modifiers (0x46ab60)
        static void ApplyModifierStats(Fighter f)
        {
            int strength = f.SpellBaseStrength;
            int speed = f.SpellBaseSpeed;
            foreach (StatModifier modifier in f.SpellModifiers)
            {
                strength += modifier.Attr(0);
                speed += modifier.Attr(1);
            }
            f.Strength = Math.Max(0, strength);
            f.Speed = Math.Max(0, speed);
            if (f.Profile == null)
                return;
            int combat = f.Profile.Skills[1];
            foreach (StatModifier modifier in f.SpellModifiers)
                combat += modifier.Attr(3);
            f.Combat = Math.Max(0, combat);
        }

        // A loaded save's modifier records of persons other than the hero (MISCSTART 0x35559a4, owner name at +0): each
        // goes back on the person of that name on this level (stricmp, as the tick 0x46aa80 matches). The names are the
        // saved ones: save_read_game_file 0x598190 renames the list to "P" in level_load_cam_invis_models 0x598bf0
        // *before* save_load_world_sections 0x5998a0 reads MISCSTART, so the rename only hits the game being left. A
        // record whose owner is not here is left out: the original's obj_stat_modifiers_tick_and_apply 0x46aa80 (every
        // frame, from game_run_frame 0x5edbd4) removes a record whose name matches no object, on the first frame after
        // the load, so no save made after that frame has it.
        public void ImportNpcModifiers(System.Collections.Generic.List<StatModifier> records)
        {
            if (records == null)
                return;
            foreach (StatModifier mod in records)
            {
                Fighter f = Find(mod.Name);
                if (f == null || f.IsHero)
                    continue;
                if (f.SpellModifiers.Count == 0)
                {
                    f.SpellBaseStrength = f.Strength;
                    f.SpellBaseSpeed = f.Speed;
                }
                f.SpellModifiers.Add(mod);
                ApplyModifierStats(f);
            }
        }

        // The current level's persons' modifier records, for the save (WorldState.NpcModifiers).
        public System.Collections.Generic.List<StatModifier> ExportNpcModifiers()
        {
            System.Collections.Generic.List<StatModifier> list = new System.Collections.Generic.List<StatModifier>();
            foreach (Fighter f in Npcs)
                list.AddRange(f.SpellModifiers);
            return list;
        }

        // Leaving a level drops every modifier record not named "P" (level_unload_objects_to_limbo 0x58eec0 compacts
        // 0x35559a4 the way it does the object-effect queue): the persons left behind lose their buffs and curses.
        public void DropNpcModifiers()
        {
            foreach (Fighter f in Npcs)
            {
                if (f.SpellModifiers.Count == 0)
                    continue;
                f.SpellModifiers.Clear();
                ApplyModifierStats(f);
            }
        }
    }
}
