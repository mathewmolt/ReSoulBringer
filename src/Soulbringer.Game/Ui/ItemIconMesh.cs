// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;

namespace Soulbringer.Ui
{
    // An item's model flattened for the UI (docs/mechanics/inventory.md 7): triangles in 768x512 art-space pixels
    // relative to the slot centre (y down), drawn back to front, each with a texture page and a flat shade.
    public class ItemIconMesh
    {
        public struct Vertex
        {
            public float X, Y;      // art-space pixels from the centre
            public float U, V;      // 0..1 in the page
        }

        public List<Vertex> Vertices = new List<Vertex>();   // three per triangle, back to front
        public List<int> Pages = new List<int>();             // one per triangle
        public List<byte> Shades = new List<byte>();          // one per triangle: 0..255 brightness
    }
}
