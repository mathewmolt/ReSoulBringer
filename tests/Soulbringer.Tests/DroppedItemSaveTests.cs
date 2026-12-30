// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Interaction;
using Soulbringer.Items;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Items dropped from the inventory stay on their level and survive a save and load. The save's cell array (IMID)
    // has rows of the level's width: an item in the south of a level taller than wide was lost while the writer took
    // every level for a square one.
    public class DroppedItemSaveTests
    {
        static Item Drop(PlaySession s, string name, int count, float x, float y)
        {
            Item it = Item.Create(s.Items.Find(name), "dropped", count);
            s.Teleport(x, y, 0);
            ItemActions.DropAtHero(s, it);
            return it;
        }

        static void Same(Item dropped, WorldState w)
        {
            Item found = Assert.Single(w.MapItems.FindAll(i => i.Label == "dropped" && i.Def == dropped.Def));
            Assert.Equal(dropped.Level, found.Level, true);
            Assert.Equal(dropped.X, found.X);
            Assert.Equal(dropped.Y, found.Y);
            Assert.Equal(dropped.Quantity, found.Quantity);
        }

        [GameDataTheory]
        [InlineData("eriv", 128, 128)]
        [InlineData("ravint1", 128, 256)]
        [InlineData("barrowex", 256, 128)]
        [InlineData("hadesrim", 64, 256)]
        public void DroppedItemsSurviveSaveAndLoad(string level, int wide, int high)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string dir = Path.Combine(Path.GetTempPath(), "sb-dropped-" + Guid.NewGuid().ToString("N"));
            try
            {
                SaveService saves = SaveService.FromEnvironment(fs);
                saves.SaveDir = dir;
                ScriptWorld scripts;
                PlaySession s = PersonControlTests.Enter(level, out scripts);
                Item sword = Drop(s, "longsword", 1, wide * 256 * 0.9f, high * 256 * 0.9f);
                Item apples = Drop(s, "apple", 3, wide * 256 * 0.1f, high * 256 * 0.9f);
                string error;
                // the first save writes the cell array anew for this level, the second changes an existing one
                Assert.True(saves.Save(s, 10, "first", out error), error);
                WorldState first = saves.Load(fs, s.Items, 10, out error);
                Same(sword, first);
                Same(apples, first);
                Item mace = Drop(s, "mace", 1, wide * 256 * 0.5f, high * 256 * 0.95f);
                Assert.True(saves.Save(s, 11, "second", out error), error);
                WorldState second = saves.Load(fs, s.Items, 11, out error);
                Same(sword, second);
                Same(apples, second);
                Same(mace, second);

                // Every chained item hangs on the cell it lies in, as in the original's own saves.
                SaveMainFile m = SaveGameFiles.ReadDirectory(Path.Combine(dir, "save11")).Main;
                Assert.Equal(wide * high * 4, m.CellHeads.Length);
                int chained = 0;
                for (int c = 0; c < wide * high; c++)
                {
                    for (int i = BitConverter.ToInt32(m.CellHeads, c * 4); i >= 0; i = m.Entities[i].CellNext)
                    {
                        Assert.Equal(c, m.Entities[i].Y / 256 * wide + m.Entities[i].X / 256);
                        chained++;
                    }
                }
                Assert.True(chained >= 3);
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }
    }
}
