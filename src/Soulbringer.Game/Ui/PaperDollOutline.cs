// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // Rebuild, NF-028: the hovered worn item's outline on the inventory figure. The original draws no highlight on
    // the figure (its equipment hit regions are invisible gfx commands; gfx_cmd_draw 0x630cc4 only animates the
    // hovered command's 3D model, i.e. the ring discs). The silhouette comes from the picture's alpha bit
    // (data/raw/<2D name>.b16, 256x256 A1R5G5B5, the same image the figure draws), computed once per picture.
    public class PaperDollOutline
    {
        public const int Size = 256;
        // A light warm grey from the inv_u stone/parchment frame.
        public static readonly Color32 Colour = new Color32(200, 192, 176, 230);

        // One horizontal run of edge texels: x0..x1 inclusive on row y.
        public struct Run
        {
            public int X0, X1, Y;
            public Run(int x0, int x1, int y) { X0 = x0; X1 = x1; Y = y; }
        }

        readonly System.Func<string, bool[]> load;
        readonly Dictionary<string, List<Run>> cache = new Dictionary<string, List<Run>>();

        // load: the opaque mask (Size x Size, row-major) of an image name ("raw/lthjerk"), null when missing.
        public PaperDollOutline(System.Func<string, bool[]> load)
        {
            this.load = load;
        }

        // Masks from the original pictures: "raw/x" -> data/raw/x.b16, opaque = bit 15.
        public static PaperDollOutline FromFiles(Soulbringer.Formats.IO.IFileSystem fs)
        {
            return new PaperDollOutline(image =>
            {
                string path = "data/" + image + ".b16";
                if (fs == null || !fs.Exists(path))
                    return null;
                return MaskFromB16(fs.ReadAllBytes(path));
            });
        }

        public static bool[] MaskFromB16(byte[] b)
        {
            if (b == null || b.Length < Size * Size * 2)
                return null;
            bool[] m = new bool[Size * Size];
            for (int i = 0; i < m.Length; i++)
                m[i] = (b[i * 2 + 1] & 0x80) != 0;
            return m;
        }

        // The cached edge runs of an image, null without a mask.
        public List<Run> Edges(string image)
        {
            List<Run> r;
            if (image == null)
                return null;
            if (cache.TryGetValue(image, out r))
                return r;
            bool[] m = load != null ? load(image) : null;
            r = m != null ? Edges(m, Size, Size) : null;
            cache[image] = r;
            return r;
        }

        // Edge texels: opaque with a transparent (or outside) 4-neighbour, merged into horizontal runs.
        public static List<Run> Edges(bool[] mask, int w, int h)
        {
            List<Run> runs = new List<Run>();
            for (int y = 0; y < h; y++)
            {
                int start = -1;
                for (int x = 0; x <= w; x++)
                {
                    bool e = x < w && IsEdge(mask, w, h, x, y);
                    if (e && start < 0)
                        start = x;
                    else if (!e && start >= 0)
                    {
                        runs.Add(new Run(start, x - 1, y));
                        start = -1;
                    }
                }
            }
            return runs;
        }

        static bool IsEdge(bool[] m, int w, int h, int x, int y)
        {
            if (!m[y * w + x])
                return false;
            return x == 0 || y == 0 || x == w - 1 || y == h - 1
                || !m[y * w + x - 1] || !m[y * w + x + 1] || !m[(y - 1) * w + x] || !m[(y + 1) * w + x];
        }

        // Fills for the runs stretched over dst; each at least MinPx virtual px (~1.7 screen px at 1080p) thick.
        public const float MinPx = 0.75f;
        public static void Draw(UiDrawList list, List<Run> runs, UiRect dst, Color32 c)
        {
            float sx = dst.Width / Size, sy = dst.Height / Size;
            float tw = sx < MinPx ? MinPx : sx, th = sy < MinPx ? MinPx : sy;
            foreach (Run r in runs)
            {
                float x0 = dst.X0 + r.X0 * sx, y0 = dst.Y0 + r.Y * sy;
                float x1 = dst.X0 + r.X1 * sx + tw;
                list.Fill(new UiRect(x0, y0, x1 > x0 + tw ? x1 : x0 + tw, y0 + th), c);
            }
        }

        // A 1 px box outline.
        public static void Box(UiDrawList list, UiRect r, Color32 c)
        {
            list.Fill(new UiRect(r.X0, r.Y0, r.X1, r.Y0 + 1), c);
            list.Fill(new UiRect(r.X0, r.Y1 - 1, r.X1, r.Y1), c);
            list.Fill(new UiRect(r.X0, r.Y0 + 1, r.X0 + 1, r.Y1 - 1), c);
            list.Fill(new UiRect(r.X1 - 1, r.Y0 + 1, r.X1, r.Y1 - 1), c);
        }
    }
}
