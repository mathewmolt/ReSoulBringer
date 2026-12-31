// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Animation;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Save;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Formats.Text;

namespace Soulbringer.World
{
    // The original's records of persons first placed in the rebuild (docs/formats/savegame.md 5.9): the g_obj_table or
    // limbo record (PersonRecordBuilder) and the s_ai.sav actor (AiNewActor), from the player's own data files. The
    // archetypes are read from cinfo.dat itself: a rebuild fix of a profile stays out of the save.
    public class NewPersons
    {
        public const int MaxOnLevel = 99, MaxInLimbo = 150;   // g_obj_table, one level's limbo store (0x12b3a50)

        // The motions a new actor can be in, per mcap/ctypes.txt type: places in ai.dll's motion table, which the 402
        // pathfind pairs of s_ai.sav follow. Women have two falls of their own, spider, kraken and tentacle one.
        class TypeMotions
        {
            public int Stand, Fall, Falls;
            public string StandClip;
        }

        static readonly TypeMotions[] Motions = {
            new TypeMotions { Stand = 160, StandClip = "stopr", Fall = 245, Falls = 8 },
            new TypeMotions { Stand = 291, StandClip = "stopr", Fall = 354, Falls = 2 },
            new TypeMotions { Stand = 358, StandClip = "step", Fall = 357, Falls = 1 },
            new TypeMotions { Stand = 370, StandClip = "stopr", Fall = -1, Falls = 0 },
            new TypeMotions { Stand = 389, StandClip = "claw1", Fall = 388, Falls = 1 },
            new TypeMotions { Stand = 401, StandClip = "tmot3", Fall = 400, Falls = 1 },
        };

        class CharacterTypeData
        {
            public MotionLibrary Motion;
            public int Parts, Points;
            public float FootMovement, StepOffset;
        }

        class ModelData
        {
            public int Type;
            public ProportionsDat Shape;
        }

        readonly IFileSystem fs;
        readonly WorldState world;
        readonly Dictionary<string, CharacterProfile> profiles = new Dictionary<string, CharacterProfile>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, SaveCharInfo> infos = new Dictionary<string, SaveCharInfo>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> captures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // vigmcap.dat
        readonly Dictionary<string, ModelData> models = new Dictionary<string, ModelData>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, CharacterTypeData> types = new Dictionary<int, CharacterTypeData>();
        readonly List<string> typeNames;
        readonly CharacterTypes typeOf;
        readonly ActionsDat actions;
        readonly ObjDat items;
        readonly PersonOrders orders;

        public double Clock;     // the AI clock of the s_ai.sav being written

        public NewPersons(WorldState world, SaveGameFiles s)
        {
            this.world = world;
            fs = world.Files;
            foreach (CharacterProfile p in CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat")))
                if (p.Name != null && !profiles.ContainsKey(p.Name))
                    profiles[p.Name] = p;
            foreach (SaveCharInfo c in s.Script.CharInfos())
                if (c.Name != null)
                    infos[c.Name] = c;
            if (fs.Exists("data/vigmcap.dat"))
                foreach (string line in TextLines.Split(fs.ReadAllText("data/vigmcap.dat")))
                {
                    string[] w = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length >= 2)
                        captures[w[0]] = w[1];
                }
            typeNames = TextLines.Split(fs.ReadAllText("mcap/ctypes.txt"));
            typeOf = new CharacterTypes(fs);
            actions = ActionsDat.Parse(fs.ReadAllText("data/actions.dat"));
            items = ObjDat.Parse(fs.ReadAllText("data/obj.dat"));
            orders = new PersonOrders(world, actions, items, captures, infos.Keys);
        }

        public static bool HasData(IFileSystem fs)
        {
            foreach (string f in new[] { "data/cinfo.dat", "mcap/ctypes.txt", "data/actions.dat", "data/obj.dat" })
                if (fs == null || !fs.Exists(f))
                    return false;
            return true;
        }

        // The fall a dead person of an s_ai.sav lies in (SavedPerson.Fall): the place of its motion in the table above.
        public static int FallOf(AiSaveFile f, AiActorEntry a)
        {
            int pair = a.Actor.U32("+0x50") == 2 ? AiNewActor.PairOf(f, a) : -1;
            foreach (TypeMotions m in Motions)
                if (pair >= 0 && pair >= m.Fall && pair < m.Fall + m.Falls)
                    return pair - m.Fall + 1;
            return 0;
        }

        // The person's record, no items in it yet; null (why says it) when the data files do not describe the person.
        public PersonRecord Record(SavedPerson p, int serial, out string why)
        {
            ModelData model;
            CharacterProfile a = Describe(p.Name, p.Level, out model, out why);
            if (a == null)
                return null;
            PersonRecord r = PersonRecordBuilder.Build(p.Name, a, Type(model.Type).Parts, (int)(Hash(p.Name) & 0x7fff), serial);
            r.Hp = (short)Math.Max(0, p.Hp);
            if (p.HpMax > 0)
                r.HpMax = (short)p.HpMax;
            if (p.HasExperienceValue)
                r.Experience = p.ExperienceValue;
            if ((p.ScriptFlags & Soulbringer.Scripting.PersonPose.Invisible) != 0)
                r.Flags |= 2;
            // was: obj_spawn_npc_from_info, obj_on_death_drop_items_and_play_anim: a person with no health is marked so
            r.ActorExtra = r.Hp == 0 ? 1 : 0;
            if (p.Dead && IsBonesModel(a.Model))
                PersonRecordBuilder.ShowParts(r, true);
            return r;
        }

        // The skeletons fall apart when they die: none of their parts is drawn in any original save.
        static bool IsBonesModel(string model)
        {
            return model != null && (model.StartsWith("skeleton", StringComparison.OrdinalIgnoreCase)
                || string.Equals(model, "lichelord", StringComparison.OrdinalIgnoreCase));
        }

        // The person's s_ai.sav actor, as one that has not moved since it was put where it is, with the orders it has;
        // null when the data files do not describe it. why: that, or why it is written without its orders.
        public AiNewActor Actor(SavedPerson p, out string why)
        {
            ModelData model;
            CharacterProfile a = Describe(p.Name, p.Level, out model, out why);
            if (a == null)
                return null;
            CharacterTypeData t = Type(model.Type);
            AiNewActor n = new AiNewActor();
            n.Type = model.Type;
            n.Points = t.Points;
            n.FootMovement = t.FootMovement;
            n.StepOffset = t.StepOffset;
            n.Shape = model.Shape;
            n.X = p.X;
            n.Y = p.Y;
            n.Heading = p.Heading;
            n.Dead = p.Dead;
            n.Done = p.Control != null && p.Control.Done;
            n.Seed = (int)Hash(p.Name);
            n.Skeleton = a.Ints[5] != 0;
            n.Field8 = (uint)a.Ints[8];
            bool good = infos[p.Name].Good == 1;
            bool set;
            if (world.Alignments.TryGetValue(p.Name, out set))
                good = set;
            n.Flags = (p.Frozen ? 1u : 0) | (good ? 4u : 0) | (a.Ints[6] != 0 ? 0x10u : 0);
            if ((p.ScriptFlags & Soulbringer.Scripting.PersonPose.CannotBeHit) != 0)
                n.Flags |= 2;
            n.Runs = (p.ScriptFlags & Soulbringer.Scripting.PersonPose.Runs) != 0;
            if (!Move(n, t, p, Mcap(p), p.Dead && a.Numbers[3] != 0))
            {
                why = "no motion for it, character type " + model.Type;
                return null;
            }
            Soulbringer.Items.Item held = p.Dead ? null : p.Weapon;
            if (held != null)
            {
                n.WeaponGroup = (uint)held.Def.Group;
                n.WeaponNumber = (uint)held.Def.Record;
                n.WeaponClass = AiHeldWeapon.StanceClass(actions, held.Def);
            }
            else if (n.Pose == AiNewPose.Fallen && a.HeldItem != null)
                n.LastClass = AiHeldWeapon.StanceClass(actions, items.Find(a.HeldItem));
            if (!p.Dead && !string.Equals(p.Level, world.LimboLevel(), StringComparison.OrdinalIgnoreCase))
                n.Orders = Orders(p, a, model, out why);
            return n;
        }

        Func<AiKeyPool, AiShared> Orders(SavedPerson p, CharacterProfile a, ModelData model, out string why)
        {
            return orders.Read(new PersonOrders.Subject { Name = p.Name, Level = p.Level, Profile = a, Type = model.Type,
                Scale = model.Shape.Scale, Special = Type(model.Type).Motion.Special, Carried = p.Carried }, p.Control, Clock, out why);
        }

        // Does the living person follow other orders now than its record of f says? Only when they are known: a person of
        // an original save that no script told anything since keeps its record. why: the new ones cannot be written.
        public bool OrdersChanged(AiSaveFile f, AiActorEntry e, SavedPerson p, out string why)
        {
            why = null;
            if (p.Dead || p.Removed || p.Control == null || p.Control.Assumed
                || string.Equals(p.Level, world.LimboLevel(), StringComparison.OrdinalIgnoreCase))
                return false;
            AiRef had = e.Actor.Ref("obj+0x130");
            bool finished = had == null || e.Actor.U32("+0x14") != 0;
            if (p.Control.Done)
                return !finished || (p.HeldMotion != null && !HasMotion(f, e, "special\\" + p.HeldMotion));
            ModelData model;
            CharacterProfile a = Describe(p.Name, p.Level, out model, out why);
            Func<AiKeyPool, AiShared> now = a != null ? Orders(p, a, model, out why) : null;
            if (now == null)
                return false;
            return finished || !AiOrderCompare.Same(now(new AiKeyPool()), had.Target);
        }

        // Is the actor in that motion of the file's motion cache?
        static bool HasMotion(AiSaveFile f, AiActorEntry e, string motion)
        {
            AiRef r = e.Actor.Ref("+0xa4");
            while (r != null && r.Target != null && r.Target.Body.Ref("source") != null)
                r = r.Target.Body.Ref("source");
            uint key = r != null && r.Target != null ? r.Target.Body.U32("source") : 0;
            AiMotionCacheEntry m = f.Motions.Find(x => (uint)x.Field08 == key);
            return m != null && string.Equals(m.Name, motion, StringComparison.OrdinalIgnoreCase);
        }

        // Which motion the person is in, its frame there and how far that has turned it.
        // fell: it died; one the archetype gives no health never did (Alvaris stands).
        bool Move(AiNewActor n, CharacterTypeData t, SavedPerson p, string mcap, bool fell)
        {
            ClipRef clip;
            TypeMotions m = n.Type < Motions.Length ? Motions[n.Type] : null;
            if (mcap != null)
            {
                n.Pose = AiNewPose.Placed;
                clip = t.Motion.Special(mcap);
                n.Motion = "special\\" + mcap;
                n.Frame = clip == null ? 0 : Math.Min(Math.Max(0, p.McapTime >= 0 ? (int)p.McapTime : infos[p.Name].Field0c), clip.FrameCount - 1);
            }
            else if (p.HeldMotion != null)
            {
                n.Pose = AiNewPose.Captured;
                clip = t.Motion.Special(p.HeldMotion);
                n.Motion = "special\\" + p.HeldMotion;
                n.Frame = clip == null ? 0 : clip.FrameCount - 1;
            }
            else if (m == null)
                return false;
            else if (fell)
            {
                if (m.Falls == 0)
                    return false;   // a girl: the original has no fall for her
                n.Pose = AiNewPose.Fallen;
                int k = (Math.Max(1, p.Fall) - 1) % m.Falls;
                clip = t.Motion.Resolve("norm", "fall" + (k + 1), false);
                n.Pair = m.Fall + k;
                n.Frame = clip == null ? 0 : clip.FrameCount - 1;
            }
            else
            {
                clip = t.Motion.Resolve("norm", m.StandClip, false);
                n.Pair = m.Stand;
                n.Frame = clip == null ? 0 : clip.FrameCount - 1;
            }
            if (clip == null)
                return false;
            n.Turn = clip.Heading(n.Frame);
            return true;
        }

        // The capture a `PlaceC person point mcap` person still is in, by its vigmcap.dat file; null: none.
        string Mcap(SavedPerson p)
        {
            SaveCharInfo c = infos[p.Name];
            if (c.Mcap == null || (p.McapTime < 0 && c.Field10 != 0))   // +0x10: "run", it gets up; else held for good
                return null;
            string file;
            return captures.TryGetValue(c.Mcap, out file) ? file : c.Mcap;
        }

        CharacterProfile Describe(string name, string level, out ModelData model, out string why)
        {
            model = null;
            why = null;
            SaveCharInfo info;
            CharacterProfile a = null;
            if (!infos.TryGetValue(name, out info) || info.Profile == null || !profiles.TryGetValue(info.Profile, out a))
                why = "no character of that name in the save's list";
            else
            {
                string m = world.PersonModel(name, a.Model);
                model = m != null ? Model(m, level) : null;
                if (model == null)
                    why = "no model " + (m ?? "") + " in the data files";
                else if (model.Type >= typeNames.Count)
                    why = "model " + m + " has an unknown character type";
            }
            return why == null ? a : null;
        }

        // The model's folder: the person's level's, the shared ones, any other level's (a person in limbo).
        ModelData Model(string name, string level)
        {
            string key = level + "/" + name;
            ModelData d;
            if (models.TryGetValue(key, out d))
                return d;
            string dir = FindModel(name, level);
            if (dir != null)
            {
                d = new ModelData { Shape = new ProportionsDat() };
                if (fs.Exists(dir + "/proportions.dat"))
                    d.Shape = ProportionsDat.Parse(fs.ReadAllText(dir + "/proportions.dat"));
                byte[] type = fs.Exists(dir + "/type.dat") ? fs.ReadAllBytes(dir + "/type.dat") : null;
                d.Type = typeOf.Index(name, type != null && type.Length > 0 ? type[0] : -1);
            }
            models[key] = d;
            return d;
        }

        string FindModel(string name, string level)
        {
            string dir = ModelOn(level, name);
            foreach (string shared in new[] { "data/" + name, "data/" + name + "/" + name })
                if (dir == null && CharacterDir.IsCharacterDir(fs, shared))
                    dir = shared;
            for (int i = 0; dir == null && i < world.LevelSlots.Count; i++)
                dir = ModelOn(world.LevelSlots[i], name);
            return dir;
        }

        string ModelOn(string level, string name)
        {
            string root = "levels/" + level;
            if (fs.ResolveDirectory(root) == null)
                return null;
            if (CharacterDir.IsCharacterDir(fs, root + "/" + name))
                return root + "/" + name;
            foreach (string state in fs.ListDirectories(root))
                if (CharacterDir.IsCharacterDir(fs, root + "/" + state + "/" + name))
                    return root + "/" + state + "/" + name;
            return null;
        }

        CharacterTypeData Type(int type)
        {
            CharacterTypeData t;
            if (types.TryGetValue(type, out t))
                return t;
            string name = typeNames[type].Trim();
            LimbSkeleton limbs = LimbSkeleton.Parse(fs.ReadAllText("mcap/" + name + "/SET.TY8"));
            t = new CharacterTypeData { Motion = new MotionLibrary(fs, name), Parts = limbs.Limbs.Count, Points = limbs.PointCount };
            foreach (string line in TextLines.Split(fs.ReadAllText("mcap/" + name + "/ctype.txt")))
            {
                string[] w = line.Split('=');
                float v;
                if (w.Length != 2 || !float.TryParse(w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
                    continue;
                if (string.Equals(w[0].Trim(), "maxfootmovement", StringComparison.OrdinalIgnoreCase))
                    t.FootMovement = v;
                else if (string.Equals(w[0].Trim(), "maxstepoffset", StringComparison.OrdinalIgnoreCase))
                    t.StepOffset = v;
            }
            types[type] = t;
            return t;
        }

        // The original draws these from its random generator; the same save gives the same file here.
        static uint Hash(string name)
        {
            uint h = 2166136261;
            foreach (char c in name.ToUpperInvariant())
                h = (h ^ c) * 16777619;
            return h ^ (h >> 15);
        }
    }
}
