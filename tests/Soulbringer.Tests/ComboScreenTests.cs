// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The combo (sequence) screen and its records: docs/mechanics/combo-screen.md.
    public class ComboScreenTests
    {
        // ---- the record operations (0x62d1e8, 0x62c8d4, 0x441580) ----

        [Fact]
        public void ResetBookMatchesTheNewGameTable()
        {
            ComboBook b = new ComboBook();
            for (int k = 0; k < 10; k++)
            {
                Assert.Equal(-1, b.Loop(k));
                Assert.Equal(0, b.Count(k));
                Assert.Equal("", b.Name(k));
            }
        }

        [Fact]
        public void DropFromASourceAppendsOrOverwrites()
        {
            ComboBook b = new ComboBook();
            Assert.Equal(0, b.DropNew(2, 7, 553, 5, 25, 3));       // a far row appends at the end
            Assert.Equal(1, b.DropNew(2, 14, 554, 5, 25, 1));
            Assert.Equal(0, b.DropNew(2, 0, 556, 5, 26, 2));       // a filled row is overwritten
            Assert.Equal(2, b.Count(2));
            Assert.Equal(new[] { 556, 554 }, b.Ids(2));
            Assert.Equal(26, b.Record(2, 0));
            Assert.Equal(5, b.Group(2, 0));
            Assert.Equal(2, b.Identified(2, 0));                   // item +0x49 & 2
            Assert.Equal(0, b.Identified(2, 1));
        }

        [Fact]
        public void DragInsideTheListCopiesTheRow()
        {
            ComboBook b = new ComboBook();
            b.DropNew(0, 0, 553, 5, 25, 2);
            b.DropNew(0, 1, 554, 5, 25, 2);
            b.DropNew(0, 2, 555, 5, 25, 2);
            Assert.Equal(0, b.DropMove(0, 0, 2));                   // onto a filled row: overwritten, the source stays
            Assert.Equal(new[] { 555, 554, 555 }, b.Ids(0));
            Assert.Equal(3, b.DropMove(0, 9, 1));                   // past the end: appended
            Assert.Equal(new[] { 555, 554, 555, 554 }, b.Ids(0));
            Assert.Equal(-1, b.DropMove(0, 1, 6));                  // a source row past the count does nothing
            Assert.Equal(-1, b.DropMove(0, 1, 1));
        }

        [Fact]
        public void RemovalShiftsTheRowsButNotTheFlagsAndMovesTheLoopMark()
        {
            ComboBook b = new ComboBook();
            b.DropNew(0, 0, 553, 5, 25, 2);
            b.DropNew(0, 1, 554, 5, 26, 0);
            b.DropNew(0, 2, 555, 5, 27, 2);
            Assert.True(b.ToggleLoop(0, 2));
            Assert.True(b.Remove(0, 0));
            Assert.Equal(new[] { 554, 555 }, b.Ids(0));
            Assert.Equal(new[] { 26, 27 }, new[] { b.Record(0, 0), b.Record(0, 1) });
            Assert.Equal(2, b.Identified(0, 0));                    // the original does not shift +0x274
            Assert.Equal(1, b.Loop(0));
            Assert.True(b.Remove(0, 1));
            Assert.Equal(0, b.Loop(0));
            Assert.True(b.Remove(0, 0));                            // the marked row removed: the mark goes too
            Assert.Equal(-1, b.Loop(0));
            Assert.Equal(0, b.Count(0));
            Assert.False(b.Remove(0, 0));
        }

        [Fact]
        public void LoopMarkTogglesOnFilledRowsOnly()
        {
            ComboBook b = new ComboBook();
            Assert.False(b.ToggleLoop(0, 0));
            b.DropNew(0, 0, 553, 5, 25, 2);
            Assert.False(b.ToggleLoop(0, 1));
            Assert.True(b.ToggleLoop(0, 0));
            Assert.Equal(0, b.Loop(0));
            Assert.True(b.ToggleLoop(0, 0));
            Assert.Equal(-1, b.Loop(0));
        }

        [Fact]
        public void NamesAreTitleCasedWithTheDefault()
        {
            ComboBook b = new ComboBook();
            b.EnsureName(0, "COMBO");
            Assert.Equal("Combo1", b.Name(0));
            b.EnsureName(9, "COMBO");
            Assert.Equal("Combo10", b.Name(9));
            b.CommitName(0, "sTAB aND rUN", "COMBO");
            Assert.Equal("Stab And Run", b.Name(0));
            b.CommitName(0, "", "COMBO");
            Assert.Equal("Combo1", b.Name(0));
        }

        [Fact]
        public void EditsReachTheCombatLists()
        {
            WorldState w = new WorldState();
            ComboBook b = w.Book();
            b.DropNew(4, 0, 542, 5, 3, 2);
            b.DropNew(4, 1, 543, 5, 3, 2);
            Assert.Equal(new[] { 542, 543 }, w.Combos[4]);
            b.Remove(4, 0);
            Assert.Equal(new[] { 543 }, w.Combos[4]);
        }

        // ---- the save: raw records, byte-identical ----

        [GameDataFact]
        public void RecordsLoadRawAndAnUneditedSaveStaysIdentical()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            int checkedSaves = 0;
            foreach (string d in SaveFormatTests.SampleDirs())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                if (s.Main.Player() == null || s.Main.Macros == null) continue;
                WorldState w = WorldState.NewGame(fs);
                OriginalSave.Load(s, cat, w);
                ComboBook b = w.Book();
                byte[] file = s.Main.Macros;
                for (int i = 0; i < ComboBook.Slots * ComboBook.Size; i++)
                    Assert.Equal(file[HeroSave.SequenceBase + i], b.Raw[i]);
                byte[] before = (byte[])file.Clone();
                SaveGameFiles t = SaveGameFiles.ReadDirectory(d);
                HeroSave.Apply(w, t);
                Assert.Equal(before, t.Main.Macros);
                if (++checkedSaves >= 6) break;
            }
        }

        [GameDataFact]
        public void EditedRecordsRoundTripByteForByte()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog cat = ItemCatalog.Load(fs);
            foreach (string d in SaveFormatTests.SampleDirs())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                if (s.Main.Player() == null || s.Main.Macros == null) continue;
                WorldState w = WorldState.NewGame(fs);
                OriginalSave.Load(s, cat, w);
                ComboBook b = w.Book();
                b.EnsureName(6, "COMBO");
                b.DropNew(6, 0, 555, 5, 25, 2);
                b.DropNew(6, 1, 553, 5, 25, 0);
                b.ToggleLoop(6, 1);
                b.CommitName(1, "whirl", "COMBO");
                byte[] expect = (byte[])b.Raw.Clone();

                SaveGameFiles t = SaveGameFiles.ReadDirectory(d);
                OriginalSave.Apply(w, t, null);
                byte[] main = t.Main.Write();
                SaveGameFiles r = SaveGameFiles.Read(main, t.Script.Write(), t.Ai);
                for (int i = 0; i < expect.Length; i++)
                    Assert.Equal(expect[i], r.Main.Macros[HeroSave.SequenceBase + i]);
                // nothing else in MACSTART moved
                byte[] orig = s.Main.Macros;
                for (int i = 0; i < HeroSave.SequenceBase; i++)
                    Assert.Equal(orig[i], r.Main.Macros[i]);
                WorldState back = WorldState.NewGame(fs);
                OriginalSave.Load(r, cat, back);
                Assert.Equal(new[] { 555, 553 }, back.Combos[6]);
                Assert.Equal("Combo7", back.Book().Name(6));
                Assert.Equal("Whirl", back.Book().Name(1));
                Assert.Equal(1, back.Book().Loop(6));
                return;
            }
        }

        // ---- the screen: drag and drop, gating ----

        static Hud TestHud(bool gated)
        {
            Hud h = new Hud();
            ItemDef sword = new ItemDef { Name = "sword", Group = 5, Record = 25, Kind = 3 };
            Item it = Item.Create(sword, "s", 1);
            h.Items.Mode = 3;
            h.Items.Selected[3] = it;
            h.Items.Entries.Add(new HudEntry { Action = new ActionDef { Id = 553 }, Label = "Slash" });
            h.Items.Entries.Add(new HudEntry { Action = new ActionDef { Id = 554 }, Label = gated ? "" : "Thrust", Hidden = gated, Disabled = gated });
            h.Items.Entries.Add(new HudEntry { Action = new ActionDef { Id = 555 }, Label = "Chop" });
            return h;
        }

        static UiInput At(UiRect r, bool down, bool click, float seconds)
        {
            UiInput i = new UiInput();
            i.PointerX = (r.X0 + r.X1) / 2;
            i.PointerY = (r.Y0 + r.Y1) / 2;
            i.PointerDown = down;
            i.Click = click;
            i.Seconds = seconds;
            return i;
        }

        static void Drag(ComboScreen s, UiRect from, UiRect to)
        {
            s.Handle(At(from, true, true, 0.01f));
            s.Handle(At(to, true, false, 0.01f));        // moved more than 5 px: the drag starts
            s.Handle(At(to, false, false, 0.01f));       // released over the target
        }

        [Fact]
        public void DraggingAMoveOntoTheListAddsIt()
        {
            ComboBook b = new ComboBook();
            List<int> sounds = new List<int>();
            ComboScreen s = new ComboScreen(b, TestHud(false), 3, "COMBO");
            s.Sound = sounds.Add;
            Assert.Equal("Combo4", b.Name(3));
            Drag(s, ComboScreen.SourceRect(0), ComboScreen.RowRect(5));
            Drag(s, ComboScreen.SourceRect(2), ComboScreen.RowRect(9));
            Assert.Equal(new[] { 553, 555 }, b.Ids(3));
            Assert.Equal(5, b.Group(3, 0));
            Assert.Equal(25, b.Record(3, 0));
            // a row dragged off every widget is removed
            Drag(s, ComboScreen.RowRect(0), ComboScreen.UiArt(480, 300));
            Assert.Equal(new[] { 555 }, b.Ids(3));
        }

        [Fact]
        public void GatedEntriesCannotBeDragged()
        {
            ComboBook b = new ComboBook();
            ComboScreen s = new ComboScreen(b, TestHud(true), 0, "COMBO");
            Assert.False(s.CanDrag(ComboScreen.HitSource + 1));     // above the hero's combat: a blank row
            Drag(s, ComboScreen.SourceRect(1), ComboScreen.RowRect(0));
            Assert.Equal(0, b.Count(0));
            // the original lets only the first n (non-empty) sources start a drag: 2 here, so slot 2 cannot
            Assert.True(s.CanDrag(ComboScreen.HitSource + 0));
            Assert.False(s.CanDrag(ComboScreen.HitSource + 2));
        }

        [Fact]
        public void TabsLoopMarkAndNameEntry()
        {
            ComboBook b = new ComboBook();
            ComboScreen s = new ComboScreen(b, TestHud(false), 0, "COMBO");
            UiInput key = new UiInput { Digit = 3 };
            s.Handle(key);
            Assert.Equal(2, s.Tab);
            Assert.Equal("Combo3", b.Name(2));
            Drag(s, ComboScreen.SourceRect(0), ComboScreen.RowRect(0));
            s.Handle(At(ComboScreen.LoopRect(0), true, true, 0.01f));
            s.Handle(At(ComboScreen.LoopRect(0), false, false, 0.01f));
            Assert.Equal(0, b.Loop(2));
            s.Handle(At(ComboScreen.NameRect, true, true, 0.01f));
            s.Handle(At(ComboScreen.NameRect, false, false, 0.01f));
            Assert.True(s.Editing);
            for (int i = 0; i < 6; i++) s.Handle(new UiInput { Backspace = true });
            s.Handle(new UiInput { Text = "big hit" });
            s.Handle(new UiInput { Enter = true });
            Assert.False(s.Editing);
            Assert.Equal("Big Hit", b.Name(2));
        }

        // ---- the HUD slots ----

        [Fact]
        public void HudSequenceSlotsShowNamesAndRunTheirSlot()
        {
            ComboBook b = new ComboBook();
            b.EnsureName(1, "COMBO");
            b.DropNew(1, 0, 553, 5, 25, 2);
            Hud h = new Hud();
            h.Combos = b;
            List<int> ran = new List<int>();
            h.RunCombo = delegate(int k) { ran.Add(k); return true; };
            UiText text = new UiText();
            Assert.Equal("Combo1", b.Name(0) == "" ? "Combo1" : b.Name(0));
            Assert.Equal("Combo2", h.SequenceLabel(1, text));
            Assert.NotEqual("Combo1", h.SequenceLabel(0, text));    // empty: pan190
            Assert.True(h.Activate(6));                              // action slot 6 = sequence 1
            Assert.Equal(new[] { 1 }, ran);
            Assert.Equal(6, h.SelectedSlot);
            h.Activate(5);                                           // an empty sequence runs but is not selected
            Assert.Equal(6, h.SelectedSlot);
        }

        // ---- running a combo queues its moves ----

        static PlaySession StartEriv()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            LevelTerrain level = LevelLoader.Load(fs, "eriv");
            return PlaySession.Start(fs, level, LevelObjects.Load(fs, "eriv", null));
        }

        [GameDataFact]
        public void RunningASequenceNeedsATargetAndQueuesItsMoves()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            c.Hero.Weapon = Item.Create(s.Items.Find("knife"), "t", 1);
            s.World.Player.Equip[9] = c.Hero.Weapon;
            ComboBook b = s.World.Book();
            b.DropNew(2, 0, 542, 5, 0, 2);
            b.DropNew(2, 1, 543, 5, 0, 2);
            b.DropNew(2, 2, 542, 5, 0, 2);
            Assert.Same(s.World.Combos, c.Combos);
            Assert.False(c.HeroRunCombo(2));                        // spell_cast_sequence_slot: no target, nothing
            Assert.Empty(c.Hero.Queue);
            Fighter brig = c.Spawn("T", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 400, s.Hero.Y, 0);
            c.Hero.Target = brig;
            Assert.True(c.HeroRunCombo(2));
            Assert.Equal(new List<int> { 542, 543, 542 }, c.Hero.Queue);
        }

        // A selected sequence survives the HUD's refresh with a real inventory (Refresh rebuilds the entries).
        [GameDataFact]
        public void SelectedSequenceSurvivesTheRefresh()
        {
            PlaySession s = StartEriv();
            s.World.Player.Give(Item.Create(s.Items.Find("longsword"), "", 1));
            Hud h = new Hud();
            h.Inv = s.World.Player;
            h.Catalog = s.Items;
            h.Flags = s.World.Flags;
            h.Items.SwitchMode(3, h.Inv, h.Catalog, h.Flags);
            Assert.NotNull(h.Items.Current());
            ComboBook b = s.World.Book();
            b.DropNew(0, 0, 542, 5, 0, 2);
            h.Combos = b;
            List<int> ran = new List<int>();
            h.RunCombo = delegate(int k) { ran.Add(k); return true; };
            h.ActivateSequence(0);
            h.Refresh();
            h.Refresh();
            Assert.Equal(5, h.SelectedSlot);
            h.Activate(h.SelectedSlot);                              // F / a click on the target
            Assert.Equal(new[] { 0, 0 }, ran);
        }

        // A combo of a weapon the hero is not holding: the hero takes that weapon and plays its moves.
        [GameDataFact]
        public void SequenceOfAnotherCarriedWeaponSwitchesToIt()
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Item sword = Item.Create(s.Items.Find("longsword"), "sw", 1);
            s.World.Player.Equip[9] = sword;
            c.Hero.Weapon = sword;
            s.World.Player.Give(Item.Create(s.Items.Find("knife"), "kn", 1));
            Fighter brig = c.Spawn("T", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 407 * (float)Math.Sin(s.Hero.Heading),
                s.Hero.Y + 407 * (float)Math.Cos(s.Hero.Heading), s.Hero.Heading + 3.14159f);
            brig.Hp = brig.HpMax = 1000;
            s.Invulnerable = true;
            c.Hero.Target = brig;
            ComboBook b = s.World.Book();
            b.DropNew(1, 0, 542, 5, 0, 2);
            b.DropNew(1, 1, 543, 5, 0, 2);
            Assert.True(c.HeroRunCombo(1));
            List<string> clips = new List<string>();
            for (int tick = 0; tick < 60 * 20 && (c.Hero.Queue.Count > 0 || c.Hero.Busy() || clips.Count == 0); tick++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                if (c.Hero.Current != null && c.Hero.Anim.Action != null && (clips.Count == 0 || c.Hero.Anim.Action.Name != clips[clips.Count - 1]))
                    clips.Add(c.Hero.Anim.Action.Name);
            }
            Assert.Equal("knife", c.Hero.Weapon.Def.Name);
            Assert.Equal(new List<string> { "comb1/dahr1", "comb1/dall1" }, clips);
        }
    

        // ---- looping (ai 0x1000af80 / 0x1004ecf0: after the last row the player jumps back to the loop row) ----

        // The hero with a knife facing a 1000-hp, harmless brigand at the knife's standoff, and three distinct
        // knife moves on combo 3's rows 0..2.
        static PlaySession LoopSetup(out int[] ids, out Fighter brig)
        {
            PlaySession s = StartEriv();
            CombatSystem c = s.Combat;
            Item knife = Item.Create(s.Items.Find("knife"), "kn", 1);
            s.World.Player.Equip[9] = knife;
            c.Hero.Weapon = knife;
            List<MeleeMove> ms = c.Moves.ForWeapon("knife", 9999);
            List<int> l = new List<int>();
            foreach (MeleeMove m in ms)
                if (!l.Contains(m.Id) && m.Set == "comb1" && l.Count < 3)
                    l.Add(m.Id);
            Assert.Equal(3, l.Count);
            ids = l.ToArray();
            brig = c.Spawn("T", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 407 * (float)Math.Sin(s.Hero.Heading),
                s.Hero.Y + 407 * (float)Math.Cos(s.Hero.Heading), s.Hero.Heading + 3.14159f);
            brig.Hp = brig.HpMax = 100000;
            s.Invulnerable = true;
            c.Hero.Target = brig;
            ComboBook b = s.World.Book();
            for (int i = 0; i < 3; i++)
                b.DropNew(3, i, ids[i], 5, 0, 2);
            return s;
        }

        // Ticks until n attacks have started (or the time runs out) and returns their move ids.
        static List<int> Started(PlaySession s, int n, int seconds = 40, Action<int> each = null)
        {
            CombatSystem c = s.Combat;
            List<int> got = new List<int>();
            MeleeMove prev = null;
            float prevTime = 0;
            for (int tick = 0; tick < 60 * seconds && got.Count < n; tick++)
            {
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
                if (each != null)
                    each(tick);
                MeleeMove cur = c.Hero.Current;
                float t = c.Hero.Anim.Player.Time;
                if (cur != null && !c.Hero.Anim.Player.Reverse && (cur != prev || t < prevTime))   // not a struck blow that plays back
                    got.Add(cur.Id);
                prev = cur;
                prevTime = cur != null ? t : 0;
            }
            return got;
        }

        [GameDataFact]
        public void ALoopingComboRepeatsFromItsLoopRow()
        {
            int[] id;
            Fighter brig;
            PlaySession s = LoopSetup(out id, out brig);
            s.World.Book().ToggleLoop(3, 1);
            Assert.True(s.Combat.HeroRunCombo(3));
            Assert.NotNull(s.Combat.HeroLoopMoves);
            Assert.Equal(new List<int> { id[0], id[1], id[2], id[1], id[2], id[1], id[2] }, Started(s, 7, 80));
        }

        [GameDataFact]
        public void ALoopOnTheFirstRowRepeatsTheWholeCombo()
        {
            int[] id;
            Fighter brig;
            PlaySession s = LoopSetup(out id, out brig);
            s.World.Book().ToggleLoop(3, 0);
            Assert.True(s.Combat.HeroRunCombo(3));
            Assert.Equal(new List<int> { id[0], id[1], id[2], id[0], id[1] }, Started(s, 5, 60));
        }

        [GameDataFact]
        public void ANonLoopingComboPlaysOnce()
        {
            int[] id;
            Fighter brig;
            PlaySession s = LoopSetup(out id, out brig);
            Assert.True(s.Combat.HeroRunCombo(3));
            Assert.Null(s.Combat.HeroLoopMoves);
            Assert.Equal(new List<int> { id[0], id[1], id[2] }, Started(s, 6, 30));
            Assert.Empty(s.Combat.Hero.Queue);
        }

        static void Run(PlaySession s, float seconds)
        {
            for (int tick = 0; tick < 60 * seconds; tick++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
        }

        // Each other order replaces the combo (the hero agent's +0x130): the loop is dropped and the hero stops
        // after what that order left queued.
        [GameDataTheory]
        [InlineData("click")]
        [InlineData("move")]
        [InlineData("combo")]
        [InlineData("script")]
        public void ALoopingComboStopsOnAnotherOrder(string how)
        {
            int[] id;
            Fighter brig;
            PlaySession s = LoopSetup(out id, out brig);
            CombatSystem c = s.Combat;
            Soulbringer.Scripting.ScriptWorld scripts = how == "script" ? new Soulbringer.Scripting.ScriptWorld(s) : null;
            s.World.Book().ToggleLoop(3, 0);
            Assert.True(c.HeroRunCombo(3));
            Started(s, 2, 30);                         // the combo is under way
            Assert.True(c.HeroComboOn);
            switch (how)
            {
                case "click": Assert.True(c.Enqueue(c.Hero, id[0])); break;   // a HUD move / attack click
                case "move": c.HeroMoveInterrupt(); break;                     // movement input
                case "combo": c.HeroRunCombo(1); break;                         // another (empty) sequence slot
                case "script":                                                  // e.g. Capture P / MoveC P
                    Soulbringer.Scripting.DelayControl d = new Soulbringer.Scripting.DelayControl();
                    d.Base = 30;
                    scripts.StartControl(scripts.Actor("P"), d);
                    Assert.Empty(c.Hero.Queue);
                    break;
            }
            Assert.False(c.HeroComboOn);
            Assert.Null(c.HeroLoopMoves);
            Run(s, 20);
            Assert.False(c.HeroComboOn);
            Assert.Empty(c.Hero.Queue);
        }

        // The order keeps its named target: a dead target is not found (host +0xf0, hp == 0), so the hero idles
        // with the order still armed; no new row starts.
        [GameDataFact]
        public void ALoopingComboIdlesWhenItsTargetIsDead()
        {
            int[] id;
            Fighter brig;
            PlaySession s = LoopSetup(out id, out brig);
            CombatSystem c = s.Combat;
            s.World.Book().ToggleLoop(3, 0);
            Assert.True(c.HeroRunCombo(3));
            Started(s, 2, 30);
            brig.Hp = 0;
            brig.Dead = true;
            Run(s, 3);                                 // the move under way ends
            Assert.Empty(Started(s, 1, 20));
            Assert.True(c.HeroComboOn);
            Assert.NotNull(c.HeroLoopMoves);
        }

        // Deselecting, selecting another person, or the target leaving the level does not end it: the hero idles
        // while the named target is not found and resumes against it when it is found again.
        [GameDataTheory]
        [InlineData("deselect")]
        [InlineData("retarget")]
        [InlineData("lost")]
        public void ALoopingComboKeepsItsNamedTarget(string how)
        {
            int[] id;
            Fighter brig;
            PlaySession s = LoopSetup(out id, out brig);
            CombatSystem c = s.Combat;
            s.World.Book().ToggleLoop(3, 0);
            Assert.True(c.HeroRunCombo(3));
            Started(s, 2, 30);
            switch (how)
            {
                case "deselect": c.Hero.Target = null; break;
                case "retarget": c.Hero.Target = c.Spawn("U", c.FindProfile("Mbrigand_Wuss"), s.Hero.X + 2000, s.Hero.Y, 0); break;
                case "lost":
                    c.Npcs.Remove(brig);
                    Run(s, 3);
                    Assert.Empty(Started(s, 1, 10));   // idle while the lookup fails
                    Assert.True(c.HeroComboOn);
                    c.Npcs.Add(brig);
                    break;
            }
            Assert.Equal(3, Started(s, 3, 40).Count);  // the loop goes on
            Assert.Same(brig, c.Hero.Target);
            Assert.True(c.HeroComboOn);
        }

        // A row whose weapon the hero no longer carries is skipped on the next pass (host +0x118 check).
        [GameDataFact]
        public void ALoopSkipsARowWhoseWeaponIsGone()
        {
            int[] id;
            Fighter brig;
            PlaySession s = LoopSetup(out id, out brig);
            CombatSystem c = s.Combat;
            Item sword = Item.Create(s.Items.Find("longsword"), "sw", 1);
            s.World.Player.Give(sword);
            MeleeMove sm = c.Moves.ForWeapon("longsword", 9999)[0];
            s.World.Book().DropNew(3, 3, sm.Id, 5, 0, 2);
            s.World.Book().ToggleLoop(3, 2);
            Assert.True(c.HeroRunCombo(3));
            Assert.Equal(4, c.Hero.Queue.Count);
            s.World.Player.Remove("longsword", 0);
            Assert.Equal(new List<int> { id[0], id[1], id[2], id[2], id[2] }, Started(s, 5, 80));
            Assert.NotNull(c.HeroLoopMoves);
        }
    }
}
