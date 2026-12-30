// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Level;
using Soulbringer.Items;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Ui
{
    // was: ui_compass_update (0x62a410), ui_hex_compass_update (0x629cc0). docs/mechanics/compass.md
    public class Compass
    {
        public const double Pi = 3.1412598;
        public const double Turn = 6.2825196;
        public const double MaxVelocity = 0.392657475;
        public float Angle, Velocity, HexAngle, HexVelocity;
        public bool Jammed;
        public int Flags;
        public int TargetRegion = -1;
        public int TargetX, TargetY;
        public List<string> Names = new List<string>();
        public List<PointRecord> Markers = new List<PointRecord>();
        readonly Random random = new Random(0x629cc0);
        double accumulator;

        public bool Add(string name)
        {
            foreach (string n in Names)
                if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
                    return false;
            Names.Insert(0, name);
            return true;
        }

        public void Remove(string name, LevelTerrain level)
        {
            for (int i = 0; i < Names.Count; i++)
            {
                if (!string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase))
                    continue;
                Names.RemoveAt(i);
                // Destruction removes every HEX_STONE-prefixed record, including those shipped in hexstone.dat.
                Markers.Clear();
                Generate(level, true);
                return;
            }
        }

        public void EnterLevel(LevelTerrain level)
        {
            Markers.Clear();
            foreach (PointRecord p in level.Points)
                if (p.Name.StartsWith("HEX_STONE", StringComparison.OrdinalIgnoreCase))
                    Markers.Add(p);
            Generate(level, false);
        }

        void Generate(LevelTerrain level, bool removedNative)
        {
            int count = level.Points.Count;
            if (removedNative)
                foreach (PointRecord p in level.Points)
                    if (p.Name.StartsWith("HEX_STONE", StringComparison.OrdinalIgnoreCase)) count--;
            char letter = 'a';
            foreach (string name in Names)
            {
                PointRecord p = PointRecord.Find(level.Points, name);
                if (p == null || (removedNative && p.Name.StartsWith("HEX_STONE", StringComparison.OrdinalIgnoreCase)) || count >= 256)
                    continue;
                PointRecord m = new PointRecord();
                m.Name = "HEX_STONE" + letter;
                letter++;
                count++;
                m.Angle = p.Angle;
                m.Message = "NULL";
                m.X = (ushort)(p.X + p.W / 2);
                m.Y = (ushort)(p.Y + p.H / 2);
                m.W = m.H = 32;
                Markers.Add(m);
            }
        }

        public void Refresh(Inventory inv)
        {
            Flags = 0;
            if (inv == null) return;
            if (inv.Count("cpassexcel") > 0) Flags = 4;
            else if (inv.Count("cpassgood") > 0) Flags = 2;
            else if (inv.Count("cpass") > 0) Flags = 1;
            if (inv.Count("hcpass") > 0) Flags |= 0x80;
        }

        public static double Error(double difference)
        {
            if (difference > Pi) return difference - Turn;
            if (difference < -Pi) return difference + Turn;
            return difference;
        }

        public static double Heading(Vec3 eye, Vec3 look, int north)
        {
            double a = -Math.Atan2(eye.X - look.X, eye.Y - look.Y) - north * (Pi / 2);
            if (a < 0) a += Turn;
            return a;
        }

        public static double Bearing(Vec3 eye, Vec3 look, float x, float y)
        {
            double a = Math.Atan2(x - look.X, y - look.Y)
                - Math.Atan2(eye.X - look.X, eye.Y - look.Y) + Pi;
            if (a > Turn) a -= Turn;
            return a;
        }

        // Strict integer-distance comparison is intentional: ties retain table order, not exact float distance.
        public static PointRecord SelectTarget(List<PointRecord> markers, LevelTerrain level, Vec3 look, byte region)
        {
            PointRecord best = null;
            int distance = 0x16a09;
            foreach (PointRecord p in markers)
            {
                if (!p.Name.StartsWith("HEX_STONE", StringComparison.OrdinalIgnoreCase)
                    || level.RegionAt(p.X + p.W / 2, p.Y + p.H / 2) != region)
                    continue;
                double dx = look.X - p.X, dy = look.Y - p.Y;
                int d = (int)Math.Sqrt(dx * dx + dy * dy);
                if (d >= distance) continue;
                distance = d;
                best = p;
            }
            return best;
        }

        public void Click()
        {
            Click(random.Next(32768));
        }

        public void Click(int roll)
        {
            if ((int)(roll * 2.0 * 0.0000305f) == 1)
                Jammed = !Jammed;
        }

        public void Update(float seconds, LevelTerrain level, Vec3 hero, Vec3 eye, Vec3 look)
        {
            accumulator += seconds;
            while (accumulator + 0.0000001 >= 0.03)
            {
                accumulator -= 0.03;
                int col = (int)hero.X / 256, row = (int)hero.Y / 256;
                int north = 0;
                if (col >= 0 && row >= 0 && col < level.Map.Width && row < level.Map.Height)
                    north = (int)((level.Map.At(col, row).RegionFlags >> 1) & 3);
                Step(Heading(eye, look, north), random.Next(32768), random.Next(32768), level,
                    level.RegionAt((int)hero.X, (int)hero.Y), eye, look);
            }
        }

        public void Step(double heading, int jamRoll, int targetRoll, LevelTerrain level, byte region, Vec3 eye, Vec3 look)
        {
            int quality = Flags & 7;
            double v = Velocity;
            double error = Error(heading - Angle);
            if ((quality & 4) != 0) v += error;
            else if (quality != 0) v += 0.01 * error;
            else v = 0;
            v = Math.Clamp(v, -MaxVelocity, MaxVelocity);
            if (Jammed) v = 0;
            int scale = (quality & 2) != 0 ? 10000 : (quality & 1) != 0 ? 2000 : 0;
            if (scale != 0 && (int)(jamRoll * (double)scale * (1.0f / 32768)) == 72)
                Jammed = true;
            Angle = (float)(Angle + v);
            Velocity = (float)(v * ((quality & 4) != 0 ? 0.1 : (quality & 2) != 0 ? 0.97 : 0.99));

            if ((int)(targetRoll * 100.0 * (1.0f / 32768)) == 72)
            {
                PointRecord p = SelectTarget(Markers, level, look, region);
                TargetRegion = -1;
                if (p != null)
                {
                    TargetX = p.X + p.W / 2;
                    TargetY = p.Y + p.H / 2;
                    TargetRegion = (sbyte)level.RegionAt(TargetX, TargetY);
                }
            }
            if ((Flags & 0x80) == 0)
            {
                HexAngle = 0;
                return;
            }
            if ((sbyte)region == TargetRegion)
            {
                double e = Error(Bearing(eye, look, TargetX, TargetY) - HexAngle);
                v = Math.Clamp(HexVelocity + 0.01 * e, -MaxVelocity, MaxVelocity);
                HexAngle = (float)(HexAngle + v);
                HexVelocity = (float)(v * 0.97);
            }
            else
            {
                double a = HexAngle + 0.01;
                while (a > Turn) a -= Turn;
                while (a < 0) a += Turn;
                HexAngle = (float)a;
            }
        }

        public void Build(UiDrawList list)
        {
            if ((Flags & 7) != 0) Draw(list, 12, 12, 40, 53.333333f, Angle);
            if ((Flags & 0x80) != 0) Draw(list, 77, 13, 39, 585.833333f, HexAngle);
        }

        static void Draw(UiDrawList list, int u, int v, int size, float x, float angle)
        {
            const float r = 16.666667f;
            // Original quad's negative edge is -radius+1. Rotate its half-pixel centre offset too.
            float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
            float cx = x + (c + s) * 0.5f;
            float cy = 442.5f + (c - s) * 0.5f;
            list.Image("map/tpage89", u, v, size, size, new UiRect(cx - r + 0.5f, cy - r + 0.5f, cx + r - 0.5f, cy + r - 0.5f));
            list.Cmds[list.Cmds.Count - 1].Angle = -angle;
        }
    }
}
