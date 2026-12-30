// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;

namespace Soulbringer.Formats.Save.Ai
{
    // What a sequential s_ai.sav parse needs but the file does not store (docs/formats/savegame.md 5.3).
    public class AiSaveLayout
    {
        // Pathfind (motion key, aux key) pairs of section 1b. They come from the mcap motion data, the same for every
        // level; 0 = find them from the file (the map size and byte count that follow must agree).
        public int PathfindPairs;
        public int TransformCount;             // g_xform_count: the level's object placements (<map>.dat)
        public int TeleportCount;              // the level's tele.dat records whose target starts "t_" / "m_"
        public int ActorCount;                 // PSTART persons + every LSTART record
        // Capture points per character type (mcap/ctypes.txt order): SET.TY8's highest point index + 1.
        public List<int> CharacterPoints = new List<int>();
        // Optional per-actor character type (index into CharacterPoints), tried first; null = from the file.
        public List<int> ActorTypes;

        // The shipped mcap data (male, female, spider, girl, kraken, tentacle), used when no game files are given.
        public static readonly int[] ShippedCharacterPoints = { 35, 35, 61, 35, 27, 8 };
        public const int ShippedPathfindPairs = 402;

        // The level parts from the level's files, the persons from s_main.sav, the character types from mcap/.
        public static AiSaveLayout FromGameData(IFileSystem fs, SaveMainFile main)
        {
            AiSaveLayout l = new AiSaveLayout();
            string level = main.LevelName();
            LevelObjects o = LevelObjects.Load(fs, level, null);
            l.TransformCount = o.Placements.Count;
            l.TeleportCount = CountTeleports(o.Tele);
            l.ActorCount = ActorsOf(main);
            l.CharacterPoints = CharacterPointsOf(fs);
            return l;
        }

        // The same without game files: the transform count from the s_main MINE tail (one 8-byte pair per transform
        // after the 7 mine records, then a dword), the shipped character types; the teleport count must be given.
        public static AiSaveLayout FromSave(SaveMainFile main, int teleports)
        {
            AiSaveLayout l = new AiSaveLayout();
            l.TransformCount = TransformsInMineTail(main);
            l.TeleportCount = teleports;
            l.ActorCount = ActorsOf(main);
            l.CharacterPoints = new List<int>(ShippedCharacterPoints);
            return l;
        }

        public static int ActorsOf(SaveMainFile main)
        {
            int n = main.Persons.Count;
            foreach (List<byte[]> g in main.LevelLimbo)
                n += g.Count;
            return n;
        }

        public static int TransformsInMineTail(SaveMainFile main)
        {
            if (main.Mines == null || main.Mines.Length < 172)
                return -1;
            return (main.Mines.Length - 172) / 8;
        }

        // was: file_level_load_teleports (0x6427b4): only records whose target is "t_..." or "m_..." (case-sensitive)
        // become teleports; save_write_game_file writes two AI regions for each one on the current level.
        public static int CountTeleports(List<PointRecord> tele)
        {
            int n = 0;
            if (tele == null)
                return 0;
            foreach (PointRecord r in tele)
            {
                if (IsTeleport(r))
                    n++;
            }
            return n;
        }

        public static bool IsTeleport(PointRecord r)
        {
            string t = r.Message ?? "";
            return t.Length >= 2 && (t[0] == 't' || t[0] == 'm') && t[1] == '_';
        }

        // ai_load_character_type_data (ai:0x1003e3f0): mcap/ctypes.txt names the types; the arrays an actor writes
        // hold 3 floats per capture point of its type's skeleton (SET.TY8).
        public static List<int> CharacterPointsOf(IFileSystem fs)
        {
            List<int> list = new List<int>();
            foreach (string name in TextLines.Split(fs.ReadAllText("mcap/ctypes.txt")))
            {
                string path = "mcap/" + name.Trim() + "/SET.TY8";
                list.Add(fs.Exists(path) ? LimbSkeleton.Parse(fs.ReadAllText(path)).PointCount : 0);
            }
            return list;
        }
    }
}
