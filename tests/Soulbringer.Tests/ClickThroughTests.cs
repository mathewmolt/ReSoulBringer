// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Map;
using Soulbringer.Interaction;
using Soulbringer.Physics;
using Soulbringer.Play;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // A press a UI screen, popup, HUD button or dialogue consumed must never reach the world (click-to-walk or a
    // pick) when that screen closes on its press or release, nor while the button stays held afterwards.
    // Mirrors TerrainViewer.UpdateInteraction: UiFlow.Update, then BlockPress while captured, then GroundClick.Pointer.
    public class ClickThroughTests
    {
        static PlaySession Session()
        {
            PlaySession s = new PlaySession();
            s.Level = new LevelTerrain();
            s.Level.Map = new MapFile();
            s.Level.Map.Width = 24; s.Level.Map.Height = 24;
            s.Level.Map.Cells = new MapCell[24 * 24];
            for (int i = 0; i < s.Level.Map.Cells.Length; i++) s.Level.Map.Cells[i] = new MapCell();
            s.Ground = new LevelGround(s.Level);
            s.Hero.X = 1024; s.Hero.Y = 1024;
            return s;
        }

        static InteractTarget Ground()
        {
            InteractTarget t = new InteractTarget();
            t.Kind = InteractKind.Ground; t.HasAimPoint = true; t.AimX = 2048; t.AimY = 1024;
            return t;
        }

        double clock = 10;
        bool lastDown;

        // One frame: the UI first (closeAfter runs as the screen's own close would, inside its Update), then the world.
        bool Frame(UiFlow flow, PlaySession s, bool down, Action closeAfter = null, bool dialogueTook = false)
        {
            UiInput input = new UiInput(); input.PointerX = 320; input.PointerY = 200;
            input.PointerDown = down; input.Click = down && !lastDown;
            lastDown = down;
            flow.Update(input);
            if (closeAfter != null) closeAfter();
            s.Paused = flow.IsPaused();
            if (flow.PointerCaptured || dialogueTook) s.GroundClick.BlockPress(down);
            clock += 0.5;
            return s.GroundClick.Pointer(s, down, !flow.IsPaused(), Ground(), clock, false, false);
        }

        void AssertNoWalk(PlaySession s)
        {
            Assert.False(s.GroundClick.Active);
            Assert.Null(s.Pick);
        }

        void AssertFreshClickWalks(UiFlow flow, PlaySession s)
        {
            Assert.Equal(UiScreen.Game, flow.Screen);
            clock += 5;   // no double-click run
            Assert.True(Frame(flow, s, true));
            Assert.True(s.GroundClick.Active);
            Assert.False(s.GroundClick.PressBlocked);
        }

        [Fact]
        public void MenuItemClosingOnPressDoesNotWalk()
        {
            UiFlow flow = new UiFlow(); PlaySession s = Session();
            flow.OpenGameMenu();
            Assert.False(Frame(flow, s, true, () => flow.Back()));   // e.g. Resume on the press
            Assert.Equal(UiScreen.Game, flow.Screen);
            for (int i = 0; i < 5; i++) Assert.False(Frame(flow, s, true));   // still held
            Assert.False(Frame(flow, s, false));
            AssertNoWalk(s);
            AssertFreshClickWalks(flow, s);
        }

        [Fact]
        public void MenuItemClosingOnReleaseDoesNotWalk()
        {
            UiFlow flow = new UiFlow(); PlaySession s = Session();
            flow.OpenGameMenu();
            Frame(flow, s, true); Frame(flow, s, true);
            Assert.False(Frame(flow, s, false, () => flow.Back()));
            Assert.False(Frame(flow, s, false));
            AssertNoWalk(s);
            AssertFreshClickWalks(flow, s);
        }

        [Fact]
        public void SaveLoadBackOrbDoesNotWalk()
        {
            UiFlow flow = new UiFlow(); PlaySession s = Session();
            flow.OpenGameMenu();
            flow.Open(UiScreen.Load);
            Frame(flow, s, true, () => { flow.Back(); flow.Back(); });   // back orb, then the menu's Resume
            Assert.Equal(UiScreen.Game, flow.Screen);
            for (int i = 0; i < 3; i++) Assert.False(Frame(flow, s, true));
            Frame(flow, s, false);
            AssertNoWalk(s);
            AssertFreshClickWalks(flow, s);
        }

        [Fact]
        public void PopupConfirmDoesNotWalk()
        {
            UiFlow flow = new UiFlow(); PlaySession s = Session();
            flow.OpenGameMenu();
            flow.Open(UiScreen.Options);
            Assert.False(Frame(flow, s, true, () => flow.Back()));
            Assert.False(Frame(flow, s, true, () => { while (flow.Screen != UiScreen.Game) flow.Back(); }));
            Assert.False(Frame(flow, s, true));
            Frame(flow, s, false);
            AssertNoWalk(s);
            AssertFreshClickWalks(flow, s);
        }

        [Theory]
        [InlineData(118, 447)]
        [InlineData(520, 447)]
        public void HudScreenToggleDoesNotWalk(float x, float y)
        {
            UiFlow flow = new UiFlow(); PlaySession s = Session();
            // the HUD button opens the screen on the press
            UiInput input = new UiInput(); input.PointerX = x; input.PointerY = y; input.PointerDown = true; input.Click = true;
            flow.Update(input);
            lastDown = true;
            Assert.NotEqual(UiScreen.Game, flow.Screen);
            Assert.True(flow.PointerCaptured);
            Frame(flow, s, false);
            // the screen's own button (or the HUD) closes it again on the next press
            Assert.False(Frame(flow, s, true, () => flow.Back()));
            Assert.Equal(UiScreen.Game, flow.Screen);
            Assert.False(Frame(flow, s, true));
            Frame(flow, s, false);
            AssertNoWalk(s);
            AssertFreshClickWalks(flow, s);
        }

        [Fact]
        public void DialogueLastOptionDoesNotWalk()
        {
            UiFlow flow = new UiFlow(); PlaySession s = Session();
            Assert.False(Frame(flow, s, true, null, true));   // the press answers the last option; the dialogue ends
            for (int i = 0; i < 3; i++) Assert.False(Frame(flow, s, true));
            Frame(flow, s, false);
            AssertNoWalk(s);
            AssertFreshClickWalks(flow, s);
        }

        [Fact]
        public void PressHeldThroughAPauseDoesNotResumeWalking()
        {
            UiFlow flow = new UiFlow(); PlaySession s = Session();
            Assert.True(Frame(flow, s, true));
            s.GroundClick.Cancel();
            flow.OpenGameMenu();
            Frame(flow, s, true);
            Frame(flow, s, true, () => flow.Back());
            Assert.False(Frame(flow, s, true));
            Assert.False(s.GroundClick.Active);
            Frame(flow, s, false);
            AssertFreshClickWalks(flow, s);
        }
    }
}
