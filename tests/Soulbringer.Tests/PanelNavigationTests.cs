// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Items;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // Original screen results: 0x42bad0, 0x42cb10, 0x430730, 0x439570, 0x43bbc0;
    // destination sounds and return to gameplay: 0x4248c4.
    public class PanelNavigationTests
    {
        static UiFlow Flow(UiScreen screen, List<int> sounds)
        {
            WorldState world = new WorldState();
            UiFlow flow = new UiFlow();
            flow.World = world;
            flow.Inventory = world.Player;
            flow.InventorySound = delegate(int id) { sounds.Add(id); };
            flow.Open(screen);
            sounds.Clear();
            return flow;
        }

        static UiInput At(float x, float y, bool down, bool click)
        {
            return new UiInput { PointerX = x * UiRect.ArtScaleX, PointerY = y * UiRect.ArtScaleY,
                PointerDown = down, Click = click };
        }

        static void Click(UiFlow flow, float x, float y)
        {
            flow.Update(At(x, y, true, true));
            flow.Update(At(x, y, false, false));
        }

        [Theory]
        [InlineData(UiScreen.Inventory, 142, UiScreen.Game, 0x1cb)]
        [InlineData(UiScreen.Inventory, 384, UiScreen.Game, 0x1cb)]
        [InlineData(UiScreen.Inventory, 628, UiScreen.Character, 0x1cb)]
        [InlineData(UiScreen.Character, 142, UiScreen.Inventory, 0x1cb)]
        [InlineData(UiScreen.Character, 384, UiScreen.Game, 0x1cb)]
        [InlineData(UiScreen.Character, 628, UiScreen.Game, 0x1cb)]
        [InlineData(UiScreen.SpellBook, 142, UiScreen.Inventory, 0x1cb)]
        [InlineData(UiScreen.SpellBook, 384, UiScreen.Game, 0x1cb)]
        [InlineData(UiScreen.SpellBook, 628, UiScreen.Character, 0x1cb)]
        [InlineData(UiScreen.Journal, 142, UiScreen.Inventory, 0x1cb)]
        [InlineData(UiScreen.Journal, 384, UiScreen.Game, 0x1cb)]
        [InlineData(UiScreen.Journal, 628, UiScreen.Character, -1)]
        [InlineData(UiScreen.Map, 142, UiScreen.Inventory, 0x1cb)]
        [InlineData(UiScreen.Map, 384, UiScreen.Game, 0x1cb)]
        [InlineData(UiScreen.Map, 628, UiScreen.Character, 0x1cb)]
        public void EveryBottomButtonSwitchesOnReleaseWithOriginalSound(UiScreen source, float x, UiScreen target, int sound)
        {
            List<int> sounds = new List<int>();
            UiFlow flow = Flow(source, sounds);
            flow.Update(At(x, 480, true, true));
            Assert.Equal(source, flow.Screen);
            Assert.Empty(sounds);
            flow.Update(At(x, 480, false, false));
            Assert.Equal(target, flow.Screen);
            Assert.Equal(sound < 0 ? new int[0] : new int[] { sound }, sounds);
            if (target == UiScreen.Game) Assert.Null(flow.Menu);
            else Assert.True(flow.IsPaused());
        }

        [Theory]
        [InlineData(UiScreen.Inventory)]
        [InlineData(UiScreen.Character)]
        [InlineData(UiScreen.SpellBook)]
        [InlineData(UiScreen.Journal)]
        [InlineData(UiScreen.Map)]
        public void AllDestinationPairsMatchOriginalLinks(UiScreen source)
        {
            UiScreen[] targets = { UiScreen.Inventory, UiScreen.Character, UiScreen.SpellBook, UiScreen.Journal, UiScreen.Map };
            float[] xs = { 142, 384, 628, 675, 45 };
            float[] ys = { 480, 480, 480, 340, 220 };
            // Check all 25 source/destination pairs against all screen-navigation hotspots.
            foreach (UiScreen target in targets)
            {
                bool found = false;
                for (int i = 0; i < xs.Length; i++)
                {
                    UiFlow flow = Flow(source, new List<int>());
                    Click(flow, xs[i], ys[i]);
                    if (flow.Screen == target && flow.Screen != source) found = true;
                }
                bool expected = target == UiScreen.Inventory && source != UiScreen.Inventory
                    || target == UiScreen.Character && source != UiScreen.Character
                    || target == UiScreen.Journal && source == UiScreen.Character;
                Assert.Equal(expected, found);
            }
        }

        [Theory]
        [InlineData(UiScreen.Inventory, "screens/inv_d")]
        [InlineData(UiScreen.Character, "screens/ncon")]
        [InlineData(UiScreen.SpellBook, "screens/qst_d")]
        [InlineData(UiScreen.Journal, "screens/qst_d")]
        [InlineData(UiScreen.Map, null)]
        public void BottomArtUsesOriginalCropWhileHeldAndNoHoverHighlight(UiScreen source, string pressed)
        {
            float[] xs = { 142, 384, 628 };
            int[] us = { 112, 352, 596 };
            for (int i = 0; i < xs.Length; i++)
            {
                UiFlow flow = Flow(source, new List<int>());
                UiDrawList list = new UiDrawList();
                flow.Update(At(xs[i], 480, false, false));
                flow.Build(list, 0);
                int idle = list.Cmds.Count;
                flow.Update(At(xs[i], 480, true, true));
                flow.Build(list, 0);
                Assert.Equal(idle + (pressed == null ? 0 : 1), list.Cmds.Count);
                if (pressed != null)
                {
                    UiDrawCmd art = list.Cmds[1];
                    Assert.Equal(pressed, art.Image);
                    Assert.Equal(us[i], art.U);
                    Assert.Equal(448, art.V);
                    Assert.Equal(i == 0 ? 60 : 64, art.W);
                    Assert.Equal(64, art.H);
                }
                flow.Update(At(780, 480, false, false));
                Assert.Equal(source, flow.Screen);
                flow.Build(list, 0);
                Assert.Equal(idle, list.Cmds.Count);
            }
        }

        [Theory]
        [InlineData(UiScreen.Inventory)]
        [InlineData(UiScreen.Character)]
        [InlineData(UiScreen.SpellBook)]
        [InlineData(UiScreen.Journal)]
        [InlineData(UiScreen.Map)]
        public void EscapeAfterCrossScreenNavigationReturnsToGame(UiScreen source)
        {
            List<int> sounds = new List<int>();
            UiFlow flow = Flow(source, sounds);
            // Deliberately leave a different panel in the old history stack.
            flow.Open(source == UiScreen.Character ? UiScreen.Inventory : UiScreen.Character);
            sounds.Clear();
            flow.Update(new UiInput { Escape = true });
            Assert.Equal(UiScreen.Game, flow.Screen);
            Assert.Equal(new int[] { 0x1cd, 0x1cb }, sounds);
        }

        [Fact]
        public void JournalPillAndPageBackKeepStatsAndOriginalSounds()
        {
            List<int> sounds = new List<int>();
            UiFlow flow = Flow(UiScreen.Character, sounds);
            flow.World.StatPoints = 6;
            // Reopen to initialize the working character sheet with points.
            flow.Open(UiScreen.Character);
            UiRect plus = CharacterScreen.Button(1);
            flow.Update(new UiInput { PointerX = plus.X0 + 1, PointerY = plus.Y0 + 1, Click = true });
            sounds.Clear();
            Click(flow, 675, 340);
            Assert.Equal(UiScreen.Journal, flow.Screen);
            Assert.Equal(new int[] { 0x1cc }, sounds);
            Assert.Equal(5, flow.World.StatPoints);
            sounds.Clear();
            Click(flow, 45, 220);
            Assert.Equal(UiScreen.Character, flow.Screen);
            Assert.Equal(new int[] { 0x1cc }, sounds); // page turn only; no character entry sound from journal
            Assert.Equal(10, flow.World.Player.Stats.Base[0]);
        }

        [Fact]
        public void InventoryBackpackReturnsToRootAndOtherDiscsDoNotInventTabs()
        {
            UiFlow flow = Flow(UiScreen.Inventory, new List<int>());
            InventoryScreen screen = (InventoryScreen)flow.Menu;
            screen.Open = new Item { Contents = new List<Item>() };
            Click(flow, 500, 360);
            Assert.Null(screen.Open);
            Click(flow, 500, 360);
            Assert.Equal(UiScreen.Inventory, flow.Screen);
            Click(flow, 600, 360); // hex-storage target, not a spell button (0x62d638)
            Click(flow, 700, 360); // drop target, not journal
            Assert.Equal(UiScreen.Inventory, flow.Screen);
        }

        [Theory]
        [InlineData(595, 480)]
        [InlineData(661, 480)]
        [InlineData(628, 447)]
        public void InventoryPortraitDoesNotExtendOutsideOriginalHitArea(float x, float y)
        {
            UiFlow flow = Flow(UiScreen.Inventory, new List<int>());
            Click(flow, x, y);
            Assert.Equal(UiScreen.Inventory, flow.Screen);
        }

        [Theory]
        [InlineData(UiScreen.Inventory, 660, 512, UiScreen.Character)]
        [InlineData(UiScreen.Character, 172, 512, UiScreen.Inventory)]
        [InlineData(UiScreen.SpellBook, 660, 512, UiScreen.Character)]
        [InlineData(UiScreen.Journal, 660, 512, UiScreen.Character)]
        [InlineData(UiScreen.Map, 660, 512, UiScreen.Character)]
        [InlineData(UiScreen.Character, 730, 370, UiScreen.Journal)]
        [InlineData(UiScreen.Journal, 90, 446, UiScreen.Character)]
        [InlineData(UiScreen.SpellBook, 90, 446, UiScreen.Game)]
        public void OriginalNavigationIncludesMaximumHitEdges(UiScreen source, float x, float y, UiScreen target)
        {
            UiFlow flow = Flow(source, new List<int>());
            Click(flow, x, y);
            Assert.Equal(target, flow.Screen);
        }

        [Theory]
        [InlineData(UiScreen.Character, 675, 340, UiScreen.Journal)]
        [InlineData(UiScreen.Journal, 45, 220, UiScreen.Character)]
        [InlineData(UiScreen.SpellBook, 45, 220, UiScreen.Game)]
        public void OtherNavigationWaitsForReleaseAndCancelsOutside(UiScreen source, float x, float y, UiScreen target)
        {
            List<int> sounds = new List<int>();
            UiFlow flow = Flow(source, sounds);
            flow.Update(At(x, y, true, true));
            Assert.Equal(source, flow.Screen);
            Assert.Empty(sounds);
            flow.Update(At(760, 440, false, false));
            Assert.Equal(source, flow.Screen);
            Assert.Empty(sounds);
            Click(flow, x, y);
            Assert.Equal(target, flow.Screen);
        }

        [Theory]
        [InlineData(UiScreen.Inventory, 0x1cb)]
        [InlineData(UiScreen.Character, 0x1cb)]
        [InlineData(UiScreen.SpellBook, 0x1cc)]
        [InlineData(UiScreen.Journal, 0x1cc)]
        [InlineData(UiScreen.Map, 0x1cb)]
        public void EntryPlaysExactlyOneOriginalSound(UiScreen target, int sound)
        {
            List<int> sounds = new List<int>();
            UiFlow flow = new UiFlow();
            flow.InventorySound = delegate(int id) { sounds.Add(id); };
            if (target == UiScreen.SpellBook) flow.OpenSpellBook(0);
            else if (target == UiScreen.Map) flow.OpenMap(null);
            else flow.Open(target);
            Assert.Equal(new int[] { sound }, sounds);
        }

        [Fact]
        public void DraggingAnItemOntoPortraitDoesNotNavigateOrLoseTheItem()
        {
            UiFlow flow = Flow(UiScreen.Inventory, new List<int>());
            Item item = new Item();
            flow.Inventory.Backpack[0] = item;
            InventoryScreen screen = (InventoryScreen)flow.Menu;
            screen.Dragging = item;
            screen.DragFrom = 0;
            Click(flow, 628, 480);
            Assert.Equal(UiScreen.Inventory, flow.Screen);
            Assert.Same(item, flow.Inventory.Backpack[0]);
            Assert.Null(screen.Dragging);
        }

        [Fact]
        public void MapGoToHexWaitsForReleaseAndReturnsToGame()
        {
            List<int> sounds = new List<int>();
            UiFlow flow = Flow(UiScreen.Inventory, sounds);
            flow.OpenMap("HEX");
            sounds.Clear();
            flow.Update(At(384, 52, true, true));
            Assert.Equal(UiScreen.Map, flow.Screen);
            Assert.Empty(sounds);
            flow.Update(At(384, 52, false, false));
            Assert.Equal(UiScreen.Game, flow.Screen);
            Assert.Equal(new int[] { 0x1cb }, sounds);
            Assert.Null(flow.MapTravel); // already standing at Hex
        }

        [Fact]
        public void LongMapPressStillBecomesADragOverBottomControls()
        {
            UiFlow flow = Flow(UiScreen.Map, new List<int>());
            flow.Update(At(628, 480, true, true));
            UiInput hold = At(628, 480, true, false);
            hold.Seconds = MapScreen.DragDelay + 0.01f;
            flow.Update(hold);
            Assert.True(((MapScreen)flow.Menu).Dragging);
            flow.Update(At(628, 480, false, false));
            Assert.Equal(UiScreen.Map, flow.Screen);
            Click(flow, 628, 480);
            Assert.Equal(UiScreen.Character, flow.Screen);
        }

        [Fact]
        public void SpellBookPageEdgeReturnsDetailToListThenClosesToGame()
        {
            List<int> sounds = new List<int>();
            UiFlow flow = Flow(UiScreen.Inventory, sounds);
            flow.OpenSpellBook(0);
            SpellBookScreen book = (SpellBookScreen)flow.Menu;
            book.Detail = 0;
            sounds.Clear();
            Click(flow, 45, 220);
            Assert.Equal(-1, book.Detail);
            Assert.Equal(new int[] { 0x1cc }, sounds);
            sounds.Clear();
            Click(flow, 45, 220);
            Assert.Equal(UiScreen.Game, flow.Screen);
            Assert.Equal(new int[] { 0x1cb }, sounds);
        }
    }
}
