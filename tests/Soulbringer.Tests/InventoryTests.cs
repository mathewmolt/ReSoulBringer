// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/inventory.md: the ferry arrival gives Allis Ham's gift through the script commands.
    public class InventoryTests
    {
        [GameDataFact]
        public void FerrySceneGivesAllisGift()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            Assert.Equal(7, s.World.Player.Gold);
            Assert.Equal(2, s.World.Player.Count("apple"));
            ScriptWorld scripts = new ScriptWorld(s);
            scripts.EnterLevel();
            for (int i = 0; i < 60 * 600 && !s.World.Player.Has("allis_key"); i++)
            {
                if (scripts.Engine.Busy())
                    scripts.Skip();
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            }
            Assert.True(s.World.Player.Has("allis_key"));
            Assert.Equal(5, s.World.Player.Gold);
            Assert.Equal("key-to-allis-hut", s.World.Player.Backpack[5].Label);
            Assert.NotNull(s.World.Quests.Find("ql001"));
            Assert.NotNull(s.World.Quests.Find("ql002"));
        }

        // An original eriv save loads into the rebuild on eriv, with its inventory and the hero at the camera focus;
        // saving it again from the rebuild and parsing the result gives the same state.
        [GameDataFact]
        public void OriginalErivSaveLoadsAndSavesBack()
        {
            string lib = System.IO.Path.Combine(SampleSaves.Dir(), "at-hammers-smithy", "save");
            if (!System.IO.Directory.Exists(System.IO.Path.Combine(lib, "save4")))
                return;
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "faith"), LevelObjects.Load(fs, "faith", null));
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sb-save-test-" + System.Guid.NewGuid().ToString("N"));
            SaveService svc = new SaveService();
            svc.SaveDir = tmp;
            svc.FallbackDir = lib;
            string err;
            WorldState w = svc.Load(fs, s.Items, 4, out err);
            Assert.Null(err);
            Assert.Equal("eriv", w.Level);
            Assert.Equal(7, w.Player.Gold);
            Assert.True(w.Player.Has("knives_rune"));
            Assert.True(w.HasPosition);
            s.LoadWorld(w);
            Assert.Equal("eriv", s.PendingLevel);
            s.EnterLevel(LevelLoader.Load(fs, s.PendingLevel), LevelObjects.Load(fs, "eriv", null), s.PendingPoint);
            Assert.Equal("eriv", s.Level.Directory);
            Assert.InRange(s.Hero.X, w.X - 1, w.X + 1);
            Assert.InRange(s.Hero.Y, w.Y - 1, w.Y + 1);
            Assert.Same(w, s.World);

            s.World.Player.Gold += 10;
            Assert.True(svc.Save(s, 2, "Rebuild test", out err), err);
            Soulbringer.Formats.Save.SaveSlotIndex idx = svc.ReadIndex();
            Assert.Equal("Rebuild test", idx.Slots[2].Name);
            WorldState back = svc.Load(fs, s.Items, 2, out err);
            Assert.Null(err);
            Assert.Equal(17, back.Player.Gold);
            Assert.Equal(w.Player.UsedSlots(), back.Player.UsedSlots());
            Assert.Equal(w.Flags.Values.Count, back.Flags.Values.Count);
            Assert.InRange(back.X, s.Hero.X - 1, s.Hero.X + 1);
            System.IO.Directory.Delete(tmp, true);
        }
    }
}
