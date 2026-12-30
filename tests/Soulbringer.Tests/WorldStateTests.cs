// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The game-wide door table (docs/mechanics/save-state.md).
    public class WorldStateTests
    {
        static DoorRecord Rec(string level, string name, int state)
        {
            DoorRecord r = new DoorRecord();
            r.Level = level;
            r.Name = name;
            r.State = state;
            r.Speed = 0.03f;
            return r;
        }

        [Fact]
        public void SyncSnapsTransientsAndCopiesStateToSameNamedDoors()
        {
            DoorTable t = new DoorTable();
            t.AddRecords(new List<DoorRecord> { Rec("eriv", "gate", 1), Rec("Faith", "gate", 1), Rec("eriv", "hut", 1), Rec("Faith", "other", 2) });
            Assert.True(t.Set("ERIV", "gate", DoorState.Opening));
            t.Get("eriv", "gate").Progress = 0.4f;
            Assert.False(t.Set("eriv", "nope", DoorState.Open));
            t.Sync("eriv");
            Assert.Equal(DoorState.Open, t.Get("eriv", "gate").State);
            Assert.Equal(0.0f, t.Get("eriv", "gate").Progress);
            Assert.Equal(DoorState.Open, t.Get("faith", "gate").State);
            Assert.Equal(DoorState.Closed, t.Get("eriv", "hut").State);
            Assert.Equal(DoorState.Locked, t.Get("faith", "other").State);
            // Instant script commands reach every level.
            Assert.Equal(2, t.SetAll("GATE", DoorState.Locked));
            Assert.Equal(1.0f, t.Get("faith", "gate").Progress);
        }

        [Fact]
        public void WriteReadRoundTrips()
        {
            WorldState w = new WorldState();
            w.Doors.AddRecords(new List<DoorRecord> { Rec("eriv", "dallis", 1), Rec("Faith", "deriv_faith", 2) });
            w.Doors.Set("eriv", "dallis", DoorState.Opening);
            w.Doors.Get("eriv", "dallis").Progress = 0.123456789f;
            string text = w.WriteToString();
            Assert.StartsWith("SBWORLD 1\nDOORS 2\nDOOR eriv dallis 8 0 0.03 0.12345679\n", text);
            WorldState r = WorldState.Read(text);
            Assert.Equal(text, r.WriteToString());
            Assert.Equal(DoorState.Locked, r.Doors.Get("faith", "deriv_faith").State);
        }

        [GameDataFact]
        public void NewGameLoadsEveryLevelsDoors()
        {
            WorldState w = WorldState.NewGame(GameFileSystem.FromEnvironment());
            Assert.True(w.Doors.Entries.Count > 100, "doors " + w.Doors.Entries.Count);
            Assert.Equal(DoorState.Closed, w.Doors.Get("eriv", "deriv_faith").State);
            Assert.NotNull(w.Doors.Get("faith", "deriv_faith"));
        }

        static void Enter(PlaySession s, string dir, string point)
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            s.EnterLevel(LevelLoader.Load(fs, dir), LevelObjects.Load(fs, dir, null), point);
        }

        [GameDataFact]
        public void OpenedDoorStaysOpenAcrossLevels()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            DoorState forest = s.World.Doors.Get("faith", "dfaith_nforest").State;
            Door gate = s.Doors.Find("deriv_faith");
            Assert.Equal(DoorState.Closed, gate.State);
            DoorSet.Activate(gate, false);
            for (int i = 0; i < 60; i++)
                s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.Equal(DoorState.Open, gate.State);
            // Allis' door is left mid-opening: it is open on return (door_table_sync_states).
            DoorSet.Activate(s.Doors.Find("dallis"), false);
            s.Tick(new Soulbringer.Actors.MoveInput(), new Soulbringer.Camera.CameraInput());
            Assert.Equal(DoorState.Opening, s.Doors.Find("dallis").State);

            Enter(s, "faith", "FS_EAST_ARCH");
            // The far side of the arch has the same name and follows (the original copies states by name on leaving);
            // faith's other gate is untouched.
            Assert.Equal(DoorState.Open, s.Doors.Find("deriv_faith").State);
            Assert.Equal(0.0f, s.Doors.Find("deriv_faith").Progress);
            Assert.Equal(forest, s.Doors.Find("dfaith_nforest").State);
            s.SetDoorsByName("dfaith_nforest", DoorState.Open);
            Assert.Equal(DoorState.Open, s.Doors.Find("dfaith_nforest").State);

            Enter(s, "eriv", "ER_NORTH_ARCH");
            Assert.Equal(DoorState.Open, s.Doors.Find("deriv_faith").State);
            Assert.Equal(0.0f, s.Doors.Find("deriv_faith").Progress);
            Assert.Equal(DoorState.Open, s.Doors.Find("dallis").State);
            Assert.Equal(DoorState.Open, s.World.Doors.Get("faith", "dfaith_nforest").State);
        }
    }
}
