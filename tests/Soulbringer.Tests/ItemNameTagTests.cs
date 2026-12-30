// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Ui;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.World;
using Soulbringer.Items;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Ui;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Xunit;

namespace Soulbringer.Tests
{
    public class ItemNameTagTests
    {
        static UiFont Font()
        {
            FontFile file = new FontFile { Name = "5pxy", MaxExtent = 10 };
            file.Glyphs.Add(new FontGlyph { Code = '?', Width = 6, Height = 10, Page = 78 });
            return new UiFont(file);
        }

        [Fact]
        public void CrowdedTagsStaySeparateAndOnScreenAndRetainTheirTargets()
        {
            PlaySession s = new PlaySession();
            ItemNameTags tags = new ItemNameTags();
            UiInput input = new UiInput { LeftAlt = true };
            tags.Begin(s, input, false);
            UiRect bounds = new UiRect(0, 0, 640, 480);
            for (int i = 0; i < 40; i++)
                tags.Add(s, new WorldThingMesh { Item = new Item { Def = new ItemDef { Name = "item" } } },
                    639, 479, bounds, Font());
            Assert.Equal(40, tags.Tags.Count);
            for (int i = 0; i < tags.Tags.Count; i++)
            {
                UiRect r = tags.Tags[i].Rect;
                Assert.InRange(r.X0, 0, 640); Assert.InRange(r.X1, 0, 640);
                Assert.InRange(r.Y0, 0, 480); Assert.InRange(r.Y1, 0, 480);
                for (int j = 0; j < i; j++)
                {
                    UiRect other = tags.Tags[j].Rect;
                    Assert.False(r.X0 < other.X1 && r.X1 > other.X0 && r.Y0 < other.Y1 && r.Y1 > other.Y0);
                }
                input.PointerX = r.X0 + 1; input.PointerY = r.Y0 + 1;
                Assert.Same(tags.Tags[i].Target.Thing, tags.Hit(input).Thing);
            }
            tags.Add(s, new WorldThingMesh { Item = new Item { Def = new ItemDef { Name = "offscreen" } } },
                -1, 100, bounds, Font());
            Assert.Equal(40, tags.Tags.Count);
            tags.Add(s, new WorldThingMesh(), 100, 100, bounds, Font());
            Assert.Equal(40, tags.Tags.Count);
            UiDrawList draw = new UiDrawList();
            tags.Build(draw, Font());
            int backdrops = 0;
            foreach (UiDrawCmd cmd in draw.Cmds)
                if (cmd.Kind == UiDrawKind.Fill && cmd.Color.A == UiDrawList.BackdropShade.A) backdrops++;
            Assert.Equal(40, backdrops);
            tags.Begin(s, new UiInput(), false);
            Assert.Empty(tags.Tags); Assert.False(tags.Enabled);
            tags.Begin(s, input, true);
            Assert.False(tags.Enabled);
            Soulbringer.Scripting.ScriptWorld script = new Soulbringer.Scripting.ScriptWorld(s);
            script.PlayerControl = false;
            tags.Begin(s, input, false);
            tags.Add(s, new WorldThingMesh { Item = new Item { Def = new ItemDef { Name = "locked" } } },
                100, 100, bounds, Font());
            Assert.Empty(tags.Tags);
            Assert.False(tags.Enabled);
        }

        [Fact]
        public void MistExcludesTagsAndTheirClickTargetsAndRebuildsAfterMoving()
        {
            PlaySession session = new PlaySession();
            ItemNameTags tags = new ItemNameTags();
            UiInput input = new UiInput { LeftAlt = true, PointerX = 100, PointerY = 101 };
            Soulbringer.Atmosphere.DistanceFade fade = new Soulbringer.Atmosphere.DistanceFade();
            fade.Update(0, 1000, 2000);
            WorldThingMesh mesh = new WorldThingMesh { Item = new Item { Def = new ItemDef { Name = "item" } },
                MinX = 1000 + fade.Outer.Current - 1, MaxX = 1000 + fade.Outer.Current - 1,
                MinY = 2000, MaxY = 2000 };
            UiRect bounds = new UiRect(0, 0, 640, 480);
            tags.Begin(session, input, false);
            tags.Add(session, mesh, 100, 100, bounds, Font(), fade);
            Assert.Single(tags.Tags);
            Assert.Same(mesh, tags.Hit(input).Thing);
            mesh.MinX = mesh.MaxX = 1000 + fade.Outer.Current;
            tags.Begin(session, input, false);
            tags.Add(session, mesh, 100, 100, bounds, Font(), fade);
            Assert.Empty(tags.Tags);
            Assert.Null(tags.Hit(input).Thing);
            mesh.MinX = mesh.MaxX = 1001 + fade.Outer.Current;
            tags.Add(session, mesh, 100, 100, bounds, Font(), fade);
            Assert.Empty(tags.Tags);
            tags.Add(session, mesh, 100, 100, bounds, Font(), null);
            Assert.Single(tags.Tags);
        }

        [GameDataFact]
        public void TagClickStartsTheSamePickAction()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            s.Script = null;
            ItemNameTags tags = new ItemNameTags();
            UiInput input = new UiInput { LeftAlt = true, Click = true, PointerX = 101, PointerY = 101 };
            tags.Begin(s, input, false);
            WorldThingMesh mesh = s.ItemMeshes[0];
            tags.Add(s, mesh, 110, 100, new UiRect(0, 0, 640, 480), Font());
            Assert.Single(tags.Tags);
            input.PointerX = tags.Tags[0].Rect.X0 + 1;
            Interactor.Activate(s, tags.Hit(input));
            Assert.NotNull(s.Pick);
            Assert.Same(mesh.Item, s.Pick.Item);
        }
    }
}
