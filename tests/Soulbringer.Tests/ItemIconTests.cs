// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.IO;
using Soulbringer.Items;
using Soulbringer.Ui;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/inventory.md 7: item models in slots.
    public class ItemIconTests
    {
        [GameDataFact]
        public void ItemModelsFitTheSlot()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            ItemCatalog c = ItemCatalog.Load(fs);
            ItemIcons icons = new ItemIcons(fs, new Soulbringer.World.ObModelCache(fs, "eriv"));
            Assert.Equal(-0.196329f, icons.Angles("VialR")[0], 5);
            foreach (string name in new string[] { "apple", "knife", "bread", "allis_key" })
            {
                Item it = Item.Create(c.Find(name), "", 1);
                ItemIconMesh m = icons.Get(it, false);
                Assert.True(m != null, name + " model " + it.Def.Model);
                Assert.True(m.Pages.Count > 0, name);
                foreach (ItemIconMesh.Vertex v in m.Vertices)
                {
                    Assert.InRange(v.X, -50, 50);
                    Assert.InRange(v.Y, -50, 50);
                }
            }
        }
    }
}
