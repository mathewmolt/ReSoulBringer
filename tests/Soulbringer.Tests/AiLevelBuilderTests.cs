// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Play;
using Soulbringer.Scripting;
using Soulbringer.World;
using Xunit;

namespace Soulbringer.Tests
{
    // The level's part of s_ai.sav built from the level's data files, and the persons' records found again for a slot
    // whose s_ai.sav is another level's (docs/formats/savegame.md 5.7).
    public class AiLevelBuilderTests
    {
        static string Text(AiRecord r)
        {
            if (r == null) return "none";
            StringBuilder b = new StringBuilder(r.Type);
            foreach (AiField f in r.Fields)
            {
                b.Append(' ').Append(f.Name).Append('=');
                if (f.Name == "pos")
                {
                    // the third dword's high half, and all of it on shapes without an angle, is stale memory
                    uint[] p = (uint[])f.Data;
                    b.Append(p[0]).Append(',').Append(p[1]).Append(',').Append(r.Type == "spatial 1" ? p[2] & 0xffff : 0);
                }
                else if (f.Data is List<AiRecord> kids)
                {
                    // the original writes a group's shapes in either order
                    List<string> t = kids.ConvertAll(Text);
                    t.Sort(StringComparer.Ordinal);
                    b.Append('(').Append(string.Join(")(", t)).Append(')');
                }
                else if (f.Data is uint[] a)
                    b.Append(string.Join(",", a));
                else
                    b.Append(f.Value);
            }
            return b.ToString();
        }

        static void Same(string what, List<AiSpatialEntry> want, List<AiSpatialEntry> got)
        {
            Assert.Equal(want.Count, got.Count);
            for (int i = 0; i < want.Count; i++)
            {
                Assert.True(Text(want[i].Object) == Text(got[i].Object), what + " " + i + "\noriginal " + Text(want[i].Object) + "\nbuilt    " + Text(got[i].Object));
                Assert.Equal(want[i].VisitKeys.Length, got[i].VisitKeys.Length);
            }
        }

        // Every original save: grid, colliders (with the doors' state), teleport strips and walk count as the original
        // wrote them, for each level a save exists for.
        [GameDataFact]
        public void BuiltLevelPartIsTheOriginals()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            HashSet<string> levels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(o.Dir);
                string level = s.Main.LevelName();
                AiSaveFile a = AiSaveReader.Read(s.Ai, AiSaveLayout.FromGameData(fs, s.Main));
                AiSaveFile b = AiLevelBuilder.Build(fs, level, a, s.Main.Doors);
                levels.Add(level);
                Assert.Equal(a.MapWidth, b.MapWidth);
                Assert.Equal(a.MapHeight, b.MapHeight);
                Assert.Equal(a.MapArray60, b.MapArray60);
                for (int i = 0; i < a.MapArray60.Length; i++)
                    if (a.MapArray60[i] != 0 && a.MapArray60[i] != 9)   // the sizes of the others are stale pointers
                        Assert.True(a.MapArray64[i] == b.MapArray64[i] && a.MapArray68[i] == b.MapArray68[i], level + " cell " + i);
                Same(level + " placement", a.Transforms, b.Transforms);
                Same(level + " teleport", a.Teleports, b.Teleports);
                Assert.Equal(a.CellWalkKeys.Length, b.CellWalkKeys.Length);
                HashSet<uint> keys = new HashSet<uint>(b.CellWalkKeys);
                foreach (AiSpatialEntry e in b.Transforms) if (e.Key != 0) { Assert.True(keys.Add(e.Key)); foreach (uint k in e.VisitKeys) Assert.True(keys.Add(k)); }
                Assert.Equal(b.CellWalkKeys.Length, new HashSet<uint>(b.CellWalkKeys).Count);
            }
            Assert.NotEmpty(levels);
        }

        static string AnyOriginal(string level)
        {
            foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
                if (SaveGameFiles.ReadDirectory(o.Dir).Main.LevelName() == level) return o.Dir;
            return null;
        }

        static PlaySession Start(GameFileSystem fs, SaveService svc, int slot)
        {
            PlaySession s = PlaySession.Start(fs, LevelLoader.Load(fs, "eriv"), LevelObjects.Load(fs, "eriv", null));
            string err;
            WorldState w = svc.Load(fs, s.Items, slot, out err);
            Assert.True(w != null, err);
            s.LoadWorld(w);
            s.EnterPendingLevel(fs);
            return s;
        }

        static void Go(GameFileSystem fs, PlaySession s, string level)
        {
            s.EnterLevel(LevelLoader.Load(fs, level), LevelObjects.Load(fs, level, null), null);
        }

        static void WithService(string level, Action<GameFileSystem, SaveService, string> test)
        {
            string src = AnyOriginal(level);
            if (src == null) return;
            string tmp = Path.Combine(Path.GetTempPath(), "sb-aibuild-" + Guid.NewGuid().ToString("N"));
            lock (AiSavePersonWriteTests.SwitchLock)
            {
                bool keep = OriginalSave.AiWriter;
                OriginalSave.AiWriter = true;
                try
                {
                    Directory.CreateDirectory(Path.Combine(tmp, "save5"));
                    foreach (string n in new[] { SaveGameFiles.MainName, SaveGameFiles.ScriptName, SaveGameFiles.AiName })
                        File.Copy(Path.Combine(src, n), Path.Combine(tmp, "save5", n));
                    test(GameFileSystem.FromEnvironment(), new SaveService { SaveDir = tmp }, tmp);
                }
                finally
                {
                    OriginalSave.AiWriter = keep;
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                }
            }
        }

        // The slot's s_ai.sav reads as its header level's, one actor per person, and nothing marks it stale.
        static AiSaveFile Fits(GameFileSystem fs, string dir)
        {
            SaveGameFiles s = SaveGameFiles.ReadDirectory(dir);
            AiSaveFile f = AiSaveReader.Read(s.Ai, AiSaveLayout.FromGameData(fs, s.Main));
            Assert.Equal(AiSaveLayout.ActorsOf(s.Main), f.Actors.Count);
            Assert.Equal(f.Transforms.Count, AiSaveLayout.TransformsInMineTail(s.Main));   // s_main's MINE tail, the same placements
            string side = Path.Combine(dir, ControlSaveFile.Name);
            Assert.False(File.Exists(side) && ControlSaveFile.ReadAiStale(File.ReadAllText(side)));
            return f;
        }

        static void Save(SaveService svc, PlaySession s, int slot)
        {
            string err;
            Assert.True(svc.Save(s, slot, "s" + slot, out err), err);
        }

        // Levels without persons in the files: the person order is the same on each (the hero, everybody else parked),
        // but the file is a level's, so each save needs its own (playtest: slots 126-195 kept faith's file).
        [GameDataFact]
        public void SamePersonsOnAnotherLevelStillGetThatLevelsFile()
        {
            WithService("southsq", (fs, svc, tmp) =>
            {
                PlaySession s = Start(fs, svc, 5);
                Go(fs, s, "ravcar");
                Save(svc, s, 6);
                Go(fs, s, "dune");
                List<string> before = SaveLimbo.PersonOrder(SaveGameFiles.ReadDirectory(Path.Combine(tmp, "save6")).Main);
                Save(svc, s, 7);
                Assert.Equal(before, SaveLimbo.PersonOrder(SaveGameFiles.ReadDirectory(Path.Combine(tmp, "save7")).Main));
                Assert.Equal(LevelObjects.Load(fs, "ravcar", null).Width - 1, Fits(fs, Path.Combine(tmp, "save6")).MapWidth);
                Assert.Equal(LevelObjects.Load(fs, "dune", null).Placements.Count, Fits(fs, Path.Combine(tmp, "save7")).Transforms.Count);
                // and after a reload
                PlaySession t = Start(fs, svc, 7);
                Go(fs, t, "thard");
                Save(svc, t, 8);
                Fits(fs, Path.Combine(tmp, "save8"));
            });
        }

        // Many levels, each saved and loaded again: every file is built over the one before it. Each person keeps the
        // record it had in the original save, and the file does not grow without end.
        [GameDataFact]
        public void ManyLevelChangesKeepEveryPersonsRecord()
        {
            WithService("southsq", (fs, svc, tmp) =>
            {
                Dictionary<string, int> types = Types(fs, Path.Combine(tmp, "save5"));
                PlaySession s = Start(fs, svc, 5);
                int first = 0, last = 0;
                string[] way = { "ravcar", "thard", "southsq", "nforest", "dune", "eriv", "ravcar", "southsq", "wsoul1", "lilith", "nforest", "southsq" };
                foreach (string level in way)
                {
                    Go(fs, s, level);
                    Save(svc, s, 6);
                    string dir = Path.Combine(tmp, "save6");
                    Fits(fs, dir);
                    foreach (KeyValuePair<string, int> t in Types(fs, dir))
                        if (types.ContainsKey(t.Key))
                            Assert.True(types[t.Key] == t.Value, level + " " + t.Key);
                    Assert.DoesNotContain(SaveService.ReadEntry(dir).Incomplete ?? new List<string>(), x => x.StartsWith("s_ai.sav", StringComparison.Ordinal));
                    last = SaveGameFiles.ReadDirectory(dir).Ai.Length;
                    if (level == "ravcar" && first == 0) first = last;
                    if (level == "ravcar") Assert.InRange(last, first * 9 / 10, first * 11 / 10);
                    s = Start(fs, svc, 6);
                }
            });
        }

        // person name -> character type, for names that occur once
        static Dictionary<string, int> Types(GameFileSystem fs, string dir)
        {
            SaveGameFiles s = SaveGameFiles.ReadDirectory(dir);
            AiSaveFile f = AiSaveReader.Read(s.Ai, AiSaveLayout.FromGameData(fs, s.Main));
            Dictionary<string, int> types = new Dictionary<string, int>();
            HashSet<string> twice = new HashSet<string>();
            List<string> order = SaveLimbo.PersonOrder(s.Main);
            for (int i = 0; i < order.Count; i++)
            {
                string name = order[i].Substring(order[i].LastIndexOf(':') + 1);
                if (!types.TryAdd(name, f.Actors[i].CharacterType)) twice.Add(name);
            }
            foreach (string n in twice) types.Remove(n);
            return types;
        }

        // A slot whose s_ai.sav is another level's, or has the persons in another order: said on the next save, and the
        // file is not used as a source. Such slots are not repaired.
        [GameDataFact]
        public void WrongFileIsReportedNotUsed()
        {
            WithService("southsq", (fs, svc, tmp) =>
            {
                PlaySession s = Start(fs, svc, 5);
                Go(fs, s, "ravcar");
                Save(svc, s, 6);
                Go(fs, s, "dune");
                Save(svc, s, 7);
                File.Copy(Path.Combine(tmp, "save6", SaveGameFiles.AiName), Path.Combine(tmp, "save7", SaveGameFiles.AiName), true);
                PlaySession t = Start(fs, svc, 7);
                Save(svc, t, 8);
                Assert.Contains(SaveService.ReadEntry(Path.Combine(tmp, "save8")).Incomplete, x => x.Contains("another level or other persons"));
                Go(fs, t, "thard");
                Save(svc, t, 9);
                Assert.Contains(SaveService.ReadEntry(Path.Combine(tmp, "save9")).Incomplete, x => x.Contains("records are not known"));
            });
        }

        // The hero's actor record names the item in the hero's hand: as the original writes it, for every original save.
        [GameDataFact]
        public void HeldWeaponIsTheOriginals()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            Soulbringer.Items.ItemCatalog items = Soulbringer.Items.ItemCatalog.Load(fs);
            string[] names = { "+0x70", "+0x74", "+0x78", "+0x7c", "+0x80", "+0x84", "+0x88", "+0x8c", "+0x90", "+0x20", "+0x24" };
            int drawn = 0, empty = 0;
            foreach (OriginalSaveFixtureTests.OriginalSave_ o in OriginalSaveFixtureTests.OriginalSaves())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(o.Dir);
                PersonRecord p = s.Main.Player();
                AiRecord a = AiSaveReader.Read(s.Ai, AiSaveLayout.FromGameData(fs, s.Main)).Actors[s.Main.Persons.IndexOf(p)].Actor;
                Assert.True(AiHeldWeapon.Matches(a, s.Main, p.HeldItem), o.Dir);
                foreach (PersonRecord r in s.Main.Persons)
                {
                    byte[] shown = (byte[])r.SlotEnabled.Clone();
                    HeroSave.ShowHands(r);
                    Assert.Equal(shown, r.SlotEnabled);
                }
                uint[] was = Array.ConvertAll(names, n => a.U32(n));
                if (p.HeldItem >= 0)
                {
                    AiHeldWeapon.Draw(a, was[0], was[1], AiHeldWeapon.StanceClass(items.Actions, items.Defs.All.Find(d => d.Group == was[0] && d.Record == was[1])));
                    drawn++;
                }
                else
                {
                    if (a.U32("+0xfc") == 0) continue;   // never had one in hand: +0x84 is unset
                    AiHeldWeapon.Sheathe(a);
                    empty++;
                }
                Assert.Equal(was, Array.ConvertAll(names, n => a.U32(n)));
            }
            Assert.True(drawn > 0 && empty > 0);
        }

        // Putting the weapon away and drawing one, on the same level and after a level change: the record follows
        // (before, the original stopped as soon as a hero with empty hands and the hand part shown came into view).
        [GameDataFact]
        public void HeldWeaponFollowsTheHerosHand()
        {
            WithService("southsq", (fs, svc, tmp) =>
            {
                foreach (string level in new[] { "southsq", "ravcar" })
                {
                    PlaySession s = Start(fs, svc, 5);
                    if (level != "southsq") Go(fs, s, level);
                    Soulbringer.Items.Item weapon = s.World.Player.Held;
                    if (weapon == null)
                        foreach (Soulbringer.Items.Item it in s.World.Player.Backpack)
                            if (it != null && it.Def.Group == 5) weapon = it;
                    Assert.NotNull(weapon);
                    foreach (Soulbringer.Items.Item hand in new[] { null, weapon, null })
                    {
                        s.World.Player.Held = hand;
                        if (hand != null)
                            Assert.True(Soulbringer.Combat.HeroRestore.MakeHeld(s.Combat, s.Combat.Hero, hand.Def.Name));
                        else
                        {
                            s.Combat.Hero.Drawn = s.Combat.Hero.WeaponVisible = false;
                            s.Combat.Hero.Weapon = null;
                        }
                        Save(svc, s, 6);
                        SaveMainFile m = SaveGameFiles.ReadDirectory(Path.Combine(tmp, "save6")).Main;
                        AiRecord a = Fits(fs, Path.Combine(tmp, "save6")).Actors[m.Persons.IndexOf(m.Player())].Actor;
                        Assert.Equal(hand == null, m.Player().HeldItem < 0);
                        Assert.Equal(hand == null, a.U32("+0x70") == AiHeldWeapon.None);
                        Assert.True(AiHeldWeapon.Matches(a, m, m.Player().HeldItem), level);
                        Assert.Equal(hand == null ? 0 : 1, SaveBytes.GetInt(m.Player().SlotEnabled, HeroSave.FirstHandPart * 4));
                    }
                }
            });
        }
    }
}
