// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace Soulbringer.Scripting
{
    // What the shipped scripts use, measured against what the rebuild binds: every command keyword (with its word
    // count) and every condition atom kind of every .s file. ScriptCoverageTests fails when a used command or query is
    // neither bound nor listed in Deferred, so a gap cannot hide; docs/mechanics/scripting-coverage.md is written from
    // the same scan.
    public static class ScriptCoverage
    {
        public class Use
        {
            public string Name;      // keyword as first seen ("AwardOb") or condition kind ("ISDEAD-", "flag=")
            public int Words;        // command words incl. keyword (0 for conditions)
            public int Count;
            public SortedSet<string> Files = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        static readonly string[] Structure = { "IF", "ELSE", "ENDIF", "WHILE", "ENDWHILE", "SWITCH", "CASE", "DEFAULT", "ENDSWITCH" };

        public static bool IsStructure(string w)
        {
            foreach (string s in Structure)
            {
                if (string.Equals(s, w, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // Command uses keyed "keyword/words" (case-insensitive keyword).
        public static Dictionary<string, Use> Commands(IEnumerable<ScriptFile> files)
        {
            Dictionary<string, Use> d = new Dictionary<string, Use>(StringComparer.OrdinalIgnoreCase);
            foreach (ScriptFile f in files)
            {
                foreach (ScriptBlock b in f.Blocks)
                {
                    foreach (ScriptLine l in b.Lines)
                    {
                        string w0 = l.Words[0];
                        if (ScriptFile.IsComment(w0) || IsStructure(w0))
                            continue;
                        string key = w0 + "/" + l.Words.Length;
                        Use u;
                        if (!d.TryGetValue(key, out u))
                        {
                            u = new Use();
                            u.Name = w0;
                            u.Words = l.Words.Length;
                            d[key] = u;
                        }
                        u.Count++;
                        u.Files.Add(f.Name);
                    }
                }
            }
            return d;
        }

        // Condition atoms of VIG triggers and IF / WHILE lines, by kind (see AtomKind).
        public static Dictionary<string, Use> Conditions(IEnumerable<ScriptFile> files)
        {
            Dictionary<string, Use> d = new Dictionary<string, Use>(StringComparer.OrdinalIgnoreCase);
            foreach (ScriptFile f in files)
            {
                foreach (ScriptBlock b in f.Blocks)
                {
                    if (b.Condition != null)
                        AddAtoms(d, b.Condition, 0, f.Name);
                    foreach (ScriptLine l in b.Lines)
                    {
                        if (l.Is("IF") || l.Is("WHILE"))
                            AddAtoms(d, new List<string>(l.Words), 1, f.Name);
                    }
                }
            }
            return d;
        }

        static void AddAtoms(Dictionary<string, Use> d, List<string> words, int first, string file)
        {
            string error;
            List<string> tokens = ScriptExpr.Tokens(words, first, out error);
            if (tokens == null)
                return;
            foreach (string t in tokens)
            {
                if (t == "!" || t == "(" || t == ")" || t == "&&" || t == "||")
                    continue;
                string k = AtomKind(t);
                Use u;
                if (!d.TryGetValue(k, out u))
                {
                    u = new Use();
                    u.Name = k;
                    d[k] = u;
                }
                u.Count++;
                u.Files.Add(file);
            }
        }

        // The query an atom goes to: "MSG-", "ISDEAD-", "ONESEC", "MENUEXIT", "flag=", "flag" ...
        public static string AtomKind(string atom)
        {
            int dash = atom.IndexOf('-');
            if (dash > 0)
            {
                string p = atom.Substring(0, dash + 1);
                bool upper = true;
                foreach (char c in p.Substring(0, dash))
                    upper &= c >= 'A' && c <= 'Z';
                if (upper)
                    return p;
            }
            string u = atom.ToUpperInvariant();
            foreach (string w in ScriptEngine.ExactWords)
            {
                if (u == w)
                    return w;
            }
            int op = atom.IndexOfAny(new char[] { '=', '>', '<' });
            if (op > 0)
                return "flag" + atom[op];
            return "flag";
        }

        // Ignored by the rebuild. Original-ignore attribution is UNVERIFIED until the complete parser /
        // handler chain is traced; the inspected command families have no matching branch.
        public static readonly Dictionary<string, string> NotKeywords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "<<", "a stray C++ stream line (guild.s, thard.s, wsoul.s)" },
            { "StartRecord", "development recording switch; original-ignore attribution UNVERIFIED" },
            { "StopRecord", "development recording switch; original-ignore attribution UNVERIFIED" },
        };

        const string Ai = "ai.dll character controller: this form is not modelled (person-control.md lists the built controllers)";
        const string Movement = "person movement / stance controller: not modelled";
        const string Stats = "person stats / damage from scripts: not modelled";
        const string Query = "query: not implemented (false)";

        // Bound, but simpler than the original (the coverage doc lists them as "partial").
        public static readonly Dictionary<string, string> Partial = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "FX_Obelisk", "thunder, flash and the bolt as glow cards; the spark emitters and the sprite art are approximated (doves.md E)" },
            { "FX_Lava", "the timed flickering light only; the lava sparks (0x5195a0) are not drawn (lighting.md A9)" },
            { "PlaceDove", "doves are not written to saves yet (the original saves the dove table)" },
            { "PlaceC", "every person with an AddCharacter profile naming a model; the mode word is ignored" },
            { "KillC", "removes the person (as the original); no corpse" },
            { "PlaceKraken", "kraken and its 8 tentacles placed on their own skeletons; the controller's state machine poses the tentacles, strikes and hits; spells S_328 / 0x148 / 0x149 are counted, not cast (kraken.md)" },
            { "MoveC", "the planner's route instead of the pathfind.tyy graph; walks ignore collision (authored paths)" },
            { "AddControl", "every sub-command the scripts use; stance / notification / synchronise controllers complete at once" },
            { "AddFilter", "FilterToStart, UntilSuccess, FailCompletes pass through; KeepPosition radii are rebuild values" },
            { "Wander", "random legs of 256..1024 units on straight clear lines instead of the vertex-graph random walk" },
            { "WanderNotFar", "as Wander, with the traced DontGoFar leash (a, b map cells)" },
            { "WanderInRectangle", "as Wander, inside the rectangles" },
            { "Filter", "as AddFilter" },
            { "LookAtTurnFollow", "turns in place toward the target, never completes" },
            { "LookAtFollow", "glance: the upper body only, never completes" },
            { "EngagePoint", "walks to within the distance and faces the point" },
            { "AttackDemo", "the person turns hostile; the combat brain fights (macro moves)" },
            { "AttackDemo2", "as AttackDemo" },
            { "MeleeAttack", "as AttackDemo" },
            { "MeleeAttackBLands", "as AttackDemo" },
            { "StaticMeleeAttackBLands", "as MeleeAttackBLands, from where the person stands" },
            { "RestrictedWanderButAttackOnSight", "hostile; wanders within DontGoFar(post, 350, 2800); fights within the attack half's DontGoFar(post, 350, 3920)" },
            { "PlayChopCapture", "completes at once" },
            { "EngageAndFace", "walk to within the distance and face the target; the target does not turn" },
            { "Engage", "as EngageAndFace without waiting" },
            { "WaitUntilDamaged", "no-op: fighters already stand at their post until struck or they see the hero" },
            { "UnDrawSword", "the hero only" },
            { "DrawSword", "the hero only" },
            { "Message", "into the bottom message queue instead of the centre message panel" },
            { "MessageID", "into the bottom message queue instead of the centre message panel" },
            { "SetWaterType", "recorded; only type 0 (all shipped scripts) is drawn" },
            { "SetCharSet", "load-time: character models load by name" },
            { "ClearCharList", "load-time: chars.s is read by CombatSystem.Create" },
            { "AddMacroEntry", "load-time: macros.s is read by CombatSystem.Create" },
            { "AddMacroEntryLoop", "load-time: macros.s is read by CombatSystem.Create" },
            { "AddCharacter", "also read at load by CombatSystem.Create" },
            { "Say", "speech, portrait and subtitles; lip sync not modelled" },
            { "ShopPanel", "needs a host with the trade screen" },
            { "DeleteObjectsInBackpackWithID", "any person on the level, backpack and containers; 3-word remove-all and 4-word counted forms" },
            { "PlaySFX", "one-shot at the hero" },
            { "PlaySFXPerson", "one-shot at the person (hero / NPC slot)" },
            { "PlaySFXPosid", "one-shot at the point" },
            { "SetGoodBad", "3-word form updates combat fighters; 2-word form is an original recognized no-op; peaceful-person support incomplete" },
            { "CC-", "true while the person's controller has not completed (person-control.md B)" },
            { "INCOMBAT-", "the rebuild's attack AI state" },
            { "DISTFROM-", "verified scale 32; original shifts each ushort coordinate >>5 before distance; rebuild uses raw floats" },
            { "LANG-", "English only" },
            { "PhotoOn", "recorded; the original's screenshot key it arms is not modelled (the rebuild shoots with --shot)" },
            { "PhotoOff", "as PhotoOn" },
            { "HideTeleportNames", "recorded and saved (LASTTELE_START); the teleport banner it hides is not drawn" },
            { "ShowTeleportNames", "as HideTeleportNames" },
            { "AttachLoopSFXArea", "the attached loop on the area (64-entry table, dropped when a start fails); no EAX, the rebuild's 3D gain/pan" },
            { "Follow", "the rebuild planner's route; stops within 750, resumes beyond 1000 units (ai 0x10023b00)" },
            { "Lock", "the person's position and heading stay put; its ai body is not modelled" },
            { "ResetStats", "removes the person; no kit-given flag (the rebuild rolls a kit on every spawn)" },
            { "ChangeProfileToNotDestiny", "flag kept and saved (CHAR_PROFMAN); read by the destiny death; hover colour not modelled" },
            { "MakeInvisible", "GameObj flag 2: no damage numbers, hero takes no hits, ISINVISIBLE-; the hero's flag is not saved" },
        };

        // Used commands and queries the rebuild does not implement yet, with what is missing. A keyword here is
        // reported "missing" (or "partial" when it is also bound for another word count). Grouped by what is missing.
        public static readonly Dictionary<string, string> Deferred = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "SetWalkType", Movement },
            { "SetMCap", Stats },
        };
    }
}
