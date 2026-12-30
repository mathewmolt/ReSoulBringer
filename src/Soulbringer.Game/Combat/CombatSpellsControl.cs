// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Scripting;

namespace Soulbringer.Combat
{
    // Spells that hand a person to an ai.dll control sequence: Pax 0x13b (0x406a40 -> 0x5b4b04 -> 0x4f42d8) and
    // Fools Gold 0x11a (0x4076c0 -> 0x5b068c -> 0x5b0f74).
    public partial class CombatSystem
    {
        // Fools Gold's gold pile: a g_fx_pool10k entry at the ground target drawing iobjs.dat model 7 (GoldLg,
        // 0x214274c = model table + 0x134) with 0x56c3a0, timer +0x48 660 (0x47c920), z snapped to the terrain.
        public class FoolsGoldPile
        {
            public float X, Y, Height, Timer = 660;
            public Soulbringer.Interaction.WorldThingMesh Mesh;
        }
        public System.Collections.Generic.List<FoolsGoldPile> FoolsGoldPiles = new System.Collections.Generic.List<FoolsGoldPile>();

        // was: fx_pool10k_spawn_actor_flash (0x5afaa8): a g_fx_pool10k entry with the duration at +0, elapsed +0x48,
        // the object id at +0x40 and the +0x5c step 0x5afb30, which writes GameObj +0xa9 (the brightness offset
        // gfx_calc_actor_shade 0x543acc adds to the actor's cell shade). Secumind's Earth branch (990 ticks).
        public class ActorFlash
        {
            public Fighter Target;
            public float Duration, Elapsed;
        }
        public System.Collections.Generic.List<ActorFlash> ActorFlashes = new System.Collections.Generic.List<ActorFlash>();
        public const float FlashRamp = 64.0f;    // floats 0x36923b4 / 0x36923bc
        public const float FlashSlope = 2.0f;    // floats 0x36923b8 / 0x36923c0

        public ActorFlash SpawnActorFlash(Fighter target, float duration)
        {
            if (target == null || ActorFlashes.Count + MagicProjectiles.Count >= 10000)
                return null;
            ActorFlash a = new ActorFlash { Target = target, Duration = duration };
            ActorFlashes.Add(a);
            return a;
        }

        // was: fx_pool10k_cb5c_actor_flash_ramp_obj_byte_a9 (0x5afb30): elapsed += dt; done (the byte left as it is)
        // once elapsed >= duration; else +0xa9 = trunc(elapsed * 2) below 64, trunc((duration - elapsed) * 2) within
        // 64 of the end, 127 in between. Returns true when done.
        public static bool StepActorFlash(ActorFlash a, float dt)
        {
            a.Elapsed += dt;
            if (!(a.Elapsed < a.Duration))
                return true;
            int v;
            if (a.Elapsed < FlashRamp) v = (int)(a.Elapsed * FlashSlope);
            else if (a.Duration - FlashRamp < a.Elapsed) v = (int)((a.Duration - a.Elapsed) * FlashSlope);
            else v = 0x7f;
            a.Target.ShadeOffset = unchecked((sbyte)(byte)v);
            return false;
        }

        public const string FoolsGoldModel = "GoldLg";
        public const float FoolsGoldRadius = 1500.0f;   // double 0x3692568
        public const float FoolsGoldRingSpeed = 30.0f;  // doubles 0x3692528 / 0x3692530
        public const float FoolsGoldRingHeight = 256.0f;

        public const float PaxHeight = 50.0f;      // float 0x367678c over fx_get_source_and_ground_target's terrain + 100
        public const float PaxReach = 150.0f;      // floats 0x3692a50 / 0x3692a58, strict per axis
        public const float PaxIntensity = 20.0f;   // float 0x3692a5c
        public const float HitFlashTicks = 33.0f;  // float 0x3687998
        public const int HitFlashSound = 0x2fd;

        public static bool ControlSpellSupported(int id)
        {
            return id == 0x13b || id == 0x11a || id == 0x134;
        }

        public bool ReleaseControlForTest(Fighter caster, SpellCast cast) { return ReleaseControlSpell(caster, cast); }

        bool ReleaseControlSpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            if (!ControlSpellSupported(id))
                return false;
            float x = (int)(cast.Target != null ? cast.Target.Mover.X : cast.X);
            float y = (int)(cast.Target != null ? cast.Target.Mover.Y : cast.Y);
            if (id == 0x134)
                SpawnSecumind(caster, x, y);
            else if (id == 0x11a)
                FoolsGold(x, y);
            else
                PaxAt(x, y, MagicGroundAt((int)x, (int)y) + 100 + PaxHeight);
            return true;
        }

        // was: fx_pool10k_spawn_spell_11a_ring_at_target (0x5b068c): the gold pile entry, then the lure, then 32
        // ring strips (angle i * 0.1963287375, velocity (sin, cos) * 30, art 0x209475c = page 91 (241,65) 14x31,
        // +0x2c/+0x44 256, owner the player, no hit; step 0x5b3530: half-width += tan(0.09816436875) * dt * speed,
        // height -= 5 * dt, dead below 1). The strips' z (+8) is never written; the draw 0x52c880 uses the terrain.
        public void FoolsGold(float x, float y)
        {
            if (LavaPools.Count + MagicProjectiles.Count >= 10000)
                return;
            FoolsGoldPile pile = new FoolsGoldPile { X = x, Y = y, Height = (int)MagicGroundAt((int)x, (int)y) };
            pile.Mesh = Play.ModelMesh(FoolsGoldModel, x, y, pile.Height);
            FoolsGoldPiles.Add(pile);
            if (pile.Mesh != null) { Play.SpellMeshes.Add(pile.Mesh); Play.ItemRevision++; }
            FoolsGoldLure(x, y);
            for (int i = 0; i < 32; i++) {
                SpiderEffect ring = new SpiderEffect();
                ring.X = x; ring.Y = y;
                ring.Angle = (float)(i * 0.1963287375);
                ring.Vx = (float)(Math.Sin(i * 0.1963287375) * FoolsGoldRingSpeed);
                ring.Vy = (float)(Math.Cos(i * 0.1963287375) * FoolsGoldRingSpeed);
                ring.Size = FoolsGoldRingHeight; ring.Shrink = 5;
                ring.RingU = 241; ring.RingV = 65; ring.RingWidth = 14; ring.RingHeight = 31;
                SpiderEffects.Add(ring);
            }
        }

        // Object ids of the original's g_obj_table: 0 is the hero, then the NPCs (descending-id scans walk Npcs
        // backwards, then the hero).
        Fighter ObjectAt(int id)
        {
            if (id == 0) return Hero;
            return id - 1 < Npcs.Count && id >= 1 ? Npcs[id - 1] : null;
        }

        // was: spell_11a_apply_to_hostiles_in_radius (0x5b0f74): living persons (descending id) with
        // hypot(dx, dy) < 1500 of the gold, collected first. For each, the archetype gate of spell 0x11a is read
        // from the npc info of g_obj_table[count] -- the NUMBER of persons found, not the person (original bug,
        // kept: every hit uses that one object's archetype; the hero/no info/out of range refuses all). Then not
        // the player, not friendly -> ai +0x2b4: FoolsGoldSequence (walk to the gold, kneel, 90 s).
        public int FoolsGoldLure(float x, float y)
        {
            var hits = new System.Collections.Generic.List<Fighter>();
            for (int k = Npcs.Count - 1; k >= -1; k--) {
                Fighter f = k < 0 ? Hero : Npcs[k];
                if (f == null || !f.Alive()) continue;
                double dx = x - (int)f.Mover.X, dy = y - (int)f.Mover.Y;
                if (Math.Sqrt(dx * dx + dy * dy) < FoolsGoldRadius) hits.Add(f);
            }
            ActionDef def = SpellDef(0x11a);
            Fighter keyed = ObjectAt(hits.Count);   // the bug: g_obj_table[count]
            int lured = 0;
            foreach (Fighter f in hits) {
                if (def == null || keyed == null || keyed.IsHero || !ScrollTargetAllowed(def, keyed)) continue;
                if (f.IsHero || f.Good) continue;
                ScriptWorld w = Play.Script;
                if (w == null) continue;
                w.StartOverride(ScriptWorld.ActorOf(f), FoolsGoldSequence.Build((short)(int)x, (short)(int)y));
                lured++;
            }
            return lured;
        }

        // was: fx_spawn_particle_box_at_ground_target_cdecl_b (0x4076f0): a g_fx_particles box emitter over
        // (dst -/+ 1000) at dst z, scale 0.1 (0x36768bc), timer 165, init 0x4e49c0: about sixteen bursts, each at a
        // random point of the box (0x4f2490), the spark itself removed at once.
        public GroundEmitter SpawnSecumind(Fighter caster, float targetX, float targetY)
        {
            int dx = (int)targetX, dy = (int)targetY;
            if (PoolEmitterCount() >= ParticleSystem.EmitterLimit)
                return null;
            GroundEmitter e = new GroundEmitter { Owner = caster, Spell = 0x134, Rate = 0.1f, Timer = 165,
                X0 = dx - 1000, Y0 = dy - 1000, X1 = dx + 1000, Y1 = dy + 1000, Z = (int)MagicGroundAt(dx, dy) + 100 };
            GroundEmitters.Add(e);
            return e;
        }

        public const float SecumindRadius = 256.0f;     // doubles 0x3686bc8 / c30 / c40 / c60 / c68
        public const float SecumindSeconds = 45.0f;     // 0x42340000 to ai +0x2b0 / +0x2b8 / +0x2bc / +0x334
        public const float SecumindMarkTicks = 990.0f;  // status particle / flash timer (0x44778000, floats 0x3686c1c..)
        public const int SecumindFireDamage = 100;
        public const double SecumindRingAffinity = 1.0 / 6;   // double 0x3686bd0

        // was: fx_pool10k_cb_spell134_random_school_burst_r256_then_remove (0x4e49c0). k = trunc(rand*5/32768);
        // the living persons within hypot 256 (descending id) are collected; each is gated by spell 0x134's
        // archetype mask read from the npc info of g_obj_table[count] (the same count-for-id bug as Fools Gold)
        // and must not be the player. Then by k:
        //   0 Air:    not friendly -> ai +0x2b0 confusion 45 s, sound 0x2ff, daze sparks 0x4e64e0 (timer >= 990)
        //   1 Earth:  not friendly -> ai +0x2b8 (ai 0x1000c3d0: Delay 45 in the priority slot), sound 0x2fd,
        //             fx_pool10k_spawn_actor_flash 990 (the model's brightness ramp, GameObj +0xa9)
        //   2 Spirit: not friendly -> sound 0x2fe, ai +0x2bc flee 45 s, status sparks 0x4e6220 (timer >= 990)
        //   3 Fire:   NO friendly check -> combat_apply_damage_with_burst_effect_at_obj 100 (Fire, 0x480ce8)
        //   4 Water:  not friendly -> ai +0x334 MhrbSequence 45 s, sound 0x2fd, Pax sparks 0x4e6380 (timer >= 990)
        // Finally, when the CASTER's affinity of that school (+0x98 Air, +0x9c Earth, +0x94 Spirit, +0x90 Fire,
        // +0xa0 Water) is at least 1/6: a 32-strip ring at the point in that school's wall art (0x2b9084c,
        // 0x2b90798, 0x2b90a68, 0x2b90900, 0x2b909b4), the Fools Gold ring's motion. Returns k.
        public int SecumindForceSchool = -1;   // tooling (sbtool SB_FX_SCHOOL): >= 0 replaces the roll's result

        public int SecumindBurst(Fighter caster, float x, float y)
        {
            int k = GroundRoll(5);
            if (SecumindForceSchool >= 0 && SecumindForceSchool < 5) k = SecumindForceSchool;
            var hits = new System.Collections.Generic.List<Fighter>();
            for (int n = Npcs.Count - 1; n >= -1; n--) {
                Fighter f = n < 0 ? Hero : Npcs[n];
                if (f == null || !f.Alive()) continue;
                double dx = x - (int)f.Mover.X, dy = y - (int)f.Mover.Y;
                if (Math.Sqrt(dx * dx + dy * dy) < SecumindRadius) hits.Add(f);
            }
            ActionDef def = SpellDef(0x134);
            Fighter keyed = ObjectAt(hits.Count);   // the bug: g_obj_table[count]
            ScriptWorld w = Play.Script;
            foreach (Fighter f in hits) {
                if (def == null || keyed == null || keyed.IsHero || !ScrollTargetAllowed(def, keyed) || f.IsHero) continue;
                if (k != 3 && f.Good) continue;
                switch (k) {
                    case 0:
                        if (w != null) w.StartOverride(ScriptWorld.ActorOf(f), ConfusionSequence.Build(SecumindSeconds, true));
                        Sound(f, DazeSound);
                        Particles.Daze(f, SecumindMarkTicks);
                        break;
                    case 1:
                        // the rebuild's ai +0x2b8 port (Rest in Peace): an idle wait with a deadline
                        IdleWait(f, SecumindSeconds);
                        f.Casting = null; f.Current = null; f.Ranged = null; f.Queue.Clear();
                        Sound(f, HitFlashSound);
                        SpawnActorFlash(f, SecumindMarkTicks);
                        break;
                    case 2:
                        Sound(f, 0x2fe);
                        f.ScrollFearSeconds = Math.Max(f.ScrollFearSeconds, SecumindSeconds);
                        Particles.Spirit(f, SecumindMarkTicks);
                        break;
                    case 3:
                        AreaBurst(f, SpellRules.Fire, SecumindFireDamage, caster);
                        break;
                    default:
                        if (w != null) w.StartOverride(ScriptWorld.ActorOf(f), MhrbSequence.Build(SecumindSeconds));
                        Sound(f, HitFlashSound);
                        Particles.Pax(f, SecumindMarkTicks);
                        break;
                }
            }
            int[] school = { SpellRules.Air, SpellRules.Earth, SpellRules.Spirit, SpellRules.Fire, SpellRules.Water };
            if (caster != null && Resistance(caster, school[k]) >= SecumindRingAffinity)
                for (int i = 0; i < 32; i++) {
                    SpiderEffect ring = new SpiderEffect();
                    ring.X = x; ring.Y = y;
                    ring.Angle = (float)(i * 0.1963287375);
                    ring.Vx = (float)(Math.Sin(i * 0.1963287375) * FoolsGoldRingSpeed);
                    ring.Vy = (float)(Math.Cos(i * 0.1963287375) * FoolsGoldRingSpeed);
                    ring.Size = FoolsGoldRingHeight; ring.Shrink = 5;
                    ParticleDefinition art = ParticleSystem.WallArt[school[k]][0];
                    ring.RingPage = art.Page; ring.RingU = art.U; ring.RingV = art.V;
                    ring.RingWidth = art.Width; ring.RingHeight = art.Height;
                    SpiderEffects.Add(ring);
                }
            return k;
        }

        void TickControlSpells(float dt)
        {
            // fx_update_all_pools (0x4dfc10) steps the entries oldest first, so a newer flash on the same person wins.
            ActorFlashes.RemoveAll(f => StepActorFlash(f, dt));
            for (int i = FoolsGoldPiles.Count - 1; i >= 0; i--) {
                FoolsGoldPile p = FoolsGoldPiles[i];
                // misc_float_timer_tick_expired (0x47c920): done once the timer would go below 0.
                if (p.Timer - dt < 0) {
                    if (p.Mesh != null) { Play.SpellMeshes.Remove(p.Mesh); Play.ItemRevision++; }
                    FoolsGoldPiles.RemoveAt(i);
                } else p.Timer -= dt;
            }
        }

        // was: spell_13b_hit_flash_hostile_at_point (0x5b4b04): the first living person by descending object id
        // with |dx| < 150 and |dy| < 150 and obj_point_in_body_cylinder (0x57ee58: within 50 of the person, z below
        // its terrain + 250). The caster is not excluded. Then: not the player, npc_archetype_allows_spell(0x13b),
        // not friendly -> fx_actor_hit_flash_start(id, 20).
        public Fighter PaxAt(float x, float y, float z)
        {
            Fighter hit = null;
            for (int k = Npcs.Count - 1; k >= 0 && hit == null; k--)
                if (PaxTouches(x, y, z, Npcs[k])) hit = Npcs[k];
            if (hit == null && PaxTouches(x, y, z, Hero)) hit = Hero;
            if (hit == null || hit.IsHero)
                return null;
            ActionDef def = SpellDef(0x13b);
            if (def == null || !ScrollTargetAllowed(def, hit) || hit.Good)
                return null;
            HitFlash(hit, PaxIntensity);
            return hit;
        }

        bool PaxTouches(float x, float y, float z, Fighter body)
        {
            if (body == null || !body.Alive())
                return false;
            int bx = (int)body.Mover.X, by = (int)body.Mover.Y;
            if (Math.Abs(x - bx) >= PaxReach || Math.Abs(y - by) >= PaxReach)
                return false;
            double dx = x - bx, dy = y - by;
            if (dx * dx + dy * dy > 2500.0)
                return false;
            return z < MagicGroundAt(bx, by) + 250;
        }

        // was: fx_actor_hit_flash_start (0x4f42d8): nothing for a friendly NPC; ai interface +0x334 (MhrbSequence,
        // 1.5 * intensity s) in the priority slot, sound 0x2fd, then the 0x4e6380 status sparks (timer intensity * 33,
        // an existing entry raised to that). Also Secumind's Water branch.
        public void HitFlash(Fighter target, float intensity)
        {
            if (target == null || (!target.IsHero && target.Good))
                return;
            ScriptWorld w = Play.Script;
            ScriptActor a = w == null ? null : target.IsHero ? w.Actor("P") : ScriptWorld.ActorOf(target);
            if (a != null && target.Alive())
                w.StartOverride(a, MhrbSequence.Build(intensity * MhrbSequence.DurationScale));
            Sound(target, HitFlashSound);
            Particles.Pax(target, intensity * HitFlashTicks);
        }
    }
}
