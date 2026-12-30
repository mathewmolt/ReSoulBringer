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
    // Melee contact takes the struck body's shape and height (docs/mechanics/combat-melee.md A1b "Contact"): the
    // original sweeps the weapon limb against the target's limb segments placed on the ground under it
    // (ai_obj_update_frame_sweep_hit ai 0x10002490 -> ai_obj_test_path_blocked ai 0x10035ac0 ->
    // ai_body_call_cached_joint_segments ai 0x10058a60), so a spider on the ground is only reached by low swings and a
    // person higher up a slope only by high ones. The rebuild sweeps the same segments (BodyContact).
    public class MeleeBodyHeightTests
    {
        readonly ITestOutputHelper output;
        public MeleeBodyHeightTests(ITestOutputHelper o) { output = o; }

        // Plays move `id` of weapon `w` at a frozen target of `profile` 520 ahead (the hero closes in to the combat
        // distance); true when the target lost hp.
        bool Lands(string w, int id, string profile, out string word, out float dz)
        {
            PlaySession s = HeroFacingTests.StartEriv();
            CombatSystem c = s.Combat;
            s.Invulnerable = true;
            HeroFacingTests.MoveToFlatGround(s);
            return LandsAt(s, w, id, profile, s.Hero.Heading, 520, out word, out dz);
        }

        bool LandsAt(PlaySession s, string w, int id, string profile, float h, float d, out string word, out float dz)
        {
            CombatSystem c = s.Combat;
            c.Hero.Weapon = Item.Create(s.Items.Find(w), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            word = "";
            foreach (MeleeMove m in c.Moves.ForWeapon(w, 9998))
                if (m.Id == id)
                    word = m.Entry.Action;
            Fighter a = c.Spawn("T", c.FindProfile(profile), s.Hero.X + d * (float)Math.Sin(h),
                s.Hero.Y + d * (float)Math.Cos(h), h + (float)Math.PI);
            a.Hp = a.HpMax = 1000;
            a.Frozen = true;   // stands still: only the hero's swing decides
            c.SelectTarget(a);
            Assert.True(c.HeroCombo(new List<int> { id }));
            dz = float.NaN;
            for (int tick = 0; tick < 60 * 15 && (c.Hero.Queue.Count > 0 || c.Hero.Busy()); tick++)
            {
                s.Tick(new MoveInput(), new Soulbringer.Camera.CameraInput());
                if (c.Hero.Anim.HitThisTick)
                {
                    dz = a.Mover.Z - s.Hero.Z;
                    LastInfo = "dist " + (int)CombatSystem.Distance(c.Hero, a);
                }
            }
            return a.Hp < 1000;
        }

        string LastInfo = "";

        static bool Low(string word) { return word.StartsWith("swingl"); }
        static bool High(string word) { return word.StartsWith("swingh") || word.StartsWith("overhead"); }

        [GameDataFact]
        public void SpiderIsHitByLowSwingsOnly()
        {
            int lowHits = 0, lowMoves = 0, highHits = 0;
            foreach (string w in new[] { "knife", "broadsword", "shortsword", "longsword" })
            {
                PlaySession probe = HeroFacingTests.StartEriv();
                if (probe.Items.Find(w) == null) continue;
                foreach (MeleeMove m in probe.Combat.Moves.ForWeapon(w, 9998))
                {
                    string word;
                    float dz;
                    bool hit = Lands(w, m.Id, "Mmonster_Spider", out word, out dz);
                    output.WriteLine(w + " " + m.Id + " " + m.Entry.Clip + " " + word + ": " + (hit ? "hits" : "misses") + " the spider (dz " + (int)dz + ") " + LastInfo);
                    if (Low(word)) { lowMoves++; if (hit) lowHits++; }
                    if (word.StartsWith("swingh") && hit) highHits++;   // a knife's DSOH3 chops down to the ground
                }
            }
            Assert.True(lowMoves > 0);
            Assert.Equal(lowMoves, lowHits);
            Assert.Equal(0, highHits);
        }

        // A spot near the start where the hero stands on level ground and the ground HillDistance ahead along
        // `bearing` is HillMin..HillMax higher and level too: a person standing there is up a hill from the hero.
        const float HillDistance = 415;   // inside the combat distance + hysteresis (407 + 15): the hero swings from where it stands
        const float HillMin = 180, HillMax = 215;

        const string HillLevel = "eriv";

        static PlaySession Start(string name)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, name);
            return PlaySession.Start(fs, level, LevelObjects.Load(fs, name, null));
        }

        static bool FindHill(PlaySession s, out float hx, out float hy, out float bearing)
        {
            float x0 = s.Hero.X, y0 = s.Hero.Y;
            for (int r = 0; r < 150; r++)
                for (int q = 0; q < 24; q++)
                {
                    float x = x0 + r * 200 * (float)Math.Sin(q * Math.PI / 12), y = y0 + r * 200 * (float)Math.Cos(q * Math.PI / 12);
                    if (Bumpy(s, x, y, 100))
                        continue;
                    float z = s.Ground.GroundHeight(x, y);
                    for (int k = 0; k < 32; k++)
                    {
                        float b = k * (float)Math.PI / 16;
                        float tx = x + HillDistance * (float)Math.Sin(b), ty = y + HillDistance * (float)Math.Cos(b);
                        float dz = s.Ground.GroundHeight(tx, ty) - z;
                        if (dz < HillMin || dz > HillMax)
                            continue;
                        hx = x; hy = y; bearing = b;
                        return true;
                    }
                }
            hx = hy = bearing = 0;
            return false;
        }

        static bool Bumpy(PlaySession s, float x, float y, float radius)
        {
            float z = s.Ground.GroundHeight(x, y);
            for (int k = 0; k < 12; k++)
                for (float d = radius / 2; d <= radius; d += radius / 2)
                    if (Math.Abs(s.Ground.GroundHeight(x + d * (float)Math.Sin(k * Math.PI / 6), y + d * (float)Math.Cos(k * Math.PI / 6)) - z) > 20)
                        return true;
            return false;
        }

        [GameDataFact]
        public void PersonUpAHillIsHitByHighSwingsOnly()
        {
            int lowHits = 0, highMoves = 0, highHits = 0;
            foreach (string w in new[] { "knife", "broadsword", "shortsword", "longsword" })
            {
                PlaySession probe = HeroFacingTests.StartEriv();
                if (probe.Items.Find(w) == null) continue;
                foreach (MeleeMove m in probe.Combat.Moves.ForWeapon(w, 9998))
                {
                    PlaySession s = Start(HillLevel);
                    s.Invulnerable = true;
                    float x, y, b;
                    Assert.True(FindHill(s, out x, out y, out b));
                    if (m == probe.Combat.Moves.ForWeapon(w, 9998)[0])
                        output.WriteLine("hill: hero at " + (int)x + " " + (int)y + ", bearing " + b.ToString("0.00"));
                    s.Hero.X = x; s.Hero.Y = y; s.Hero.Z = s.Ground.GroundHeight(x, y);
                    s.Hero.Params.NoClip = true;
                    string word;
                    float dz;
                    bool hit = LandsAt(s, w, m.Id, "Mbrigand_Wuss", b, HillDistance, out word, out dz);
                    output.WriteLine(w + " " + m.Id + " " + m.Entry.Clip + " " + word + ": " + (hit ? "hits" : "misses") + " the brigand up the hill (dz " + (int)dz + ") " + LastInfo);
                    if (Low(word) && hit) lowHits++;
                    if (High(word) && !word.StartsWith("overhead")) { highMoves++; if (hit) highHits++; }
                }
            }
            Assert.Equal(0, lowHits);
            Assert.True(highMoves > 0);
            Assert.Equal(highMoves, highHits);
        }
    }
}
