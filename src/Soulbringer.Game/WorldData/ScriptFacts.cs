// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Scripting;

namespace Soulbringer.WorldData
{
    // Static knowledge about script words that the dossier needs: condition atoms, which atoms are flags,
    // which commands set flags, steer characters, start cutscenes or give rewards. Keyword semantics follow
    // docs/mechanics/scripting.md and scripting-coverage.md (the original's handler tables).
    public static class ScriptFacts
    {
        // Commands whose second word is the character they act on (person-control and character handlers).
        public static readonly string[] CharacterCommands = {
            "PlaceC", "removec", "KillC", "FreezeC", "UnFreezeC", "StopC", "Wander", "WanderNotFar", "SetWalkType",
            "MoveC", "MoveCDir", "MoveC_1tel", "AddControl", "AddFilter", "Capture", "SequenceRandomlySelects",
            "SequenceLoops", "SwitchOnSightOfPlayer", "SwitchOnScriptFlag", "GiveSightOfPlayerTo", "WanderButAttackOnSight",
            "RestrictedWanderButAttackOnSight", "WanderButAttackIfProvoked", "RestrictedWanderButAttackIfProvoked",
            "AttackDemoIfProvoked", "BrigandControl6", "AttackDemo", "AttackDemo2", "StaticAttack", "MeleeAttack",
            "StaticMeleeAttack", "MeleeAttackBlands", "StaticMeleeAttackBlands", "Engage", "EngageAndFace", "EngagePoint",
            "Face", "LookAt", "LookAtFollow", "LookAtTurn", "LookAtTurnFollow", "Follow", "DrawSword", "UnDrawSword",
            "CanBeHit", "CannotBeHit", "SwapModel", "ChangeProfile", "SetHP", "HealCharacter", "SetGoodBad",
            "MakeInvisible", "MakeVisible", "SetMCap", "spideron", "spiderattack", "AggressiveSpider", "SpiderBite", "makecorpse", "waituntildamaged",
            "runawayfrom", "wanderinrectangle", "delaycontrol", "setscriptflagcontrol", "PushControl", "PopControl",
            "Lock", "UnLock", "AddFilterCompleteOnSightOfPlayer", "playchopcapture", "tcapture",
            "tdcapture", "synchronizewith", "notificationcontrol", "UUComplete",
        };

        // Controls that make a character attack the hero.
        public static readonly string[] AttackControls = {
            "AttackDemo", "AttackDemo2", "StaticAttack", "MeleeAttack", "StaticMeleeAttack", "MeleeAttackBlands",
            "StaticMeleeAttackBlands", "BrigandControl6", "WanderButAttackOnSight", "RestrictedWanderButAttackOnSight",
            "spiderattack", "AggressiveSpider",
        };

        public static readonly string[] ProvokedControls = {
            "WanderButAttackIfProvoked", "RestrictedWanderButAttackIfProvoked", "AttackDemoIfProvoked",
        };

        public static readonly string[] CameraCommands = { "CamCut", "CamPan", "CamNLock", "CamCentre" };
        public static readonly string[] SayCommands = { "Say", "QuickSay", "UnimportantSay" };

        public static bool IsAny(string word, string[] list)
        {
            foreach (string s in list)
            {
                if (string.Equals(s, word, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // Condition words split into atoms at ! && || ( ), as the original's parser does (formats/scripts.md).
        public static List<string> Atoms(List<string> words)
        {
            List<string> atoms = new List<string>();
            if (words == null)
                return atoms;
            foreach (string w in words)
                SplitAtoms(w, atoms);
            return atoms;
        }

        public static List<string> Atoms(string text)
        {
            List<string> atoms = new List<string>();
            foreach (string w in text.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                SplitAtoms(w, atoms);
            return atoms;
        }

        static void SplitAtoms(string w, List<string> atoms)
        {
            int start = 0;
            for (int i = 0; i <= w.Length; i++)
            {
                bool sep = i == w.Length || w[i] == '!' || w[i] == '&' || w[i] == '|' || w[i] == '(' || w[i] == ')';
                if (!sep)
                    continue;
                if (i > start)
                    atoms.Add(w.Substring(start, i - start));
                start = i + 1;
            }
        }

        // The flag an atom tests ("gt_X=2" -> "gt_X"), or null when the atom is a query / constant.
        public static string FlagOf(string atom)
        {
            string kind = ScriptCoverage.AtomKind(atom);
            if (!kind.StartsWith("flag", StringComparison.Ordinal))
                return null;
            int op = atom.IndexOfAny(new char[] { '=', '>', '<' });
            string name = op > 0 ? atom.Substring(0, op) : atom;
            if (string.Equals(name, "TRUE", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "FALSE", StringComparison.OrdinalIgnoreCase))
                return null;
            int n;
            if (int.TryParse(name, out n))
                return null;
            return name;
        }

        // The character a MSG- atom stands for when it is a click on a person ("MSG-iMG_PATA" -> "MG_PATA"). MSG-x
        // also matches a queued message minus its first letter, so "MSG-LAEN_GUARD_2" matches the click "iLAEN_GUARD_2":
        // a known character id after MSG- counts too.
        public static string ClickedCharacter(string atom, Dictionary<string, string> characters)
        {
            if (characters != null && atom.StartsWith("MSG-", StringComparison.Ordinal) && characters.ContainsKey(atom.Substring(4)))
                return atom.Substring(4);
            return ClickedCharacter(atom);
        }

        public static string ClickedCharacter(string atom)
        {
            if (!atom.StartsWith("MSG-i", StringComparison.Ordinal) || atom.Length <= 5)
                return null;
            string rest = atom.Substring(5);
            if (rest.StartsWith("_", StringComparison.Ordinal))
                return null;    // MSG-i_X: an object / zone message, not a person
            return rest;
        }

        // Flags written by a command: Add / Set / AddTo set, Remove clears, RemoveMany clears a prefix.
        // An AI control "SetScriptFlagControl flag" (AddControl / SwitchOnSightOfPlayer ...) sets the flag when the
        // control runs, so it counts as a write too.
        public static string FlagWrite(ScriptLine l, out bool clears)
        {
            clears = false;
            if (l.Words.Length < 2)
                return null;
            for (int i = 1; i + 1 < l.Words.Length; i++)
            {
                if (string.Equals(l.Words[i], "SetScriptFlagControl", StringComparison.OrdinalIgnoreCase))
                    return l.Words[i + 1];
            }
            if (l.Is("Add") || l.Is("Set") || l.Is("AddTo"))
                return l.Words[1];
            if (l.Is("Remove") || l.Is("RemoveMany"))
            {
                clears = true;
                return l.Is("RemoveMany") ? l.Words[1] + "*" : l.Words[1];
            }
            return null;
        }
    }
}
