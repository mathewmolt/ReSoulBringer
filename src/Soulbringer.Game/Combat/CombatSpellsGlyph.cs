// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Maths;

namespace Soulbringer.Combat
{
    // Glyph spells (handlers of table 0x68f430, mode 9 ground target). Each handler is a cdecl
    // wrapper of fx_pool10k_spawn_lobbed_projectile_by_kind (0x5af440) with a kind:
    //   0x132 Haunting 0x407aa0 kind 0, 0x111 Stone 0x407ac0 kind 1, 0x126 Magma 0x407a80 kind 2,
    //   0x108 Gas 0x407a60 kind 3, 0x103 Elemental 0x407a40 kind 4.
    // The lob dies on the ground and its +0x60 (0x5af9e0..0x5af6a0) places a persistent glyph with
    // fx_pool10k_spawn_bounded_drop (0x5be5ac); the glyph's +0x54 is its trigger test. See spell-fx.md.
    public partial class CombatSystem
    {
        public class GlyphLob
        {
            public Fighter Owner;
            public int Kind;
            public float X, Y, Height, Vx, Vy, Vz;
            public bool Fresh = true; // entry +0x35: the first pool step only clears it
            public FxParticle Head;
        }

        public class Glyph
        {
            public Fighter Owner;
            public int Kind;
            public float X0, Y0, X1, Y1; // entry +0/+4 and +0xc/+0x10: the 188-unit box
            public bool Fresh = true;
            public GroundSprite Decal; // terrain decal 0x5672b0 over the box
        }

        public List<GlyphLob> GlyphLobs = new List<GlyphLob>();
        public List<Glyph> Glyphs = new List<Glyph>();

        // Kinds whose trigger payload is ported (see TriggerGlyph).
        public static bool GlyphSpellSupported(int id)
        {
            return id == 0x103 || id == 0x132 || id == 0x111 || id == 0x126 || id == 0x108;
        }

        public static int GlyphKind(int id)
        {
            switch (id) {
                case 0x132: return 0;
                case 0x111: return 1;
                case 0x126: return 2;
                case 0x108: return 3;
                case 0x103: return 4;
            }
            return -1;
        }

        bool ReleaseGlyphSpell(Fighter caster, SpellCast cast)
        {
            int id = cast.Action.Id;
            if (!GlyphSpellSupported(id))
                return false;
            SpawnGlyphLob(caster, GlyphKind(id), cast.Target != null ? cast.Target.Mover.X : cast.X,
                cast.Target != null ? cast.Target.Mover.Y : cast.Y);
            return true;
        }

        // was: fx_pool10k_spawn_lobbed_projectile_by_kind (0x5af440). Source point 33, destination
        // terrain + 100 (fx_get_source_and_ground_target 0x405d6c), fx_calc_lob_velocity (0x5be3a8:
        // speed 40 + trunc(rand*20/32768), same as Flare), accel z -2, billboard 0x52da80 of the kind's
        // descriptor at size +0x44 = 50, ground kill 0x4f8610, integrator 0x4681c0.
        public GlyphLob SpawnGlyphLob(Fighter caster, int kind, float targetX, float targetY)
        {
            if (GlyphLobs.Count + Glyphs.Count + MagicProjectiles.Count >= 10000)
                return null;
            int tx = (int)targetX, ty = (int)targetY;
            Vec3 source = SpellSource(caster, 33);
            MagicProjectile aim = new MagicProjectile();
            aim.X = source.X; aim.Y = source.Z; aim.Height = source.Y;
            if (!aim.AimLob(tx, ty, MagicGroundAt(tx, ty) + 100, Play.Rand.Next()))
                return null;
            GlyphLob lob = new GlyphLob();
            lob.Owner = caster; lob.Kind = kind;
            lob.X = aim.X; lob.Y = aim.Y; lob.Height = aim.Height;
            lob.Vx = aim.Vx; lob.Vy = aim.Vy; lob.Vz = aim.Vz;
            lob.Head = Particles.Spawn(ParticleSystem.GlyphHead[kind], lob.X, lob.Y, lob.Height);
            GlyphLobs.Add(lob);
            return lob;
        }

        void TickGlyphSpells(float dt)
        {
            for (int i = GlyphLobs.Count - 1; i >= 0; i--) {
                GlyphLob lob = GlyphLobs[i];
                if (StepGlyphLob(lob, dt)) {
                    GlyphLobs.RemoveAt(i);
                    if (lob.Head != null) Particles.Particles.Remove(lob.Head);
                    // +0x60 0x5af6a0..0x5af9e0: the glyph at the truncated death position.
                    PlaceGlyph(lob.Owner, lob.Kind, (int)lob.X, (int)lob.Y);
                }
            }
            for (int i = Glyphs.Count - 1; i >= 0; i--) {
                Glyph g = Glyphs[i];
                if (g.Fresh) { g.Fresh = false; continue; }
                if (TriggerGlyph(g)) {
                    Glyphs.RemoveAt(i);
                    if (g.Decal != null) Particles.GroundSprites.Remove(g.Decal);
                }
            }
        }

        // was: fx_pool10k_entry_step (0x4c63a4) with 0x4681c0 / 0x57dfa4 / 0x4f8610; true = entry dies.
        bool StepGlyphLob(GlyphLob lob, float dt)
        {
            if (lob.Fresh) { lob.Fresh = false; return false; }
            lob.X = (float)(lob.X + (double)dt * lob.Vx);
            lob.Y = (float)(lob.Y + (double)dt * lob.Vy);
            lob.Height = (float)(lob.Height + (double)dt * lob.Vz);
            lob.Vz = (float)(lob.Vz + (double)dt * -2.0);
            if (lob.Head != null) { lob.Head.X = lob.X; lob.Head.Y = lob.Y; lob.Head.Height = lob.Height; }
            if (Play.Level != null) {
                // map_is_pos_out_of_bounds: x/y outside [256, (size-2)*256]
                float maxX = (Play.Level.Map.Width - 2) << 8, maxY = (Play.Level.Map.Height - 2) << 8;
                if (lob.X < 256 || !(maxX >= lob.X) || lob.Y < 256 || !(maxY >= lob.Y))
                    return true;
            }
            return (int)(lob.Height - MagicGroundAt((int)lob.X, (int)lob.Y)) < 0;
        }

        // was: fx_pool10k_spawn_bounded_drop (0x5be5ac): box (x-94, y-94)..(x+94, y+94), no motion
        // (+0x50 noop), no expiry, trigger +0x54 per kind, terrain decal 0x5672b0 of the descriptor.
        public Glyph PlaceGlyph(Fighter owner, int kind, int x, int y)
        {
            if (GlyphLobs.Count + Glyphs.Count + MagicProjectiles.Count >= 10000)
                return null;
            Glyph g = new Glyph();
            g.Owner = owner; g.Kind = kind;
            g.X0 = x - 0x5e; g.Y0 = y - 0x5e; g.X1 = x + 0x5e; g.Y1 = y + 0x5e;
            g.Decal = Particles.GlyphDecal(kind, g.X0, g.Y0, g.X1, g.Y1);
            Glyphs.Add(g);
            return g;
        }

        // The shared scan of 0x5cba90 / 0x5cd210 / 0x5cd3c0 / 0x5ccc40 / 0x5cc7d0: the first object in
        // g_obj_table order (hero id 0, then the NPCs) with nonzero hp whose map position is within
        // 100 of the box centre on both axes. The caster and friends trigger it too.
        public Fighter GlyphToucher(Glyph g)
        {
            int cx = (int)((g.X1 + (double)g.X0) * 0.5);
            int cy = (int)((g.Y1 + (double)g.Y0) * 0.5);
            if (Touches(Hero, cx, cy)) return Hero;
            for (int k = 0; k < Npcs.Count; k++)
                if (Touches(Npcs[k], cx, cy)) return Npcs[k];
            return null;
        }

        static bool Touches(Fighter f, int cx, int cy)
        {
            if (f == null || f.Hp == 0)
                return false;
            int dx = cx - (int)f.Mover.X;
            if (dx < 0) dx = -dx;
            if (dx >= 100) return false;
            int dy = cy - (int)f.Mover.Y;
            if (dy < 0) dy = -dy;
            return dy < 100;
        }

        // The +0x54 trigger; true = the glyph is consumed.
        bool TriggerGlyph(Glyph g)
        {
            Fighter found = GlyphToucher(g);
            if (found == null)
                return false;
            switch (g.Kind) {
                case 4:
                    ElementalGlyphHit(g, found);
                    return true;
                case 0:
                    return HauntingGlyphHit(g, found);
                case 1:
                    // 1 Stone 0x5cd210: no gate; one 0x5be6ec Earthquake box (rate 0.2) at the corner (x0, y0).
                    SpawnQuake(g.Owner, (int)g.X0, g.Y0, 0.2f);
                    return true;
                case 2:
                    // 2 Magma 0x5cd3c0: no gate; two Magma emitters 0x40883c at (x0, y0) and once jittered.
                    for (int k = 0; k < 2; k++) {
                        if (k > 0) { g.X0 = GlyphJitter() + g.X0; g.Y0 = GlyphJitter() + g.Y0; }
                        SpawnMagma(g.Owner, (int)g.X0, g.Y0);
                    }
                    return true;
                case 3:
                    return GasGlyphHit(g, found);
            }
            return false;
        }

        // 0 Haunting 0x5cc7d0: gate npc_archetype_allows_spell(0x132, toucher) (rejected = the glyph stays);
        // then three Wall of Screams rings 0x5ac95c at the corner (x0, y0), each later one after adding
        // trunc(rand*17/32768) - 9 to x0 and then y0 (written back into the entry).
        bool HauntingGlyphHit(Glyph g, Fighter found)
        {
            ActionDef action = SpellDef(0x132);
            if (action == null || !ScrollTargetAllowed(action, found))
                return false;
            for (int k = 0; k < 3; k++) {
                if (k > 0) {
                    g.X0 = GlyphJitter() + g.X0;
                    g.Y0 = GlyphJitter() + g.Y0;
                }
                SpawnWall(g.Owner, 0x10f, (int)g.X0, g.Y0);
            }
            return true;
        }

        // 3 Gas 0x5ccc40: gate npc_archetype_allows_spell(0x109) - Recover's id, not Gas's - then four Gas
        // bursts 0x40519c (five emitters each) at (x0, y0) and three successive jittered points.
        bool GasGlyphHit(Glyph g, Fighter found)
        {
            ActionDef action = SpellDef(0x109);
            if (action == null || !ScrollTargetAllowed(action, found))
                return false;
            for (int k = 0; k < 4; k++) {
                if (k > 0) { g.X0 = GlyphJitter() + g.X0; g.Y0 = GlyphJitter() + g.Y0; }
                SpawnGas(g.Owner, (int)g.X0, g.Y0);
            }
            return true;
        }

        int GlyphJitter()
        {
            return (int)((long)Play.Rand.Next() * 17 / 32768) - 9;
        }

        static readonly int[] ElementalGlyphOrder = { SpellRules.Earth, SpellRules.Spirit, SpellRules.Fire, SpellRules.Air, SpellRules.Water };

        // was: fx_bounded_drop_kind4_hit_check_pickup (0x5cba90). No archetype gate and no attacker (-1).
        // Number/ring point (cx, cy, terrain + 10); two rand draws for the direction the blood takes; then
        // the five elemental wrappers, each trunc(250 * owner affinity of that element):
        // Earth 0x45902c (+0x9c), Spirit 0x458c0c (+0x94), Fire 0x41b2cc (+0x90), Air 0x45923c (+0x98),
        // Water 0x458e1c (+0xa0).
        void ElementalGlyphHit(Glyph g, Fighter found)
        {
            double sx = (g.X1 + (double)g.X0) * 0.5, sy = (g.Y1 + (double)g.Y0) * 0.5;
            float px = (float)sx, py = (float)sy;
            float height = (int)MagicGroundAt((int)px, (int)sy) + 10;
            float dx = (int)((long)Play.Rand.Next() * 11 / 32768) - 5;
            Blow blow = new Blow(dx, (int)((long)Play.Rand.Next() * 11 / 32768) - 5, -32);
            Vec3 at = new Vec3(px, py, height);
            for (int k = 0; k < 5; k++) {
                int element = ElementalGlyphOrder[k];
                ElementalBurst(found, element, ElementalGlyphAmount(g.Owner, element), at, px, py, null, blow);
            }
        }

        public int ElementalGlyphAmount(Fighter owner, int element)
        {
            if (owner == null)
                return 0;
            return (int)(250.0f * (double)Resistance(owner, element));
        }
    }
}
