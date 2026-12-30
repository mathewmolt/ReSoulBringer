// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Magic;
using Soulbringer.Progress;
using Soulbringer.Ui;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // docs/mechanics/seculorum.md: the element wheel of the character screen.
    public class SeculorumWheelTests
    {
        static int Polygons(CharacterScreen s)
        {
            UiDrawList list = new UiDrawList();
            s.Build(list, new UiFonts(), new UiText());
            return list.Cmds.FindAll(c => c.Kind == UiDrawKind.Polygon).Count;
        }

        [Fact]
        public void ShownOnlyAfterMalkuthExplainedIt()
        {
            WorldState w = new WorldState();
            Assert.Equal(0, Polygons(new CharacterScreen(w)));
            w.Flags.Set("f_SECULORUM", 1);
            // five wedges with their rim, five bars with their pointer, the hub
            Assert.Equal(21, Polygons(new CharacterScreen(w)));
        }

        [Fact]
        public void WedgesAreAsWideAsTheHeroesShares()
        {
            WorldState w = new WorldState();
            w.ElementShares[SpellRules.Fire] = 0.5f;
            w.ElementShares[SpellRules.Spirit] = 0.25f;
            w.ElementShares[SpellRules.Air] = 0.125f;
            w.ElementShares[SpellRules.Earth] = 0.125f;
            w.ElementShares[SpellRules.Water] = 0;
            Assert.Equal(new[] { 0, 180, 270, 315, 360 }, new SeculorumWheel(w, null).Angles);
        }

        [Fact]
        public void TurnsFifteenDegreesASecondClockwise()
        {
            WorldState w = new WorldState();
            w.Flags.Set("f_SECULORUM", 1);
            CharacterScreen s = new CharacterScreen(w);
            Assert.Equal(new[] { 0, 72, 144, 216, 288 }, s.Wheel.Angles);
            for (int i = 0; i < 61; i++)
                s.Handle(new UiInput { Seconds = 1 / 60.0f });
            Assert.Equal(new[] { 15, 87, 159, 231, 303 }, s.Wheel.Angles);
            Assert.Equal(2, s.Wheel.Frame);   // six art frames a second, four in a round
            s.Wheel.Update(5);
            Assert.Equal(18, s.Wheel.Angles[4]);
        }

        [Fact]
        public void LengthIsThePartOfTheSpellsTheHeroCanCast()
        {
            ActionsDat a = new ActionsDat();
            for (int i = 0; i < 10; i++)
                a.All.Add(new ActionDef { Id = 0x100 + i, Flags = 1u << SpellRules.Fire, Word20 = 10 * (i + 1) });
            a.All.Add(new ActionDef { Id = 0x14a, Flags = 1u << SpellRules.Fire, Word20 = 1 });   // past the counted ids
            Assert.Equal(0.5f, SeculorumWheel.Length(a, SpellRules.Fire, 20));
            Assert.Equal(0.7f, SeculorumWheel.Length(a, SpellRules.Fire, 70));
            Assert.Equal(1.0f, SeculorumWheel.Length(a, SpellRules.Fire, 200));
        }

        // The original's mix-up: the lengths are in spell mask order, the wedges are not.
        [Fact]
        public void LengthsKeepTheOriginalsOrder()
        {
            ActionsDat a = new ActionsDat();
            a.All.Add(new ActionDef { Id = 0x100, Flags = 1u << SpellRules.Air, Word20 = 5 });
            WorldState w = new WorldState();
            w.Player.Stats.Base[HeroStats.Magic] = 9;
            Assert.Equal(new[] { 1.0f, 0.5f, 0.5f, 0.5f, 0.5f }, new SeculorumWheel(w, a).Lengths);
            Assert.Equal(SpellRules.Fire, SeculorumWheel.Order[0]);
        }

        [Theory]
        [InlineData(0, 72, new[] { 63, 63, 63, 0, 127, 0, 127, 42 })]
        [InlineData(100, 130, new[] { 63, 63, 127, 74, 127, 115 })]
        [InlineData(0, 180, new[] { 63, 63, 63, 0, 127, 0, 127, 127, 63, 127 })]
        [InlineData(10, 5, new[] { 63, 63, 74, 0, 127, 0, 127, 127, 0, 127, 0, 0, 68, 0 })]
        public void WedgeOutlineFollowsTheSquare(int start, int end, int[] expected)
        {
            List<int> outline = SeculorumWheel.Outline(start, end);
            Assert.Equal(expected, outline.ToArray());
        }
    }
}
