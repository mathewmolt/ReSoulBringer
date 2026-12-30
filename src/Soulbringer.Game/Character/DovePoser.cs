// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Maths;
using Soulbringer.World;

namespace Soulbringer.Character
{
    // A dove's billboard cards (docs/mechanics/doves.md C): BODY + two WINGs while flapping, else DOVE, each placed
    // like a character part between two points with a twist reference. Points are in render order (x, height, y).
    // was: dove_draw_flapping (0x477f74), dove_draw_all (0x477d80)
    public static class DovePoser
    {
        const float Front = 35.0f;        // 0x367cdc0 / 0x367cde0
        const float BackScale = 1.5f;     // 0x367cdd0 / 0x367cde8
        const float WingLength = 40.0f;   // 0x42200000

        static Vec3 R(float x, float y, float z)
        {
            return new Vec3(x, z, y);
        }

        // The dove model directory gfx_level_load_dove_models (0x478820) loads: levels/<level>/<story state>/Dove
        // (emoors/WM1, obelisk/HS1), drawn with that state's texture pack. The data/DOVE|BODY|WING.ty7 copies point at
        // other page ids and are not what the game draws. Null when the level has none.
        public static string ModelDir(Soulbringer.Formats.IO.IFileSystem fs, string level)
        {
            string root = "levels/" + level;
            List<string> states;
            try { states = fs.ListDirectories(root); }
            catch (Exception) { return null; }
            foreach (string state in states)
            {
                foreach (string d in fs.ListDirectories(root + "/" + state))
                {
                    if (string.Equals(d, "Dove", StringComparison.OrdinalIgnoreCase))
                        return root + "/" + state + "/" + d;
                }
            }
            return null;
        }

        // `previous`: one view per part kept between frames (the view set's own last choice, shared by every dove as
        // the original's model object is), or null.
        public static List<PartQuad> Pose(CharacterAsset asset, Dove d, Vec3 camera, int[] previous = null)
        {
            List<PartQuad> quads = new List<PartQuad>();
            float s = (float)Math.Sin(d.Heading), c = (float)Math.Cos(d.Heading);
            Vec3 front = R(d.X + s * Front, d.Y + c * Front, d.Z);
            Vec3 back = R(d.X - s * Front * BackScale, d.Y - c * Front * BackScale, d.Z);
            Vec3 below = R(d.X, d.Y, d.Z - 10);
            Vec3 at = R(d.X, d.Y, d.Z);
            if (!d.Flapping)
            {
                Add(quads, asset, "DOVE", front, back, below, camera, previous);
                return quads;
            }
            // the two wings share one view set: no carried-over view for them, else each would bias the other's choice
            Add(quads, asset, "BODY", front, back, below, camera, previous);
            float w = (float)Math.Cos(d.Wing) * WingLength;
            float dz = -(float)Math.Sin(d.Wing) * WingLength;
            Add(quads, asset, "WING", R(d.X + c * w, d.Y - s * w, d.Z + dz), at, front, camera, null);
            Add(quads, asset, "WING", R(d.X - c * w, d.Y + s * w, d.Z + dz), at, back, camera, null);
            return quads;
        }

        static void Add(List<PartQuad> quads, CharacterAsset asset, string name, Vec3 a, Vec3 b, Vec3 up, Vec3 camera, int[] previous)
        {
            for (int i = 0; i < asset.Parts.Count; i++)
            {
                CharacterAssetPart part = asset.Parts[i];
                if (!string.Equals(part.Name, name, StringComparison.OrdinalIgnoreCase) || !part.HasViews)
                    continue;
                PartQuad q = BillboardView.Place(part, a, b, up, true, camera, 0, previous != null ? previous[i] : -1);
                if (q.View < 0)
                    return;
                q.Part = i;
                if (previous != null)
                    previous[i] = q.View;
                quads.Add(q);
                return;
            }
        }
    }
}
