// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Save;
using Xunit;

namespace Soulbringer.Tests
{
    // SaveLimbo: PSTART <-> LSTART moves as level_unload_objects_to_limbo (0x58eec0) and level_finish_load_and_init
    // (0x58f810) / obj_place_or_spawn_by_name (0x5c9640) make them.
    public class LimboMoveTests
    {
        static PersonRecord Person(string name, int slots, int seed, int extra)
        {
            byte[] raw = new byte[PersonRecord.Size];
            SaveBytes.SetString(raw, 0, 24, name);
            for (int i = 24; i < raw.Length; i++)
                raw[i] = (byte)(i * 7 + name.Length);
            PersonRecord p = new PersonRecord(raw);
            p.SlotEnabled = new byte[slots * 4];
            for (int i = 0; i < slots; i++)
                SaveBytes.SetInt(p.SlotEnabled, i * 4, i % 2);
            p.RandSeed = seed;
            p.ActorExtra = extra;
            return p;
        }

        static SaveMainFile File(params PersonRecord[] persons)
        {
            SaveMainFile m = new SaveMainFile();
            m.Persons.AddRange(persons);
            for (int g = 0; g < 4; g++)
                m.LevelLimbo.Add(new List<byte[]>());
            return m;
        }

        [Fact]
        public void ParkWritesTheOriginalFields()
        {
            PersonRecord p = Person("ER_BRIG_2", 5, 1234, 1);
            LimboPersonRecord r = SaveLimbo.Park(p, 2, 9000, 7000, 1.5f, 42.0);
            Assert.Equal(p.Raw, r.Raw.AsSpan(0, 0x1d0).ToArray());
            Assert.Equal(p.SlotEnabled, r.Raw.AsSpan(0x1d0, 20).ToArray());
            Assert.All(r.Raw.AsSpan(0x1d0 + 20, 0x250 - 0x1d0 - 20).ToArray(), b => Assert.Equal(0, b));
            Assert.Equal(5, r.SlotCount);
            Assert.Equal(9000, r.MapX);
            Assert.Equal(7000, r.MapY);
            Assert.Equal(1.5f, r.Heading);
            Assert.Equal(2, r.LevelIndex);
            Assert.Equal(0, SaveBytes.GetInt(r.Raw, 0x264));
            Assert.Equal(42.0, r.Time);
            Assert.Equal(1234, r.RandSeed);
            Assert.Equal(1, r.ActorExtra);
            PersonRecord back = SaveLimbo.Restore(r);
            Assert.Equal(p.Raw, back.Raw);
            Assert.Equal(p.SlotEnabled, back.SlotEnabled);
            Assert.Equal(p.RandSeed, back.RandSeed);
            Assert.Equal(p.ActorExtra, back.ActorExtra);
        }

        [Fact]
        public void LevelChangeOrderAndHero()
        {
            // level 1 (current): P, A, B; level 2's slot holds C, D (parked earlier)
            SaveMainFile m = File(Person("P", 3, 1, 0), Person("A", 4, 2, 0), Person("B", 4, 3, 1));
            m.LevelLimbo[2].Add(SaveLimbo.Park(Person("C", 2, 4, 0), 2, 1, 1, 0, 5.0).Raw);
            m.LevelLimbo[2].Add(SaveLimbo.Park(Person("D", 2, 5, 0), 2, 1, 1, 0, 5.0).Raw);
            SaveLimbo.ParkAll(m, 1, 100.0, i => Tuple.Create(10 * i, 20 * i, 0f));
            Assert.Empty(m.Persons);
            Assert.Equal(new[] { "B", "A", "P" }, m.LevelLimbo[1].ConvertAll(b => new LimboPersonRecord(b).Name));
            Assert.Equal(SaveLimbo.ParkTime(100.0), new LimboPersonRecord(m.LevelLimbo[1][0]).Time);
            Assert.Equal(20, new LimboPersonRecord(m.LevelLimbo[1][0]).MapX);   // B was index 2
            Assert.Equal(2, SaveLimbo.RestoreLevel(m, 2, 100.0));
            Assert.True(SaveLimbo.PlaceFromLimbo(m, "P"));
            Assert.Equal(new[] { "D", "C", "P" }, m.Persons.ConvertAll(p => p.Name));
            Assert.Equal(new[] { "B", "A" }, m.LevelLimbo[1].ConvertAll(b => new LimboPersonRecord(b).Name));
            // and back: level 1 comes back in its old order, the hero last
            SaveLimbo.ParkAll(m, 2, 200.0, i => Tuple.Create(0, 0, 0f));
            SaveLimbo.RestoreLevel(m, 1, 200.0);
            SaveLimbo.PlaceFromLimbo(m, "P");
            Assert.Equal(new[] { "A", "B", "P" }, m.Persons.ConvertAll(p => p.Name));
            Assert.Equal(new[] { "C", "D" }, m.LevelLimbo[2].ConvertAll(b => new LimboPersonRecord(b).Name));
        }

        // obj_restore_saved_person restores a record only once g_game_time has passed its time: the 40 steps start
        // 10 before the entry time, the last pass runs at entry + 0.01.
        [Fact]
        public void RestoreFollowsTheRecordTime()
        {
            SaveMainFile m = File();
            m.LevelLimbo[0].Add(SaveLimbo.Park(Person("OLD", 1, 0, 0), 0, 0, 0, 0, 10.0).Raw);
            m.LevelLimbo[0].Add(SaveLimbo.Park(Person("RECENT", 1, 0, 0), 0, 0, 0, 0, 95.0).Raw);
            m.LevelLimbo[0].Add(SaveLimbo.Park(Person("FUTURE", 1, 0, 0), 0, 0, 0, 0, 100.5).Raw);
            Assert.Equal(2, SaveLimbo.RestoreLevel(m, 0, 100.0));
            Assert.Equal(new[] { "OLD", "RECENT" }, m.Persons.ConvertAll(p => p.Name));
            Assert.Single(m.LevelLimbo[0]);
        }

        [Fact]
        public void AiOrderTracksMoves()
        {
            SaveGameFiles s = new SaveGameFiles();
            s.Main = File(Person("P", 1, 0, 0), Person("A", 1, 0, 0));
            Assert.True(s.AiMatchesPersons());
            s.AiOrder = SaveLimbo.PersonOrder(s.Main);
            SaveLimbo.ParkAll(s.Main, 0, 0, i => Tuple.Create(0, 0, 0f));
            SaveLimbo.RestoreLevel(s.Main, 1, 0);
            SaveLimbo.PlaceFromLimbo(s.Main, "P");
            Assert.False(s.AiMatchesPersons());
        }
    }
}
