// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Formats.Save.Ai
{
    // One person of the s_main order (PSTART, then every LSTART record by group) the assembled s_ai.sav is written for.
    public class AiPersonSlot
    {
        public string Name;
        public string Level;          // the level the person is on
        public int LevelSlot = -1;    // that level's place in paths.dat; -1 past the levels (RemoveC)
        public bool Current;          // PSTART: the current level's g_obj_table
        public int Source = -1;       // its actor in the source file (the files the persons were loaded from)
        public bool Dead;             // s_main hp <= 0 now
        public bool WasDead;          // already dead in the source file (its record is a dead body)
        public AiNewActor New;        // the actor to make: the source file has none, or the person died or got new orders since
        public bool HasPlace;
        public float X, Y, Heading;   // map units, radians
    }

    // Builds the s_ai.sav of a save whose level or person order differs from the one its persons' file was written
    // for (docs/formats/savegame.md 5.7). Sections 1, 1b, 1c, 2 and 4 belong to the level and come from `level`
    // (a file the original wrote on the target level); section 3 is rebuilt in the s_main order from the persons'
    // own records in `source`, copied with fresh keys (AiKeyRemap), in the form their place needs (AiActorForm), placed
    // with AiActorPlacement. A person the source does not have, or killed since, gets a new record (AiNewActor); without
    // the data for one, a killed person gets a dead body of an original save (AiDeadBodySample).
    public static class AiLevelAssembler
    {
        public class Result
        {
            public AiSaveFile File;
            public Dictionary<int, float[]> Placed = new Dictionary<int, float[]>();
            public List<string> Incomplete = new List<string>();   // what the original will not see as the rebuild left it
            public string Failure;                                 // set: no file (fall back)
        }

        public static Result Assemble(AiSaveFile level, AiSaveFile source, IList<AiPersonSlot> slots, int hero,
            IList<AiDeadBodySample> bodies, double clock)
        {
            Result r = new Result();
            AiSaveFile f = Shell(level);
            f.LevelTime = (ulong)BitConverter.DoubleToInt64Bits(clock);
            AiKeyPool pool = new AiKeyPool(level);
            pool.Reserve(source);
            AiKeyRemap remap = new AiKeyRemap(source, f, pool);
            if (!remap.Valid)
            {
                r.Failure = "source and level file differ: " + remap.Problem;
                return r;
            }
            Dictionary<AiSaveFile, AiKeyRemap> others = new Dictionary<AiSaveFile, AiKeyRemap>();
            Dictionary<int, float[]> want = new Dictionary<int, float[]>();
            HashSet<int> linked = new HashSet<int>();
            for (int i = 0; i < slots.Count; i++)
            {
                AiPersonSlot s = slots[i];
                AiActorEntry from = s.Source >= 0 && s.Source < source.Actors.Count ? source.Actors[s.Source] : null;
                AiActorEntry e = s.New != null ? s.New.Build(f, pool) : null;
                if (e == null && from == null)
                {
                    r.Failure = s.Name + ": no record in the source file";
                    return r;
                }
                if (e == null && s.Dead && !s.WasDead)
                {
                    AiDeadBodySample b = bodies != null ? AiDeadBodySample.Pick(bodies, s.Name, s.Level, from.CharacterType, from.PointCount) : null;
                    if (b == null)
                    {
                        // the original then has a body with hp 0 that keeps its living AI (as before); the caller reports
                        // it when it checks the written file (OriginalSave.Revalidate)
                        e = remap.Clone(from);
                    }
                    else
                        e = RemapFor(others, b.File, f, pool, source, remap).Clone(b.Actor);
                }
                else if (e == null)
                    e = remap.Clone(from);
                if (e == null)
                {
                    r.Failure = s.Name + ": " + remap.Problem;
                    return r;
                }
                if (s.Current)
                {
                    // brought back on another level than it was left on: without its orders, as the original does it
                    // (ai_actor_relink_to_spatial_obj_and_restart ai:0x10004440)
                    int left = (int)e.Actor.U32("+0x4");
                    if (left != -1 && left != s.LevelSlot)
                        AiActorForm.DropTasks(e);
                    if (s.Dead && (!s.WasDead || e.Link.Key != 0 || e.ListNode == 0) && !AiActorForm.HasTask(e))
                        AiActorForm.Body(e, pool);
                    else if (e.Link.Key == 0 && !AiActorForm.IsDeadBody(e))
                    {
                        AiActorForm.Link(e, pool);
                        linked.Add(i);
                    }
                    if (s.HasPlace)
                        want[i] = new[] { s.X, s.Y, s.Heading };
                    else if (linked.Contains(i))
                        r.Incomplete.Add(s.Level + "/" + s.Name + ": no position known");
                }
                else
                {
                    AiActorForm.Limbo(e, s.Dead, s.LevelSlot);
                    if (s.Dead && s.HasPlace)
                    {
                        e.Actor.Set("+0xe0", Clamp(s.X));
                        e.Actor.Set("+0xe2", Clamp(s.Y));
                    }
                }
                f.Actors.Add(e);
            }
            Dictionary<int, float[]> done = AiActorPlacement.Place(f, want, hero);
            foreach (KeyValuePair<int, float[]> kv in want)
            {
                if (done.ContainsKey(kv.Key))
                    continue;
                // no free spot: the file's place is the stale one of another level, so put it there anyway
                if (AiActorPlacement.Move(f.Actors[kv.Key], kv.Value[0], kv.Value[1], kv.Value[2]))
                    done[kv.Key] = kv.Value;
                r.Incomplete.Add(slots[kv.Key].Level + "/" + slots[kv.Key].Name + ": no free spot at " + (int)kv.Value[0] + ", " + (int)kv.Value[1]);
            }
            r.Placed = done;
            r.File = f;
            return r;
        }

        static AiKeyRemap RemapFor(Dictionary<AiSaveFile, AiKeyRemap> others, AiSaveFile from, AiSaveFile to, AiKeyPool pool, AiSaveFile source, AiKeyRemap sourceRemap)
        {
            if (from == source)
                return sourceRemap;
            AiKeyRemap m;
            if (!others.TryGetValue(from, out m))
            {
                pool.Reserve(from);
                others[from] = m = new AiKeyRemap(from, to, pool);
            }
            return m;
        }

        // The level's sections without persons; the motion cache is copied (entries may be appended).
        static AiSaveFile Shell(AiSaveFile l)
        {
            AiSaveFile f = new AiSaveFile();
            f.Version = l.Version;
            f.LevelField64 = l.LevelField64;
            f.LevelTime = l.LevelTime;
            f.LevelField18 = l.LevelField18;
            f.Global4c = l.Global4c;
            f.Global50 = l.Global50;
            f.Global54 = l.Global54;
            f.Words = (ushort[])l.Words.Clone();
            f.Name = l.Name;
            foreach (AiMotionCacheEntry m in l.Motions)
                f.Motions.Add(new AiMotionCacheEntry { Name = m.Name, Field10 = m.Field10, Field08 = m.Field08, Field0c = m.Field0c });
            f.PathfindPairs = new List<AiKeyPair>(l.PathfindPairs);
            f.MapWidth = l.MapWidth;
            f.MapHeight = l.MapHeight;
            f.MapArray60 = l.MapArray60;
            f.MapArray64 = l.MapArray64;
            f.MapArray68 = l.MapArray68;
            f.Transforms = l.Transforms;
            f.Teleports = l.Teleports;
            f.CellWalkKeys = l.CellWalkKeys;
            return f;
        }

        static ushort Clamp(float v)
        {
            return (ushort)Math.Max(1, Math.Min(0xfffe, (int)Math.Round(v)));
        }

        // A person killed in the rebuild on the file's own level (NF-031 path): actor i of f becomes the dead body
        // sample b at the record's place. False when b is null.
        public static bool MakeDead(AiSaveFile f, int i, AiDeadBodySample b)
        {
            if (b == null)
                return false;
            AiKeyPool pool = new AiKeyPool(f);
            pool.Reserve(b.File);
            AiKeyRemap m = new AiKeyRemap(b.File, f, pool);
            AiActorEntry e = m.Clone(b.Actor);
            if (e == null)
                return false;
            AiActorForm.Body(e, pool);
            f.Actors[i] = e;
            return true;
        }

        // The same with the body made anew, in the fall the person died in.
        public static bool MakeDead(AiSaveFile f, int i, AiNewActor body)
        {
            AiKeyPool pool = new AiKeyPool(f);
            AiActorEntry e = body != null ? body.Build(f, pool) : null;
            if (e == null)
                return false;
            AiActorForm.Body(e, pool);
            f.Actors[i] = e;
            return true;
        }

        // A living person whose orders changed since its record was written: actor i of f is made anew, on the file's
        // level (slot -1) or as left on the level of that slot.
        public static bool Renew(AiSaveFile f, int i, AiNewActor person, int slot)
        {
            AiKeyPool pool = new AiKeyPool(f);
            AiActorEntry e = person != null ? person.Build(f, pool) : null;
            if (e == null)
                return false;
            if (slot < 0)
                AiActorForm.Link(e, pool);
            else
                AiActorForm.Limbo(e, false, slot);
            f.Actors[i] = e;
            return true;
        }
    }
}

namespace Soulbringer.Formats.Save.Ai
{
    // The persons' s_ai.sav as loaded, kept across level changes in play (SaveGameFiles.AiSource).
    public class AiSaveSource
    {
        public AiSaveFile File;
        public List<string> Order;    // SaveLimbo.PersonOrder of the files it was written for
        public List<bool> Dead;       // s_main hp <= 0 per person, same order
        public string Level;          // the level it was written on
        public double GameTime;       // s_main g_game_time when it was written
    }
}
