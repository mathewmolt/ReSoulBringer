// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/hud-actions.md: the HUD item selector, its action column and executing actions.
    public class HudActionTests
    {
        static PlaySession StartEriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            PlaySession s = PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
            s.World.Player.Backpack = new Item[Inventory.BackpackSlots];
            s.World.Player.Equip = new Item[Inventory.EquipSlots];
            return s;
        }

        static Hud BindHud(PlaySession s)
        {
            Hud hud = new Hud();
            hud.Inv = s.World.Player;
            hud.Catalog = s.Items;
            hud.Flags = s.World.Flags;
            hud.Run = delegate(Soulbringer.Formats.Items.ActionDef a) { return HudActions.Run(s, a); };
            return hud;
        }

        static List<string> Labels(HudItems h)
        {
            List<string> l = new List<string>();
            foreach (HudEntry e in h.Entries)
                l.Add(e.Label);
            return l;
        }

        // Seen in the original on 2026-12-30: its first save's mace lies in a bag, and weapons handed out loose come before it.
        [GameDataFact]
        public void LooseItemsAreListedBeforeThoseInBags()
        {
            PlaySession s = StartEriv();
            Item bag = Item.Create(s.Items.Find("backpack"), "", 1);
            Assert.True(Inventory.AddInto(bag, Item.Create(s.Items.Find("mace"), "", 1)));
            s.World.Player.Backpack[0] = bag;
            s.World.Player.Backpack[1] = Item.Create(s.Items.Find("bladechain"), "", 1);
            s.World.Player.Backpack[2] = Item.Create(s.Items.Find("katana"), "", 1);
            Hud hud = BindHud(s);
            hud.Items.SwitchMode(3, s.World.Player, s.Items, s.World.Flags);
            Assert.Equal(new[] { "bladechain", "katana", "mace" }, hud.Items.List.ConvertAll(i => i.Def.Name));
        }

        [GameDataFact]
        public void ListsFollowTheItemKinds()
        {
            PlaySession s = StartEriv();
            ItemCatalog cat = s.Items;
            Assert.Equal(2, cat.Find("apple").Kind);          // food: list 4
            Assert.Equal(1, cat.Find("allis_key").Kind);      // misc: list 5
            Assert.Equal(3, cat.Find("longsword").Kind);      // melee: list 3
            Assert.Equal(4, cat.Find("ptn_heal_l").Kind);     // potions and scrolls: list 0
        }

        [GameDataFact]
        public void AppleShowsEatAndEatingHealsWithItsSound()
        {
            PlaySession s = StartEriv();
            s.World.Player.Give(Item.Create(s.Items.Find("apple"), "", 2));
            s.World.Hp = 50;
            Hud hud = BindHud(s);
            hud.Items.SwitchMode(4, hud.Inv, hud.Catalog, hud.Flags);
            Assert.Equal("apple", hud.Items.Current().Def.Name);
            Assert.Equal(new List<string> { "Eat" }, Labels(hud.Items));
            Assert.True(hud.Activate(0));
            Assert.Equal(70, s.World.Hp);
            Assert.Equal(1, s.World.Player.Count("apple"));
            Assert.Contains(s.Sounds, delegate(SoundRequest r) { return r.Index == 0x33; });   // WAV_DA0 eat1.wav
            Assert.True(hud.Activate(0));
            Assert.Null(hud.Items.Current());                  // the last apple is gone: the list is empty
            Assert.Null(hud.Items.EntryAt(0));
        }

        [GameDataFact]
        public void WeaponListsItsMovesAndTheyQueue()
        {
            PlaySession s = StartEriv();
            s.World.Player.Give(Item.Create(s.Items.Find("longsword"), "", 1));
            Hud hud = BindHud(s);
            hud.Items.SwitchMode(3, hud.Inv, hud.Catalog, hud.Flags);
            // longsword 547..551 gate at combat 0/18/19/20/22: a new hero (9) sees the first; the rest stay as
            // blank disabled rows in place (0x41ea30), and ui_try_select_slot (0x422434) cannot select them
            List<HudEntry> es = hud.Items.Entries;
            // + the hidden finishing moves 685/686 (gate 9999, "#"): blank rows 5..6, past the visible column
            Assert.Equal(7, es.Count);
            Assert.True(es[5].Hidden && es[6].Hidden);
            Assert.False(es[0].Hidden);
            Assert.False(string.IsNullOrEmpty(es[0].Label));
            for (int i = 1; i < 5; i++)
            {
                Assert.True(es[i].Hidden);
                Assert.True(es[i].Disabled);
                Assert.Equal("", es[i].Label);
                Assert.Equal(547 + i, es[i].Action.Id);
                Assert.False(hud.Activate(i));
            }
            Assert.Equal(0, hud.Items.Slot[3]);
            Assert.Equal(HudActionKind.Move, HudItems.KindOf(hud.Items.Entries[0].Action));
            List<HudEntry> high = HudItems.EntriesFor(Item.Create(s.Items.Find("longsword"), "", 1), s.Items, 1000, 22, 0);
            Assert.Equal(7, high.Count);
            for (int i = 0; i < 5; i++)
                Assert.False(high[i].Hidden);
            Assert.True(hud.Activate(0));     // the move joins the hero's attack queue (combat-melee.md)
            Assert.Single(s.Combat.Hero.Queue);
        }

        // A weapon carried inside a sack: the melee list shows it (lists recurse into bags, hud-actions.md A1) and its
        // move readies it like one loose in the backpack (playtest 2026-11-03: listed, but the move did nothing).
        [GameDataFact]
        public void WeaponInASackListsAndReadies()
        {
            PlaySession s = StartEriv();
            Item sack = Item.Create(s.Items.Find("sack2"), "", 1);
            Item sword = Item.Create(s.Items.Find("longsword"), "", 1);
            Assert.True(Inventory.AddInto(sack, sword));
            s.World.Player.Give(sack);
            Hud hud = BindHud(s);
            hud.Items.SwitchMode(3, hud.Inv, hud.Catalog, hud.Flags);
            Assert.Same(sword, hud.Items.Current());
            Assert.Equal(HudActionKind.Move, HudItems.KindOf(hud.Items.Entries[0].Action));
            Assert.True(hud.Activate(0));
            Assert.Same(sword, s.Combat.Hero.Weapon);
            Assert.Single(s.Combat.Hero.Queue);
        }

        [GameDataFact]
        public void AttunedSpellbookListsItsSpells()
        {
            PlaySession s = StartEriv();
            Hud hud = BindHud(s);
            hud.Items.SwitchMode(HudItems.SpellbookMode, hud.Inv, hud.Catalog, hud.Flags);
            Assert.Null(hud.Items.Current());
            s.World.Flags.Set("f_ATTUNED_MEDICINES", 1);
            hud.Refresh();
            Assert.Equal("medicines_book", hud.Items.Current().Def.Name);
            Assert.Contains("Cure", Labels(hud.Items));
            Assert.Equal(HudActionKind.Spell, HudItems.KindOf(hud.Items.Entries[0].Action));
        }

        [GameDataFact]
        public void AllisKeyUnlocksOnlyAllisDoor()
        {
            PlaySession s = StartEriv();
            s.World.Player.Give(Item.Create(s.Items.Find("allis_key"), "key-to-allis-hut", 1));
            Door allis = s.Doors.Find("dallis");
            Door hammer = s.Doors.Find("dhammer");
            allis.State = DoorState.Locked;
            hammer.State = DoorState.Locked;
            Hud hud = BindHud(s);
            hud.Items.SwitchMode(5, hud.Inv, hud.Catalog, hud.Flags);
            Assert.Equal("allis_key", hud.Items.Current().Def.Name);
            Assert.Equal(new List<string> { "Unlock" }, Labels(hud.Items));
            // armed, then the wrong door: "Locked.", nothing changes, the key stays
            Assert.True(hud.Activate(0));
            Assert.NotNull(s.ArmedAction);
            Assert.Equal(CursorMode.Spell, Interactor.CursorFor(s, new InteractTarget()));
            Interactor.Use(s, DoorTarget(hammer));
            Assert.Equal(DoorState.Locked, hammer.State);
            Assert.Equal(1, s.World.Player.Count("allis_key"));
            Assert.Null(s.ArmedAction);
            // the right door: unlocked, opening, the key consumed, the state in the game-wide door table
            Assert.True(hud.Activate(0));
            Interactor.Use(s, DoorTarget(allis));
            Assert.Equal(DoorState.Opening, allis.State);
            Assert.Equal(0, s.World.Player.Count("allis_key"));
            s.Doors.Store();
            Assert.NotEqual(DoorState.Locked, s.World.Doors.Get("eriv", "dallis").State);
            // a plain click on a locked door without a key still says it is locked
            Interactor.Use(s, DoorTarget(hammer));
            Assert.Equal(DoorState.Locked, hammer.State);
        }

        static InteractTarget DoorTarget(Door d)
        {
            InteractTarget t = new InteractTarget();
            t.Kind = InteractKind.Door;
            t.Door = d;
            t.Name = "Door";
            return t;
        }
    
        // 0x41ea30 / 0x68f430: spellbook entries in registration order; spells gated above the hero's magic are
        // blank, disabled rows in their place (not greyed labels).
        [GameDataFact]
        public void SpellbookListsRegistrationOrderAndBlanksUnreachableSpells()
        {
            PlaySession s = StartEriv();
            ItemCatalog cat = s.Items;
            Item book = Item.Create(cat.Find("medicines_book"), "", 1);
            List<Soulbringer.Formats.Items.ActionDef> spells = cat.Actions.ForSchoolRegistered("medicines");
            int last = -1;
            foreach (Soulbringer.Formats.Items.ActionDef a in spells)
            {
                int r = System.Array.IndexOf(Soulbringer.Formats.Items.ActionsDat.SpellRegistrationOrder, a.Id);
                Assert.True(r > last);
                last = r;
            }
            List<HudEntry> all = HudItems.EntriesFor(book, cat, 1000, 9, int.MaxValue);
            Assert.Equal(spells.Count, all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                Assert.Equal(spells[i].Id, all[i].Action.Id);
                Assert.False(all[i].Hidden);
                Assert.False(string.IsNullOrEmpty(all[i].Label));
            }
            int magic = 9;
            List<HudEntry> low = HudItems.EntriesFor(book, cat, 1000, 9, magic);
            Assert.Equal(spells.Count, low.Count);
            bool anyHidden = false, anyShown = false;
            for (int i = 0; i < low.Count; i++)
            {
                bool gated = spells[i].Cost != 0 && spells[i].Word20 > magic;
                Assert.Equal(gated, low[i].Hidden);
                if (gated) { Assert.Equal("", low[i].Label); Assert.True(low[i].Disabled); anyHidden = true; }
                else anyShown = true;
            }
            Assert.True(anyHidden && anyShown);

            Hud hud = BindHud(s);
            s.World.Flags.Set("f_ATTUNED_MEDICINES", 1);
            hud.Items.SwitchMode(HudItems.SpellbookMode, hud.Inv, cat, hud.Flags);
            for (int slot = 0; slot < 5; slot++)
            {
                HudEntry e = hud.Items.EntryAt(slot);
                if (e != null && e.Hidden)
                    Assert.False(hud.Activate(slot));
            }
        }
}
}
