// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Combat;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // A person PlaceC takes from another level's table (obj_place_or_spawn_by_name 0x5c9640: the stash record is the
    // GameObj copy only) comes without the controller it had there. Playtest 2026-12-06: after a load, the hero went by
    // hex stone (well, Jaard) to Madrigal; StartBartsAssault ran during the level entry and took ELRIC from faith1,
    // where the save had left his idle routine (ElricActions: Filter Timeout 5 Wander + captures,
    // SequenceRandomlySelects). That saved routine was replayed after the entry scripts, over EngageAndFace ELRIC P
    // 600: Elric stood laughing by the stone, the EngageAndFace wait and the next UUComplete ELRIC both ran into their
    // 30 s timeouts before ela401 and the walk to the town hall.
    public class ParkedPersonControlTests
    {
        readonly ITestOutputHelper output;

        public ParkedPersonControlTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        [GameDataFact]
        public void ElricTakenFromFaith1AfterALoadEngagesTheHeroAtOnce()
        {
            ScriptWorld scripts;
            PlaySession s = PersonControlTests.Enter("faith1", out scripts, "mj_BEEN_TO_HEX", "mj_RECOVER_CROWN");
            scripts.Engine.LoadFile("common.s");
            scripts.Engine.LoadFile("hexstns.s");   // loaded by eriv's SETUP (setup.s InitialSetup) in a real game
            scripts.Engine.RunBlock(scripts.Engine.FindVig("InitHexStones"));
            PersonControlTests.Settle(s, scripts);
            Fighter elric = s.Combat.Find("ELRIC");
            Assert.NotNull(elric);
            Assert.True(elric.Actor != null && elric.Actor.Control != null, "faith1 SETUP gives Elric ElricActions");
            // As a loaded save leaves a person of a level not yet entered (PlaySession.RestoreFighter): its
            // controller kept for replay when that level is entered.
            elric.SavedControl = elric.Actor.SaveControl();
            elric.FromSave = true;
            Assert.NotNull(elric.SavedControl);

            // Jaard hex stone in the well, the travel map, Madrigal's hex stone (as in the playtest).
            s.HasMapUi = true;
            s.RequestLevel("well", "WL_HEXSTONE");
            s.EnterPendingLevel((Soulbringer.Formats.IO.GameFileSystem)s.Files);
            PersonControlTests.Play(s, scripts, 60);
            s.World.Flags.Set("gd_GOT_TO_JAARD_HEX", 1);
            for (int i = 0; i < 60 * 30 && s.PendingHexStone == null; i++)
                PersonControlTests.Play(s, scripts, 1);
            Assert.Equal("JAARD", s.PendingHexStone);
            s.PendingHexStone = null;
            s.HexMapOpen = true;
            PersonControlTests.Play(s, scripts, 60);
            s.UseTeleMessage("t_FS_HEXSTONE");
            s.HexMapOpen = false;
            Assert.Equal("faith", s.PendingLevel);
            s.EnterPendingLevel((Soulbringer.Formats.IO.GameFileSystem)s.Files);

            int ticks = 0;
            for (; ticks < 60 * 40 && scripts.Dialogue.LineId != "ela401"; ticks++)
                PersonControlTests.Play(s, scripts, 1);
            output.WriteLine("ela401 after " + ticks * PlaySession.TickSeconds + " s");
            Assert.Equal("ela401", scripts.Dialogue.LineId);
            Assert.True(ticks * PlaySession.TickSeconds < 5.0f, "EngageAndFace ELRIC P 600 took " + ticks * PlaySession.TickSeconds + " s");
            elric = s.Combat.Find("ELRIC");
            Assert.Null(elric.SavedControl);
            float dx = elric.Mover.X - s.Hero.X, dy = elric.Mover.Y - s.Hero.Y;
            Assert.True(dx * dx + dy * dy <= 610.0f * 610.0f, "Elric within 600 of the hero");
            Assert.False(elric.Actor.Control is SequenceControl, "faith1's idle routine does not come along");
        }
    }
}
