// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    // Area and wall spells from the shipped handler table 0x68f430.
    public partial class CombatSystem
    {
        // One g_fx_pool10k wall entry of 0x5ac95c / 0x5aeabc / 0x5acf3c: an upright segment (update 0x5af300)
        // or the roof quad joining two segments (0x5af290). Each runs its +0x54 body hit until it fires.
        public class WallEntry
        {
            public Fighter Owner;
            public int Spell, Element;
            public float X, Y;
            public float Timer = 1980;      // +0x48
            public float Top, Top2;         // +0x2c / +0x44 (quad: +0x44 only)
            public float FrameTime;         // +0x38, period 4 (type byte), rate 0.5 (+0x3c)
            public float Angle, HalfWidth;  // segment +0x24 / +0x28
            public float[] Offsets;         // roof +0x08..+0x24: four (dx, dy) corner offsets
            public bool Roof, HitActive = true, Fresh = true;
            public FxParticle Sprite;
        }
        public List<WallEntry> WallEntries = new List<WallEntry>();

        public bool ReleaseAreaForTest(Fighter caster, SpellCast cast) { return ReleaseAreaSpell(caster, cast); }
        public void TickAreaForTest(float dt) { TickAreaSpells(dt); }

        public static bool AreaSpellSupported(int id)
        {
            return id == 0x10f || id == 0x118 || id == 0x141 || id == 0x12f || id == 0x147 || id == 0x116 || id == 0x12b;
        }

        bool ReleaseAreaSpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            switch (id) {
                case 0x12f: // Holy Presence 0x404f30
                    HolyPresence(cast.Target);
                    return true;
                case 0x10f: // Wall of Screams 0x408800 -> 0x5ac95c
                case 0x118: // Wall of Sand 0x4087d0 -> 0x5aeabc
                case 0x141: // Wall of Elements 0x408b10 -> 0x5acf3c
                    SpawnWall(caster, cast);
                    return true;
                case 0x147: // Tidal Wave 0x4079e0 -> 0x5b13ac
                    SpawnWave(caster, cast);
                    return true;
                case 0x116: // Earthquake 0x408b40
                    SpawnQuake(caster, cast);
                    return true;
                case 0x12b: // Holy Radiance 0x4073c0 -> 0x5b244c: the handler's first argument is the caster
                    SpawnRadiance(caster);
                    return true;
            }
            return false;
        }

        // 0x404f30: a behaviour-8 spark box (0x4f3150, scale 0.5, timer 100) on the target; a non-player
        // target allowed by 0x12f's archetype mask gets fx_apply_hostile_actor_effect intensity 20.
        void HolyPresence(Fighter target)
        {
            if (target == null)
                return;
            Particles.AddRelease(target, 8, ParticleSystem.SparkHealEarth, 0.5f, 100);
            if (target.IsHero)
                return;
            ActionDef action = SpellDef(0x12f);
            if (action != null && ScrollTargetAllowed(action, target))
                HostileEffect(target, 20);
        }

        // 0x5ac95c and its copies: 32 steps of 0.1963287375 rad; per step an inner segment at radius 512
        // (half-width tan(0.09816436875) * 512), an outer one at 612 and the roof quad at the centre of
        // their four edge points. Wall of Elements lights a step only while the caster's element value
        // (+0x9c Earth steps 0-5, +0x98 Air 6-11, +0x90 Fire 12-18, +0xa0 Water 19-24, +0x94 Spirit 25-31)
        // exceeds 0.028, subtracting 0.028 per lit step.
        void SpawnWall(Fighter caster, SpellCast cast)
        {
            SpawnWall(caster, cast.Action.Id, cast.Target != null ? cast.Target.Mover.X : cast.X,
                cast.Target != null ? cast.Target.Mover.Y : cast.Y);
        }

        void SpawnWall(Fighter caster, int id, float targetX, float targetY)
        {
            float tx = (int)targetX;
            float ty = (int)targetY;
            int[] groupElement = { SpellRules.Earth, SpellRules.Air, SpellRules.Fire, SpellRules.Water, SpellRules.Spirit };
            int[] groupEnd = { 6, 12, 19, 25, 32 };
            int first = 0;
            for (int g = 0; g < 5; g++) {
                int element = id == 0x10f ? SpellRules.Spirit : id == 0x118 ? SpellRules.Earth : groupElement[g];
                double value = id == 0x141 ? Resistance(caster, groupElement[g]) : 0;
                for (int i = first; i < groupEnd[g]; i++) {
                    if (id == 0x141) {
                        if (0.028 >= value) continue;
                        value = value - 0.028;
                    }
                    if (!WallStep(caster, id, element, i, tx, ty))
                        return;
                }
                first = groupEnd[g];
            }
        }

        bool WallStep(Fighter caster, int id, int element, int i, double tx, double ty)
        {
            if (Particles.Particles.Count + 2 > Soulbringer.Fx.ParticleSystem.ParticleLimit)
                return false;
            double a = i * 0.1963287375;
            WallEntry inner = WallSegment(caster, id, element, a, 512, tx, ty);
            WallEntry outer = WallSegment(caster, id, element, a, 612, tx, ty);
            double ia, oa, ib, ob, ic, oc, id2, od;
            WallEdges(a, inner, 512, out ia, out ib, out ic, out id2);
            WallEdges(a, outer, 612, out oa, out ob, out oc, out od);
            // ia/ib = x +/- , ic/id2 = y +/- for each segment; the roof sits at their average.
            WallEntry roof = new WallEntry { Owner = caster, Spell = id, Element = element, Roof = true };
            roof.X = (float)((ob + oa + ib + ia) * 0.25);
            roof.Y = (float)((od + oc + id2 + ic) * 0.25);
            // +0x08/+0x0c inner plus end, +0x10/+0x14 inner minus, +0x18/+0x1c outer plus, +0x20/+0x24 outer minus.
            roof.Offsets = new float[] { (float)(ia - roof.X), (float)(ic - roof.Y), (float)(ib - roof.X), (float)(id2 - roof.Y),
                (float)(oa - roof.X), (float)(oc - roof.Y), (float)(ob - roof.X), (float)(od - roof.Y) };
            roof.Sprite = Particles.Spawn(ParticleSystem.WallArt[element][0], roof.X, roof.Y, MagicGroundAt(roof.X, roof.Y));
            WallEntries.Add(roof);
            return true;
        }

        WallEntry WallSegment(Fighter caster, int id, int element, double a, double radius, double tx, double ty)
        {
            WallEntry e = new WallEntry { Owner = caster, Spell = id, Element = element };
            e.X = (float)(Math.Sin(a) * radius + tx);
            e.Y = (float)(Math.Cos(a) * radius + ty);
            e.Angle = (float)a;
            e.HalfWidth = (float)(Math.Tan(0.09816436875) * radius);
            e.Sprite = Particles.Spawn(ParticleSystem.WallArt[element][0], e.X, e.Y, MagicGroundAt(e.X, e.Y));
            WallEntries.Add(e);
            return e;
        }

        // Edge points along the segment: angle + 1.5706299, half-width tan(0.09816436875) * radius.
        static void WallEdges(double a, WallEntry e, double radius, out double xp, out double xm, out double yp, out double ym)
        {
            float halfWidth = (float)(Math.Tan(0.09816436875) * radius);
            double edge = (float)a + 1.5706299;
            double s = Math.Sin(edge) * halfWidth, c = Math.Cos(edge) * halfWidth;
            xp = e.X + s; xm = e.X - s; yp = e.Y + c; ym = e.Y - c;
        }

        // Pool order per frame: fresh entries skip their first update; then +0x54 hit, +0x58 frame
        // accumulator (0x4f6ef0, never kills), +0x5c timer; a nonzero result removes the entry.
        void TickAreaSpells(float dt)
        {
            TickWaves(dt);
            TickQuakes(dt);
            TickRadiance(dt);
            for (int i = WallEntries.Count - 1; i >= 0; i--) {
                WallEntry e = WallEntries[i];
                if (e.Fresh) { e.Fresh = false; continue; }
                bool dead = e.HitActive && WallHit(e);
                if (!dead) {
                    e.FrameTime = dt * 0.5f + e.FrameTime;
                    while (e.FrameTime >= 4) e.FrameTime -= 4;
                    dead = e.Roof ? RoofTimer(e, dt) : WallTimer(e, dt);
                }
                if (dead) {
                    if (e.Sprite != null) Particles.Particles.Remove(e.Sprite);
                    WallEntries.RemoveAt(i);
                    continue;
                }
                if (e.Sprite != null) {
                    e.Sprite.Definition = ParticleSystem.WallArt[e.Element][(int)e.FrameTime & 3];
                    if (e.Roof) RoofCorners(e.Sprite, e.X, e.Y, e.Offsets, e.Top2);
                    else UprightCorners(e.Sprite, e.X, e.Y, e.Angle, e.HalfWidth, e.Top, e.Top2);
                }
            }
        }

        // 0x5af300: rise by dt to 200 while +0x48 > 0, then sink by dt; dies below 0.
        static bool WallTimer(WallEntry e, float dt)
        {
            if (!(e.Timer <= 0)) {
                e.Timer -= dt;
                e.Top += dt;
                e.Top2 = dt + e.Top2;
                if (!(200 >= e.Top)) { e.Top = 200; e.Top2 = 200; }
                return false;
            }
            e.Top -= dt;
            e.Top2 -= dt;
            return 0 > e.Top;
        }

        // 0x5af290: same, on the roof height +0x44 only.
        static bool RoofTimer(WallEntry e, float dt)
        {
            if (!(0 >= e.Timer)) {
                e.Timer -= dt;
                e.Top2 += dt;
                if (!(200 >= e.Top2)) e.Top2 = 200;
                return false;
            }
            e.Top2 -= dt;
            return 0 > e.Top2;
        }

        // +0x54 callbacks 0x5797d0 (Screams), 0x57a0f0 (Sand), 0x578600/0x577440/0x577d20/0x576b60/0x578ee0
        // (Elements). First living body by descending id, owner excluded: |dx|,|dy| < 256 against the
        // truncated position, then obj_point_in_body_cylinder_b (radius 100, squared distance <= 10000;
        // terrain under the entry below the body's terrain + 250). The unused fx_missile_pick_hit_zone_by_height
        // reads the entry's never-initialised +8 height and may consume one rand(); not ported.
        bool WallHit(WallEntry e)
        {
            Fighter target = AreaBody(e.X, e.Y, e.Owner, MagicGroundAt((int)e.X, (int)e.Y));
            if (target == null)
                return false;
            bool friendly = !target.IsHero && target.Good;
            if (e.Spell == 0x10f) {
                ActionDef action = SpellDef(0x10f);
                if (action == null || !ScrollTargetAllowed(action, target))
                    return false;
                e.HitActive = false;
                if (friendly) return false;
                HostileEffect(target, 10);
                AreaBurst(target, SpellRules.Spirit, 50, e.Owner);
                return true;
            }
            if (e.Spell == 0x118) {
                AreaBurst(target, SpellRules.Earth, 25, e.Owner);
                e.HitActive = false;
                return true;
            }
            if (e.Element == SpellRules.Spirit) {
                e.HitActive = false;
                if (friendly) return false;
                AreaBurst(target, SpellRules.Spirit, 25, e.Owner);
                HostileEffect(target, 10);
                return true;
            }
            if (friendly)
                return false;
            AreaBurst(target, e.Element, 25, e.Owner);
            e.HitActive = false;
            return true;
        }

        // Tidal Wave 0x5b13ac: 24 type-4 entries (art 0x2b909b4, frame rate 0.4) in three rows of eight.
        public class WaveEntry
        {
            public Fighter Owner;
            public float X, Y, Height, Vy = 20;
            public float Top, Top2, Age, FrameTime; // +0x2c / +0x44 / +0x48 / +0x38
            public bool HitActive = true, Fresh = true;
            public FxParticle Sprite;
        }
        public List<WaveEntry> WaveEntries = new List<WaveEntry>();

        // Anchor: cell trunc(dst * 1/256) - 4, clamped to [0, map - 10]; rows at y, y + 64, y + 128, x = cell*256
        // + 128 + i*256; the middle row starts 32 high. Every row moves toward +map Y at 20 per FX unit.
        void SpawnWave(Fighter caster, SpellCast cast)
        {
            float dx = cast.Target != null ? (int)cast.Target.Mover.X : (int)cast.X;
            float dy = cast.Target != null ? (int)cast.Target.Mover.Y : (int)cast.Y;
            int cx = (int)(dx * (double)0.00390625f) - 4;
            int cy = (int)(dy * (double)0.00390625f) - 4;
            if (Play.Level != null) {
                cx = Math.Min(Play.Level.Map.Width - 10, cx);
                cy = Math.Min(Play.Level.Map.Height - 10, cy);
            }
            cx = Math.Max(0, cx); cy = Math.Max(0, cy);
            for (int row = 0; row < 3; row++) {
                for (int i = 0; i < 8; i++) {
                    if (Particles.Particles.Count >= ParticleSystem.ParticleLimit)
                        return;
                    WaveEntry e = new WaveEntry { Owner = caster };
                    e.X = cx * 256 + 128 + i * 256;
                    e.Y = cy * 256 + 64 * row;
                    e.Top = e.Top2 = row == 1 ? 32 : 0;
                    e.Sprite = Particles.Spawn(ParticleSystem.WallArt[SpellRules.Water][0], e.X, e.Y, MagicGroundAt(e.X, e.Y));
                    WaveEntries.Add(e);
                }
            }
        }

        // Per frame: 0x56ec50 move and ride terrain + 32; 0x5761a0 hit (gate 0x147, Water 0x458e1c amount 100 at
        // the entry, then sound 0x300..0x303; never kills); 0x4f6ef0 frame; 0x5b18d0 grow both heights by
        // 10 + trunc(rand*10/32768) while age < 50, then shrink the same way and die below 0. The original
        // steps the heights once per frame, not per FX unit (frame-rate dependent; preserved).
        void TickWaves(float dt)
        {
            for (int i = WaveEntries.Count - 1; i >= 0; i--) {
                WaveEntry e = WaveEntries[i];
                if (e.Fresh) { e.Fresh = false; continue; }
                e.Y = e.Y + dt * e.Vy;
                float ground = MagicGroundAt((int)e.X, (int)e.Y);
                e.Height = ground + 32;
                if (e.HitActive) {
                    Fighter target = AreaBody(e.X, e.Y, e.Owner, ground);
                    ActionDef action = target != null ? SpellDef(0x147) : null;
                    if (action != null && ScrollTargetAllowed(action, target)) {
                        ElementalBurst(target, SpellRules.Water, 100, new Soulbringer.Maths.Vec3(e.X, e.Y, e.Height), e.X, e.Y, e.Owner, new Blow(0, e.Vy, 0));
                        e.HitActive = false;
                        Soulbringer.Play.SoundRequest sound = new Soulbringer.Play.SoundRequest();
                        sound.Index = 0x300 + (int)((long)Play.Rand.Next() * 4 / 32768);
                        sound.X = (int)e.X; sound.Y = (int)e.Y;
                        Play.Sounds.Add(sound);
                    }
                }
                e.FrameTime = dt * 0.4f + e.FrameTime;
                while (e.FrameTime >= 4) e.FrameTime -= 4;
                e.Age = dt + e.Age;
                bool dead = false;
                if (e.Age < 50) {
                    e.Top += WaveStep(); e.Top2 += WaveStep();
                } else {
                    e.Top -= WaveStep(); e.Top2 -= WaveStep();
                    dead = !(e.Top >= 0) || !(e.Top2 >= 0);
                }
                if (dead) {
                    if (e.Sprite != null) Particles.Particles.Remove(e.Sprite);
                    WaveEntries.RemoveAt(i);
                    continue;
                }
                if (e.Sprite != null) {
                    // Draw 0x52c880 with the wave's +0x24 angle 0 and +0x28 half-width 128.
                    e.Sprite.Definition = ParticleSystem.WallArt[SpellRules.Water][(int)e.FrameTime & 3];
                    UprightCorners(e.Sprite, e.X, e.Y, 0, 128, e.Top, e.Top2);
                }
            }
        }

        int WaveStep()
        {
            return (int)((long)Play.Rand.Next() * 10 / 32768) + 10;
        }

        // Earthquake 0x408b40: one fx_particles emitter (rate 0.4, timer 660, owner = caster) over the box
        // trunc(dst -/+ 512). Each emission (0x4f2490 + init 0x4e91c0) is a Boulder rock (0x5b00bc descriptor,
        // hit 0x4f7ed0 gated on 0x11e, Earth 150, split 0x4e9ae0) starting on the terrain and thrown upward.
        public class QuakeEmitter
        {
            public Fighter Owner;
            public int X0, Y0, X1, Y1;
            public float Fraction, Timer = 660;
            public float Rate = 0.4f; // fx_spawn_particle scale: 0.4 (0x36769dc) Earthquake, 0.2 (0x36932a0) Stone Glyph
        }
        public List<QuakeEmitter> QuakeEmitters = new List<QuakeEmitter>();

        void SpawnQuake(Fighter caster, SpellCast cast)
        {
            SpawnQuake(caster, cast.Target != null ? cast.Target.Mover.X : cast.X,
                cast.Target != null ? cast.Target.Mover.Y : cast.Y, 0.4f);
        }

        // Stone Glyph's 0x5be6ec is the same box (0x369328c..0x369329c = 2048/512/512/512/512) and init
        // 0x4e91c0, with scale 0.2 instead of 0.4.
        QuakeEmitter SpawnQuake(Fighter caster, float targetX, float targetY, float rate)
        {
            float dx = (int)targetX, dy = (int)targetY;
            if (QuakeEmitters.Count + Particles.Emitters.Count >= ParticleSystem.EmitterLimit)
                return null;
            QuakeEmitter q = new QuakeEmitter { Owner = caster, Rate = rate,
                X0 = (int)(dx - 512), Y0 = (int)(dy - 512), X1 = (int)(dx + 512), Y1 = (int)(dy + 512) };
            QuakeEmitters.Add(q);
            return q;
        }

        void TickQuakes(float dt)
        {
            for (int i = QuakeEmitters.Count - 1; i >= 0; i--) {
                QuakeEmitter q = QuakeEmitters[i];
                float acc = dt * q.Rate + q.Fraction;
                int steps = (int)acc;
                q.Fraction = acc - steps;
                for (int k = 0; k < steps && MagicProjectiles.Count < 10000; k++) {
                    int x = q.X0 + (int)((long)Play.Rand.Next() * (q.X1 - q.X0) / 32768);
                    int y = q.Y0 + (int)((long)Play.Rand.Next() * (q.Y1 - q.Y0) / 32768);
                    Play.Rand.Next(); // z axis of the box, zero range
                    MagicProjectile p = new MagicProjectile { Owner = q.Owner, ActionId = 0x11e, Gravity = -2 };
                    p.X = x; p.Y = y; p.Height = MagicGroundAt(x, y);
                    p.Vx = 20 - (int)((long)Play.Rand.Next() * 40 / 32768);
                    p.Vy = 20 - (int)((long)Play.Rand.Next() * 40 / 32768);
                    p.Vz = (int)((long)Play.Rand.Next() * 44 / 32768) + 10;
                    p.Magnitude = (int)((long)Play.Rand.Next() * 30 / 32768) + 20;
                    MagicProjectiles.Add(p);
                }
                // 0x4f3d40: the emitter is removed once its timer would go negative.
                if (q.Timer - dt < 0) QuakeEmitters.RemoveAt(i); else q.Timer -= dt;
            }
        }

        // Holy Radiance 0x5b244c: immediate 0x5b40f4 flee (< 800 around the caster), then a ring of 32 upright
        // quads (0x56c5c0, page 91 strip (trunc(+0x38), 160) 64x32) expanding at 40 per FX unit.
        public class RadianceEntry
        {
            public float X, Y, Vx, Vy, Vz, Angle, Width, Top = 512, Top2 = 512, FrameTime, Rate;
            public bool Spinning, Fresh = true;
            public FxParticle Sprite;
        }
        public List<RadianceEntry> RadianceEntries = new List<RadianceEntry>();

        void SpawnRadiance(Fighter target)
        {
            float x = (int)target.Mover.X, y = (int)target.Mover.Y;
            RadianceArea(x, y, 800, false);
            for (int i = 0; i < 32; i++) {
                if (Particles.Particles.Count >= ParticleSystem.ParticleLimit)
                    return;
                RadianceEntry e = new RadianceEntry { X = x, Y = y };
                double a = i * 0.1963287375;
                e.Angle = (float)a;
                e.Vx = (float)(Math.Sin(a) * 40);
                e.Vy = (float)(Math.Cos(a) * 40);
                e.Sprite = Particles.Spawn(ParticleSystem.RadianceArt[0], x, y, MagicGroundAt(x, y));
                RadianceEntries.Add(e);
            }
        }

        // 0x5b40f4 / 0x5b35c4: living objects with hypot < radius, ids descending. The player has no npc info
        // and is skipped; others need the 0x12b archetype mask and must not be friendly. 0x5b40f4 calls ai +0x2bc
        // (flee) with 10.5 directly (no 0x2fe sound); 0x5b35c4 applies Spirit 0x5b38f8 amount 100 credited to
        // the player.
        void RadianceArea(float x, float y, double radius, bool damage)
        {
            List<double> distances;
            List<Fighter> victims = InBlast(x, y, radius, out distances);
            ActionDef action = SpellDef(0x12b);
            for (int k = 0; k < victims.Count; k++) {
                Fighter f = victims[k];
                if (f.IsHero || action == null || !ScrollTargetAllowed(action, f) || f.Good)
                    continue;
                if (damage) AreaBurst(f, SpellRules.Spirit, 100, Hero);
                else f.ScrollFearSeconds = 10.5f;
            }
        }

        // 0x4681c0 move, then 0x5b2cc0: heights fall by 8*dt while above 256; half-width grows by
        // tan(0.09816436875)*dt*hypot(v); past 64 the entry stops, vz = 0.4, strip u = 4, then 0x5b2d70:
        // u += dt*rate (wrap 64), rate += dt*0.4 until above 16, then heights fall by 8*dt and the entry dies
        // at <= 0. The angle-0 entry's death runs 0x5b35c4 around the player's position (not the caster: differs only for NPC casters).
        void TickRadiance(float dt)
        {
            for (int i = RadianceEntries.Count - 1; i >= 0; i--) {
                RadianceEntry e = RadianceEntries[i];
                if (e.Fresh) { e.Fresh = false; continue; }
                e.X = e.X + dt * e.Vx;
                e.Y = e.Y + dt * e.Vy;
                bool dead = false;
                if (!(256 >= e.Top)) { e.Top = (float)(e.Top - 8.0 * dt); e.Top2 = e.Top; }
                if (!e.Spinning) {
                    double h = Math.Sqrt((double)e.Vx * e.Vx + (double)e.Vy * e.Vy);
                    e.Width = (float)(e.Width + Math.Tan(0.09816436875) * dt * h);
                    if (!(64 >= e.Width)) {
                        e.Vz = 0.4f; e.Vx = 0; e.Vy = 0; e.FrameTime = 4; e.Spinning = true;
                    }
                } else {
                    float t = dt * e.Rate + e.FrameTime;
                    e.FrameTime = t;
                    while (!(64 >= e.FrameTime)) e.FrameTime -= 64;
                    if (16 >= e.Rate) {
                        e.Rate = dt * e.Vz + e.Rate;
                    } else {
                        e.Top = (float)(e.Top - 8.0 * dt); e.Top2 = e.Top;
                        if (0 >= e.Top) {
                            dead = true;
                            if (e.Angle == 0)
                                RadianceArea((int)Hero.Mover.X, (int)Hero.Mover.Y, 750, true);
                        }
                    }
                }
                if (dead) {
                    if (e.Sprite != null) Particles.Particles.Remove(e.Sprite);
                    RadianceEntries.RemoveAt(i);
                    continue;
                }
                if (e.Sprite != null) {
                    e.Sprite.Definition = ParticleSystem.RadianceArt[(int)e.FrameTime & 63];
                    UprightCorners(e.Sprite, e.X, e.Y, e.Angle, e.Width, e.Top, e.Top2);
                }
            }
        }

        // 0x52c880 / 0x56c5c0: an upright quad across the entry. End A = (x, y) + (sin, cos)(angle + 1.5706299)
        // * half-width, end B the opposite; each end stands on the terrain at its truncated position, top A at
        // +0x2c above it, top B at +0x44. Corners: top A, top B, ground B, ground A (UV order).
        public void UprightCorners(FxParticle p, float x, float y, float angle, float halfWidth, float topA, float topB)
        {
            double edge = 1.5706299 + angle;
            double s = Math.Sin(edge) * halfWidth, c = Math.Cos(edge) * halfWidth;
            float ax = (float)(s + x), ay = (float)(y + c);
            float bx = (float)(x - s), by = (float)(y - c);
            float ha = (int)MagicGroundAt((int)(s + x), (int)(y + c));
            float hb = (int)MagicGroundAt((int)(x - s), (int)(y - c));
            if (p.Corners == null) p.Corners = new Soulbringer.Maths.Vec3[4];
            p.Corners[0] = new Soulbringer.Maths.Vec3(ax, ay, topA + ha);
            p.Corners[1] = new Soulbringer.Maths.Vec3(bx, by, hb + topB);
            p.Corners[2] = new Soulbringer.Maths.Vec3(bx, by, hb);
            p.Corners[3] = new Soulbringer.Maths.Vec3(ax, ay, ha);
            p.X = x; p.Y = y; p.Height = (ha + hb) * 0.5f;
        }

        // 0x56a5f0: the roof quad, each corner (x, y) + offset at its own terrain + +0x44. Drawn in the
        // order inner plus, inner minus, outer minus, outer plus.
        public void RoofCorners(FxParticle p, float x, float y, float[] offsets, float top)
        {
            if (p.Corners == null) p.Corners = new Soulbringer.Maths.Vec3[4];
            int[] order = { 0, 2, 6, 4 };
            for (int k = 0; k < 4; k++) {
                float cx = x + offsets[order[k]], cy = y + offsets[order[k] + 1];
                p.Corners[k] = new Soulbringer.Maths.Vec3(cx, cy, top + (int)MagicGroundAt((int)cx, (int)cy));
            }
            p.Height = p.Corners[0].Z;
        }

        // First living body by descending id, owner excluded, |dx|,|dy| < 256, then radius 100 (cylinder _b).
        Fighter AreaBody(float x, float y, Fighter owner, float ground)
        {
            for (int k = Npcs.Count - 1; k >= 0; k--)
                if (AreaTouches(x, y, owner, Npcs[k], ground)) return Npcs[k];
            if (AreaTouches(x, y, owner, Hero, ground)) return Hero;
            return null;
        }

        bool AreaTouches(float x, float y, Fighter owner, Fighter body, float ground)
        {
            if (body == null || body == owner || !body.Alive())
                return false;
            int bx = (int)body.Mover.X, by = (int)body.Mover.Y;
            if (Math.Abs((double)x - bx) >= 256 || Math.Abs((double)y - by) >= 256)
                return false;
            double dx = (double)x - bx, dy = (double)y - by;
            if (dx * dx + dy * dy > 10000)
                return false;
            return ground < MagicGroundAt(bx, by) + 250;
        }
    }
}
