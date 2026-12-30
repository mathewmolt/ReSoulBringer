// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Soulbringer.Formats.Model
{
    // A parsed .col file: 2D collision shapes of one placed object (text).  See docs/formats/col-shapes.md.
    public class ColFile
    {
        public string Header;   // first line: the author's original path, ignored by the game
        public ColAxisRect[] Rects;
        public ColPolygon[] Polygons;
        public ColCircle[] Circles;
        public List<string> Flags = new List<string>();
        public bool CanCollide;
        public bool CanMove;
        public bool CanRotate;
        public bool IsDoor;
        public float Power;
        public float Mass;
        public int CentreX;
        public int CentreY;

        // was: xform_place_collision_object (0x67d5c0) for the shapes,
        //      xform_load_collision_shapes_file (0x67e8a0) for flags, settings and centre of mass
        public static ColFile Parse(string text, string name)
        {
            ColFile c = new ColFile();
            // First line is free text (a path). A file that starts straight with the section header has none.
            int firstLineEnd = text.IndexOf('\n');
            string first = firstLineEnd < 0 ? text : text.Substring(0, firstLineEnd);
            if (first.TrimStart().StartsWith("AXIS_RECTS", StringComparison.OrdinalIgnoreCase))
            {
                c.Header = "";
            }
            else
            {
                c.Header = first.Trim();
                text = firstLineEnd < 0 ? "" : text.Substring(firstLineEnd + 1);
            }
            TextTokens t = new TextTokens(text, name);
            t.Expect("AXIS_RECTS:");
            int nRects = t.NextInt();
            t.Expect("POLYS:");
            int nPolys = t.NextInt();
            t.Expect("CIRCLES:");
            int nCircles = t.NextInt();
            if (nRects < 0 || nPolys < 0 || nCircles < 0)
                throw new FormatException(name + ": negative shape count");

            t.Expect("AXIS_RECTS:");
            c.Rects = new ColAxisRect[nRects];
            for (int i = 0; i < nRects; i++)
            {
                c.Rects[i].X1 = t.NextInt();
                c.Rects[i].Y1 = t.NextInt();
                c.Rects[i].X2 = t.NextInt();
                c.Rects[i].Y2 = t.NextInt();
            }
            t.Expect("POLYS:");
            c.Polygons = new ColPolygon[nPolys];
            for (int i = 0; i < nPolys; i++)
            {
                int count = t.NextInt();
                if (count < 0)
                    throw new FormatException(name + ": negative polygon point count");
                ColPolygon p = new ColPolygon();
                p.Points = new int[count * 2];
                for (int k = 0; k < count * 2; k++)
                    p.Points[k] = t.NextInt();
                c.Polygons[i] = p;
            }
            t.Expect("CIRCLES:");
            c.Circles = new ColCircle[nCircles];
            for (int i = 0; i < nCircles; i++)
            {
                c.Circles[i].Radius = t.NextInt();
                c.Circles[i].X = t.NextInt();
                c.Circles[i].Y = t.NextInt();
            }
            t.Expect("FLAGS:");
            while (!string.Equals(t.Peek(), "SETTINGS:", StringComparison.OrdinalIgnoreCase))
            {
                string flag = t.Next();
                c.Flags.Add(flag);
                if (string.Equals(flag, "CAN_COLLIDE", StringComparison.OrdinalIgnoreCase)) c.CanCollide = true;
                else if (string.Equals(flag, "CAN_MOVE", StringComparison.OrdinalIgnoreCase)) c.CanMove = true;
                else if (string.Equals(flag, "CAN_ROTATE", StringComparison.OrdinalIgnoreCase)) c.CanRotate = true;
                else if (string.Equals(flag, "IS_DOOR", StringComparison.OrdinalIgnoreCase)) c.IsDoor = true;
            }
            t.Expect("SETTINGS:");
            c.Power = ReadSetting(t, "POWER=");
            c.Mass = ReadSetting(t, "MASS=");
            t.Expect("CENTRE_OF_MASS:");
            c.CentreX = t.NextInt();
            c.CentreY = t.NextInt();
            return c;
        }

        // "POWER= 1" or "POWER=1"
        static float ReadSetting(TextTokens t, string key)
        {
            string token = t.Next();
            if (!token.StartsWith(key, StringComparison.OrdinalIgnoreCase))
                throw new FormatException(t.Source + ": expected '" + key + "' but found '" + token + "'");
            string rest = token.Substring(key.Length);
            if (rest.Length == 0)
                return t.NextFloat();
            return float.Parse(rest, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        public int ShapeCount()
        {
            return Rects.Length + Polygons.Length + Circles.Length;
        }

        // JSON export (assets/collision/<dir>/<name>.json). Coordinates are the file's local ground-plane ints.
        public string ToJson()
        {
            StringBuilder s = new StringBuilder();
            s.Append("{\n");
            s.Append("  \"canCollide\": ").Append(Bool(CanCollide)).Append(",\n");
            s.Append("  \"canMove\": ").Append(Bool(CanMove)).Append(",\n");
            s.Append("  \"canRotate\": ").Append(Bool(CanRotate)).Append(",\n");
            s.Append("  \"isDoor\": ").Append(Bool(IsDoor)).Append(",\n");
            s.Append("  \"power\": ").Append(Power.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            s.Append("  \"mass\": ").Append(Mass.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            s.Append("  \"centreOfMass\": [").Append(CentreX).Append(", ").Append(CentreY).Append("],\n");
            s.Append("  \"rects\": [");
            for (int i = 0; i < Rects.Length; i++)
            {
                if (i > 0) s.Append(", ");
                s.Append("[").Append(Rects[i].X1).Append(", ").Append(Rects[i].Y1).Append(", ")
                 .Append(Rects[i].X2).Append(", ").Append(Rects[i].Y2).Append("]");
            }
            s.Append("],\n  \"polygons\": [");
            for (int i = 0; i < Polygons.Length; i++)
            {
                if (i > 0) s.Append(", ");
                s.Append("[");
                for (int k = 0; k < Polygons[i].Points.Length; k++)
                {
                    if (k > 0) s.Append(", ");
                    s.Append(Polygons[i].Points[k]);
                }
                s.Append("]");
            }
            s.Append("],\n  \"circles\": [");
            for (int i = 0; i < Circles.Length; i++)
            {
                if (i > 0) s.Append(", ");
                s.Append("[").Append(Circles[i].Radius).Append(", ").Append(Circles[i].X).Append(", ")
                 .Append(Circles[i].Y).Append("]");
            }
            s.Append("]\n}\n");
            return s.ToString();
        }

        static string Bool(bool b)
        {
            return b ? "true" : "false";
        }
    }
}
