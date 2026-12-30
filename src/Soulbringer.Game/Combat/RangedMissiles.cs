// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Fx;
using Soulbringer.Magic;

namespace Soulbringer.Combat
{
    // What a missile does when its +0x54 callback reports a body hit.
    public enum MissileHit
    {
        None,       // bombs: 0x4f8610 tests terrain only
        Physical,   // combat_apply_damage_to_obj (0x41b4e0)
        Poison,     // physical damage plus object-effect queue entry a=2, 330 units (0x41ac00)
        Elemental,  // burst wrappers 0x41b2cc / 0x458c0c / 0x45902c / 0x45923c / 0x458e1c, amount 50
    }

    // The +0x60 callback that runs when the missile dies (ground or a hit that did not clear it).
    public enum MissileEnd
    {
        Rest,           // 0x570ab0: frozen copy at ground +50 for 1024 units
        None,           // 0x468f50 (also installed by every special hit callback on a body hit)
        ExplodeArrow,   // 0x56f3a0 -> 0x56f3a4: r512, 25 scale, fire, sound 0x308
        ExplodeBolt,    // 0x4806d0 -> 0x4806d4: r512, 50 scale, fire, sound 0x309
        HurtBomb,       // 0x5ac570
        PoisonBomb,     // 0x5ac150
        ExplodeBomb,    // 0x5ab000
        SkeletonBomb,   // 0x5aab30
    }

    // Per-action spawner data: fx_fire_* (0x404b70..0x404ef0) and spell_fire_lobbed_* (0x401c00..0x401c90).
    public class MissileSpec
    {
        public int Action;
        public uint Spawner, HitCallback, EndCallback;
        public bool Lob;                 // fx_calc_lob_velocity + gravity -2, else 100-unit straight line
        public float Size;               // +0x44 billboard half-size (also the explosion radius offset)
        public ParticleDefinition Head;  // +0x30 UV record, drawn by +0x4c
        public MissileHit Hit;
        public MissileEnd End;
        public int Nominal, NominalStone; // direct damage; NominalStone when npc kind code == 0 (ap ammo)
        public float A, B;               // physical channel fractions
        public int Element = -1;         // elemental arrows: SpellRules element, also the +0x5c trail
        public bool GroundSound;         // p_bolt plays 0x300..0x303 at the missile, not the victim set
        public bool ClearsEndOnHit;      // special hit callbacks install 0x468f50 at +0x60
    }

    public static class RangedMissiles
    {
        // 0x683ed0: page 88 records 0x20939dc.. (48x48), bomb 0x2094814 on page 91 (15x15).
        static ParticleDefinition Sprite(uint record, int page, int u, int v, int size, bool oriented)
        {
            return new ParticleDefinition { Address = record, Page = page, U = u, V = v, Width = size, Height = size,
                Frames = 1, FrameRate = 0, Oriented = oriented };
        }

        static MissileSpec Arrow(int id, uint spawner, uint hit, uint end, uint record, int u, int v, float size,
            MissileHit kind, MissileEnd endKind, int nominal, float a, float b)
        {
            return new MissileSpec { Action = id, Spawner = spawner, HitCallback = hit, EndCallback = end, Lob = true, Size = size,
                Head = Sprite(record, 88, u, v, 48, true), Hit = kind, End = endKind, Nominal = nominal, NominalStone = nominal, A = a, B = b };
        }

        static MissileSpec Bolt(int id, uint spawner, uint hit, uint end, uint record, int u, int v,
            MissileHit kind, MissileEnd endKind, int nominal, float a, float b)
        {
            MissileSpec s = Arrow(id, spawner, hit, end, record, u, v, 50, kind, endKind, nominal, a, b);
            s.Lob = false;
            return s;
        }

        static MissileSpec Elemental(int id, uint spawner, uint hit, uint trail, int element)
        {
            MissileSpec s = Arrow(id, spawner, hit, 0x570ab0, 0x20939dc, 0, 0xd0, 75, MissileHit.Elemental, MissileEnd.Rest, 50, 0, 0);
            s.Element = element;
            s.ClearsEndOnHit = true;
            return s;
        }

        static MissileSpec Bomb(int id, uint spawner, uint end, MissileEnd kind)
        {
            return new MissileSpec { Action = id, Spawner = spawner, HitCallback = 0x4f8610, EndCallback = end, Lob = true, Size = 15,
                Head = Sprite(0x2094814, 91, 0xc1, 0x51, 15, false), Hit = MissileHit.None, End = kind };
        }

        public static readonly MissileSpec[] All = Build();

        static MissileSpec[] Build()
        {
            MissileSpec apArrow = Arrow(222, 0x48019c, 0x57d8f0, 0x570ab0, 0x2093a24, 0x30, 0xd0, 50, MissileHit.Physical, MissileEnd.Rest, 30, 0, 1);
            apArrow.NominalStone = 50; apArrow.ClearsEndOnHit = true;
            MissileSpec slArrow = Arrow(223, 0x47fe1c, 0x57db50, 0x570ab0, 0x2093a00, 0x60, 0xd0, 50, MissileHit.Physical, MissileEnd.Rest, 40, 1, 0);
            slArrow.ClearsEndOnHit = true;
            MissileSpec pArrow = Arrow(221, 0x48035c, 0x57d6b0, 0x570ab0, 0x2093a48, 0xc0, 0xd0, 50, MissileHit.Poison, MissileEnd.Rest, 20, 0.4f, 0.6f);
            pArrow.ClearsEndOnHit = true;
            MissileSpec pBolt = Bolt(226, 0x47fa9c, 0x57b9e0, 0x570ab0, 0x2093afc, 0xc0, 0xa0, MissileHit.Poison, MissileEnd.Rest, 30, 0.4f, 0.6f);
            pBolt.GroundSound = true; pBolt.ClearsEndOnHit = true;
            // 0x2093ad8 is never written by 0x683ed0 (only its page tag is): zero UVs sample transparent texel (0,0).
            MissileSpec apBolt = Bolt(227, 0x47f8dc, 0x57bc20, 0x570ab0, 0x2093ad8, 0, 0, MissileHit.Physical, MissileEnd.Rest, 50, 0, 1);
            apBolt.Head.Width = apBolt.Head.Height = 0;
            apBolt.NominalStone = 70; apBolt.ClearsEndOnHit = true;
            MissileSpec slBolt = Bolt(228, 0x47f55c, 0x57be80, 0x570ab0, 0x2093ab4, 0x60, 0xa0, MissileHit.Physical, MissileEnd.Rest, 40, 1, 0);
            slBolt.ClearsEndOnHit = true;
            return new[] {
                Arrow(220, 0x48051c, 0x57dd60, 0x570ab0, 0x20939dc, 0, 0xd0, 50, MissileHit.Physical, MissileEnd.Rest, 20, 0.4f, 0.6f),
                pArrow, apArrow, slArrow,
                Arrow(224, 0x47ffdc, 0x57dd60, 0x56f3a0, 0x2093a6c, 0x90, 0xd0, 50, MissileHit.Physical, MissileEnd.ExplodeArrow, 20, 0.4f, 0.6f),
                Bolt(225, 0x47fc5c, 0x57c090, 0x570ab0, 0x2093a90, 0, 0xa0, MissileHit.Physical, MissileEnd.Rest, 30, 0.4f, 0.6f),
                pBolt, apBolt, slBolt,
                Bolt(229, 0x47f71c, 0x57c090, 0x4806d0, 0x2093b20, 0x90, 0xa0, MissileHit.Physical, MissileEnd.ExplodeBolt, 30, 0.4f, 0.6f),
                Elemental(230, 0x47f38c, 0x57b600, 0x5747b0, SpellRules.Fire),
                Elemental(231, 0x47f1bc, 0x57b400, 0x574230, SpellRules.Earth),
                Elemental(232, 0x47efec, 0x57b200, 0x573cb0, SpellRules.Air),
                Elemental(233, 0x47ee1c, 0x57b000, 0x5731b0, SpellRules.Spirit),
                Elemental(234, 0x47ec4c, 0x57ae00, 0x573730, SpellRules.Water),
                Bomb(22, 0x47e7dc, 0x5ac570, MissileEnd.HurtBomb),
                Bomb(23, 0x47e61c, 0x5ac150, MissileEnd.PoisonBomb),
                Bomb(24, 0x47e45c, 0x5ab000, MissileEnd.ExplodeBomb),
                Bomb(25, 0x47e29c, 0x5aab30, MissileEnd.SkeletonBomb),
            };
        }

        public static MissileSpec Find(int action)
        {
            foreach (MissileSpec s in All)
                if (s.Action == action)
                    return s;
            return null;
        }
    }
}
