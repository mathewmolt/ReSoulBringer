// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The melee spacing table of docs/mechanics/combat-melee.md B ("Spacing measured"): for the hero with each weapon and for
    // key enemies, in a live PlaySession (flat eriv ground), the distance each move starts at, how far its root step carries
    // the attacker in, and whether it hits.
    public class MeleeSpacingTableTests
    {
        readonly ITestOutputHelper output;
        public MeleeSpacingTableTests(ITestOutputHelper o) { output = o; }

        static PlaySession StartEriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            return PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
        }

        static void MoveToFlatGround(PlaySession s)
        {
            float x0 = s.Hero.X, y0 = s.Hero.Y;
            for (int r = 0; r < 40; r++)
                for (int q = 0; q < 16; q++)
                {
                    float x = x0 + r * 250 * (float)Math.Sin(q * Math.PI / 8), y = y0 + r * 250 * (float)Math.Cos(q * Math.PI / 8);
                    float z = s.Ground.GroundHeight(x, y), worst = 0;
                    for (int k = 0; k < 24; k++)
                        for (int d = 100; d <= 700; d += 150)
                            worst = Math.Max(worst, Math.Abs(s.Ground.GroundHeight(x + d * (float)Math.Sin(k * Math.PI / 12), y + d * (float)Math.Cos(k * Math.PI / 12)) - z));
                    if (worst < 8)
                    {
                        s.Hero.X = x; s.Hero.Y = y; s.Hero.Z = z;
                        s.Hero.Params.NoClip = true;
                        return;
                    }
                }
            throw new Exception("no flat ground near the start");
        }

        // One move as measured: the start distance, the closest centre distance while it played, and whether it
        // landed.
        public class Row
        {
            public string Who, Weapon, Clip;
            public int Id;
            public float Start, Closest;
            public bool Hit;
        }

        // The hero plays each move of `weapon` against a standing target placed 520 away (the hero walks in to the combat
        // distance first, as from a click).
        public static List<Row> HeroRows(string weapon, string targetProfile)
        {
            List<Row> rows = new List<Row>();
            for (int mi = 0; mi < 12; mi++)
            {
                PlaySession s = StartEriv();
                CombatSystem c = s.Combat;
                s.Invulnerable = true;
                MoveToFlatGround(s);
                c.Hero.Weapon = Item.Create(s.Items.Find(weapon), "t", 1);
                s.World.Player.Equip[9] = c.Hero.Weapon;
                List<MeleeMove> moves = c.Moves.ForWeapon(weapon, 9998);
                if (mi >= moves.Count)
                    break;
                MeleeMove m = moves[mi];
                float h = s.Hero.Heading;
                Fighter a = c.Spawn("T", c.FindProfile(targetProfile), s.Hero.X + 520 * (float)Math.Sin(h),
                    s.Hero.Y + 520 * (float)Math.Cos(h), h + (float)Math.PI);
                a.Hp = a.HpMax = 5000;
                a.Hostile = false;
                c.SelectTarget(a);
                Assert.True(c.HeroCombo(new List<int> { m.Id }));
                Row r = new Row();
                r.Who = "hero"; r.Weapon = weapon; r.Clip = m.Entry.Clip; r.Id = m.Id;
                r.Start = -1; r.Closest = float.MaxValue;
                for (int tick = 0; tick < 60 * 15 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); tick++)
                {
                    s.Tick(new MoveInput(), new Soulbringer.Camera.CameraInput());
                    if (c.Hero.Current != null && c.Hero.Current.Id == m.Id)
                    {
                        float d = CombatSystem.Distance(c.Hero, a);
                        if (r.Start < 0)
                            r.Start = d;
                        r.Closest = Math.Min(r.Closest, d);
                    }
                }
                r.Hit = a.Hp < a.HpMax;
                rows.Add(r);
            }
            return rows;
        }

        // A hostile NPC of `profile` fights the (invulnerable, passive) hero from 600 away; each macro move it plays in
        // `seconds` is one row.
        public static List<Row> NpcRows(string profile, float seconds)
        {
            List<Row> rows = new List<Row>();
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            MoveToFlatGround(s);
            float h = s.Hero.Heading;
            Fighter a = c.Spawn("E", c.FindProfile(profile), s.Hero.X + 600 * (float)Math.Sin(h),
                s.Hero.Y + 600 * (float)Math.Cos(h), h + (float)Math.PI);
            a.Hostile = true;
            c.Hero.Hp = c.Hero.HpMax = 1000000;
            Row r = null;
            MeleeMove last = null;
            for (int tick = 0; tick < 60 * seconds; tick++)
            {
                int hp = c.Hero.Hp;
                s.Tick(new MoveInput(), new Soulbringer.Camera.CameraInput());
                if (a.Current != null && a.Current != last)
                {
                    r = new Row();
                    r.Who = profile; r.Weapon = a.Weapon != null ? a.Weapon.Def.Name : "-"; r.Clip = a.Current.Entry.Clip; r.Id = a.Current.Id;
                    r.Start = CombatSystem.Distance(a, c.Hero); r.Closest = float.MaxValue;
                    rows.Add(r);
                }
                last = a.Current;
                if (r != null && a.Current != null)
                    r.Closest = Math.Min(r.Closest, CombatSystem.Distance(a, c.Hero));
                if (r != null && c.Hero.Hp < hp)
                    r.Hit = true;
                c.Hero.Hp = c.Hero.HpMax;
            }
            return rows;
        }

        void Print(List<Row> rows)
        {
            foreach (Row r in rows)
                output.WriteLine("| " + r.Who + " | " + r.Weapon + " | " + r.Clip + " (" + r.Id + ") | " + (int)r.Start + " | "
                    + (r.Closest < float.MaxValue ? (int)(r.Start - r.Closest) : -1) + " | " + (r.Hit ? "yes" : "no") + " |");
        }

        // From the original's combat distance (407) the root step carries the weapon's contact segment onto the target for
        // the short-model weapons too: the original sweeps the wrapper's joint pair, 160 units from the grip for every
        // non-staff weapon (ai 0x10049600 / 0x100585e0 / 0x10002490), not the held model's length (spade, waraxe, club).
        // With the model length the spade's moves passed 170..185 from the body axis and never hit. Each lands by the sweep
        // alone; the spade's ALR1 only grazes the legs' front and is left out.
        [GameDataFact]
        public void ShortModelWeaponsLandFromTheCombatDistance()
        {
            string[] want = { "spade AMR1", "club AUR1", "waraxe AUR1", "waraxe STR1", "waraxe SBR1" };
            List<Row> rows = new List<Row>();
            foreach (string w in new[] { "spade", "club", "waraxe" })
                rows.AddRange(HeroRows(w, "Mbrigand_Wuss"));
            Print(rows);
            foreach (string key in want)
            {
                Row found = null;
                foreach (Row r in rows)
                    if (r.Weapon + " " + r.Clip == key)
                        found = r;
                Assert.NotNull(found);
                Assert.InRange(found.Start, CombatSystem.CombatDistance - 15, CombatSystem.CombatDistance + CombatSystem.CombatHysteresis);
                Assert.True(found.Hit, key);
            }
        }

        // The table itself (output only; docs/mechanics/combat-melee.md B "Spacing measured").
        [GameDataFact]
        public void SpacingTable()
        {
            output.WriteLine("| attacker | weapon | move | start | root step in | hits |");
            output.WriteLine("|---|---|---|---|---|---|");
            foreach (string w in new[] { "knife", "spade", "club", "mace", "longsword", "waraxe" })
                Print(HeroRows(w, "Mbrigand_Wuss"));
            foreach (string p in new[] { "Rundead_Mortan", "Mbrigand_Hunter", "Mbrigand_Wuss", "Tsoldier_Infantry", "Tsoldier_Halberdier", "Esoldier_Spearsoldier" })
                Print(NpcRows(p, 25));
        }
    }
}
