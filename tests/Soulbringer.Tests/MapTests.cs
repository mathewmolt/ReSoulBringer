// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.Save;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/map.md: hex stones, their save section, the map screen and the hero marker.
    public class MapTests
    {
        static HexStoneList Stage1()
        {
            HexStoneList l = new HexStoneList();
            l.Add("FAITH", "earth", 278, 404, "hs0001", "FS_HEXSTONE", "faith");
            l.Add("RAVENSCAR", "earth", 159, 377, "hs0002", "RV_HEXSTONE", "ravcar");
            l.Add("OBELISK", "earth", 203, 390, "hs0003", "HS_HEXSTONE", "obelisk");
            l.Add("HEX", "elemental", 512, 120, "hs0004", "NX_HEXSTONE", "newhex");
            return l;
        }

        static UiInput ClickAt(UiRect r)
        {
            return new UiInput { PointerX = (r.X0 + r.X1) / 2, PointerY = (r.Y0 + r.Y1) / 2, Click = true, PointerDown = true };
        }

        // AddHexStone pushes at the head (save order = reverse script order), refuses duplicates and bad kinds.
        [Fact]
        public void AddOrderAndActivate()
        {
            HexStoneList l = Stage1();
            Assert.Equal("HEX", l.Stones[0].Name);
            Assert.Equal("FAITH", l.Stones[3].Name);
            Assert.False(l.Add("FAITH", "earth", 0, 0, "x", "FS_HEXSTONE", "faith"));
            Assert.False(l.Add("NEW", "water", 0, 0, "x", "XX_HEXSTONE", null));
            Assert.False(l.IsActive("FAITH"));
            Assert.True(l.Activate("faith"));
            Assert.True(l.IsActive("FAITH"));
            Assert.Equal(HexStone.Elemental, l.Find("HEX").Kind);
            Assert.Same(l.Find("RAVENSCAR"), l.OnLevel("ravcar"));
        }

        // Travel: a click on another active stone queues t_<point> (m_ on the same level) and closes; the stone
        // the hero stands at just closes. Inactive stones are not buttons.
        [Fact]
        public void TravelClicks()
        {
            HexStoneList l = Stage1();
            l.Activate("FAITH");
            l.Activate("RAVENSCAR");
            MapScreen m = new MapScreen(l, "RAVENSCAR");
            m.CurrentLevel = "ravcar";
            Assert.Equal(-1, m.HitTestAt(Mid(m.StoneRect(l.Find("OBELISK"))).Item1, Mid(m.StoneRect(l.Find("OBELISK"))).Item2));
            MenuEvent e = m.Handle(ClickAt(m.StoneRect(l.Find("FAITH"))));
            Assert.Equal(MenuEventKind.Back, e.Kind);
            Assert.Equal("t_FS_HEXSTONE", m.Travel);
            Assert.Equal("m_RV_HEXSTONE", MapScreen.TeleMessage(l.Find("RAVENSCAR"), "ravcar"));

            MapScreen same = new MapScreen(l, "RAVENSCAR");
            same.Handle(ClickAt(same.StoneRect(l.Find("RAVENSCAR"))));
            Assert.Null(same.Travel);
        }

        // The elemental art's orbs are clicked anywhere on the painted orb (the original's fixed rectangles,
        // 0x636970), not only in a 30-px box at the stone's (x, y) (playtest 2026-11-04: hard to hit); earth
        // stones take 35 px (0x23).
        [Fact]
        public void ElementalOrbsAreClickedOnTheWholeOrb()
        {
            HexStoneList l = Stage1();
            l.Add("WELL", "elemental", 364, 574, "hs0012", "WS_HEXSTONE", "wsoul1");
            l.Activate("WELL");
            l.Activate("HEX");
            l.Activate("FAITH");
            MapScreen m = new MapScreen(l, "HEX");
            m.CurrentLevel = "newhex";
            m.Earth = false;
            // WELL's orb spans about 280..450 x 486..657 art px; its lower-left edge is far outside 364..394 x 574..604
            UiRect edge = m.MapRect(300, 630, 302, 632);
            Assert.Equal(l.Stones.IndexOf(l.Find("WELL")), m.HitTestAt((edge.X0 + edge.X1) / 2, (edge.Y0 + edge.Y1) / 2));
            MenuEvent e = m.Handle(ClickAt(edge));
            Assert.Equal(MenuEventKind.Back, e.Kind);
            Assert.Equal("t_WS_HEXSTONE", m.Travel);
            // between the orbs: nothing
            UiRect gap = m.MapRect(510, 420, 512, 422);
            Assert.Equal(-1, m.HitTestAt((gap.X0 + gap.X1) / 2, (gap.Y0 + gap.Y1) / 2));

            MapScreen earth = new MapScreen(l, "HEX");
            UiRect r = earth.MapRect(278 + 33, 404 + 33, 278 + 34, 404 + 34);   // inside 35, outside the 30 marker
            Assert.Equal(l.Stones.IndexOf(l.Find("FAITH")), earth.HitTestAt((r.X0 + r.X1) / 2, (r.Y0 + r.Y1) / 2));
        }

        // The world map (M) shows stones but does not travel; Go to Hex only in travel mode; after
        // mj_DEFEAT_GARGOS_2 the top button toggles earth / elemental instead.
        [Fact]
        public void TopButtonAndViewMode()
        {
            HexStoneList l = Stage1();
            l.Activate("FAITH");
            MapScreen view = new MapScreen(l, null);
            view.Handle(ClickAt(view.StoneRect(l.Find("FAITH"))));
            Assert.Null(view.Travel);

            MapScreen travel = new MapScreen(l, "FAITH");
            travel.CurrentLevel = "faith";
            UiInput top = ClickAt(UiRect.FromArt(334, 0, 434, 104));
            Assert.Equal(MenuEventKind.None, travel.Handle(top).Kind);
            top.Click = false;
            top.PointerDown = false;
            MenuEvent e = travel.Handle(top);
            Assert.Equal(MenuEventKind.Back, e.Kind);
            Assert.Equal("t_NX_HEXSTONE", travel.Travel);

            MapScreen late = new MapScreen(l, "FAITH");
            late.GargosDefeated = true;
            late.Handle(ClickAt(UiRect.FromArt(334, 0, 434, 104)));
            Assert.True(late.Earth);
            late.Handle(top);
            Assert.False(late.Earth);
            Assert.Null(late.Travel);
        }

        // The pan clamps to [-256, 0] art px on both axes; centring clamps too.
        [Fact]
        public void PanClamp()
        {
            MapScreen m = new MapScreen(new HexStoneList(), null);
            m.CentreOn(1000, 700);
            Assert.Equal(-256f, m.OffsetX);
            Assert.Equal(-256f, m.OffsetY);
            m.CentreOn(0, 0);
            Assert.Equal(0f, m.OffsetX);
            Assert.Equal(0f, m.OffsetY);
        }

        // Held WASD eases up to KeyPanSpeed (W/A show the top/left, offset toward 0), eases out on release, and
        // stops at the clamp.
        [Fact]
        public void KeyPan()
        {
            MapScreen m = new MapScreen(new HexStoneList(), null);
            m.CentreOn(384, 384);   // x offset 0: the full 256 px to pan right
            float x0 = m.OffsetX;
            UiInput right = new UiInput { PanX = 1, Seconds = 1 / 60f, PointerX = -100, PointerY = -100 };
            m.Handle(right);
            float first = x0 - m.OffsetX;
            Assert.True(first > 0 && first < MapScreen.KeyPanSpeed / 60f / 2);   // accelerating, not instant
            float before = m.OffsetX;
            for (int i = 0; i < 20; i++)
                m.Handle(right);
            Assert.True(before - m.OffsetX > 0);
            UiInput none = new UiInput { Seconds = 1 / 60f, PointerX = -100, PointerY = -100 };
            float atRelease = m.OffsetX;
            m.Handle(none);
            Assert.True(m.OffsetX < atRelease);   // coasts after release
            for (int i = 0; i < 120; i++)
                m.Handle(none);
            float rest = m.OffsetX;
            m.Handle(none);
            Assert.Equal(rest, m.OffsetX);        // then stops
            for (int i = 0; i < 600; i++)
                m.Handle(new UiInput { PanY = 1, Seconds = 1 / 60f, PointerX = -100, PointerY = -100 });
            Assert.Equal(-256f, m.OffsetY);
        }

        // Own stone: centre + hero offset / 512; other levels: their table stone, fixed.
        [Fact]
        public void HeroPlacement()
        {
            HexStoneList l = Stage1();
            WorldMapPlacement.Spot s = WorldMapPlacement.Locate(l, "faith", 13184 + 1024, 24000 - 512, 0, true, 13184, 24000);
            Assert.True(s.Found && s.AtOwnStone && s.Earth);
            Assert.Equal(278 + 15 + 2f, s.X);
            Assert.Equal(404 + 15 - 1f, s.Y);
            WorldMapPlacement.Spot e = WorldMapPlacement.Locate(l, "eriv", 19000, 4400, 0, false, 0, 0);
            Assert.True(e.Found);
            Assert.False(e.AtOwnStone);
            Assert.Equal(293f, e.X);
            Assert.False(WorldMapPlacement.Locate(l, "nosuchlevel", 0, 0, 0, false, 0, 0).Found);
        }

        // Every sample save's hex-stone section parses (15 stones in the shipped game) and writes back unchanged
        // through the world state.
        [Fact]
        public void SampleSavesHexStones()
        {
            List<string> dirs = SaveFormatTests.SampleDirs();
            int n = 0;
            foreach (string d in dirs)
            {
                byte[] script = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.ScriptName));
                SaveScriptFile s = SaveScriptFile.Read(script);
                Assert.NotNull(s.Gap3);
                Assert.Equal(15, s.HexStones.Count);
                n++;
            }
            if (n == 0)
                return;
            SaveScriptFile f = SaveScriptFile.Read(File.ReadAllBytes(Path.Combine(dirs[0], SaveGameFiles.ScriptName)));
            byte[] before = f.Write();
            SaveScriptFile g = SaveScriptFile.Read(before);
            g.HexStones[0].Active = 1 - g.HexStones[0].Active;
            SaveScriptFile h = SaveScriptFile.Read(g.Write());
            Assert.Equal(g.HexStones[0].Active, h.HexStones[0].Active);
            Assert.Equal(before.Length, g.Write().Length);
        }

        static System.Tuple<float, float> Mid(UiRect r)
        {
            return System.Tuple.Create((r.X0 + r.X1) / 2, (r.Y0 + r.Y1) / 2);
        }
    }
}
