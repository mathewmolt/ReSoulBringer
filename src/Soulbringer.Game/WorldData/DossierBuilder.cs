// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Items;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Text;
using Soulbringer.Scripting;

namespace Soulbringer.WorldData
{
    // Builds the per-level world dossiers and the cross-level index from the original files
    // (docs/formats/data-map.md section 3). The chain it follows:
    //   maps.dat level -> <dir>.s (+ shared scripts) -> PlaceC / control commands -> chars.s AddCharacter ->
    //   cinfo.dat profile -> <l>_cinfo.uni names; MSG-i<ID> VIGs -> Say keys -> <l>_stage1.uni text;
    //   point names -> tele/spos/hexstone.dat; CamCut names -> cam.dat; INAREA- -> areas.dat;
    //   nwobj.dat / rtr.dat -> obj.dat -> <l>_obj.uni; flags and QLAdd keys -> <l>_qltext.uni.
    public class DossierBuilder
    {
        public IFileSystem Fs;
        public List<MapsDatEntry> Maps = new List<MapsDatEntry>();
        public Dictionary<string, ScriptFile> ScriptCache = new Dictionary<string, ScriptFile>();
        public Dictionary<string, string> CharacterProfiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, CharacterProfile> Profiles = new Dictionary<string, CharacterProfile>(StringComparer.OrdinalIgnoreCase);
        public ObjDat Objects;
        public List<WorldObjectDef> WorldObjects = new List<WorldObjectDef>();
        public LangText Speech, QuestText, Names, ObjectNames;
        HashSet<string> ObjectClicks = new HashSet<string>();   // rtr.dat c_i_<name>: clicks on objects, not people

        public DossierBuilder(IFileSystem fs, string language)
        {
            Fs = fs;
            Maps = MapsDat.Parse(fs.ReadAllText("data/maps.dat"));
            foreach (CharacterProfile p in CharacterInfoFile.Read(fs.ReadAllText("data/cinfo.dat")))
            {
                if (!Profiles.ContainsKey(p.Name))
                    Profiles[p.Name] = p;
            }
            Objects = ObjDat.Parse(fs.ReadAllText("data/obj.dat"));
            WorldObjects = NwobjDat.Parse(fs.ReadAllText("data/nwobj.dat"));
            char letter = language[0];
            string dir = "data/lang/" + language + "/" + letter;
            Speech = Lang(dir + "_stage1.uni", letter);
            QuestText = Lang(dir + "_qltext.uni", letter);
            Names = Lang(dir + "_cinfo.uni", letter);
            ObjectNames = Lang(dir + "_obj.uni", letter);
            foreach (string name in fs.ListFiles("data/script"))
            {
                if (!name.EndsWith(".s", StringComparison.OrdinalIgnoreCase))
                    continue;
                ScriptFile f = ScriptSet.Get(fs, name, ScriptCache);
                foreach (ScriptBlock b in f.Blocks)
                {
                    foreach (ScriptLine l in b.Lines)
                    {
                        if (l.Words.Length == 3 && l.Is("AddCharacter") && !CharacterProfiles.ContainsKey(l.Words[1]))
                            CharacterProfiles[l.Words[1]] = l.Words[2];
                    }
                }
            }
        }

        LangText Lang(string path, char letter)
        {
            return Fs.Exists(path) ? LangText.Read(Fs.ReadAllBytes(path), letter) : new LangText();
        }

        static string Text(LangText t, string key)
        {
            string s;
            return key != null && t.Table.TryGetValue(key, out s) ? s : null;
        }

        static void AddUnique(List<string> list, string s)
        {
            if (s == null)
                return;
            foreach (string e in list)
            {
                if (string.Equals(e, s, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            list.Add(s);
        }

        static string Trim(string s)
        {
            return s.Trim('"');
        }

        static string BlockCondition(ScriptBlock b)
        {
            if (b.Kind == ScriptBlockKind.Setup)
                return "SETUP";
            return b.Condition == null ? "(no condition: never triggers)" : string.Join(" ", b.Condition);
        }

        static string Raw(ScriptLine l)
        {
            return string.Join(" ", l.Words);
        }

        // was: (no original counterpart) one level's dossier
        public LevelDossier BuildLevel(MapsDatEntry entry)
        {
            LevelDossier d = new LevelDossier();
            d.Level = entry.Directory.ToLowerInvariant();
            d.Code = entry.Code;
            d.MapFile = entry.MapFile;
            d.StartPoint = entry.StartPoint;
            LevelObjects lo;
            try
            {
                lo = LevelObjects.Load(Fs, entry.Directory, null);
            }
            catch (Exception e)
            {
                d.Unresolved.Add("level tables: " + e.Message);
                lo = new LevelObjects();
            }
            ScriptSet ss = ScriptSet.ForLevel(Fs, d.Level, ScriptCache);
            foreach (ScriptFile f in ss.Files)
                d.Scripts.Add(f.Name);
            if (ss.LevelFile == null)
                d.Unresolved.Add("no script data/script/" + d.Level + ".s");

            ObjectClicks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RtrRecord r in lo.Rtr)
            {
                if (r.Message != null && r.Message.StartsWith("c_i_", StringComparison.OrdinalIgnoreCase))
                    ObjectClicks.Add(r.Message.Substring(4).TrimEnd(';'));
            }
            List<ScriptBlock> blocks = ss.LevelBlocks(d.Level);
            Dictionary<ScriptBlock, List<ScriptStep>> walks = new Dictionary<ScriptBlock, List<ScriptStep>>();
            HashSet<ScriptBlock> reached = new HashSet<ScriptBlock>();
            foreach (ScriptBlock b in blocks)
            {
                List<ScriptStep> steps = ss.Walk(b);
                walks[b] = steps;
                if (!IsSubroutine(b))
                {
                    foreach (ScriptStep s in steps)
                    {
                        if (s.Block != b)
                            reached.Add(s.Block);
                    }
                }
            }

            // Triggers
            foreach (ScriptBlock b in blocks)
                d.Triggers.Add(BuildTrigger(b, walks[b]));

            // Characters: from entry blocks, and subroutines no entry of this level reaches (run from elsewhere)
            Dictionary<string, NpcDossier> npcs = new Dictionary<string, NpcDossier>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, NpcAction> seen = new Dictionary<string, NpcAction>();
            foreach (ScriptBlock b in blocks)
            {
                if (IsSubroutine(b) && reached.Contains(b))
                    continue;
                string trigger = BlockCondition(b);
                foreach (ScriptStep s in walks[b])
                    CollectAction(d, lo, npcs, seen, s, trigger);
                foreach (string clicked in ClickedIn(b))
                    Npc(npcs, clicked).Talk.Add(BuildTalk(b, walks[b]));
            }
            foreach (NpcDossier n in npcs.Values)
            {
                FillProfile(d, n);
                BuildRoutes(n);
                ClassifyHostility(n);
                d.Npcs.Add(n);
            }
            d.Npcs.Sort(delegate (NpcDossier a, NpcDossier c) { return string.Compare(a.Id, c.Id, StringComparison.OrdinalIgnoreCase); });

            AddPlaces(d, lo, walks);
            AddItems(d, lo, walks);
            foreach (TriggerDossier t in d.Triggers)
            {
                foreach (string f in t.FlagsRead) AddUnique(d.FlagsRead, f);
                foreach (string f in t.FlagsSet) AddUnique(d.FlagsSet, f);
                foreach (string q in t.Quest) AddUnique(d.Quest, q);
            }
            d.FlagsRead.Sort(StringComparer.OrdinalIgnoreCase);
            d.FlagsSet.Sort(StringComparer.OrdinalIgnoreCase);
            return d;
        }

        static bool IsSubroutine(ScriptBlock b)
        {
            return b.Kind == ScriptBlockKind.Vig && (b.Condition == null ||
                (b.Condition.Count == 1 && string.Equals(b.Condition[0], "FALSE", StringComparison.OrdinalIgnoreCase)));
        }

        List<string> ClickedIn(ScriptBlock b)
        {
            List<string> list = new List<string>();
            foreach (string atom in ScriptFacts.Atoms(b.Condition))
            {
                string who = ScriptFacts.ClickedCharacter(atom, CharacterProfiles);
                if (who != null && !ObjectClicks.Contains(who))
                    AddUnique(list, who);
            }
            return list;
        }

        static NpcDossier Npc(Dictionary<string, NpcDossier> npcs, string id)
        {
            NpcDossier n;
            if (!npcs.TryGetValue(id, out n))
            {
                n = new NpcDossier();
                n.Id = id;
                npcs[id] = n;
            }
            return n;
        }

        DialogueLine Line(ScriptStep s)
        {
            DialogueLine dl = new DialogueLine();
            dl.Key = s.Line.Words[1];
            dl.Portrait = s.Line.Words.Length > 2 ? s.Line.Words[2] : "";
            dl.Text = Text(Speech, dl.Key);
            dl.Guard = s.Guard;
            dl.Via = s.Via;
            return dl;
        }

        TriggerDossier BuildTrigger(ScriptBlock b, List<ScriptStep> steps)
        {
            TriggerDossier t = new TriggerDossier();
            t.File = b.File;
            t.Name = b.Name;
            t.Line = b.Line;
            t.Condition = BlockCondition(b);
            if (b.Kind == ScriptBlockKind.Setup)
                t.Kinds.Add("setup");
            else if (IsSubroutine(b))
                t.Kinds.Add("subroutine");
            foreach (string atom in ScriptFacts.Atoms(b.Condition))
            {
                AddUnique(t.Kinds, AtomCategory(atom));
                AddUnique(t.FlagsRead, ScriptFacts.FlagOf(atom));
                AreaOf(atom, t.Areas);
            }
            bool talk = t.Kinds.Contains("talk");
            bool camera = false;
            foreach (ScriptStep s in steps)
            {
                ScriptLine l = s.Line;
                string w = l.Word0();
                t.Commands++;
                foreach (string atom in ScriptFacts.Atoms(s.Guard))
                {
                    AddUnique(t.FlagsRead, ScriptFacts.FlagOf(atom));
                    AreaOf(atom, t.Areas);
                }
                if (l.Is("Widescreen") && l.Words.Length == 2 && string.Equals(l.Words[1], "TRUE", StringComparison.OrdinalIgnoreCase))
                    t.Letterbox = true;
                if (ScriptFacts.IsAny(w, ScriptFacts.CameraCommands))
                {
                    camera = true;
                    if (l.Words.Length > 1)
                        AddUnique(t.Cameras, l.Words[1]);
                }
                if (ScriptFacts.IsAny(w, ScriptFacts.SayCommands) && l.Words.Length >= 2)
                    t.Lines.Add(Line(s));
                if ((l.Is("Capture") && l.Words.Length >= 3) || (l.Is("AddControl") && l.Words.Length >= 4 && string.Equals(l.Words[2], "Capture", StringComparison.OrdinalIgnoreCase)))
                    AddUnique(t.Captures, l.Words[l.Words.Length - 1]);
                if (ScriptFacts.IsAny(w, ScriptFacts.CharacterCommands) && l.Words.Length >= 2 && !string.Equals(l.Words[1], "P", StringComparison.OrdinalIgnoreCase))
                    AddUnique(t.Characters, l.Words[1]);
                bool clears;
                string flag = ScriptFacts.FlagWrite(l, out clears);
                if (flag != null)
                    AddUnique(clears ? t.FlagsCleared : t.FlagsSet, flag);
                AddEffects(l, t.Quest, t.Rewards);
                if (l.Is("PostMsg") && l.Words.Length >= 2)
                    AddUnique(t.Messages, l.Words[1]);
                if ((l.Is("playmusic") || l.Is("PlayLoopedMusic")) && l.Words.Length >= 2)
                    AddUnique(t.Music, l.Words[1]);
                if ((l.Is("RunS") || l.Is("TryToRunS")) && l.Words.Length >= 2)
                    AddUnique(t.Runs, l.Words[1]);
                if (l.Is("SWITCH") && l.Words.Length >= 2 && l.Words[1].StartsWith("FLAG-", StringComparison.OrdinalIgnoreCase))
                    AddUnique(t.FlagsRead, l.Words[1].Substring(5));
            }
            t.Cutscene = camera || (t.Letterbox && !talk);
            return t;
        }

        static void AreaOf(string atom, List<string> areas)
        {
            if (atom.StartsWith("INAREA-", StringComparison.Ordinal) || atom.StartsWith("OBJINAREA-", StringComparison.Ordinal) ||
                atom.StartsWith("CARTINAREA-", StringComparison.Ordinal))
            {
                int dash = atom.LastIndexOf('-');
                AddUnique(areas, atom.Substring(dash + 1));
            }
        }

        // Quest-log and reward effects of a line (shared by triggers and talks).
        void AddEffects(ScriptLine l, List<string> quest, List<string> rewards)
        {
            if ((l.Is("QLAdd") || l.Is("QLAddScroll") || l.Is("QLRemove") || l.Is("QLDelete")) && l.Words.Length >= 2)
            {
                string text = Text(QuestText, l.Words[1]);
                AddUnique(quest, l.Word0() + " " + l.Words[1] + (text != null ? ": " + Shorten(text) : ""));
            }
            if (l.Is("Gold+") || l.Is("Gold-") || l.Is("AwardOb") || l.Is("AwardEP") || l.Is("ChangeXP") || l.Is("GainMP") ||
                l.Word0().StartsWith("AwardObjToContainer", StringComparison.OrdinalIgnoreCase))
                AddUnique(rewards, Raw(l));
        }

        static string Shorten(string s)
        {
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length > 160 ? s.Substring(0, 157) + "..." : s;
        }

        string AtomCategory(string atom)
        {
            string clicked = ScriptFacts.ClickedCharacter(atom, CharacterProfiles);
            if (clicked != null) return ObjectClicks.Contains(clicked) ? "object" : "talk";
            if (atom.StartsWith("MSG-od_", StringComparison.OrdinalIgnoreCase)) return "door";
            if (atom.StartsWith("MSG-", StringComparison.Ordinal)) return "message";
            if (atom.StartsWith("INAREA-", StringComparison.Ordinal) || atom.StartsWith("OBJINAREA-", StringComparison.Ordinal) ||
                atom.StartsWith("CARTINAREA-", StringComparison.Ordinal) || atom.StartsWith("DISTFROM-", StringComparison.Ordinal)) return "area";
            if (atom.StartsWith("ISDEAD-", StringComparison.Ordinal)) return "death";
            if (atom.StartsWith("DAMAGED-", StringComparison.Ordinal) || atom.StartsWith("HPLESSTHAN-", StringComparison.Ordinal) ||
                atom.StartsWith("INCOMBAT-", StringComparison.Ordinal)) return "damage";
            if (atom.StartsWith("DOOR", StringComparison.Ordinal)) return "door";
            if (atom.StartsWith("THISLEVEL-", StringComparison.Ordinal)) return "level";
            if (atom.StartsWith("POS-", StringComparison.Ordinal) || atom.StartsWith("ISEQUIPED-", StringComparison.Ordinal) ||
                atom.StartsWith("ISEXAMINED-", StringComparison.Ordinal) || atom.StartsWith("AFFORD-", StringComparison.Ordinal)) return "item";
            string u = atom.ToUpperInvariant();
            if (u == "ONESEC" || u == "HALFSEC" || u == "TENTHSEC" || u == "FIVESEC" || u == "TENSEC" || u == "ONEMIN") return "timer";
            if (u == "TRUE") return "always";
            if (u == "FALSE") return "subroutine";
            if (ScriptFacts.FlagOf(atom) != null) return "flag";
            return "query:" + ScriptCoverage.AtomKind(atom);
        }

        TalkDossier BuildTalk(ScriptBlock b, List<ScriptStep> steps)
        {
            TalkDossier t = new TalkDossier();
            t.Vig = b.Name;
            t.Where = b.File + ":" + b.Line;
            t.Trigger = BlockCondition(b);
            foreach (ScriptStep s in steps)
            {
                ScriptLine l = s.Line;
                string w = l.Word0();
                if (l.Is("Widescreen") && l.Words.Length == 2 && string.Equals(l.Words[1], "TRUE", StringComparison.OrdinalIgnoreCase))
                    t.Letterbox = true;
                if (ScriptFacts.IsAny(w, ScriptFacts.SayCommands) && l.Words.Length >= 2)
                    t.Lines.Add(Line(s));
                if (l.Is("addchoice") && l.Words.Length >= 3)
                {
                    string text = Text(Speech, l.Words[2]);
                    t.Choices.Add(l.Words[1] + " " + l.Words[2] + (text != null ? ": " + Shorten(text) : ""));
                }
                if (l.Is("ShopPanel") || l.Is("Stock") || l.Is("Restock") || l.Is("DelStock"))
                    AddUnique(t.Shop, Raw(l));
                if (l.Is("Identify") || l.Is("IdentifyObject") || l.Is("ChangeProfileToIdentified"))
                    AddUnique(t.Identify, Raw(l));
                bool clears;
                string flag = ScriptFacts.FlagWrite(l, out clears);
                if (flag != null && !clears)
                    AddUnique(t.FlagsSet, flag);
                AddEffects(l, t.Quest, t.Rewards);
                if (l.Word0().StartsWith("Wander", StringComparison.OrdinalIgnoreCase) || (l.Is("RunS") && l.Words.Length > 1 && l.Words[1].EndsWith("Orders", StringComparison.OrdinalIgnoreCase)))
                    AddUnique(t.Behaviour, Raw(l));
            }
            return t;
        }

        void CollectAction(LevelDossier d, LevelObjects lo, Dictionary<string, NpcDossier> npcs, Dictionary<string, NpcAction> seen,
            ScriptStep s, string trigger)
        {
            ScriptLine l = s.Line;
            string w = l.Word0();
            if (l.Words.Length < 2 || !ScriptFacts.IsAny(w, ScriptFacts.CharacterCommands))
                return;
            string who = l.Words[1];
            if (string.Equals(who, "P", StringComparison.OrdinalIgnoreCase) || string.Equals(who, "ALL", StringComparison.OrdinalIgnoreCase))
                return;
            string key = s.Where() + "|" + s.Guard + "|" + s.Via;
            NpcAction existing;
            if (seen.TryGetValue(key, out existing))
            {
                if (existing.Trigger.IndexOf(trigger, StringComparison.Ordinal) < 0)
                    existing.Trigger += " | " + trigger;
                return;
            }
            NpcAction a = new NpcAction();
            a.Command = Raw(l);
            a.Where = s.Where();
            a.Trigger = trigger;
            a.Guard = s.Guard;
            a.Via = s.Via;
            a.Kind = ActionKind(l);
            string point = PointWord(l);
            if (point != null)
            {
                a.Point = point;
                PointRecord r = lo.FindPoint(point);
                if (r != null)
                    a.Pos = new int[] { r.X, r.Y };
                else
                    AddUnique(d.Unresolved, "point " + point + " (" + a.Where + ")");
            }
            seen[key] = a;
            NpcDossier n = Npc(npcs, who);
            if (a.Kind == "place")
                n.Placements.Add(a);
            else if (a.Kind == "remove")
                n.Removals.Add(a);
            else if (l.Is("ChangeProfile") || l.Is("SwapModel") || l.Is("SetGoodBad") || l.Word0().StartsWith("ChangeProfileTo", StringComparison.OrdinalIgnoreCase))
                n.ProfileChanges.Add(a.Command + "  @" + a.Where);
            else
                n.Actions.Add(a);
        }

        // The word of a character command that names a script position, if any.
        static string PointWord(ScriptLine l)
        {
            if ((l.Is("PlaceC") || l.Is("MoveC") || l.Is("MoveCDir")) && l.Words.Length >= 3)
                return l.Words[2];
            if (l.Is("MoveC_1tel") && l.Words.Length >= 4)
                return l.Words[3];
            if (l.Is("EngagePoint") && l.Words.Length >= 3)
                return l.Words[2];
            if (l.Is("AddControl") && l.Words.Length >= 4 && (string.Equals(l.Words[2], "MoveC", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(l.Words[2], "MoveCDir", StringComparison.OrdinalIgnoreCase)))
                return l.Words[3];
            return null;
        }

        static string ActionKind(ScriptLine l)
        {
            string w = l.Word0();
            if (l.Is("PlaceC")) return "place";
            if (l.Is("removec") || l.Is("KillC")) return "remove";
            if (w.StartsWith("Wander", StringComparison.OrdinalIgnoreCase) || w.StartsWith("RestrictedWander", StringComparison.OrdinalIgnoreCase) ||
                l.Is("wanderinrectangle"))
            {
                if (ScriptFacts.IsAny(w, ScriptFacts.AttackControls)) return "attack";
                if (ScriptFacts.IsAny(w, ScriptFacts.ProvokedControls)) return "provoked";
                return "wander";
            }
            if (l.Is("MoveC") || l.Is("MoveCDir") || l.Is("MoveC_1tel")) return "walk";
            if (l.Is("AddControl") && l.Words.Length >= 3)
            {
                string c = l.Words[2];
                if (string.Equals(c, "MoveC", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "MoveCDir", StringComparison.OrdinalIgnoreCase)) return "patrol-step";
                if (string.Equals(c, "Capture", StringComparison.OrdinalIgnoreCase)) return "idle-capture";
                if (ScriptFacts.IsAny(c, ScriptFacts.AttackControls)) return "attack";
                if (ScriptFacts.IsAny(c, ScriptFacts.ProvokedControls)) return "provoked";
                return "control";
            }
            if (l.Is("SwitchOnSightOfPlayer")) return "on-sight";
            if (l.Is("SequenceLoops") || l.Is("SequenceRandomlySelects")) return "sequence";
            if (l.Is("AddFilter") || l.Is("AddFilterCompleteOnSightOfPlayer")) return "filter";
            if (ScriptFacts.IsAny(w, ScriptFacts.AttackControls)) return "attack";
            if (ScriptFacts.IsAny(w, ScriptFacts.ProvokedControls)) return "provoked";
            if (l.Is("Capture")) return "capture";
            if (w.StartsWith("Look", StringComparison.OrdinalIgnoreCase) || l.Is("Face") || w.StartsWith("Engage", StringComparison.OrdinalIgnoreCase)) return "look";
            return "other";
        }

        void FillProfile(LevelDossier d, NpcDossier n)
        {
            string profile;
            if (!CharacterProfiles.TryGetValue(n.Id, out profile))
            {
                if (Profiles.ContainsKey(n.Id))
                    profile = n.Id;
                else
                {
                    AddUnique(d.Unresolved, "character " + n.Id + ": no AddCharacter / cinfo profile (shown by its script id)");
                    return;
                }
            }
            n.Profile = profile;
            CharacterProfile p;
            if (!Profiles.TryGetValue(profile, out p))
            {
                AddUnique(d.Unresolved, "character " + n.Id + ": profile " + profile + " not in cinfo.dat");
                return;
            }
            n.Name = Text(Names, p.NameId);
            n.Title = Text(Names, p.TitleId);
            n.Model = p.Model;
            n.Portrait = p.Portrait;
            n.SpeechPrefix = p.SpeechPrefix;
            n.Hp = p.Numbers.Length > 3 ? p.Numbers[3] : 0;
            n.Held = p.HeldItem;
            n.Macro = p.Macro;
        }

        // Groups the behaviour commands of one block (as reached from one trigger) into a route.
        static void BuildRoutes(NpcDossier n)
        {
            Dictionary<string, NpcRoute> byBlock = new Dictionary<string, NpcRoute>();
            List<string> order = new List<string>();
            foreach (NpcAction a in n.Actions)
            {
                bool routeKind = a.Kind == "walk" || a.Kind == "patrol-step" || a.Kind == "idle-capture" || a.Kind == "wander" ||
                    a.Kind == "sequence" || a.Kind == "on-sight" || a.Kind == "attack" || a.Kind == "provoked" || a.Kind == "filter" ||
                    a.Kind == "control" || a.Kind == "capture";
                if (!routeKind)
                    continue;
                int sp = a.Where.IndexOf(' ');
                string block = a.Where.Substring(0, a.Where.IndexOf(':')) + a.Where.Substring(sp) + "|" + a.Trigger;
                NpcRoute r;
                if (!byBlock.TryGetValue(block, out r))
                {
                    r = new NpcRoute();
                    r.Where = a.Where;
                    r.Trigger = a.Trigger;
                    r.Guard = a.Guard;
                    byBlock[block] = r;
                    order.Add(block);
                }
                string[] w = a.Command.Split(' ');
                switch (a.Kind)
                {
                    case "walk":
                    case "patrol-step":
                        r.Steps.Add("walk " + a.Point + (a.Pos != null ? " @ " + a.Pos[0] + "," + a.Pos[1] : " (unresolved)") +
                            (a.Guard != r.Guard ? "  [if " + a.Guard + "]" : ""));
                        if (a.Pos != null)
                            r.Waypoints.Add(a.Pos);
                        break;
                    case "idle-capture":
                        r.Steps.Add("idle " + w[w.Length - 1]);
                        break;
                    case "capture":
                        r.Steps.Add("play " + w[w.Length - 1]);
                        break;
                    case "sequence":
                        r.Mode = string.Equals(w[0], "SequenceLoops", StringComparison.OrdinalIgnoreCase) ? "loop" : "random";
                        break;
                    case "on-sight":
                        r.OnSight = (r.OnSight == null ? "" : r.OnSight + " / ") + string.Join(" ", w, 2, w.Length - 2) +
                            (a.Guard != r.Guard && a.Guard.Length > 0 ? " [if " + a.Guard + "]" : "");
                        break;
                    default:
                        r.Steps.Add(string.Join(" ", w, 0, 1) + (w.Length > 2 ? " " + string.Join(" ", w, 2, w.Length - 2) : "") +
                            (a.Guard != r.Guard && a.Guard.Length > 0 ? "  [if " + a.Guard + "]" : ""));
                        break;
                }
            }
            foreach (string k in order)
                n.Routes.Add(byBlock[k]);
        }

        static void ClassifyHostility(NpcDossier n)
        {
            bool hostile = false, provoked = false, when = false;
            foreach (NpcRoute r in n.Routes)
            {
                bool filterOnDamage = false;
                foreach (string s in r.Steps)
                {
                    if (s.IndexOf("CompletesOnDamaged", StringComparison.OrdinalIgnoreCase) >= 0)
                        filterOnDamage = true;
                }
                foreach (NpcAction a in n.Actions)
                {
                    if (a.Where != r.Where && !SameBlock(a.Where, r.Where))
                        continue;
                    bool attack = a.Kind == "attack" || (a.Kind == "on-sight" && AttackWord(a.Command));
                    if (a.Kind == "provoked")
                    {
                        provoked = true;
                        AddUnique(n.HostilityWhy, "provoked: " + a.Command + " @" + a.Where);
                        continue;
                    }
                    if (!attack)
                        continue;
                    bool damageTrigger = a.Trigger.IndexOf("DAMAGED-", StringComparison.Ordinal) >= 0 || a.Trigger.IndexOf("HPLESSTHAN-", StringComparison.Ordinal) >= 0;
                    if (filterOnDamage || damageTrigger)
                    {
                        provoked = true;
                        AddUnique(n.HostilityWhy, "provoked: " + a.Command + (filterOnDamage ? " after AddFilter CompletesOnDamaged" : " when " + a.Trigger) + " @" + a.Where);
                    }
                    else if (a.Guard.Length == 0)
                    {
                        hostile = true;
                        AddUnique(n.HostilityWhy, "hostile: " + a.Command + " (" + a.Trigger + ") @" + a.Where);
                    }
                    else
                    {
                        when = true;
                        AddUnique(n.HostilityWhy, "hostile if " + a.Guard + ": " + a.Command + " @" + a.Where);
                    }
                }
            }
            if (hostile) n.Hostility = "hostile";
            else if (provoked) n.Hostility = "provoked";
            else if (when) n.Hostility = "hostile-when";
            else if (n.Talk.Count > 0) n.Hostility = "friendly";
            else n.Hostility = "neutral";
        }

        static bool SameBlock(string a, string b)
        {
            int sa = a.IndexOf(' '), sb = b.IndexOf(' ');
            return sa > 0 && sb > 0 && a.Substring(sa) == b.Substring(sb) && a.Substring(0, a.IndexOf(':')) == b.Substring(0, b.IndexOf(':'));
        }

        static bool AttackWord(string command)
        {
            foreach (string w in command.Split(' '))
            {
                if (ScriptFacts.IsAny(w, ScriptFacts.AttackControls))
                    return true;
            }
            return false;
        }

        void AddPlaces(LevelDossier d, LevelObjects lo, Dictionary<ScriptBlock, List<ScriptStep>> walks)
        {
            // Words and condition atoms of every block, for "used by".
            Dictionary<string, List<string>> uses = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<ScriptBlock, List<ScriptStep>> kv in walks)
            {
                string where = kv.Key.File + ":" + kv.Key.Line + " " + kv.Key.Name;
                foreach (string atom in ScriptFacts.Atoms(kv.Key.Condition))
                {
                    Use(uses, atom, where);
                    int dash = atom.LastIndexOf('-');
                    if (dash > 0)
                        Use(uses, atom.Substring(dash + 1), where);
                    if (atom.StartsWith("MSG-od_", StringComparison.OrdinalIgnoreCase))
                        Use(uses, atom.Substring(7), where);
                }
                foreach (ScriptStep s in kv.Value)
                {
                    if (s.Block != kv.Key)
                        continue;
                    for (int i = 1; i < s.Line.Words.Length; i++)
                        Use(uses, s.Line.Words[i], where);
                }
            }
            foreach (PointRecord r in lo.Tele)
            {
                PointDossier p = Point(r, "tele", uses);
                p.Effect = TeleEffect(r.Message);
                d.Teleports.Add(p);
            }
            foreach (PointRecord r in lo.Spos)
            {
                if (uses.ContainsKey(r.Name))
                    d.Points.Add(Point(r, "spos", uses));
            }
            foreach (PointRecord r in lo.Hexstone)
                d.Points.Add(Point(r, "hexstone", uses));
            foreach (AreaRecord a in lo.Areas)
            {
                PointDossier p = new PointDossier();
                p.Name = a.Name;
                p.Table = "area";
                if (a.Rects.Length > 0)
                {
                    int x1 = int.MaxValue, y1 = int.MaxValue, x2 = int.MinValue, y2 = int.MinValue;
                    foreach (int[] rc in a.Rects)
                    {
                        x1 = Math.Min(x1, Math.Min(rc[0], rc[2])); x2 = Math.Max(x2, Math.Max(rc[0], rc[2]));
                        y1 = Math.Min(y1, Math.Min(rc[1], rc[3])); y2 = Math.Max(y2, Math.Max(rc[1], rc[3]));
                    }
                    p.X = x1; p.Y = y1; p.W = x2 - x1; p.H = y2 - y1;
                }
                p.Message = a.Rects.Length + " rectangles";
                p.Effect = "INAREA- / OBJINAREA- tests, area sounds (PlaySFXArea), water";
                AddUses(p, uses);
                d.Areas.Add(p);
            }
            foreach (CamNode c in lo.Cams)
            {
                PointDossier p = new PointDossier();
                p.Name = c.Name;
                p.Table = "cam";
                p.X = c.Eye[0]; p.Y = c.Eye[1];
                p.Message = "eye " + c.Eye[0] + "," + c.Eye[1] + "," + c.Eye[2] + " -> " + c.Target[0] + "," + c.Target[1] + "," + c.Target[2];
                p.Effect = "CamCut / CamPan target";
                AddUses(p, uses);
                d.Cameras.Add(p);
            }
            foreach (DoorRecord r in lo.Doors)
            {
                if (!string.Equals(r.Level, d.Level, StringComparison.OrdinalIgnoreCase))
                    continue;
                PointDossier p = new PointDossier();
                p.Name = r.Name;
                p.Table = "door";
                p.Message = r.State == 0 ? "open" : r.State == 1 ? "closed" : r.State == 2 ? "locked" : "state " + r.State;
                p.Effect = "using it posts MSG-od_" + r.Name + " unless open (locked too); keys / scripts lock and open it";
                if (r.Parts.Length > 0)
                {
                    p.X = r.Parts[0].PoseA[0]; p.Y = r.Parts[0].PoseA[2];
                }
                AddUses(p, uses);
                d.Doors.Add(p);
            }
        }

        static void Use(Dictionary<string, List<string>> uses, string word, string where)
        {
            List<string> l;
            if (!uses.TryGetValue(word, out l))
            {
                l = new List<string>();
                uses[word] = l;
            }
            AddUnique(l, where);
        }

        static void AddUses(PointDossier p, Dictionary<string, List<string>> uses)
        {
            List<string> l;
            if (p.Name != null && uses.TryGetValue(p.Name, out l))
                p.UsedBy.AddRange(l);
        }

        static PointDossier Point(PointRecord r, string table, Dictionary<string, List<string>> uses)
        {
            PointDossier p = new PointDossier();
            p.Name = r.Name;
            p.Table = table;
            p.X = r.X; p.Y = r.Y; p.W = r.W; p.H = r.H;
            p.Message = r.Message;
            AddUses(p, uses);
            return p;
        }

        string TeleEffect(string message)
        {
            if (message == null || string.Equals(message, "NULL", StringComparison.OrdinalIgnoreCase))
                return "none (arrival point)";
            if (message.StartsWith("m_", StringComparison.OrdinalIgnoreCase))
                return "move within the level to " + message.Substring(2);
            if (message.StartsWith("t_", StringComparison.OrdinalIgnoreCase))
            {
                string target = message.Substring(2);
                string level = "?";
                int us = target.IndexOf('_');
                if (us > 0)
                {
                    foreach (MapsDatEntry e in Maps)
                    {
                        if (string.Equals(e.Code, target.Substring(0, us), StringComparison.OrdinalIgnoreCase))
                            level = e.Directory;
                    }
                }
                return "travel to " + target + " (level " + level + ")";
            }
            return "message " + message + " (posted for scripts)";
        }

        void AddItems(LevelDossier d, LevelObjects lo, Dictionary<ScriptBlock, List<ScriptStep>> walks)
        {
            Dictionary<string, List<string>> uses = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<ScriptBlock, List<ScriptStep>> kv in walks)
            {
                foreach (ScriptStep s in kv.Value)
                {
                    if (s.Block != kv.Key)
                        continue;
                    for (int i = 1; i < s.Line.Words.Length; i++)
                        Use(uses, Trim(s.Line.Words[i]), s.Where());
                }
            }
            foreach (WorldObjectDef o in WorldObjects)
            {
                if (!string.Equals(o.Level, d.Level, StringComparison.OrdinalIgnoreCase))
                    continue;
                ItemDossier it = new ItemDossier();
                it.Source = "nwobj";
                it.Label = o.Label;
                it.Template = o.Template;
                it.Name = ItemName(o.Template);
                it.X = o.X; it.Y = o.Y;
                it.AutoPlace = o.Auto != 0;
                foreach (WorldObjectChild c in o.Children)
                    it.Contents.Add((c.Quantity > 1 ? c.Quantity + " x " : "") + c.Template + (ItemName(c.Template) != null ? " (" + ItemName(c.Template) + ")" : ""));
                List<string> l;
                if (o.Label != null && uses.TryGetValue(o.Label, out l))
                    it.UsedBy.AddRange(l);
                d.Items.Add(it);
            }
            foreach (RtrRecord r in lo.Rtr)
            {
                if (r.Message == null || string.Equals(r.Message, "none;", StringComparison.OrdinalIgnoreCase))
                    continue;
                ItemDossier it = new ItemDossier();
                it.Source = "rtr";
                it.Label = r.Message;
                it.Template = r.Model;
                it.X = r.X; it.Y = r.Y;
                string m = r.Message.TrimEnd(';');
                if (m.StartsWith("c_r_", StringComparison.OrdinalIgnoreCase))
                    it.Name = "container -> nwobj label " + m.Substring(4);
                else if (m.StartsWith("c_x_", StringComparison.OrdinalIgnoreCase))
                    it.Name = "examine text " + m.Substring(4);
                else if (m.StartsWith("c_i_", StringComparison.OrdinalIgnoreCase))
                    it.Name = "click posts " + m.Substring(4) + " for scripts";
                else if (m.StartsWith("c_o_", StringComparison.OrdinalIgnoreCase))
                    it.Name = "door part " + m.Substring(4);
                List<string> l;
                if (m.Length > 4 && uses.TryGetValue(m.Substring(4), out l))
                    it.UsedBy.AddRange(l);
                d.Items.Add(it);
            }
        }

        string ItemName(string template)
        {
            if (template == null)
                return null;
            ItemDef def = Objects.Find(template);
            return def == null ? null : Text(ObjectNames, def.TextId);
        }

        // The cross-level index over every shipped script and the given dossiers.
        public WorldIndex BuildIndex(List<LevelDossier> levels)
        {
            WorldIndex x = new WorldIndex();
            foreach (KeyValuePair<string, ScriptFile> kv in ScriptCache)
            {
                ScriptFile f = kv.Value;
                if (f == null)
                    continue;
                foreach (ScriptBlock b in f.Blocks)
                {
                    string where = f.Name + ":" + b.Line + " " + b.Name;
                    foreach (string atom in ScriptFacts.Atoms(b.Condition))
                        AddFlag(x, ScriptFacts.FlagOf(atom), where, 2);
                    foreach (ScriptLine l in b.Lines)
                    {
                        string lw = f.Name + ":" + l.Number + " " + b.Name;
                        if ((l.Is("IF") || l.Is("WHILE")) && l.Words.Length > 1)
                        {
                            foreach (string atom in ScriptFacts.Atoms(string.Join(" ", l.Words, 1, l.Words.Length - 1)))
                                AddFlag(x, ScriptFacts.FlagOf(atom), lw, 2);
                        }
                        if (l.Is("SWITCH") && l.Words.Length > 1 && l.Words[1].StartsWith("FLAG-", StringComparison.OrdinalIgnoreCase))
                            AddFlag(x, l.Words[1].Substring(5), lw, 2);
                        bool clears;
                        string flag = ScriptFacts.FlagWrite(l, out clears);
                        if (flag != null)
                            AddFlag(x, flag, lw, clears ? 1 : 0);
                        if ((l.Is("QLAdd") || l.Is("QLAddScroll")) && l.Words.Length >= 2 && !x.QuestLog.ContainsKey(l.Words[1]))
                            x.QuestLog[l.Words[1]] = Text(QuestText, l.Words[1]) ?? "(no text)";
                    }
                }
            }
            foreach (KeyValuePair<string, FlagUse> kv in x.Flags)
            {
                if (kv.Value.Set.Count == 0 && kv.Value.Read.Count > 0)
                    x.FlagsNeverSet.Add(kv.Key);
                if (kv.Value.Read.Count == 0 && kv.Value.Set.Count > 0 && !kv.Key.EndsWith("*", StringComparison.Ordinal))
                    x.FlagsNeverRead.Add(kv.Key);
            }
            foreach (LevelDossier d in levels)
            {
                x.Levels.Add(d.Level);
                foreach (TriggerDossier t in d.Triggers)
                {
                    if (!t.Cutscene)
                        continue;
                    CutsceneRef c = new CutsceneRef();
                    c.Level = d.Level;
                    c.Where = t.File + ":" + t.Line;
                    c.Name = t.Name;
                    c.Condition = t.Condition;
                    c.Cameras.AddRange(t.Cameras);
                    c.Characters.AddRange(t.Characters);
                    c.Lines = t.Lines.Count;
                    x.Cutscenes.Add(c);
                }
                foreach (NpcDossier n in d.Npcs)
                {
                    if (n.Placements.Count == 0)
                        continue;
                    List<string> l;
                    if (!x.Characters.TryGetValue(n.Id, out l))
                    {
                        l = new List<string>();
                        x.Characters[n.Id] = l;
                    }
                    AddUnique(l, d.Level);
                }
            }
            return x;
        }

        static void AddFlag(WorldIndex x, string flag, string where, int kind)
        {
            if (flag == null)
                return;
            FlagUse u;
            if (!x.Flags.TryGetValue(flag, out u))
            {
                u = new FlagUse();
                x.Flags[flag] = u;
            }
            List<string> list = kind == 0 ? u.Set : kind == 1 ? u.Cleared : u.Read;
            AddUnique(list, where);
        }
    }
}
