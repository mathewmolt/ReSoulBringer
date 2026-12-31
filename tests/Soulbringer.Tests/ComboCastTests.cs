// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.Text;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The combo rows that are not weapon moves: spells, item specials, missiles and items (docs/mechanics/combo-screen.md
    // A5b; ai 0x1004ecf0, ai 0x10029940).
    public class ComboCastTests
    {
        const int MinorHeal = 0x140, FireBolt = 0x122, Flare = 0x10b, Recollection = 0x12d, HealPotion = 6, Slot = 3;

        // The hero with a knife 407 units from an idle brigand with 100000 hp, every book learned, 1000 mana.
        internal static PlaySession Session(out Fighter brig)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            CombatSystem c = s.Combat;
            c.Npcs.Clear();
            s.Ground = null;
            s.Collision = null;
            s.Hero.X = s.Hero.Y = 3000;
            s.Hero.Z = 0;
            s.Invulnerable = true;
            s.World.Hp = c.Hero.Hp = 100;
            s.World.HpMax = c.Hero.HpMax = 500;
            s.World.Mana = s.World.ManaMax = 1000;
            s.World.Player.Stats.Base[4] = 100;
            foreach (string school in HudItems.Schools)
                s.World.Flags.Set("f_ATTUNED_" + school.ToUpperInvariant(), 1);
            Item knife = Item.Create(s.Items.Find("knife"), "kn", 1);
            s.World.Player.Equip[9] = knife;
            c.Hero.Weapon = knife;
            brig = c.Spawn("T", c.FindProfile("Mbrigand_Wuss"), s.Hero.X, s.Hero.Y + 407, (float)Math.PI);
            brig.Hp = brig.HpMax = 100000;
            brig.Frozen = true;   // he never strikes: no blocks, dodges or hit reactions between the rows
            c.Hero.Target = brig;
            return s;
        }

        internal static void Rows(PlaySession s, params int[] ids)
        {
            ComboBook b = s.World.Book();
            for (int i = 0; i < ids.Length; i++)
                b.DropNew(Slot, i, ids[i], 5, 0, 2);
        }

        internal static ActionDef Action(PlaySession s, int id)
        {
            foreach (ActionDef a in s.Items.Actions.All)
                if (a.Id == id) return a;
            throw new Exception("action " + id);
        }

        internal static void Tick(PlaySession s)
        {
            s.Combat.Think(1.0f / 60);
            s.HeroAnim.Tick(1.0f / 60, s.Hero);
            s.Combat.AfterHero();
        }

        static void Run(PlaySession s, float seconds)
        {
            for (int i = 0; i < 60 * seconds; i++)
                Tick(s);
        }

        // The clips the hero starts, in order, until `n` have started or the time is up.
        static List<string> Clips(PlaySession s, int n, float seconds)
        {
            List<string> got = new List<string>();
            Soulbringer.Animation.ClipRef last = s.HeroAnim.Action;
            float time = s.HeroAnim.Player.Time;
            for (int i = 0; i < 60 * seconds && got.Count < n; i++)
            {
                Tick(s);
                Soulbringer.Animation.ClipRef now = s.HeroAnim.Action;
                if (now != null && !s.HeroAnim.Player.Reverse && (now != last || s.HeroAnim.Player.Time < time))
                    got.Add(now.Name.ToLowerInvariant());
                last = now;
                time = s.HeroAnim.Player.Time;
            }
            return got;
        }

        static string Clip(PlaySession s, int move)
        {
            MeleeMove m = s.Combat.Moves.Find(move);
            return s.Motion.Resolve(m.Set, m.Entry.Clip, false).Name.ToLowerInvariant();
        }

        static string Special(PlaySession s, string name)
        {
            return s.Motion.Special(name).Name.ToLowerInvariant();
        }

        // Rows play in order; between a move and a cast the knife stays in the hand and only the stance changes
        // (COMB1/norm, NORM/comb1); mana and the potion go once, at their own row.
        [GameDataFact]
        public void ASpellAndAPotionRunBetweenWeaponMoves()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.Player.Give(Item.Create(s.Items.Find("ptn_heal_l"), "", 1));
            Rows(s, 542, FireBolt, HealPotion, 543);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Equal(new List<string> { "comb1/draw", Clip(s, 542), "comb1/norm", Special(s, "MSP_1LB1"),
                Special(s, "RNMECA1"), "norm/comb1", Clip(s, 543) }, Clips(s, 9, 40));
            Assert.Equal(985, s.World.Mana);
            Assert.Equal(165, s.World.Hp);
            Assert.Equal(0, s.World.Player.Count("ptn_heal_l"));
            Assert.Equal("knife", s.Combat.Hero.Weapon.Def.Name);
            Assert.True(s.Combat.Hero.Drawn);
            Assert.Equal("comb1", s.HeroAnim.Stance);
            Assert.Empty(s.Combat.Hero.Queue);
            Assert.False(s.Combat.HeroComboOn);
        }

        // The fire bolt flies at the combo's target, also when the player has picked someone else meanwhile.
        [GameDataFact]
        public void ASpellIsCastAtTheCombosTarget()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            Rows(s, FireBolt);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            s.Combat.Hero.Target = s.Combat.Spawn("U", s.Combat.FindProfile("Mbrigand_Wuss"), s.Hero.X - 900, s.Hero.Y, 0);
            Tick(s);
            Assert.NotNull(s.Combat.Hero.Casting);
            Assert.Equal(brig.Mover.Y, s.Combat.Hero.Casting.Y);
            Assert.Same(brig, s.Combat.Hero.Target);
            Run(s, 8);
            Assert.True(brig.Hp < brig.HpMax);
        }

        // Without the mana the row is passed over: no clip, no cost, and the next one starts.
        [GameDataFact]
        public void ASpellWithoutTheManaIsPassedOver()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.Mana = 14;
            Rows(s, 542, FireBolt, 543);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Equal(new List<string> { "comb1/draw", Clip(s, 542), Clip(s, 543) }, Clips(s, 9, 30));
            Assert.Equal(14, s.World.Mana);
        }

        // The rows from the loop mark repeat, the spell as long as there is mana, the potion as long as there is one.
        [GameDataFact]
        public void ALoopCastsUntilManaAndItemsAreGone()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.Mana = 40;   // two of 15
            s.World.Player.Give(Item.Create(s.Items.Find("ptn_heal_l"), "", 1));
            Rows(s, 542, FireBolt, HealPotion, 543);
            s.World.Book().ToggleLoop(Slot, 1);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            string bolt = Special(s, "MSP_1LB1"), drink = Special(s, "RNMECA1");
            Assert.Equal(new List<string> { "comb1/draw", Clip(s, 542), "comb1/norm", bolt, drink, "norm/comb1", Clip(s, 543),
                "comb1/norm", bolt, "norm/comb1", Clip(s, 543), Clip(s, 543), Clip(s, 543) }, Clips(s, 13, 90));
            Assert.Equal(10, s.World.Mana);
            Assert.True(s.Combat.HeroComboOn);
        }

        // A loop in which no row can be done idles with its order kept, and goes on when the mana is back.
        [GameDataFact]
        public void ALoopOfFailingRowsWaitsForMana()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.Mana = 0;
            Rows(s, FireBolt, MinorHeal);
            s.World.Book().ToggleLoop(Slot, 0);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Empty(Clips(s, 1, 10));
            Assert.True(s.Combat.HeroComboOn);
            s.World.Mana = 15;
            Assert.Equal(new List<string> { Special(s, "MSP_1LB1") }, Clips(s, 1, 5));
        }

        // A dead target is not found: no row starts, not even a spell on the hero himself, and the order stays.
        [GameDataFact]
        public void NoRowStartsWhenTheTargetIsDead()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            Rows(s, FireBolt, MinorHeal, 542);
            s.World.Book().ToggleLoop(Slot, 0);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Single(Clips(s, 1, 5));
            brig.Hp = 0;
            brig.Dead = true;
            Assert.Empty(Clips(s, 1, 15));
            Assert.True(s.Combat.HeroComboOn);
        }

        // No range is checked for a cast row and nothing is walked.
        [GameDataFact]
        public void ACastRowIsDoneFromWhereTheHeroStands()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            brig.Mover.Y = s.Hero.Y + 3000;
            Rows(s, MinorHeal, FireBolt);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            for (int i = 0; i < 600; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.Equal(1000 - 20 - 15, s.World.Mana);
            Assert.Equal(125, s.World.Hp);
            Assert.True(Math.Abs(s.Hero.X - 3000) < 1 && Math.Abs(s.Hero.Y - 3000) < 1);
        }

        // Flare is aimed at the ground: the first time the row waits for a click, then every later one uses that point.
        [GameDataFact]
        public void ACursorSpellWaitsForOneClickAndKeepsThePoint()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            Rows(s, Flare, MinorHeal);
            s.World.Book().ToggleLoop(Slot, 0);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Empty(Clips(s, 1, 3));
            Assert.Equal(Flare, s.Combat.PendingSpell.Id);
            Assert.Equal(CursorMode.Spell, Interactor.CursorFor(s, new InteractTarget()));
            s.Combat.PendingSpell = null;                             // the HUD's cancel: the row asks again
            Tick(s);
            Assert.NotNull(s.Combat.PendingSpell);
            Assert.True(s.Combat.HeroAimSpell(null, 3300.7f, 3400.2f));
            Assert.Null(s.Combat.PendingSpell);
            Assert.Null(s.Combat.Hero.Casting);                       // the click only stores the point
            Assert.True(s.Combat.HeroComboOn);
            Tick(s);
            Assert.Equal(3300, s.Combat.Hero.Casting.X);
            Assert.Equal(3400, s.Combat.Hero.Casting.Y);
            Assert.Equal(3, Clips(s, 3, 30).Count);                   // heal, flare, heal: no second click
            Assert.Null(s.Combat.PendingSpell);
            s.Combat.HeroMoveInterrupt();
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Tick(s);
            Assert.Equal(Flare, s.Combat.Hero.Casting.Action.Id);     // nor for the next run
        }

        // Another order takes the combo's cursor away with the combo.
        [GameDataFact]
        public void WalkingEndsAWaitingComboAndItsCursor()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            Rows(s, Flare);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Tick(s);
            Assert.NotNull(s.Combat.PendingSpell);
            s.Combat.HeroMoveInterrupt();
            Assert.Null(s.Combat.PendingSpell);
            Assert.False(s.Combat.HeroComboOn);
            Assert.Empty(Clips(s, 1, 2));
        }

        // Death's Recollection asks for a body; the clicked cast is an order of its own and replaces the combo.
        [GameDataFact]
        public void RecollectionInAComboEndsItWithTheClick()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            Fighter corpse = s.Combat.Spawn("CORPSE", new CharacterProfile { Name = "corpse" }, s.Hero.X + 300, s.Hero.Y, 0);
            corpse.Hp = 0;
            corpse.Dead = true;
            Rows(s, Recollection, MinorHeal);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Tick(s);
            Assert.Equal(Recollection, s.Combat.PendingSpell.Id);
            Assert.True(s.Combat.HeroAimSpell(corpse, 0, 0));
            Assert.Equal(Recollection, s.Combat.Hero.Casting.Action.Id);
            Assert.False(s.Combat.HeroComboOn);
            Assert.Empty(Clips(s, 1, 12));                            // the heal never follows
            Assert.Equal(995, s.World.Mana);
        }

        // A key asks for its door every time; used up, its row is passed over and the combo goes on.
        [GameDataFact]
        public void AKeyRowWaitsForItsDoor()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.Player.Give(Item.Create(s.Items.Find("tower_key"), "", 1));
            Rows(s, 32, MinorHeal);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Empty(Clips(s, 1, 2));
            Assert.Equal(32, s.ArmedAction.Id);
            s.ArmedAction = null;                                     // the click on the door: KeyUse takes the key
            s.World.Player.Remove("tower_key", 1);
            Assert.Equal(new List<string> { Special(s, "MSP_PER2") }, Clips(s, 1, 3));
            Assert.Null(s.ArmedAction);
        }

        // An arrow row brings its own bow into the hand and shoots; the next weapon move draws the knife again. Out of
        // arrows, or without the bow, it is passed over.
        [GameDataFact]
        public void AnArrowRowShootsWithTheBowItCameFrom()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            Item other = Item.Create(s.Items.Find("longbow"), "", 1), bow = Item.Create(s.Items.Find("bow"), "", 1);
            s.World.Player.Give(other);
            s.World.Player.Give(bow);
            s.World.Player.Give(Item.Create(s.Items.Find("arrow"), "", 1));
            ComboBook b = s.World.Book();
            b.DropNew(Slot, 0, 542, 5, 0, 2);
            b.DropNew(Slot, 1, 220, bow.Def.Group, bow.Def.Record, 2);
            b.DropNew(Slot, 2, 543, 5, 0, 2);
            b.ToggleLoop(Slot, 1);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Equal(new List<string> { "comb1/draw", Clip(s, 542), "comb1/undraw", Special(s, "MBW_SLN1") }, Clips(s, 4, 30));
            Assert.Same(bow, s.Combat.Hero.Weapon);
            Assert.Equal(new List<string> { "comb1/draw", Clip(s, 543), Clip(s, 543) }, Clips(s, 3, 40));
            Assert.Equal(0, s.World.Player.Count("arrow"));
            s.World.Player.Give(Item.Create(s.Items.Find("arrow"), "", 1));
            s.World.Player.Remove("bow", 0);
            Assert.Equal(new List<string> { Clip(s, 543), Clip(s, 543) }, Clips(s, 2, 30));
            Assert.Equal(1, s.World.Player.Count("arrow"));
        }

        // The last bomb leaves the hand, the rows after it still run.
        [GameDataFact]
        public void TheRowsAfterTheLastBombStillRun()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.Player.Give(Item.Create(s.Items.Find("hurt_bomb"), "", 1));
            Rows(s, 22, MinorHeal, 542);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Equal(new List<string> { Special(s, "RNMEDK1"), Special(s, "MSP_PER2"), "comb1/draw", Clip(s, 542) }, Clips(s, 9, 40));
            Assert.Equal(0, s.World.Player.Count("hurt_bomb"));
        }

        // A scroll is read once, at its row, and used up.
        [GameDataFact]
        public void AScrollRowReadsTheScroll()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.Player.Give(Item.Create(s.Items.Find("mscroll_strength"), "", 1));
            Rows(s, 54, 54, MinorHeal);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Equal(new List<string> { Special(s, "MS2JA1"), Special(s, "MSP_PER2") }, Clips(s, 9, 30));
            Assert.Equal(0, s.World.Player.Count("mscroll_strength"));
            Assert.Equal(1000 - 20, s.World.Mana);
        }

        // The fire sword's own special: the sword is drawn first, then he goes to NORM and strikes the flame.
        [GameDataFact]
        public void AnItemSpecialTakesItsWeaponInHand()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            Rows(s, 400, 542);
            Assert.True(s.Combat.HeroRunCombo(Slot));                 // not carried: passed over
            Assert.Equal(new List<string> { "comb1/draw", Clip(s, 542) }, Clips(s, 9, 15));
            PlaySession t = Session(out brig);
            t.World.Player.Give(Item.Create(t.Items.Find("firesword"), "", 1));
            Rows(t, 400);
            Assert.True(t.Combat.HeroRunCombo(Slot));
            string set = t.Combat.Moves.SetOf("firesword");
            Assert.Equal(new List<string> { set + "/draw", set + "/norm", Special(t, "MSP_1LB1") }, Clips(t, 9, 15));
            Assert.Equal("firesword", t.Combat.Hero.Weapon.Def.Name);
        }

        // A spell cast from the HUD, and movement during the clip, replace the combo like any other order.
        [GameDataTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnotherOrderReplacesTheRowsLeft(bool walk)
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            Rows(s, MinorHeal, FireBolt, 542);
            s.World.Book().ToggleLoop(Slot, 0);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Assert.Single(Clips(s, 1, 3));
            if (walk)
                Assert.True(s.Combat.HeroMoveInterrupt());
            else
            {
                while (s.Combat.Hero.Busy())
                    s.HeroAnim.Tick(1.0f / 60, s.Hero);
                Assert.True(s.Combat.HeroUseSpell(Action(s, MinorHeal)));
            }
            Assert.False(s.Combat.HeroComboOn);
            Assert.Empty(s.Combat.Hero.Queue);
            Assert.Empty(Clips(s, 1, 10));
        }

        // A move clicked in the HUD replaces the combo: the spell and the arrow still waiting are not done.
        [GameDataFact]
        public void AClickedMoveDropsTheCastRowsLeft()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.Player.Give(Item.Create(s.Items.Find("bow"), "", 1));
            s.World.Player.Give(Item.Create(s.Items.Find("arrow"), "", 2));
            Rows(s, 542, FireBolt, 220, MinorHeal);
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Clips(s, 2, 10);
            Assert.True(s.Combat.HeroUseMove(Action(s, 543)));
            Assert.Equal(new List<string> { Clip(s, 543) }, Clips(s, 9, 20));
            Assert.Equal(1000, s.World.Mana);
            Assert.Equal(2, s.World.Player.Count("arrow"));
        }

        // Rows and the clicked point go through an original save and run after it is loaded.
        [GameDataFact]
        public void AClickedMoveReplacesTheWholeCombo()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            CombatSystem c = s.Combat;
            Assert.True(c.HeroCombo(new List<int> { 542, 542, 542, 542 }, 0));
            Run(s, 1);
            Assert.True(c.HeroComboOn);
            Assert.True(c.Enqueue(c.Hero, 543));
            Assert.Equal(new[] { 543 }, c.Hero.Queue);
            Assert.False(c.HeroComboOn);
            Assert.Null(c.HeroLoopMoves);
            Assert.True(c.Enqueue(c.Hero, 542));   // NF-008: one move waits, the newest
            Assert.Equal(new[] { 542 }, c.Hero.Queue);
        }

        [GameDataFact]
        public void ALoadEndsARunningCombo()
        {
            Fighter brig;
            PlaySession s = Session(out brig);
            CombatSystem c = s.Combat;
            Assert.True(c.HeroCombo(new List<int> { 542, MinorHeal }, 0));
            Run(s, 1);
            Assert.True(c.HeroComboOn);
            HeroRestore.Apply(c, s.World);
            Assert.False(c.HeroComboOn);
            c.Hero.Target = brig;
            int mana = s.World.Mana;
            Run(s, 6);
            Assert.Equal(mana, s.World.Mana);
            Assert.Null(c.Hero.Current);
        }

        [GameDataFact]
        public void ASavedMixedComboRunsAfterTheLoad()
        {
            string dir = Path.Combine(SampleSaves.Dir(), "start", "save", "save0");
            if (!File.Exists(Path.Combine(dir, SaveGameFiles.MainName)))
                return;   // no samples on this machine
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            SaveGameFiles file = SaveGameFiles.ReadDirectory(dir);
            byte[] misc = (byte[])file.Main.Misc.Clone();
            WorldState w = WorldState.NewGame(fs);
            OriginalSave.Load(file, cat, w);
            HeroSave.Apply(w, file);
            Assert.Equal(misc, file.Main.Misc);                       // untouched: byte for byte
            ComboBook b = w.Book();
            for (int i = b.Length(Slot); i > 0; i--)
                b.Remove(Slot, 0);
            b.DropNew(Slot, 0, Flare, 0, 0, 0);
            b.DropNew(Slot, 1, HealPotion, 1, 7, 2);
            b.DropNew(Slot, 2, 542, 5, 0, 2);
            b.ToggleLoop(Slot, 1);
            w.ComboPointX = 3300;
            w.ComboPointY = 3400;
            w.ComboPointSet = 1;
            HeroSave.Apply(w, file);
            SaveGameFiles again = SaveGameFiles.Read(file.Main.Write(), file.Script.Write(), file.Ai);
            for (int i = 6; i < misc.Length; i++)
                Assert.Equal(misc[i], again.Main.Misc[i]);
            WorldState back = WorldState.NewGame(fs);
            OriginalSave.Load(again, cat, back);
            Assert.Equal(new[] { Flare, HealPotion, 542 }, back.Combos[Slot]);
            Assert.Equal(1, back.Book().Loop(Slot));

            Fighter brig;
            PlaySession s = Session(out brig);
            s.World.ComboBook = back.ComboBook;
            s.World.Combos = s.Combat.Combos = back.Combos;
            s.World.ComboPointX = back.ComboPointX;
            s.World.ComboPointY = back.ComboPointY;
            s.World.ComboPointSet = back.ComboPointSet;
            Assert.True(s.Combat.HeroRunCombo(Slot));
            Tick(s);
            Assert.Equal(Flare, s.Combat.Hero.Casting.Action.Id);
            Assert.Equal(3300, s.Combat.Hero.Casting.X);
            Assert.Equal(new List<string> { "comb1/draw", Clip(s, 542) }, Clips(s, 2, 15));   // no potion carried: passed over
        }
    }
}
