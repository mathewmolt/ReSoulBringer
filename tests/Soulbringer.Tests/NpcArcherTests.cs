// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Items;
using Soulbringer.World;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;

namespace Soulbringer.Tests
{
    // The four shipped archer archetypes: melee weapon in hand, launcher in the backpack, an "Offensive" ammunition
    // row in cinfo.dat (ai 0x1002bfb0, docs/mechanics/combat-ranged.md B "Archers").
    public class NpcArcherTests
    {
        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear();
            s.Combat.Hero.Target = null;
            new ScriptWorld(s);
            s.Ground = null;
            s.Collision = null;
            s.Hero.X = s.Hero.Y = 6000;
            s.Hero.Z = 0;
            s.Combat.Hero.Hp = s.Combat.Hero.HpMax = 100000;
            return s;
        }

        static Fighter Archer(PlaySession s, string archetype, float distance)
        {
            Fighter f = s.Combat.Spawn("ARCHER", s.Combat.FindProfile(archetype), s.Hero.X + distance, s.Hero.Y, 0);
            f.Mover.Heading = Soulbringer.Actors.PlayerMover.HeadingOf(-distance, 0);
            f.Hostile = true;
            f.Ai = FighterAi.Attack;
            return f;
        }

        static void Tick(PlaySession s, int count)
        {
            for (int i = 0; i < count; i++)
            {
                s.Combat.Think(1.0f / 60);
                s.HeroAnim.Tick(1.0f / 60, s.Hero);
                s.Combat.AfterHero();
            }
        }

        static int Shots(PlaySession s, string ammo)
        {
            int n = 0;
            foreach (string line in s.Combat.Log)
                if (line == "ARCHER fires " + ammo) n++;
            return n;
        }

        static bool Condition(PlaySession s, string text)
        {
            Assert.NotNull(s.Script);
            string error;
            List<string> words = new List<string>();
            words.Add(text);
            ScriptExpr e = ScriptExpr.Parse(words, 0, out error);
            Assert.Null(error);
            return e.Eval(s.Script.Engine);
        }

        [GameDataTheory]
        [InlineData("Bundead_zombie_bow", "bow", "arrow", "club")]
        [InlineData("sbloodkin_bowman", "bow", "arrow", "longsword")]
        [InlineData("Esoldier_crossbow", "xbow", "bolt", "longsword")]
        [InlineData("Tsoldier_crossbowman", "vhcrossbow", "ap_bolt", "scimitar")]
        public void EveryArcherShootsInsideItsRowsRange(string archetype, string launcher, string ammo, string melee)
        {
            PlaySession s = Session();
            Fighter f = Archer(s, archetype, 1600);
            Assert.Equal(melee, f.Weapon.Def.Name, true);
            int before = RangedActions.Count(f.Carried, ammo);
            Assert.True(before > 0);
            Tick(s, 1200);
            int shots = Shots(s, ammo);
            Assert.True(shots >= 1, string.Join("\n", s.Combat.Log));
            Assert.Equal(before - shots, RangedActions.Count(f.Carried, ammo));
            Assert.Contains(s.Combat.Log, delegate(string l) { return l == "ARCHER takes " + launcher + " in hand to shoot"; });
            Assert.True(f.Has(melee) && f.Has(launcher));
        }

        [GameDataFact]
        public void ACloseHeroIsFoughtWithTheMeleeWeapon()
        {
            PlaySession s = Session();
            Fighter f = Archer(s, "Bundead_zombie_bow", 1000);
            Tick(s, 300);
            Assert.Equal("bow", f.Weapon.Def.Name, true);
            Assert.Equal("club", f.Stowed.Def.Name, true);
            f.Mover.X = s.Hero.X + 350;   // nearer than the row's 500
            int shots = -1;
            for (int i = 0; i < 20 && (f.Weapon.Def.Name != "club"); i++)
            {
                Tick(s, 60);
                shots = Shots(s, "arrow");
            }
            Assert.Equal("club", f.Weapon.Def.Name, true);
            Assert.Null(f.Stowed);
            Tick(s, 300);
            Assert.Equal(shots, Shots(s, "arrow"));
        }

        [GameDataFact]
        public void WithoutAmmunitionItComesToFight()
        {
            PlaySession s = Session();
            Fighter f = Archer(s, "sbloodkin_bowman", 1600);
            f.Carried.RemoveAll(delegate(Item it) { return it.Def.Name == "arrow"; });
            Tick(s, 300);
            Assert.Equal(0, Shots(s, "arrow"));
            Assert.True(f.Mover.X < s.Hero.X + 1500);
        }

        [GameDataFact]
        public void AStaticAttackerShootsButNeverSteps()
        {
            PlaySession s = Session();
            Fighter f = Archer(s, "Bundead_zombie_bow", 1600);
            f.Static = true;
            Tick(s, 600);
            Assert.True(Shots(s, "arrow") > 0);
            f.Carried.RemoveAll(delegate(Item it) { return it.Def.Name == "arrow"; });
            float x = f.Mover.X, y = f.Mover.Y;
            Tick(s, 600);
            Assert.Equal(x, f.Mover.X, 1);
            Assert.Equal(y, f.Mover.Y, 1);
        }

        [GameDataFact]
        public void DeathDropsBothWeaponsOnce()
        {
            PlaySession s = Session();
            Fighter f = Archer(s, "Bundead_zombie_bow", 1000);
            Tick(s, 300);
            Assert.NotNull(f.Stowed);
            s.World.MapItems.Clear();
            s.Combat.Damage(f, 100000, s.Combat.Hero, new Soulbringer.Maths.Vec3(f.Mover.X, f.Mover.Y, 100));
            Assert.False(f.Alive());
            int clubs = 0, bows = 0;
            foreach (Item it in s.World.MapItems)
            {
                if (it.Def.Name == "club") clubs++;
                if (it.Def.Name == "bow") bows++;
            }
            Assert.Equal(1, clubs);
            Assert.Equal(1, bows);
        }

        [GameDataFact]
        public void TheStaticControllerCommandMarksThePerson()
        {
            PlaySession s = Session();
            Fighter f = Archer(s, "Bundead_zombie_bow", 1600);
            s.Script.Engine.ExecuteNow("StaticMeleeAttackBLands ARCHER");
            s.Script.Tick(1.0f / 60, 1.0f / 60);
            Assert.True(f.Static && f.FightsPeople);
            s.Script.Engine.ExecuteNow("MeleeAttackBLands ARCHER");
            s.Script.Tick(1.0f / 60, 1.0f / 60);
            Assert.True(f.FightsPeople && !f.Static);
        }

        // blands.s as shipped: the first ambush puts the bowmen of both sides on StaticMeleeAttackBLands, they shoot,
        // and OutOfAmmo_07 sends one into melee once its arrows are gone, not before.
        [GameDataFact]
        public void TheBloodlandsArchersShootAndFightHandToHandWhenOutOfArrows()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("blands", out scripts);
            Fighter f = s.Combat.Find("BLAND_EVIL_07");
            s.Combat.Hero.Hp = s.Combat.Hero.HpMax = 100000;
            f.Hp = f.HpMax = 100000;
            for (int i = 0; i < 200 && (!f.Static || scripts.Engine.Busy()); i++)
                PersonControlTests.Play(s, scripts, 60);
            Assert.True(f.Static && s.World.Flags.Has("gt_STATIC_07"));
            float x = f.Mover.X, y = f.Mover.Y;
            PersonControlTests.Play(s, scripts, 900);
            Assert.True(f.Static);
            Assert.True(System.Math.Abs(f.Mover.X - x) < 64 && System.Math.Abs(f.Mover.Y - y) < 64);
            Assert.Contains(s.Combat.Log, delegate(string l) { return l == "BLAND_EVIL_07 fires arrow"; });
            Assert.Contains(s.Combat.Log, delegate(string l) { return l.StartsWith("BLAND_BKIN_") && l.EndsWith(" fires arrow"); });
            f.Carried.RemoveAll(delegate(Item it) { return it.Def.Name == "arrow"; });
            for (int i = 0; i < 20 && s.World.Flags.Has("gt_STATIC_07"); i++)
                PersonControlTests.Play(s, scripts, 60);
            Assert.False(s.World.Flags.Has("gt_STATIC_07"));
            PersonControlTests.Play(s, scripts, 30);
            Assert.True(!f.Static && f.FightsPeople);
        }

        // The bow in hand stays a backpack item in the stored person; the held item is the melee weapon, neither doubled.
        [GameDataFact]
        public void LeavingTheLevelKeepsTheMeleeWeaponAsTheHeldItem()
        {
            PlaySession s = Session();
            Fighter f = Archer(s, "Bundead_zombie_bow", 1000);
            Tick(s, 300);
            Assert.NotNull(f.Stowed);
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null), null);
            SavedPerson p = s.World.Persons.Find("eriv", "ARCHER");
            Assert.Equal("club", p.Weapon.Def.Name, true);
            Assert.Equal(1, RangedActions.Count(p.Carried, "bow"));
            Assert.Equal(0, RangedActions.Count(p.Carried, "club"));
        }

        [GameDataFact]
        public void PosConditionReadsAnyPersonsBackpack()
        {
            PlaySession s = Session();
            Fighter f = Archer(s, "Bundead_zombie_bow", 1000);
            Assert.True(Condition(s, "POS-ARCHER-arrow"));
            Assert.False(Condition(s, "POS-ARCHER-bolt"));
            Assert.False(Condition(s, "POS-NOBODY_HERE-arrow"));
            f.Carried.RemoveAll(delegate(Item it) { return it.Def.Name == "arrow"; });
            Assert.False(Condition(s, "POS-ARCHER-arrow"));
        }
    }
}
