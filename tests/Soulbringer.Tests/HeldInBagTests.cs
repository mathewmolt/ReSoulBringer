// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Combat;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // A weapon drawn from a bag is held like one from the backpack (+0x174 is a pointer to the item, wherever it lies),
    // and MakeHeld (inv_make_held_item 0x542088). Playtest 2026-12-29: Messenger lay in a sack while it killed the
    // Chimera, and well.s did not upgrade it. Spec: docs/mechanics/inventory.md 3.
    public class HeldInBagTests
    {
        static PlaySession Session(string level)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null));
            s.Combat.Npcs.Clear();
            return s;
        }

        static PlaySession Load(GameFileSystem fs, SaveService svc, int slot)
        {
            string err;
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            WorldState w = svc.Load(fs, s.Items, slot, out err);
            Assert.Null(err);
            s.LoadWorld(w);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, s.PendingLevel, null), s.PendingPoint);
            return s;
        }

        static Item New(PlaySession s, string template)
        {
            return Item.Create(s.Items.Find(template), "t", 1);
        }

        // Messenger drawn; in a sack in backpack slot 0, or in slot 1 itself.
        static Item DrawMessenger(PlaySession s, bool inSack)
        {
            Item mess = New(s, "mess2"), sack = New(s, "sack");
            Array.Clear(s.World.Player.Backpack);
            s.World.Player.Backpack[0] = sack;
            if (inSack)
                Assert.True(Inventory.AddInto(sack, mess));
            else
                s.World.Player.Backpack[1] = mess;
            Assert.Equal(!inSack, HeroRestore.MakeHeld(s.Combat, s.Combat.Hero, "mess2"));   // slots only, no bags
            s.Combat.Hero.Weapon = mess;
            s.Combat.Hero.Set = s.Combat.Moves.SetOf("mess2");
            s.Combat.Hero.Drawn = s.Combat.Hero.WeaponVisible = true;
            return mess;
        }

        [GameDataFact]
        public void ADrawnWeaponInASackIsHeldUntilItLeavesTheSack()
        {
            PlaySession s = Session("eriv");
            ScriptWorld script = new ScriptWorld(s);
            Item mess = DrawMessenger(s, true);
            bool known;
            Assert.True(script.Query("ISEQUIPED-P-mess2", out known));
            Assert.Same(mess, HeroRestore.HeldItem(s.Combat, s.World.Player));
            s.World.Player.Held = mess;
            s.World.Player.Remove("apple", 1);
            Assert.Same(mess, s.World.Player.Held);   // removing something else does not empty the hand
            s.World.Player.Remove("mess2", 0);
            Assert.Null(s.World.Player.Held);
            Assert.False(script.Query("ISEQUIPED-P-mess2", out known));
        }

        [GameDataTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheChimerasDeathUpgradesTheMessengerInHand(bool inSack)
        {
            PlaySession s = Session("well");
            ScriptWorld script = new ScriptWorld(s);
            script.EnterLevel();
            script.Engine.DropRunning();
            DrawMessenger(s, inSack);
            script.Engine.ExecuteNow("PlaceC CHIMERA pCHIMERA");
            script.Engine.ExecuteNow("Set gg_FX_CHIMERA_DEATH 4");
            script.Engine.ExecuteNow("Add gt_P_V_CHIMERA");
            s.Combat.Damage(s.Combat.Find("CHIMERA"), 99999, s.Combat.Hero);
            for (int i = 0; i < 60 * 25; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.True(s.World.Flags.Has("mj_DEFEAT_CHIMERA"));
            Assert.Equal(0, s.World.Player.Count("mess2"));
            Assert.Equal(1, s.World.Player.Count("mess3"));
            // MakeHeld P mess3: AwardOb put it in the first free backpack slot, so it is in the hand
            Item held = HeroRestore.HeldItem(s.Combat, s.World.Player);
            Assert.NotNull(held);
            Assert.Equal("mess3", held.Def.Name);
            Assert.True(s.Combat.Hero.WeaponVisible);
        }

        [GameDataFact]
        public void MakeHeldPutsAPersonsOwnItemInItsHandAndNothingElse()
        {
            PlaySession s = Session("eriv");
            ScriptWorld script = new ScriptWorld(s);
            Fighter f = s.PlacePerson("RENYA", s.Hero.X + 2000, s.Hero.Y, 0);
            Assert.NotNull(f);
            Assert.True(f.Has("broadsword"));
            f.Weapon = null;
            script.Engine.ExecuteNow("MakeHeld RENYA mess2");
            Assert.Null(f.Weapon);
            script.Engine.ExecuteNow("MakeHeld RENYA broadsword");
            Assert.Equal("broadsword", f.Weapon.Def.Name);
            Assert.Contains(f.Weapon, f.Carried);
            Assert.True(f.Drawn && f.WeaponVisible);

            Fighter b = s.PlacePerson("BARTH", s.Hero.X - 2000, s.Hero.Y, 0);
            Item own = New(s, "knife");
            b.Weapon = own;   // a held item outside the backpack is put away, not lost
            script.Engine.ExecuteNow("MakeHeld BARTH ptn_heal_f");
            Assert.Equal("ptn_heal_f", b.Weapon.Def.Name);
            Assert.True(b.WeaponVisible);
            Assert.False(b.Drawn);   // a potion has no fighting stance
            Assert.Same(own, b.Stowed);
        }

        [GameDataFact]
        public void SaveAndLoadKeepAWeaponDrawnFromASackInHand()
        {
            string lib = Path.Combine(SampleSaves.Dir(), "start", "save");
            if (!Directory.Exists(Path.Combine(lib, "save2"))) return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string tmp = Path.Combine(Path.GetTempPath(), "sb-heldbag-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService svc = new SaveService { SaveDir = tmp, FallbackDir = lib };
                PlaySession s = Load(fs, svc, 2);
                new ScriptWorld(s);
                DrawMessenger(s, true);
                string err;
                Assert.True(svc.Save(s, 3, "held", out err), err);
                PlaySession r = Load(fs, svc, 3);
                Assert.NotNull(r.World.Player.Held);
                Assert.Equal("mess2", r.World.Player.Held.Def.Name);
                Assert.Same(r.World.Player.Held, r.Combat.Hero.Weapon);
                Assert.Contains(r.World.Player.Held, r.World.Player.Backpack[0].Contents);
                Assert.True(r.Combat.Hero.Drawn);
            }
            finally
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            }
        }
    }
}
