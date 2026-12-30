// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    public class MagicTests
    {
        [Theory]
        [InlineData(0, 0, -45)]
        [InlineData(0, 32767, -59)]
        [InlineData(0.4f, 32767, 0)]
        [InlineData(0.5f, 0, 0)]
        [InlineData(1, 0, 45)]
        [InlineData(1, 32767, 59)]
        public void ElementalDamageCanAbsorbAndHeal(float resistance, int random, int delta)
        {
            Assert.Equal(delta, SpellRules.ElementalDelta(20, resistance, random));
        }

        [Fact]
        public void CostWheelUsesAirEarthBitOrderAndSpillsDrain()
        {
            float[] shares = { 0.2f, 0.2f, 0.2f, 0.2f, 0.2f };
            SpellRules.Award(shares, 1, 15); // Air -> drains Spirit
            Assert.Equal(0.202f, shares[SpellRules.Air], 5);
            Assert.Equal(0.198f, shares[SpellRules.Spirit], 5);
            SpellRules.Award(shares, 2, 15); // Earth -> drains Air
            Assert.Equal(0.202f, shares[SpellRules.Earth], 5);
            Assert.Equal(0.200f, shares[SpellRules.Air], 5);
            shares = new float[] { 0.2f, 0.2f, 0.001f, 0.2f, 0.399f };
            SpellRules.Award(shares, 1, 15);
            Assert.Equal(0, shares[SpellRules.Spirit]);
            Assert.Equal(0.399f, shares[SpellRules.Fire], 5);
            Assert.Equal(0.199f, shares[SpellRules.Water], 5);
        }

        [Theory]
        [InlineData(90, 100, 25, 100)]
        [InlineData(-10, 100, 5, 0)]
        [InlineData(110, 100, 25, 100)]
        public void ManaRestorationHasBothClamps(int mana, int maximum, int amount, int result)
        {
            Assert.Equal(result, SpellRules.RestoreMana(mana, maximum, amount));
        }

        static PlaySession Session()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.Combat.Npcs.Clear();
            s.Ground = null;
            s.Collision = null;
            s.Hero.X = s.Hero.Y = 2000;
            s.Hero.Z = 0;
            s.World.Hp = s.Combat.Hero.Hp = 10;
            s.World.HpMax = s.Combat.Hero.HpMax = 500;
            s.World.Player.Stats.Base[4] = 100;
            s.World.Mana = 1000;
            s.World.ManaMax = 1000;
            return s;
        }

        static ActionDef Action(PlaySession s, int id)
        {
            foreach (ActionDef action in s.Items.Actions.All)
                if (action.Id == id) return action;
            throw new Exception("Missing action " + id);
        }

        static void Tick(PlaySession s, int count)
        {
            for (int i = 0; i < count; i++)
            {
                s.Combat.Think(1f / 60);
                s.HeroAnim.Tick(1f / 60, s.Hero);
                s.Combat.AfterHero();
            }
        }

        [GameDataFact]
        public void MinorHealReleasesOnceAndPaysOnlyAtRelease()
        {
            PlaySession s = Session();
            ActionDef a = Action(s, 0x140);
            Assert.False(HudActions.Run(s, a));
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            Assert.True(HudActions.Run(s, a));
            Assert.Equal(1000, s.World.Mana);
            Assert.Equal(10, s.World.Hp);
            Tick(s, 600);
            Assert.Equal(35, s.World.Hp);
            Assert.Equal(980, s.World.Mana);
            Assert.Contains(s.Sounds, r => r.Index == SpellRules.Sound(0x140));
        }

        [GameDataFact]
        public void CastingRechecksManaAndInterruptsBeforeRelease()
        {
            PlaySession s = Session();
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            Assert.True(HudActions.Run(s, Action(s, 0x140)));
            s.World.Mana = 0;
            Tick(s, 600);
            Assert.Equal(10, s.World.Hp);
            s.World.Mana = 1000;
            Assert.True(HudActions.Run(s, Action(s, 0x140)));
            Assert.True(s.Combat.HeroMoveInterrupt());
            Tick(s, 600);
            Assert.Equal(1000, s.World.Mana);
            Assert.Equal(10, s.World.Hp);
        }

        [GameDataFact]
        public void HealArmsModeTenAndTargetsClickedPersonWithoutLearningFromBook()
        {
            PlaySession s = Session();
            ActionDef a = Action(s, 0x142);
            SpellBookScreen book = new SpellBookScreen(s.Items, 9);
            Assert.Equal(5, book.Spells.Count);
            Item medicineBook = Item.Create(s.Items.Find("medicines_book"), "", 1);
            foreach (HudEntry entry in HudItems.EntriesFor(medicineBook, s.Items, 1000))
                if (entry.Action.Id == 0x146) Assert.False(entry.Disabled); // Cure now has its original release handler.
            Assert.False(s.World.Flags.Has("f_ATTUNED_MEDICINES"));
            s.World.Flags.Set("f_ATTUNED_MEDICINES", 1);
            Assert.True(HudActions.Run(s, a));
            Assert.Same(a, s.Combat.PendingSpell);
            Assert.Equal(10, (int)Interactor.CursorFor(s, new InteractTarget()));
            Assert.False(s.Combat.HeroAimSpell(null, 10, 10));
            Assert.True(s.Combat.HeroAimSpell(s.Combat.Hero, 0, 0));
            Tick(s, 600);
            Assert.Equal(130, s.World.Hp);
            Assert.Equal(920, s.World.Mana);
        }

        [Fact]
        public void ARayMeetsACapsuleOnlyWithinItsRadiusAndInFront()
        {
            var a = new Soulbringer.Maths.Vec3(0, 0, 0); var b = new Soulbringer.Maths.Vec3(0, 0, 100);
            var forward = new Soulbringer.Maths.Vec3(0, 1, 0); var up = new Soulbringer.Maths.Vec3(0, 0, 1);
            Assert.Equal(200, Picking.RayCapsule(new Soulbringer.Maths.Vec3(20, -200, 50), forward, a, b, 24), 3);
            Assert.Equal(float.MaxValue, Picking.RayCapsule(new Soulbringer.Maths.Vec3(25, -200, 50), forward, a, b, 24));
            Assert.Equal(200, Picking.RayCapsule(new Soulbringer.Maths.Vec3(0, -200, 120), forward, a, b, 24), 3);            // past the end, within the radius
            Assert.Equal(float.MaxValue, Picking.RayCapsule(new Soulbringer.Maths.Vec3(0, -200, 125), forward, a, b, 24));
            Assert.Equal(float.MaxValue, Picking.RayCapsule(new Soulbringer.Maths.Vec3(0, 200, 50), forward, a, b, 24));      // behind
            Assert.Equal(200, Picking.RayCapsule(new Soulbringer.Maths.Vec3(10, 0, -200), up, a, b, 24), 3);                  // along the axis
        }

        // A view ray from behind and above the hero through a point beside / on the hero's chest.
        static InteractTarget LookAtHero(PlaySession s, float beside)
        {
            Soulbringer.Maths.Vec3 eye = new Soulbringer.Maths.Vec3(s.Hero.X + beside, s.Hero.Y - 600, s.Hero.Z + 400);
            float dy = 600, dz = -300, length = (float)Math.Sqrt(dy * dy + dz * dz);
            return Interactor.Pick(s, eye, new Soulbringer.Maths.Vec3(0, dy / length, dz / length));
        }

        // was: ui_hover_test_character (0x508c68): the player is under the cursor only while flag 0x2a98750 is set
        [GameDataFact]
        public void AWaitingSpellCanBeClickedOntoTheHero()
        {
            PlaySession s = Session();
            s.World.Flags.Set("f_ATTUNED_MEDICINES", 1);
            Tick(s, 2);
            Assert.NotSame(s.Combat.Hero, LookAtHero(s, 0).Fighter);         // no spell waiting: the click goes past the hero
            Assert.True(HudActions.Run(s, Action(s, 0x120)));                // Cauterise, nobody selected
            Assert.NotNull(s.Combat.PendingSpell);
            Assert.Null(LookAtHero(s, 80).Fighter);                          // beside the figure
            Assert.Null(LookAtHero(s, -80).Fighter);
            InteractTarget own = LookAtHero(s, 0);
            Assert.Same(s.Combat.Hero, own.Fighter);
            int before = s.World.Hp;
            Interactor.Activate(s, own);
            Assert.Null(s.Combat.PendingSpell);
            Assert.Same(s.Combat.Hero, s.Combat.Hero.Casting.Target);
            Tick(s, 600);
            Assert.NotEqual(before, s.World.Hp);
            Assert.NotSame(s.Combat.Hero, LookAtHero(s, 0).Fighter);         // cast: the own figure is no target any more
        }

        [GameDataFact]
        public void AHiddenHeroIsNoTargetForAWaitingSpell()
        {
            PlaySession s = Session();
            s.World.Flags.Set("f_ATTUNED_MEDICINES", 1);
            new Soulbringer.Scripting.ScriptWorld(s);
            Tick(s, 2);
            Assert.True(HudActions.Run(s, Action(s, 0x120)));
            Assert.Same(s.Combat.Hero, LookAtHero(s, 0).Fighter);
            s.Script.HeroInvisible = true;
            Assert.NotSame(s.Combat.Hero, LookAtHero(s, 0).Fighter);
        }

        // Death's Recollection is refused on a living person (OB-014), so the hero is not in its way; a ground spell lands at the hero's feet.
        [GameDataFact]
        public void TheHeroTakesOnlyTheSpellsThatFit()
        {
            PlaySession s = Session();
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            Tick(s, 2);
            Assert.True(HudActions.Run(s, Action(s, 0x12d)));
            Assert.NotSame(s.Combat.Hero, LookAtHero(s, 0).Fighter);
            s.Combat.OriginalLivingRecollection = true;
            Assert.Same(s.Combat.Hero, LookAtHero(s, 0).Fighter);
            s.Combat.OriginalLivingRecollection = false;
            Assert.True(HudActions.Run(s, Action(s, 0x122)));
            Interactor.Activate(s, LookAtHero(s, 0));
            Assert.Null(s.Combat.PendingSpell);
            Assert.Equal(s.Hero.X, s.Combat.Hero.Casting.X, 1);
            Assert.Equal(s.Hero.Y, s.Combat.Hero.Casting.Y, 1);
        }

        [GameDataFact]
        public void BookPanelUsesOriginalArtRowsAndLocalizedDescriptions()
        {
            PlaySession s = Session();
            SpellBookScreen book = new SpellBookScreen(s.Items, 4);
            Assert.Equal("screens/qst_u", book.Background);
            Assert.Equal(5, book.Spells.Count);
            Assert.Equal(125 * 640f / 768, SpellBookScreen.Row(0).X0);
            ActionDef a = Action(s, 0x140);
            Assert.NotEqual(a.DescKey, s.Items.ActionDescription(a));
            UiInput click = new UiInput();
            click.Click = true;
            click.PointerX = SpellBookScreen.Row(0).X0 + 2;
            click.PointerY = SpellBookScreen.Row(0).Y0 + 2;
            book.Handle(click);
            Assert.Equal(0, book.Detail);
        }

        [GameDataFact]
        public void ProfileAbilitiesAndElementalResistancesComeFromData()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            var profiles = CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat"));
            CharacterProfile p = null;
            foreach (CharacterProfile profile in profiles)
                if (profile.Name == "Erev_Lilith") p = profile;
            Assert.NotNull(p);
            Assert.Single(p.Abilities);
            Assert.Equal(319, p.Abilities[0].Id);
            Assert.Equal(250, p.Abilities[0].Near);
            Assert.Equal(2500, p.Abilities[0].Far);
            Assert.Equal(35, p.Abilities[0].Delay);
            Assert.Equal(1, p.Elements[3]);
        }

        [Fact]
        public void BuffRefreshDoesNotStackAndExpiresInFxUnits()
        {
            var modifiers = new System.Collections.Generic.List<Soulbringer.Progress.StatModifier>();
            SpellModifiers.Apply(modifiers, "P", 0x112);
            Assert.Single(modifiers);
            Assert.Equal(40, modifiers[0].Armour(0));
            SpellModifiers.Tick(modifiers, 100);
            SpellModifiers.Apply(modifiers, "P", 0x112);
            Assert.Single(modifiers);
            Assert.Equal(1485, BitConverter.ToSingle(modifiers[0].Raw, 0x48));
            SpellModifiers.Tick(modifiers, 1485);
            Assert.Empty(modifiers);
            SpellModifiers.Apply(modifiers, "P", 0x136);
            Assert.Equal(-20, modifiers[0].Attr(1));
            Soulbringer.Formats.Save.SaveBytes.SetFloat(modifiers[0].Raw, 0x48, 0);
            SpellModifiers.Tick(modifiers, 100);
            Assert.Single(modifiers); // original timer sentinel 0 is permanent
            Soulbringer.Formats.Save.SaveBytes.SetFloat(modifiers[0].Raw, 0x48, -1);
            SpellModifiers.Tick(modifiers, 1);
            Assert.Empty(modifiers);
        }

        [GameDataFact]
        public void FireBoltKillingBlowAwardsExperienceButCastingOnlyChangesSchoolAffinity()
        {
            PlaySession s = Session();
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            CharacterProfile profile = new CharacterProfile { Name = "target" };
            profile.Numbers[0] = 11;
            profile.Numbers[2] = profile.Numbers[3] = 1;
            profile.Elements[2] = 0;   // fire
            Fighter t = s.Combat.Spawn("TARGET", profile, s.Hero.X + 450, s.Hero.Y, 0);
            uint before = s.World.Experience;
            Assert.True(HudActions.Run(s, Action(s, 0x122)));
            Assert.True(s.Combat.HeroAimSpell(null, s.Hero.X + 900, s.Hero.Y));
            Assert.Equal(before, s.World.Experience);
            Tick(s, 600);
            Assert.True(t.Dead);
            Assert.Equal(before + 11u, s.World.Experience);
        }

        [GameDataFact]
        public void FireBoltSnapshotsGroundTargetAndCanHitAnotherBody()
        {
            PlaySession s = Session();
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            CharacterProfile profile = new CharacterProfile();
            profile.Name = "target";
            profile.Numbers[2] = profile.Numbers[3] = 500;
            profile.Ints[0] = 0;
            profile.Elements[2] = 0;   // fire
            Fighter blocker = s.Combat.Spawn("BLOCKER", profile, s.Hero.X + 450, s.Hero.Y, 0);
            blocker.Ai = FighterAi.None;
            Assert.True(HudActions.Run(s, Action(s, 0x122)));
            Assert.True(s.Combat.HeroAimSpell(null, s.Hero.X + 900, s.Hero.Y));
            Tick(s, 600);
            Assert.Equal(985, s.World.Mana);
            Assert.True(blocker.Hp < 500);
            Assert.Empty(s.Combat.MagicProjectiles);
            Assert.Contains(s.Sounds, r => r.Index == 0x308);
        }

        [GameDataFact]
        public void NpcHealingUsesAbilityWithoutPlayerManaAndBeforeOffence()
        {
            PlaySession s = Session();
            CharacterProfile profile = new CharacterProfile();
            profile.Name = "healer";
            profile.Numbers[2] = 500;
            profile.Numbers[3] = 50;
            CharacterAbility ability = new CharacterAbility();
            ability.Id = 0x140;
            ability.Kind = "Healing";
            ability.Far = 5000;
            ability.Delay = 100;
            profile.Abilities.Add(ability);
            Fighter npc = s.Combat.Spawn("HEALER", profile, s.Hero.X + 400, s.Hero.Y, 0);
            npc.Ai = FighterAi.Attack;
            s.Combat.Think(1f / 60);
            Assert.NotNull(npc.Casting);
            Assert.Equal(0x140, npc.Casting.Action.Id);
            for (int i = 0; i < 600; i++)
            {
                s.Combat.Think(1f / 60);
                s.Combat.AfterHero();
            }
            Assert.Equal(75, npc.Hp);
            Assert.Equal(1000, s.World.Mana);
        }

        [Fact]
        public void SavingModifiersPreservesOtherPersonsOrderAndTail()
        {
            var save = new Soulbringer.Formats.Save.SaveMainFile();
            save.Misc = new byte[14 + 3 * 0x4c + 12];
            Soulbringer.Formats.Save.SaveBytes.SetInt(save.Misc, 10, 3);
            string[] names = { "P", "NPC", "P" };
            for (int i = 0; i < 3; i++)
                Soulbringer.Formats.Save.SaveBytes.SetString(save.Misc, 14 + i * 0x4c, 16, names[i]);
            save.Misc[save.Misc.Length - 1] = 123;
            WorldState world = new WorldState();
            foreach (var modifier in OriginalSave.Modifiers(save))
                if (modifier.Name == "P") world.Player.Stats.Modifiers.Add(modifier);
            byte[] before = (byte[])save.Misc.Clone();
            MagicSave.Apply(world, save);
            Assert.Equal(before, save.Misc);
            SpellModifiers.Apply(world.Player.Stats.Modifiers, "P", 0x10a);
            MagicSave.Apply(world, save);
            Assert.Equal(4, Soulbringer.Formats.Save.SaveBytes.GetInt(save.Misc, 10));
            Assert.Equal("NPC", OriginalSave.Modifiers(save)[1].Name);
            Assert.Equal(123, save.Misc[save.Misc.Length - 1]);
        }

        [GameDataFact]
        public void DreamsFamilyIncludesLobbedFlareAndCorpseRecollection()
        {
            PlaySession s = Session();
            s.World.Flags.Set("f_ATTUNED_DREAMS", 1);
            foreach (ActionDef action in s.Items.Actions.ForSchool("dreams"))
                Assert.True(SpellRules.Supported(action.Id));
            Assert.True(HudActions.Run(s, Action(s, 0x10b)));
            Assert.True(s.Combat.HeroAimSpell(null, s.Hero.X + 500, s.Hero.Y));
            Tick(s, 600);
            Assert.Equal(992, s.World.Mana);
            Assert.Single(s.Combat.MagicProjectiles);
            Assert.True(s.Combat.MagicProjectiles[0].Resting);
            Assert.Equal(10, s.World.Hp);
            new Soulbringer.Scripting.ScriptWorld(s);
            CharacterProfile profile = new CharacterProfile();
            profile.Name = "corpse";
            profile.DeadReaction = "DR_TEST";
            profile.Numbers[2] = profile.Numbers[3] = 100;
            Fighter corpse = s.Combat.Spawn("CORPSE", profile, s.Hero.X + 300, s.Hero.Y, 0);
            corpse.Hp = 0;
            corpse.Dead = true;
            Assert.True(HudActions.Run(s, Action(s, 0x12d)));
            Assert.True(s.Combat.HeroAimSpell(corpse, 0, 0));
            Tick(s, 600);
            Assert.Contains("i_DR_TEST", s.Script.Engine.Messages.Queue);
            Assert.Equal(0, corpse.Hp);
            Assert.Equal(987, s.World.Mana);
        }
    }
}
