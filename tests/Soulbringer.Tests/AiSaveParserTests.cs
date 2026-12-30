// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.World;
using Xunit;
using Xunit.Abstractions;

namespace Soulbringer.Tests
{
    // The sequential s_ai.sav parser (docs/formats/savegame.md 5): every sample parses to the end and writes back
    // byte-identical; its person records agree with the located positions (5.2) and cover the saves 5.2 misses.
    public class AiSaveParserTests
    {
        readonly ITestOutputHelper output;

        public AiSaveParserTests(ITestOutputHelper output)
        {
            this.output = output;
        }

        // Every distinct sample (s_main hash), original ones first.
        static List<string> Samples()
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>();
            foreach (OriginalSaveFixtureTests.OriginalSave_ s in OriginalSaveFixtureTests.OriginalSaves())
                Add(list, seen, s.Dir);
            foreach (string d in SaveFormatTests.SampleDirs())
                Add(list, seen, d);
            return list;
        }

        static void Add(List<string> list, HashSet<string> seen, string d)
        {
            if (!File.Exists(Path.Combine(d, SaveGameFiles.AiName)))
                return;
            byte[] main = File.ReadAllBytes(Path.Combine(d, SaveGameFiles.MainName));
            if (seen.Add(Convert.ToBase64String(System.Security.Cryptography.SHA1.HashData(main))))
                list.Add(d);
        }

        static AiSaveFile Parse(GameFileSystem fs, SaveGameFiles s, out AiSaveLayout layout)
        {
            layout = AiSaveLayout.FromGameData(fs, s.Main);
            return AiSaveReader.Read(s.Ai, layout);
        }

        [GameDataFact]
        public void EverySampleParsesAndWritesBackByteIdentical()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            List<string> samples = Samples();
            int originals = OriginalSaveFixtureTests.OriginalSaves().Count;
            int n = 0;
            SortedDictionary<string, int> classes = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (string d in samples)
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                AiSaveLayout layout;
                AiSaveFile f = Parse(fs, s, out layout);
                // the level's placements are the transforms the MINE tail has one pair for
                Assert.Equal(AiSaveLayout.TransformsInMineTail(s.Main), layout.TransformCount);
                Assert.Equal(AiSaveLayout.ShippedPathfindPairs, f.PathfindPairs.Count);
                Assert.Equal(layout.ActorCount, f.Actors.Count);
                CountClasses(f, classes);
                byte[] back = AiSaveWriter.Write(f);
                Assert.True(s.Ai.AsSpan().SequenceEqual(back), "s_ai.sav round trip " + d);
                // the layout without game files gives the same parse
                AiSaveFile g = AiSaveReader.Read(s.Ai, AiSaveLayout.FromSave(s.Main, layout.TeleportCount));
                Assert.Equal(f.Actors.Count, g.Actors.Count);
                n++;
            }
            output.WriteLine(n + " samples (" + originals + " original)");
            foreach (KeyValuePair<string, int> kv in classes)
                output.WriteLine(kv.Key + ": " + kv.Value);
            Assert.True(n > 0 || samples.Count == 0);
        }

        // Definitions per family and class id ("Poly 0x29"), spatial kind and actor character type.
        static void CountClasses(AiSaveFile f, SortedDictionary<string, int> counts)
        {
            HashSet<AiShared> seen = new HashSet<AiShared>();
            List<AiRecord> todo = new List<AiRecord>();
            foreach (AiSpatialEntry e in f.Transforms)
                if (e.Object != null) todo.Add(e.Object);
            foreach (AiSpatialEntry e in f.Teleports)
                if (e.Object != null) todo.Add(e.Object);
            foreach (AiActorEntry a in f.Actors)
            {
                if (a.Link.Object != null) todo.Add(a.Link.Object);
                todo.Add(a.Actor);
                Bump(counts, "actor type " + a.CharacterType);
            }
            while (todo.Count > 0)
            {
                AiRecord r = todo[todo.Count - 1];
                todo.RemoveAt(todo.Count - 1);
                if (r.Type.StartsWith("spatial", StringComparison.Ordinal))
                    Bump(counts, r.Type);
                foreach (AiField x in r.Fields)
                {
                    if (x.Data is AiRecord) todo.Add((AiRecord)x.Data);
                    else if (x.Data is List<AiRecord>) todo.AddRange((List<AiRecord>)x.Data);
                    else if (x.Data is AiRef)
                    {
                        AiShared t = ((AiRef)x.Data).Target;
                        if (t != null && seen.Add(t))
                        {
                            Bump(counts, t.Family + " 0x" + t.ClassId.ToString("x2"));
                            todo.Add(t.Body);
                        }
                    }
                }
            }
        }

        static void Bump(SortedDictionary<string, int> counts, string key)
        {
            int v;
            counts.TryGetValue(key, out v);
            counts[key] = v + 1;
        }

        // The parsed current-level persons against the located positions (5.2). The locator agrees person for person,
        // except where it skipped an actor record whose snapshots it does not recognise (a new motion resource between
        // the two snapshots, a heading beyond 2 pi): from there on every located position is the next parsed actor's.
        // The parser also covers the saves the locator gives up on.
        [GameDataFact]
        public void ParsedPersonsAgreeWithLocatedPositions()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int same = 0, shifted = 0, missed = 0, all = 0;
            foreach (string d in Samples())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                if (!s.AiMatchesPersons())
                    continue;
                all++;
                AiSaveLayout layout;
                AiSaveFile f = Parse(fs, s, out layout);
                List<AiActorPosition> parsed = OriginalSave.ParsedActorPositions(s, f);
                Assert.Equal(s.Main.Persons.Count, parsed.Count);
                List<AiActorPosition> at = OriginalSave.CurrentActorPositions(s);
                if (at == null)
                {
                    missed++;
                    output.WriteLine("located only by the parser: " + d);
                    continue;
                }
                // every snapshot pair of every actor, in file order (the locator's candidates come from these)
                List<int> offsets = new List<int>();
                foreach (AiActorEntry e in f.Actors)
                    offsets.Add(e.Position.Find("+0x20").Offset);
                int shift = 0;
                for (int i = 0; i < at.Count; i++)
                {
                    int k = offsets.IndexOf(at[i].PosOffset);
                    Assert.True(k >= 0, d + ": located #" + i + " is no actor's snapshot");
                    Assert.True(k == i + shift || k == i + shift + 1, d + ": located #" + i + " is actor " + k);
                    if (k == i + shift + 1)
                    {
                        output.WriteLine(d + ": the locator skipped actor " + (k - 1) + " (" + s.Main.Persons[k - 1].Name + ")");
                        shift++;
                    }
                    AiRecord pos = f.Actors[k].Position;
                    Assert.Equal((int)pos.U32("+0x28"), at[i].X);
                    Assert.Equal((int)pos.U32("+0x2a"), at[i].Y);
                    Assert.Equal(pos.F32("+0x24"), at[i].Heading);
                    Assert.Equal(f.Actors[k].Goal.Find("+0x20").Offset, at[i].GoalOffset);
                }
                if (shift == 0)
                    same++;
                else
                    shifted++;
            }
            output.WriteLine(same + " agree, " + shifted + " located one record off, " + missed + " only by the parser, of " + all);
            Assert.Equal(all, same + shifted + missed);
        }

        // The parsed offsets are those of the snapshots in the raw file: moving an actor in place and parsing again
        // gives the new position, and the rest of the file is unchanged.
        [GameDataFact]
        public void ParsedPositionsMoveInPlace()
        {
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            int n = 0;
            foreach (string d in Samples())
            {
                SaveGameFiles s = SaveGameFiles.ReadDirectory(d);
                if (s.Main.Persons.Count == 0 || n >= 6)
                    continue;
                AiSaveLayout layout;
                AiSaveFile f = Parse(fs, s, out layout);
                List<AiActorPosition> parsed = OriginalSave.ParsedActorPositions(s, f);
                SaveAiFile raw = SaveAiFile.Read((byte[])s.Ai.Clone());
                int last = parsed.Count - 1;
                raw.SetPosition(parsed[last], 1234, 5678, 1.5f);
                AiSaveFile g = AiSaveReader.Read(raw.Raw, layout);
                Assert.Equal(1234u, g.Actors[last].Position.U32("+0x28"));
                Assert.Equal(5678u, g.Actors[last].Goal.U32("+0x2a"));
                Assert.Equal(1.5f, g.Actors[last].Position.F32("+0x24"));
                Assert.True(raw.Raw.AsSpan().SequenceEqual(AiSaveWriter.Write(g)));
                n++;
            }
        }
    }
}
