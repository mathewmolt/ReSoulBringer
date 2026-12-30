// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.Save;

namespace Soulbringer.Fx
{
    // One EMSTART emitter record the rebuild simulates (scripted fire / burn, daze, vomit), with its owner's name in
    // place of the g_obj_table index (+0x1d), which only means something against the file's PSTART order.
    public class SavedFxEmitter
    {
        public byte[] Raw;
        public string Owner;   // null: no owner (0xff, the fire boxes)
    }

    // The EMSTART records of the fire / burn boxes (ScriptFireParticles), the daze sparks and the vomit
    // (StatusParticles). save_write_world_state (0x59a0a0) writes every g_fx_particles entry (0x34 bytes) with its
    // +0x28 / +0x2c / +0x30 callbacks turned into g_fx_handler_table ids (misc_remap_id_inverse_through_table 0x59d734,
    // table fx_handler_table_init 0x67b780); a callback missing from the table (blue fire's 0x4f27d0) stays a raw
    // pointer, which the reader (0x59d704) leaves as it is. Records the rebuild does not simulate keep their place.
    public static class FxEmitterSave
    {
        public const int LightId = 0x01;           // 0x4f3fc0 fx_pool10k_draw_light_at_box_center (AddBigFire)
        public const int TimerId = 0x02;           // 0x4f3d40 misc_float_timer18_tick_expired
        public const int BoxId = 0x05;             // 0x4f2490 random point in the box pos..vel
        public const int RenderPointId = 0x0d;     // 0x4f14f0 (behaviour 1)
        public const int BlendPointId = 0x15;      // 0x4f11a0 (behaviour 12)
        public const int DazeId = 0x21;            // 0x4e64e0
        public const int SpiritId = 0x22;          // 0x4e6220 (Secumind's Spirit sparks)
        public const int VomitId = 0x63;           // 0x51d9d0
        public const int YellowFireId = 0x19;      // 0x4f3470
        public const int GreenFireId = 0x1a;       // 0x4f2970
        public const int BlueFireRaw = 0x4f27d0;   // not in the table: saved as the pointer
        public const int Size = 0x34;
        public const int PointId = 0x10;           // 0x4f2760 fx_pool10k_alloc_at_point (fx_spawn_particle_at default)
        public const int SphereId = 0x12;          // 0x4f1a60 random point on the sphere pos, radius +0xc
        public const int LockDoorId = 0x33;        // 0x5287d0 (FX_LockDoor)
        public const int SpellGlowId = 0x52;       // 0x5286e0 (DoAction 330, the gather at the target)
        public static readonly int[] PuzzleIds = { 0x6b, 0x6a, 0x69 };   // 0x51d220 / 0x51d490 / 0x51d700

        static int Int(byte[] b, int o) { return SaveBytes.GetInt(b, o); }

        // AddBigFire (0x561468): the yellow fire box whose +0x28 callback is the never-ending light 0x4f3fc0.
        public static bool IsBigFire(byte[] b)
        {
            return b != null && b.Length == Size && b[0x1c] == 1 && Int(b, 0x28) == LightId && Int(b, 0x2c) == BoxId &&
                Int(b, 0x30) == YellowFireId;
        }

        public static int FireColour(byte[] b)
        {
            if (b == null || b.Length != Size || b[0x1c] != 1 || Int(b, 0x28) != TimerId || Int(b, 0x2c) != BoxId)
                return -1;
            int id = Int(b, 0x30);
            return id == YellowFireId ? 0 : id == BlueFireRaw ? 1 : id == GreenFireId ? 2 : -1;
        }

        public static bool IsDaze(byte[] b)
        {
            return b != null && b.Length == Size && b[0x1c] == 8 && Int(b, 0x28) == TimerId &&
                Int(b, 0x2c) == RenderPointId && Int(b, 0x30) == DazeId;
        }

        public static bool IsSpirit(byte[] b)
        {
            return b != null && b.Length == Size && b[0x1c] == 8 && Int(b, 0x28) == TimerId &&
                Int(b, 0x2c) == RenderPointId && Int(b, 0x30) == SpiritId;
        }

        public static bool IsVomit(byte[] b)
        {
            return b != null && b.Length == Size && b[0x1c] == 8 && Int(b, 0x28) == TimerId &&
                Int(b, 0x2c) == BlendPointId && Int(b, 0x30) == VomitId;
        }

        // An original save keeps the hero's confusion sequence in s_ai.sav (priority slot +0x134), which the rebuild
        // does not decode. Its daze sparks' timer (duration * 33 FX ticks, 0x47e998) is in EMSTART, and the sequence
        // runs duration * 1.5 s, so the time left is taken as 1.5 * timer / 33 (an inference: the sequence restarted by
        // a second mushroom while the sparks' timer only grows to the larger value can be longer).
        public static float InferHeroDaze(List<SavedFxEmitter> list)
        {
            if (list == null)
                return 0;
            foreach (SavedFxEmitter e in list)
                if (IsDaze(e.Raw) && e.Owner == "P")
                {
                    float t = SaveBytes.GetFloat(e.Raw, 0x18);
                    if (t > 0 && float.IsFinite(t))
                        return t / ParticleSystem.DazeTicksPerSecond * Soulbringer.Scripting.ConfusionSequence.DurationScale;
                }
            return 0;
        }

        // The puzzle jets (PuzzleParticles): kind 0, no owner, point spawn, init 0x51d220 / 0x51d490 / 0x51d700.
        public static int PuzzleKind(byte[] b)
        {
            if (b == null || b.Length != Size || b[0x1c] != 0 || Int(b, 0x28) != TimerId || Int(b, 0x2c) != PointId)
                return -1;
            return Array.IndexOf(PuzzleIds, Int(b, 0x30));
        }

        // FX_LockDoor (LockDoorParticles): kind 2 (0x4eebf0), no owner, sphere spawn, init 0x5287d0.
        public static bool IsLockDoor(byte[] b)
        {
            return b != null && b.Length == Size && b[0x1c] == 2 && Int(b, 0x28) == TimerId &&
                Int(b, 0x2c) == SphereId && (Int(b, 0x30) == LockDoorId || Int(b, 0x30) == SpellGlowId);
        }

        public static bool Handled(byte[] b)
        {
            return IsLockDoor(b) || IsBigFire(b) || FireColour(b) >= 0 || IsDaze(b) || IsSpirit(b) || IsVomit(b) || PuzzleKind(b) >= 0;
        }

        public static List<SavedFxEmitter> Load(SaveMainFile m)
        {
            List<SavedFxEmitter> list = new List<SavedFxEmitter>();
            foreach (byte[] b in m.Particles)
            {
                if (!Handled(b))
                    continue;
                string owner = null;
                if (FireColour(b) < 0 && !IsBigFire(b) && PuzzleKind(b) < 0 && !IsLockDoor(b))
                {
                    int i = b[0x1d];
                    if (i >= m.Persons.Count)
                        continue;   // an owner the file has no person for: nothing to attach to
                    owner = m.Persons[i].Name;
                }
                list.Add(new SavedFxEmitter { Raw = (byte[])b.Clone(), Owner = owner });
            }
            return list;
        }

        // Writes `list` over the file's handled records (in their places, extra ones appended up to the pool's 100);
        // the owner goes back to its PSTART index, a record whose owner is not in PSTART is dropped. Unchanged records
        // give the same bytes, so a load + save without play stays byte-identical.
        public static void Store(SaveMainFile m, List<SavedFxEmitter> list)
        {
            if (list == null)
                return;
            List<byte[]> mine = new List<byte[]>();
            foreach (SavedFxEmitter e in list)
            {
                byte[] b = (byte[])e.Raw.Clone();
                if (e.Owner != null)
                {
                    int at = -1;
                    for (int i = 0; i < m.Persons.Count && i < 0xff; i++)
                        if (string.Equals(m.Persons[i].Name, e.Owner, StringComparison.OrdinalIgnoreCase)) { at = i; break; }
                    if (at < 0)
                        continue;
                    b[0x1d] = (byte)at;
                }
                mine.Add(b);
            }
            List<byte[]> updated = new List<byte[]>();
            int next = 0;
            foreach (byte[] b in m.Particles)
            {
                if (!Handled(b)) updated.Add(b);
                else if (next < mine.Count) updated.Add(mine[next++]);
            }
            while (next < mine.Count && updated.Count < ParticleSystem.EmitterLimit)
                updated.Add(mine[next++]);
            m.Particles.Clear();
            m.Particles.AddRange(updated);
        }
    }

    public partial class ParticleSystem
    {
        // Brings back a save's fire / daze / vomit emitters (after the level's persons exist). `person` finds an owner
        // by name ("P" = the hero); an owner not found drops its entry.
        public void ImportSaved(List<SavedFxEmitter> list, Func<string, Fighter> person, LimbSkeleton skeleton)
        {
            if (list == null)
                return;
            int serial = 0;
            foreach (SavedFxEmitter s in list)
            {
                byte[] b = s.Raw;
                if (FxEmitterSave.IsBigFire(b))
                {
                    // save_read_game_file (0x598190) restores EMSTART and then runs TempSetup, which adds the level's
                    // AddBigFire boxes again: the original ends up with both (each load of a save adds one more).
                    FireEmitters.Add(new FireEmitter { X = SaveBytes.GetFloat(b, 0) + 50, Y = SaveBytes.GetFloat(b, 4) + 50,
                        Height = SaveBytes.GetFloat(b, 8) - 5, Remaining = SaveBytes.GetFloat(b, 0x18),
                        Rate = SaveBytes.GetFloat(b, 0x20), Fraction = SaveBytes.GetFloat(b, 0x24),
                        Definition = ScriptFire[0], Permanent = true, SaveRecord = (byte[])b.Clone(), Serial = serial++ });
                    continue;
                }
                int colour = FxEmitterSave.FireColour(b);
                if (colour >= 0)
                {
                    // box (x-50, y-50, ground+5)..(x+50, y+50, ground+45) of 0x52a418 / 0x529e68 / 0x52a9c8 / 0x52af74
                    FireEmitters.Add(new FireEmitter { X = SaveBytes.GetFloat(b, 0) + 50, Y = SaveBytes.GetFloat(b, 4) + 50,
                        Height = SaveBytes.GetFloat(b, 8) - 5, Remaining = SaveBytes.GetFloat(b, 0x18),
                        Rate = SaveBytes.GetFloat(b, 0x20), Fraction = SaveBytes.GetFloat(b, 0x24),
                        Definition = ScriptFire[colour], SaveRecord = (byte[])b.Clone(), Serial = serial++ });
                    continue;
                }
                if (FxEmitterSave.IsLockDoor(b))
                {
                    LockDoorEmitters.Add(new LockDoorEmitter { X = SaveBytes.GetFloat(b, 0), Y = SaveBytes.GetFloat(b, 4),
                        Height = SaveBytes.GetFloat(b, 8), Radius = SaveBytes.GetFloat(b, 0xc),
                        Remaining = SaveBytes.GetFloat(b, 0x18), Rate = SaveBytes.GetFloat(b, 0x20),
                        Fraction = SaveBytes.GetFloat(b, 0x24), SaveRecord = (byte[])b.Clone(), Serial = serial++,
                        Definition = SaveBytes.GetInt(b, 0x30) == FxEmitterSave.SpellGlowId ? SpellGlowSpark : LockDoorSpark });
                    continue;
                }
                int puzzle = FxEmitterSave.PuzzleKind(b);
                if (puzzle >= 0)
                {
                    PuzzleEmitters.Add(new PuzzleEmitter { X = SaveBytes.GetFloat(b, 0), Y = SaveBytes.GetFloat(b, 4),
                        Height = SaveBytes.GetFloat(b, 8), Angle = SaveBytes.GetFloat(b, 0xc),
                        Remaining = SaveBytes.GetFloat(b, 0x18), Rate = SaveBytes.GetFloat(b, 0x20),
                        Fraction = SaveBytes.GetFloat(b, 0x24), Kind = (PuzzleJet)puzzle,
                        SaveRecord = (byte[])b.Clone(), Serial = serial++ });
                    continue;
                }
                Fighter owner = s.Owner != null && person != null ? person(s.Owner) : null;
                if (owner == null)
                    continue;
                StatusEmitters.Add(new StatusEmitter { Owner = owner,
                    Kind = FxEmitterSave.IsDaze(b) ? StatusKind.Daze : FxEmitterSave.IsSpirit(b) ? StatusKind.Spirit :
                        StatusKind.Vomit,
                    Remaining = SaveBytes.GetFloat(b, 0x18), Rate = SaveBytes.GetFloat(b, 0x20),
                    Fraction = SaveBytes.GetFloat(b, 0x24), Skeleton = skeleton,
                    SaveRecord = (byte[])b.Clone(), Serial = serial++ });
            }
        }

        // The live fire / daze / vomit emitters as EMSTART records, in pool order.
        public List<SavedFxEmitter> ExportSaved()
        {
            List<KeyValuePair<int, SavedFxEmitter>> all = new List<KeyValuePair<int, SavedFxEmitter>>();
            foreach (FireEmitter e in FireEmitters)
            {
                byte[] b = e.SaveRecord != null ? (byte[])e.SaveRecord.Clone() : new byte[FxEmitterSave.Size];
                SetIfChanged(b, 0, e.X - 50); SetIfChanged(b, 4, e.Y - 50); SetIfChanged(b, 8, e.Height + 5);
                SetIfChanged(b, 0xc, e.X + 50); SetIfChanged(b, 0x10, e.Y + 50); SetIfChanged(b, 0x14, e.Height + 45);
                if (e.Permanent)
                {
                    Common(b, e.SaveRecord == null, 1, 0xff, e.Remaining, e.Rate, e.Fraction, FxEmitterSave.BoxId,
                        FxEmitterSave.YellowFireId);
                    if (e.SaveRecord == null) SaveBytes.SetInt(b, 0x28, FxEmitterSave.LightId);
                    all.Add(new KeyValuePair<int, SavedFxEmitter>(e.Serial, new SavedFxEmitter { Raw = b }));
                    continue;
                }
                Common(b, e.SaveRecord == null, 1, 0xff, e.Remaining, e.Rate, e.Fraction, FxEmitterSave.BoxId,
                    e.Definition == ScriptFire[0] ? FxEmitterSave.YellowFireId : e.Definition == ScriptFire[1] ?
                    FxEmitterSave.BlueFireRaw : FxEmitterSave.GreenFireId);
                all.Add(new KeyValuePair<int, SavedFxEmitter>(e.Serial, new SavedFxEmitter { Raw = b }));
            }
            foreach (LockDoorEmitter e in LockDoorEmitters)
            {
                byte[] b = e.SaveRecord != null ? (byte[])e.SaveRecord.Clone() : new byte[FxEmitterSave.Size];
                SetIfChanged(b, 0, e.X); SetIfChanged(b, 4, e.Y); SetIfChanged(b, 8, e.Height);
                SetIfChanged(b, 0xc, e.Radius);
                Common(b, e.SaveRecord == null, 2, 0xff, e.Remaining, e.Rate, e.Fraction, FxEmitterSave.SphereId,
                    e.Definition == SpellGlowSpark ? FxEmitterSave.SpellGlowId : FxEmitterSave.LockDoorId);
                all.Add(new KeyValuePair<int, SavedFxEmitter>(e.Serial, new SavedFxEmitter { Raw = b }));
            }
            foreach (PuzzleEmitter e in PuzzleEmitters)
            {
                byte[] b = e.SaveRecord != null ? (byte[])e.SaveRecord.Clone() : new byte[FxEmitterSave.Size];
                SetIfChanged(b, 0, e.X); SetIfChanged(b, 4, e.Y); SetIfChanged(b, 8, e.Height);
                SetIfChanged(b, 0xc, e.Angle);
                Common(b, e.SaveRecord == null, 0, 0xff, e.Remaining, e.Rate, e.Fraction, FxEmitterSave.PointId,
                    FxEmitterSave.PuzzleIds[(int)e.Kind]);
                all.Add(new KeyValuePair<int, SavedFxEmitter>(e.Serial, new SavedFxEmitter { Raw = b }));
            }
            foreach (StatusEmitter e in StatusEmitters)
            {
                if (e.Owner == null || e.Kind == StatusKind.Pax)
                    continue;   // Pax flashes are transient (rebuild gap: EMSTART would keep the 0x4e6380 entry)
                byte[] b = e.SaveRecord != null ? (byte[])e.SaveRecord.Clone() : new byte[FxEmitterSave.Size];
                bool vomit = e.Kind == StatusKind.Vomit;
                Common(b, e.SaveRecord == null, 8, b[0x1d], e.Remaining, e.Rate, e.Fraction,
                    vomit ? FxEmitterSave.BlendPointId : FxEmitterSave.RenderPointId,
                    vomit ? FxEmitterSave.VomitId : e.Kind == StatusKind.Spirit ? FxEmitterSave.SpiritId : FxEmitterSave.DazeId);
                all.Add(new KeyValuePair<int, SavedFxEmitter>(e.Serial, new SavedFxEmitter { Raw = b, Owner = e.Owner.IsHero ? "P" : e.Owner.Name }));
            }
            all.Sort((a, c) => a.Key.CompareTo(c.Key));
            List<SavedFxEmitter> list = new List<SavedFxEmitter>();
            foreach (var kv in all)
                list.Add(kv.Value);
            return list;
        }

        // The float fields only when their value changed, so a record's bytes (a NaN payload, -0) survive a round trip.
        static void SetIfChanged(byte[] b, int offset, float v)
        {
            if (SaveBytes.GetFloat(b, offset) != v)
                SaveBytes.SetFloat(b, offset, v);
        }

        static void Common(byte[] b, bool fresh, byte kind, byte owner, float remaining, float rate, float fraction, int spawn, int init)
        {
            SetIfChanged(b, 0x18, remaining);
            SetIfChanged(b, 0x20, rate);
            SetIfChanged(b, 0x24, fraction);
            if (!fresh)
                return;
            b[0x1c] = kind;
            b[0x1d] = owner;
            SaveBytes.SetInt(b, 0x28, FxEmitterSave.TimerId);
            SaveBytes.SetInt(b, 0x2c, spawn);
            SaveBytes.SetInt(b, 0x30, init);
        }
    }
}
