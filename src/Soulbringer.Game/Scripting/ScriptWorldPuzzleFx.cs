// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Formats.Level;
using Soulbringer.Fx;
using Soulbringer.Magic;
using Soulbringer.Play;
using Soulbringer.World;

namespace Soulbringer.Scripting
{
    // The jet puzzles' effects (Barrow of Horath, Temple of Shadows) and the scripts' elemental damage.
    // docs/mechanics/puzzle-fx.md.
    public partial class ScriptWorld
    {
        void BindPuzzleFx(ScriptCommandTable t)
        {
            // script_handler_message_fx_misc_commands (0x5e9790)
            t.Add("FX_PuzzleBurn", 2, CmdFxPuzzle);
            t.Add("FX_PuzzleFreeze", 2, CmdFxPuzzle);
            t.Add("FX_PuzzleManifest", 2, CmdFxPuzzle);
            t.Add("FX_LockDoor", 2, CmdFxLockDoor);   // 0x5beb90 -> 0x527fb4
            // script_handler_world_fx_sound_commands (0x5beb90), exact argc 3
            foreach (string e in new[] { "Fire", "Earth", "Water", "Air", "Spirit" })
            {
                t.Add(e + "Damage", 3, CmdElementDamage);
                t.Add(e + "DamageNA", 3, CmdElementDamage);
            }
        }

        public static PuzzleJet PuzzleKindOf(string command)
        {
            if (string.Equals(command, "FX_PuzzleBurn", StringComparison.OrdinalIgnoreCase)) return PuzzleJet.Burn;
            if (string.Equals(command, "FX_PuzzleFreeze", StringComparison.OrdinalIgnoreCase)) return PuzzleJet.Freeze;
            return PuzzleJet.Manifest;
        }

        // FX_PuzzleBurn / FX_PuzzleFreeze / FX_PuzzleManifest RECT (0x5f5464 / 0x5f5374 / 0x5f5284): a rect name only
        // (no person); nothing when absent. The ground height is read at the rect's corner (x, y), not its centre,
        // with map_get_height_at_b (0x5d9678): the bare ground triangles, raised features (walls, ledges) ignored.
        // A jet whose rect corner lies on a wall (Temple of Shadows' trap C) stays at floor level.
        ScriptWait CmdFxPuzzle(string[] w)
        {
            if (Play.Combat == null)
                return null;
            PointRecord p = Play.FindPoint(w[1]);
            if (p == null)
                return null;
            int h = PuzzleGroundHeight(p.X, p.Y);
            int cx = p.X + (p.W >> 1), cy = p.Y + (p.H >> 1);
            PuzzleJet kind = PuzzleKindOf(w[0]);
            Play.Sounds.Add(new SoundRequest { Index = ParticleSystem.PuzzleSound(kind), X = cx, Y = cy, TrackPosition = true });
            Play.Combat.Particles.Puzzle(kind, cx, cy, h + ParticleSystem.PuzzleHeight, p.Angle);
            return null;
        }

        int PuzzleGroundHeight(int x, int y)
        {
            if (Play.Level != null && Play.Level.Map != null)
                return TerrainHeight.HeightAt(Play.Level.Map, null, x, y);
            return Play.Ground != null ? (int)Play.Ground.GroundHeight(x, y) : 0;
        }

        // FX_LockDoor RECT (0x527fb4): centre trunc(pos + size * 0.5), ground + 200, sound 0x2d7.
        ScriptWait CmdFxLockDoor(string[] w)
        {
            if (Play.Combat == null)
                return null;
            PointRecord p = Play.FindPoint(w[1]);
            if (p == null)
                return null;
            int cx = (int)(p.X + p.W * 0.5), cy = (int)(p.Y + p.H * 0.5);
            int h = Play.Ground != null ? (int)Play.Ground.GroundHeight(cx, cy) : 0;
            Play.Sounds.Add(new SoundRequest { Index = 0x2d7, X = cx, Y = cy, TrackPosition = true });
            Play.Combat.Particles.LockDoor(cx, cy, h + 200);
            return null;
        }

        public static int ElementOf(string command)
        {
            string c = command.ToLowerInvariant();
            return c.StartsWith("fire") ? SpellRules.Fire : c.StartsWith("earth") ? SpellRules.Earth :
                c.StartsWith("water") ? SpellRules.Water : c.StartsWith("air") ? SpellRules.Air : SpellRules.Spirit;
        }

        // FireDamage / EarthDamage / WaterDamage / AirDamage / SpiritDamage PERSON AMOUNT (+ the NA forms): the
        // affinity-ramped elemental hit with its ring burst and number (NA: the plain -amount). A person not on the
        // map does nothing; strtol(amount, 0, 0) is parsed before the lookup.
        ScriptWait CmdElementDamage(string[] w)
        {
            int amount = (int)StrtolAuto(w[2]);
            Soulbringer.Combat.Fighter f = FindFighter(w[1]);
            if (f != null && Play.Combat != null)
                Play.Combat.ScriptElementDamage(f, ElementOf(w[0]), amount,
                    w[0].EndsWith("NA", StringComparison.OrdinalIgnoreCase));
            return null;
        }

        // crt_strtol(s, 0, 0): optional sign, 0x / 0 prefixes, stops at the first bad digit, clamps to int.
        public static long StrtolAuto(string s)
        {
            int i = 0;
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            bool neg = false;
            if (i < s.Length && (s[i] == '+' || s[i] == '-')) { neg = s[i] == '-'; i++; }
            int radix = 10;
            if (i + 1 < s.Length && s[i] == '0' && (s[i + 1] == 'x' || s[i + 1] == 'X')) { radix = 16; i += 2; }
            else if (i < s.Length && s[i] == '0') radix = 8;
            long v = 0;
            for (; i < s.Length; i++)
            {
                int d = char.IsDigit(s[i]) ? s[i] - '0' : char.IsLetter(s[i]) ? char.ToLowerInvariant(s[i]) - 'a' + 10 : 99;
                if (d >= radix) break;
                v = v * radix + d;
                if (v > (long)int.MaxValue + 1) { v = (long)int.MaxValue + 1; }
            }
            if (neg) v = -v;
            return Math.Max(int.MinValue, Math.Min(int.MaxValue, v));
        }
    
        // OBJINAREA-template-area: an item of that template lies in the named area. Only items lying on the current
        // level count (the entity's +0x38 tag is the level name, or the level path 0x2140530 a drop writes); a
        // template or area name not known is false. The temple trap
        // puzzles (stemptop TrapTests) and the Thard bomb wagon use it.
        // was: script_cb_cond_objinarea_object_in_area (0x5f1ca0): template search over the 8 item groups, then every
        // g_map_entity_table entry of that template with +0x38 = the level name or path, tested at its ushort
        // map x / y against misc_point_in_group_bounds.
        bool ObjInArea(string arg)
        {
            int dash = arg.IndexOf('-');
            if (dash < 0)
                return false;
            string template = arg.Substring(0, dash), area = arg.Substring(dash + 1);
            if (Play.Items != null && Play.Items.Find(template) == null)
                return false;
            if (Play.Objects == null || !Play.Objects.Areas.Exists(r => string.Equals(r.Name, area, StringComparison.OrdinalIgnoreCase)))
                return false;
            foreach (Soulbringer.Items.Item it in Play.LevelItems())
            {
                if (it.Def == null || !string.Equals(it.Def.Name, template, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (InArea(area, (ushort)it.X, (ushort)it.Y))
                    return true;
            }
            return false;
        }
    }
}
