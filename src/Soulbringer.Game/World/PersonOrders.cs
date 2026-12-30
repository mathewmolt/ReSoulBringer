// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using Soulbringer.Animation;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Save.Ai;
using Soulbringer.Formats.Text;
using Soulbringer.Interaction;
using Soulbringer.Scripting;

namespace Soulbringer.World
{
    // A person's orders for s_ai.sav (docs/formats/savegame.md 5.10): the script lines that built its controller in the
    // rebuild (ControlRecord) give the controller ai.dll's factories build for the same commands (AiOrders). The words
    // are read as ScriptWorld.BuildControl reads them; the saved progress of sequences, delays and timeouts is kept.
    public class PersonOrders
    {
        // script_handler_person_control_commands and its helpers (0x5c4130, 0x5cafa0, 0x5eb490; ai 0x10004940)
        const float RestrictedNear = 350, RestrictedFar = 2800, RestrictedAttackFar = 3920;
        const float AttackDemoNear = 1200, AttackDemoFar = 2500;
        const int WanderNear = 15, WanderFar = 5;   // the 2-word WanderNotFar, map cells
        const int SpiderType = 2;

        // What the person is, for its attack: its body, macro and abilities.
        public class Subject
        {
            public string Name, Level;
            public CharacterProfile Profile;
            public int Type;
            public float Scale = 1;
            public Func<string, ClipRef> Special;       // a motion of mcap/SPECIAL
            public List<Soulbringer.Items.Item> Carried = new List<Soulbringer.Items.Item>();
        }

        // A controller of the rebuild and how to write it. The parts are in the order their saved state is in
        // (ScriptControl.SaveState): Own numbers of its own, then the parts'.
        class Order
        {
            public Func<AiOrders, Order, AiShared> Make;
            public Order[] Items = new Order[0];
            public bool IsSequence;
            public uint Mode;
            public int Own;
            public float[] State = new float[2];
            public Order Alone;          // TDCapture, a sequence of one to the original: what more is added to follows this

            public AiShared Part(AiOrders o, int i) { return Items[i].Make(o, Items[i]); }
        }

        // Why a line cannot be written.
        class NotWritten : Exception
        {
            public NotWritten(string why) : base(why) { }
        }

        readonly IFileSystem fs;
        readonly WorldState world;
        readonly ActionsDat actions;
        readonly ObjDat items;
        readonly Dictionary<string, string> captures;   // vigmcap.dat
        readonly HashSet<string> names;                  // every character the save knows
        readonly Dictionary<string, Macro> macros;
        readonly Dictionary<string, List<PointRecord>> points = new Dictionary<string, List<PointRecord>>(StringComparer.OrdinalIgnoreCase);

        readonly Stack<Order> pushed = new Stack<Order>();   // PushControl

        public PersonOrders(WorldState world, ActionsDat actions, ObjDat items, Dictionary<string, string> captures, IEnumerable<string> names)
        {
            this.world = world;
            fs = world.Files;
            this.actions = actions;
            this.items = items;
            this.captures = captures;
            this.names = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            macros = fs.Exists("data/script/macros.s") ? MacroFile.Parse(fs.ReadAllText("data/script/macros.s"))
                : new Dictionary<string, Macro>(StringComparer.OrdinalIgnoreCase);
        }

        // Makes the controller of a file with the AI clock `clock`; null when there is none to write (why: could not be).
        public Func<AiKeyPool, AiShared> Read(Subject s, ControlRecord r, double clock, out string why)
        {
            why = null;
            if (r == null || r.Done || r.Lines.Count == 0)
                return null;
            Order slot = null;
            pushed.Clear();
            try
            {
                foreach (ControlLine l in r.Lines)
                    if (l.Words != null && l.Words.Length >= 2)
                        slot = Apply(s, slot, l, clock);
            }
            catch (NotWritten e)
            {
                why = e.Message;
                return null;
            }
            if (slot == null)
                return null;
            int at = 0;
            LoadState(slot, r.State, ref at);
            return pool => slot.Make(new AiOrders(pool, s.Scale), slot);
        }

        static void LoadState(Order o, List<float> state, ref int at)
        {
            for (int k = 0; k < o.Own; k++, at++)
                o.State[k] = at < state.Count ? state[at] : 0;
            foreach (Order i in o.Items)
                LoadState(i, state, ref at);
        }

        // One line of the journal: a new controller, or a change of the one in the slot (ScriptWorld.ReplayControlLine).
        Order Apply(Subject s, Order slot, ControlLine l, double clock)
        {
            string[] w = l.Words;
            switch (w[0].ToLowerInvariant())
            {
                case "addcontrol":
                    return Append(slot, Build(s, Sub(w, 2, w[1]), l, clock));
                case "addfilter":
                    return Filter(s, slot, w, 2, l, clock);
                case "addfiltercompleteonsightofplayer":
                    return Filter(s, slot, new[] { w[0], w[1], "CompletesOnSightOfPlayer" }, 2, l, clock);
                case "sequenceloops":
                    return WithMode(slot, 1);
                case "sequencerandomlyselects":
                    return WithMode(slot, 2);
                case "switchonsightofplayer":
                    return Switch(slot, Build(s, Sub(w, 2, w[1]), l, clock), null);
                case "switchonscriptflag":
                    Need(w, 4);
                    return Switch(slot, Build(s, Sub(w, 3, w[1]), l, clock), w[2]);
                case "setscriptflagcontrol":
                    return Append(slot, Build(s, w, l, clock));
                case "pushcontrol":
                    pushed.Push(slot);
                    return null;
                default:
                    return Build(s, w, l, clock);
            }
        }

        // was: ai_object_append_child_ref (ai 0x1000a920)
        static Order Append(Order slot, Order o)
        {
            if (slot == null)
                return o;
            Order q = slot.IsSequence ? slot : Sequence(slot.Alone ?? slot);
            Array.Resize(ref q.Items, q.Items.Length + 1);
            q.Items[q.Items.Length - 1] = o;
            return q;
        }

        // was: ai_obj_ensure_slot_130_value_ref (ai 0x1000aaa0, 0x1000ab30)
        static Order WithMode(Order slot, uint mode)
        {
            if (slot == null)
                return null;
            Order q = slot.IsSequence ? slot : Sequence(slot.Alone ?? slot);
            q.Mode = mode;
            return q;
        }

        static Order Sequence(params Order[] items)
        {
            return new Order
            {
                IsSequence = true,
                Own = 1,
                Items = items,
                Make = (o, me) =>
                {
                    List<AiShared> l = new List<AiShared>();
                    for (int i = 0; i < me.Items.Length; i++)
                        l.Add(me.Part(o, i));
                    int current = (int)me.State[0];
                    return o.Sequence(l, me.Mode, current >= 0 && current < l.Count ? current : 0);
                },
            };
        }

        static Order Switch(Order slot, Order when, string flag)
        {
            if (slot == null)
                throw new NotWritten("a switch without orders to switch from");
            return new Order { Own = 1, Items = new[] { slot, when }, Make = (o, me) =>
            {
                AiShared first = me.Part(o, 1);
                return o.Switch(first, me.Part(o, 0), flag);
            } };
        }

        static Order One(Func<AiOrders, AiShared> make, int own = 0)
        {
            return new Order { Own = own, Make = (o, me) => make(o) };
        }

        // The controller of `keyword person args...`.
        Order Build(Subject s, string[] w, ControlLine l, double clock)
        {
            string word = w[0].ToLowerInvariant();
            int n = w.Length, x, y, px = Units(l.X), py = Units(l.Y);
            float angle;
            switch (word)
            {
                case "movec":
                case "movecdir":
                    {
                        Need(w, 3);
                        Point(s.Level, w[2], out x, out y, out angle);
                        uint mode = n >= 4 ? MovementMode(w[3]) : 0;
                        return One(o => o.Goto(x, y, word == "movecdir" ? angle : (float?)null, mode));
                    }
                case "engage":
                case "engagepoint":
                    {
                        Need(w, 3);
                        float distance = n >= 4 ? Atoi(w[3]) : ScriptWorld.EngageDistance;
                        if (word == "engagepoint")
                            Point(s.Level, w[2], out x, out y, out angle);
                        else if (!Standing(s.Level, w[2], out x, out y))
                            throw new NotWritten("no place of " + w[2] + " for " + w[0]);
                        return One(o => o.Approach(x, y, distance));
                    }
                case "lookat":
                case "lookatfollow":
                case "lookatturn":
                case "lookatturnfollow":
                case "face":
                    {
                        Need(w, 3);
                        bool turn = word != "lookat" && word != "lookatfollow";
                        if (TryPoint(s.Level, w[2], out x, out y, out angle))
                            return One(o => o.Look(o.Point(x, y), turn));
                        string who = Known(w[2]);
                        if (word.EndsWith("follow", StringComparison.Ordinal))
                            return One(o => o.Forever(o.Look(o.Person(who), turn)));
                        return One(o => o.Look(o.Person(who), turn));
                    }
                case "capture":
                    {
                        Need(w, 3);
                        string motion = Motion(w[2]);
                        List<KeyValuePair<int, string>> notifies = Notifies(w, 3);
                        return One(o => o.Capture(motion, notifies));
                    }
                case "tdcapture":
                    return CaptureAt(s, w);
                case "delaycontrol":
                    {
                        float a = n >= 3 ? Number(w[2]) : 0, b = n >= 4 ? Number(w[3]) : 0;
                        return new Order { Own = 1, Make = (o, me) => o.Delay(a, b, me.State[0] > 0 ? clock + me.State[0] : 0) };
                    }
                case "setscriptflagcontrol":
                    Need(w, 3);
                    return One(o => o.SetFlag(w[2]));
                case "follow":
                    string whom = Known(n >= 3 ? w[2] : "P");
                    return One(o => o.Follow(whom));
                case "wander":
                    return One(o => o.Wander());
                case "wandernotfar":
                    {
                        float near = 256 * (n == 4 ? Atoi(w[2]) : WanderNear), far = 256 * (n == 4 ? Atoi(w[3]) : WanderFar);
                        return One(o => o.Leash(o.Wander(), px, py, near, far), 2);
                    }
                case "wanderinrectangle":
                    {
                        Need(w, 4);
                        int x2, y2;
                        Point(s.Level, w[2], out x, out y, out angle);
                        Point(s.Level, w[3], out x2, out y2, out angle);
                        return One(o => o.WanderIn(x, y, x2, y2));
                    }
                case "runawayfrom":
                    {
                        string from = n >= 3 ? w[2] : "P";
                        if (TryPoint(s.Level, from, out x, out y, out angle))
                            return One(o => o.FleeFrom(null, x, y));
                        from = Known(from);
                        return One(o => o.FleeFrom(from, 0, 0));
                    }
                case "filter":
                    {
                        Need(w, 4);
                        int first = 2 + ModifierWords(w[2]);
                        Need(w, first + 1);
                        return Filter(s, Build(s, Sub(w, first, w[1]), l, clock), w, 2, l, clock);
                    }
                case "popcontrol":
                    {
                        Order o = pushed.Count > 0 ? pushed.Pop() : null;
                        if (o == null)
                            throw new NotWritten("PopControl, and nothing is known to be pushed");
                        return o;
                    }
                case "waituntildamaged":
                    return One(o => o.WaitUntilDamaged(), 2);
                case "spiderattack":
                case "aggressivespider":
                    return One(o => o.SpiderAttack());
                case "attackdemo":
                    return One(Leashed(s, px, py, AttackDemoNear, AttackDemoFar));
                case "attackdemo2":
                    return One(Attack(s, 0, false));
                case "staticattackdemo2":
                    return One(Attack(s, 0, true));
                case "meleeattack":
                case "staticmeleeattack":
                    return One(Attack(s, 5, word[0] == 's'));
                case "meleeattackblands":
                case "staticmeleeattackblands":
                    return One(Attack(s, 8, word[0] == 's'));
                case "restrictedwanderbutattackonsight":
                    {
                        // was: gfx_obj_by_name_set_two_position_transition (0x5cafa0)
                        Func<AiOrders, AiShared> attack = Leashed(s, px, py, RestrictedNear, RestrictedAttackFar);
                        return One(o => o.Switch(attack(o), o.Leash(o.Wander(), px, py, RestrictedNear, RestrictedFar), null), 2);
                    }
            }
            throw new NotWritten("no original form of " + w[0]);
        }

        Func<AiOrders, AiShared> Leashed(Subject s, int x, int y, float near, float far)
        {
            Func<AiOrders, AiShared> attack = Attack(s, 0, false);
            return o => o.Leash(attack(o), x, y, near, far);
        }

        // The archetype's macro and abilities, as the game hands them to ai.dll (0x533f30, host slots +0x17c..+0x18c).
        Func<AiOrders, AiShared> Attack(Subject s, int melee, bool still)
        {
            if (s.Type == SpiderType && melee == 0 && !still)
                return o => o.SpiderAttack();
            Macro macro;
            if (s.Profile.Macro == null || !macros.TryGetValue(s.Profile.Macro, out macro))
                throw new NotWritten("no macro " + (s.Profile.Macro ?? "") + " to attack with");
            List<AiAttackRow> rows = new List<AiAttackRow>();
            foreach (int id in macro.Moves)
            {
                ActionDef move = actions.All.Find(a => a.Id == id);
                ItemDef weapon = move != null && move.WeaponClass > 0 && move.Item != null ? items.Find(move.Item) : null;
                if (weapon == null)
                    throw new NotWritten("no weapon for the move " + id);
                rows.Add(new AiAttackRow { Group = (uint)weapon.Group, Number = (uint)weapon.Record, Found = 1,
                    Class = (uint)move.WeaponClass, Move = (uint)move.Word16 });
            }
            List<AiSpellRow> spells = new List<AiSpellRow>();
            foreach (CharacterAbility a in s.Profile.Abilities)
            {
                // was: npc_get_archetype_spell_entry (0x534280): the bow or crossbow among the things it carries
                Soulbringer.Items.Item launcher = Soulbringer.Combat.RangedActions.FindLauncher(s.Carried, a.Id);
                spells.Add(new AiSpellRow { Action = "S_" + a.Id.ToString(CultureInfo.InvariantCulture), Kind = a.Kind, Delay = a.Delay,
                    Near = a.Near, Far = a.Far, Condition = a.Condition ?? "",
                    Group = launcher != null ? launcher.Def.Group : -1, Number = launcher != null ? launcher.Def.Record : 0 });
            }
            return o => o.Attack(rows, macro.LoopFrom, spells, melee, still);
        }

        // TDCapture clip point a b: the walk to where the clip's point b meets the place at frame a, then the clip, in a
        // sequence of its own. was: 0x10009360, 0x1000abc0
        Order CaptureAt(Subject s, string[] w)
        {
            Need(w, 6);
            int x, y;
            float angle;
            Point(s.Level, w[3], out x, out y, out angle);
            string motion = Motion(w[2]);
            ClipRef clip = s.Special(motion.Substring(motion.IndexOf('\\') + 1));
            int frame = Atoi(w[4]), point = Atoi(w[5]);
            if (clip == null || clip.FrameCount == 0 || frame < 0 || point < 0 || point >= MotionLibrary.HumanoidPoints)
                throw new NotWritten("no motion " + w[2]);
            PickEntry e = new PickEntry();
            float sx, sy;
            PickMotion.CaptureOffset(clip, Math.Min(frame, clip.FrameCount - 1), point, out e.Forward, out e.Right);
            e.Forward *= s.Scale;
            e.Right *= s.Scale;
            PickMotion.StandPoint(e, x, y, angle, out sx, out sy);
            List<KeyValuePair<int, string>> notifies = Notifies(w, 6);
            Order both = One(o => o.Sequence(new List<AiShared> { o.GotoStand(Units(sx), Units(sy), angle), o.Capture(motion, notifies) }, 0, 0));
            Order one = One(o => o.Sequence(new List<AiShared> { both.Make(o, both) }, 0, 0));
            one.Alone = both;
            return one;
        }

        static int ModifierWords(string modifier)
        {
            switch (modifier.ToLowerInvariant())
            {
                case "dontgofar": return 3;
                case "dontgofarfrom": return 4;
                case "keepposition":
                case "keeppositiond":
                case "completesonscriptflag":
                case "timeout": return 2;
                default: return 1;
            }
        }

        // The modifier at w[at] around `inner` (addfilter, filter).
        Order Filter(Subject s, Order inner, string[] w, int at, ControlLine l, double clock)
        {
            if (inner == null)
                throw new NotWritten("a filter without orders");
            Need(w, at + ModifierWords(w[at]));
            int x = Units(l.X), y = Units(l.Y);
            float angle;
            Func<AiOrders, AiShared, Order, AiShared> wrap;
            switch (w[at].ToLowerInvariant())
            {
                case "filtertostart": wrap = (o, c, me) => o.FilterToStart(c); break;
                case "permanent": wrap = (o, c, me) => o.Forever(c); break;
                case "untilsuccess": wrap = (o, c, me) => o.UntilSuccess(c); break;
                case "failcompletes": wrap = (o, c, me) => o.FailCompletes(c); break;
                case "completesonsightofplayer": wrap = (o, c, me) => o.OnSight(c); break;
                case "completesondamaged": wrap = (o, c, me) => o.OnDamaged(c); break;
                case "timeout":
                    {
                        float seconds = Number(w[at + 1]);
                        wrap = (o, c, me) => o.Timeout(c, seconds, clock + seconds - me.State[0]);
                        break;
                    }
                case "keepposition":
                case "keeppositiond":
                    {
                        bool faces = w[at].EndsWith("d", StringComparison.OrdinalIgnoreCase);
                        Point(s.Level, w[at + 1], out x, out y, out angle);
                        wrap = (o, c, me) => o.KeepPosition(c, x, y, faces ? angle : (float?)null);
                        break;
                    }
                case "dontgofar":
                case "dontgofarfrom":
                    {
                        float near = Number(w[at + 1]), far = Number(w[at + 2]);
                        if (ModifierWords(w[at]) == 4)
                            Point(s.Level, w[at + 3], out x, out y, out angle);
                        wrap = (o, c, me) => o.Leash(c, x, y, near, far);
                        break;
                    }
                default:
                    throw new NotWritten("no original form of the filter " + w[at]);
            }
            return new Order { Own = 2, Items = new[] { inner }, Make = (o, me) => wrap(o, me.Part(o, 0), me) };
        }

        // ---- words ----

        static void Need(string[] w, int count)
        {
            if (w.Length < count)
                throw new NotWritten("too few words in " + string.Join(" ", w));
        }

        // `keyword args...` from w[at], with the person after its keyword (script_execute_sub_command 0x5cb610)
        static string[] Sub(string[] w, int at, string person)
        {
            Need(w, at + 1);
            List<string> s = new List<string> { w[at], person };
            for (int i = at + 1; i < w.Length; i++)
                s.Add(w[i]);
            return s.ToArray();
        }

        static int Atoi(string s) { return ScriptEngine.Atoi(s); }
        static float Number(string s) { return ScriptWorld.ParseFloat(s); }
        static int Units(float v) { return Math.Max(0, Math.Min(0xffff, (int)v)); }

        // was: misc_parse_movement_mode
        static uint MovementMode(string word)
        {
            string[] modes = { "walk", "long", "back", "run", "stealth", "march" };
            int i = Array.FindIndex(modes, m => string.Equals(m, word, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? 0 : (uint)i;
        }

        string Motion(string capture)
        {
            string file;
            return "special\\" + (captures.TryGetValue(capture, out file) ? file : capture);
        }

        // [notify frame flag | notifies n (frame flag)...]
        static List<KeyValuePair<int, string>> Notifies(string[] w, int at)
        {
            List<KeyValuePair<int, string>> l = new List<KeyValuePair<int, string>>();
            if (at >= w.Length)
                return l;
            bool many = string.Equals(w[at], "notifies", StringComparison.OrdinalIgnoreCase);
            if (!many && !string.Equals(w[at], "notify", StringComparison.OrdinalIgnoreCase))
                return l;
            int count = many && at + 1 < w.Length ? Atoi(w[at + 1]) : 1;
            for (int i = 0, j = at + (many ? 2 : 1); i < count && j + 1 < w.Length; i++, j += 2)
                l.Add(new KeyValuePair<int, string>(Atoi(w[j]), w[j + 1]));
            return l;
        }

        string Known(string who)
        {
            if (!string.Equals(who, "P", StringComparison.OrdinalIgnoreCase) && !names.Contains(who))
                throw new NotWritten("no point or person " + who);
            return who;
        }

        // Where a person of the level stands.
        bool Standing(string level, string name, out int x, out int y)
        {
            bool hero = string.Equals(name, "P", StringComparison.OrdinalIgnoreCase);
            SavedPerson p = hero ? null : world.Persons.Find(level, name);
            bool known = hero ? world.HasPosition && string.Equals(level, world.Level, StringComparison.OrdinalIgnoreCase)
                : p != null && p.HasPosition;
            x = !known ? 0 : Units(hero ? world.X : p.X);
            y = !known ? 0 : Units(hero ? world.Y : p.Y);
            return known;
        }

        void Point(string level, string name, out int x, out int y, out float angle)
        {
            if (!TryPoint(level, name, out x, out y, out angle))
                throw new NotWritten("no point " + name + " on " + level);
        }

        // The middle of a record of the level's tele.dat, spos.dat or hexstone.dat (0x3571334).
        bool TryPoint(string level, string name, out int x, out int y, out float angle)
        {
            List<PointRecord> all;
            if (!points.TryGetValue(level, out all))
            {
                all = new List<PointRecord>();
                foreach (string f in new[] { "tele.dat", "spos.dat", "hexstone.dat" })
                    if (fs.Exists("levels/" + level + "/" + f))
                        all.AddRange(PointRecord.Parse(fs.ReadAllText("levels/" + level + "/" + f)));
                points[level] = all;
            }
            PointRecord p = PointRecord.Find(all, name);
            x = p == null ? 0 : (ushort)(p.X + (p.W >> 1));
            y = p == null ? 0 : (ushort)(p.Y + (p.H >> 1));
            angle = p == null ? 0 : p.Angle;
            return p != null;
        }
    }
}
