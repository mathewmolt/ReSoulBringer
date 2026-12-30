// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Soulbringer.Formats.Level
{
    // The map object table <map>.dat ("SJLRESOURCEFILEV1.0", text, CRLF): the list of .ob models the level uses and
    // where every object stands. The file is named after the map (eriv/east.dat). Every shipped level is .hed VER 4.
    //   SJLRESOURCEFILEV1.0
    //   MODELS=37
    //   MODEL=pine.ob          (one per model)
    //   O=1,X=11391,Y=26142,H=415,RX=0.000000,SX=1.000000,SY=1.000000,SZ=1.000000,DF=0,COL=0
    // The .hed version picks the record layout: < 3 has no DF/COL, 3 has DF, 4 has DF and COL.
    // was: model_load_datafile_list (0x67d290), map_dat_load_object_placements (0x55dc34)
    public class ObjectsDat
    {
        public List<string> Models = new List<string>();            // file names as written, e.g. "pine.ob"
        public List<ObjectPlacement> Placements = new List<ObjectPlacement>();

        // Model name without the extension (a placed object refers to its .ob and .col by it).
        public string ModelName(int index)
        {
            string n = Models[index];
            int dot = n.IndexOf('.');
            return dot < 0 ? n : n.Substring(0, dot);
        }

        public static ObjectsDat Parse(string text, string source)
        {
            ObjectsDat d = new ObjectsDat();
            string[] lines = text.Replace("\r", "").Split('\n');
            if (lines.Length == 0 || lines[0].Trim() != "SJLRESOURCEFILEV1.0")
                throw new FormatException(source + ": not an SJLRESOURCEFILEV1.0 file");
            int expected = -1;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                    continue;
                if (line.StartsWith("MODELS=", StringComparison.Ordinal))
                    expected = int.Parse(line.Substring(7), CultureInfo.InvariantCulture);
                else if (line.StartsWith("MODEL=", StringComparison.Ordinal))
                    d.Models.Add(line.Substring(6).Trim());
                else if (line.StartsWith("O=", StringComparison.Ordinal))
                    d.Placements.Add(ParsePlacement(line, source));
            }
            if (expected != d.Models.Count)
                throw new FormatException(source + ": MODELS=" + expected + " but " + d.Models.Count + " MODEL= lines");
            return d;
        }

        static ObjectPlacement ParsePlacement(string line, string source)
        {
            ObjectPlacement p = new ObjectPlacement();
            p.ScaleX = 1.0f;
            p.ScaleY = 1.0f;
            p.ScaleZ = 1.0f;
            string[] fields = line.Split(',');
            foreach (string f in fields)
            {
                int eq = f.IndexOf('=');
                if (eq < 0)
                    throw new FormatException(source + ": bad field '" + f + "'");
                string key = f.Substring(0, eq).Trim();
                string val = f.Substring(eq + 1).Trim();
                if (key == "O") p.ModelIndex = ParseInt(val);
                else if (key == "X") p.X = ParseInt(val);
                else if (key == "Y") p.Y = ParseInt(val);
                else if (key == "H") p.Height = ParseInt(val);
                else if (key == "RX") p.Angle = ParseFloat(val);
                else if (key == "SX") p.ScaleX = ParseFloat(val);
                else if (key == "SY") p.ScaleY = ParseFloat(val);
                else if (key == "SZ") p.ScaleZ = ParseFloat(val);
                else if (key == "DF") p.Region = ParseInt(val);
                else if (key == "COL") p.NoCollision = ParseInt(val) & 1;
            }
            return p;
        }

        static int ParseInt(string s)
        {
            return int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        static float ParseFloat(string s)
        {
            return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        // Placements whose model index lies outside the MODEL list (the game stops loading at the first one).
        public int CountBadModelIndices()
        {
            int bad = 0;
            foreach (ObjectPlacement p in Placements)
            {
                if (p.ModelIndex < 0 || p.ModelIndex >= Models.Count)
                    bad++;
            }
            return bad;
        }
    }
}
