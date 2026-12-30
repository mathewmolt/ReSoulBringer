// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Formats.Items;
using Soulbringer.Magic;
using Soulbringer.Progress;
using Soulbringer.World;

namespace Soulbringer.Ui
{
    // The Seculorum, the turning wheel of the five elements in the middle of the character screen
    // (docs/mechanics/seculorum.md). A wedge's width is the hero's share of its element; its length depends on the
    // number of spells the hero's Magic is enough for.
    // was: ui_run_character_screen (0x42cb10), ui_draw_five_sector_wheel (0x42f0a0),
    // ui_compass_draw_angle_wedge (0x63895c), ui_compass_draw_segment_poly (0x6393bc).
    public class SeculorumWheel
    {
        public const string KnownFlag = "f_SECULORUM";
        // The wedges clockwise from the top: the GameObj floats +0x7c..+0x8c, which is also the order of the art sec0..sec4.
        public static readonly int[] Order = { SpellRules.Fire, SpellRules.Spirit, SpellRules.Air, SpellRules.Earth, SpellRules.Water };
        public static readonly string[] Art = { "seculorum/fire", "seculorum/spirit", "seculorum/air", "seculorum/earth", "seculorum/water" };
        public const string RimArt = "seculorum/rim", PartsArt = "seculorum/parts";

        public const float CentreX = 385, CentreY = 224;      // 768x512 art space
        const float WedgeLeft = 322, WedgeTop = 164;          // the wedge texture's 128x128 square
        const int Middle = 63, Edge = 127, FrameSize = 128;
        const float RimScale = 1.05f;
        const float MinLength = 0.5f, MaxLength = 1.25f;
        const int FirstSpell = 0x100, LastSpell = 0x149, MaxLevel = 0x7f;
        // The original turns one degree every fourth drawn frame: 15 degrees a second at its 60 frames.
        const float TurnSeconds = 4 / 60.0f;
        const float FrameSeconds = 1 / 6.0f;                  // the art's four animation frames, six a second
        const double Radian = 0.01745327777777778, MarkerRadian = 0.017451443333333334;

        // Per start side (top, bottom, left, right): the end side that stops the walk round the square, and the corners.
        static readonly int[][] EndOrder = { new[] { 0, 2, 1, 3 }, new[] { 1, 3, 0, 2 }, new[] { 2, 1, 3, 0 }, new[] { 3, 0, 2, 1 } };
        static readonly int[][] Corners = { new[] { 0, 2, 3, 1 }, new[] { 3, 1, 0, 2 }, new[] { 2, 3, 1, 0 }, new[] { 1, 0, 2, 3 } };

        public readonly int[] Angles = new int[5];            // where each wedge starts, degrees clockwise from the top
        public readonly float[] Lengths = { 1, 1, 1, 1, 1 };
        public int Frame;
        float turnTime, frameTime;

        public SeculorumWheel(WorldState world, ActionsDat actions)
        {
            for (int i = 1; i < 5; i++)
                Angles[i] = (int)(360.0 * world.ElementShares[Order[i - 1]] + Angles[i - 1]);
            if (actions == null)
                return;
            // The original fills the lengths in spell mask order (air, earth, spirit, water, fire) and uses them in
            // wedge order, so the fire wedge has the length of the air spells and so on. Kept.
            for (int i = 0; i < 5; i++)
                Lengths[i] = Length(actions, i, world.Player.Stats.Base[HeroStats.Magic]);
        }

        // The part of the spells with this element that need no more than `magic`, within 0.5 .. 1.25.
        // was: combat_calc_unlocked_move_counts (0x68f320)
        public static float Length(ActionsDat actions, int element, int magic)
        {
            int known = 0, total = 0;
            foreach (ActionDef a in actions.All)
            {
                if (a.Id < FirstSpell || a.Id > LastSpell || (a.Flags & (1u << element)) == 0 || a.Word20 > MaxLevel)
                    continue;
                total++;
                if (a.Word20 <= magic)
                    known++;
            }
            if (total == 0)
                return MinLength;
            return Math.Max(MinLength, Math.Min(MaxLength, (float)known / total));
        }

        public void Update(float seconds)
        {
            turnTime += seconds;
            while (turnTime >= TurnSeconds)
            {
                turnTime -= TurnSeconds;
                for (int i = 0; i < 5; i++)
                {
                    if (++Angles[i] == 360)
                        Angles[i] = 0;
                }
            }
            frameTime += seconds;
            while (frameTime >= FrameSeconds)
            {
                frameTime -= FrameSeconds;
                Frame = (Frame + 1) % 4;
            }
        }

        public void Build(UiDrawList list)
        {
            for (int i = 0; i < 5; i++)
            {
                List<int> outline = Outline(Angles[i], Angles[(i + 1) % 5]);
                Wedge(list, Art[i], outline, Lengths[i], 1, Frame % 2 * FrameSize, Frame / 2 * FrameSize);
                Wedge(list, RimArt, outline, Lengths[i] * RimScale, 2, 0, 0);
            }
            for (int i = 0; i < 5; i++)
                Marker(list, Angles[i], Math.Max(Lengths[(i + 4) % 5], Lengths[i]));
            Quad(list, 2, 195, 30, 30, new float[] { -14, -14, 14, -14, 14, 14, -14, 14 });
        }

        // The wedge as x, y pairs in the 128x128 texture square: the middle, the start on the square's edge, the
        // corners between, the end.
        public static List<int> Outline(int start, int end)
        {
            int sx = EdgeX(start), sy = EdgeY(start), ex = EdgeX(end), ey = EdgeY(end);
            List<int> p = new List<int> { Middle, Middle, sx, sy };
            int span = end - start;
            if (span < 0)
                span += 360;
            int from = Side(sx, sy), to = Side(ex, ey);
            if (span > 45 && (from != to || span > 90))
            {
                int stop = Array.IndexOf(EndOrder[from], to);
                for (int j = 3; j >= stop; j--)
                {
                    int corner = Corners[from][j];
                    p.Add((corner & 1) != 0 ? Edge : 0);
                    p.Add((corner & 2) != 0 ? Edge : 0);
                }
            }
            p.Add(ex);
            p.Add(ey);
            return p;
        }

        static int Side(int x, int y)
        {
            if (y == 0)
                return 0;
            if (x == Edge)
                return 3;
            if (y == Edge)
                return 1;
            return x == 0 ? 2 : 3;
        }

        // was: gfx_angle_to_tan_ramp_value (0x63ae04)
        static int EdgeX(int angle)
        {
            if (angle == 90)
                return Edge;
            if (angle == 270 || angle >= 360)
                return 0;
            if (angle < 90)
                return Clamp(Middle + Math.Tan(angle * Radian) * Middle);
            if (angle <= 180)
                return Clamp(Middle + Math.Tan((180 - angle) * Radian) * Middle);
            if (angle < 270)
                return Clamp(Middle - Math.Tan((angle - 180) * Radian) * Middle);
            return Clamp(Middle - Math.Tan((360 - angle) * Radian) * Middle);
        }

        // was: misc_angle_deg_to_square_edge_offset (0x63ac94)
        static int EdgeY(int angle)
        {
            if (angle == 90 || angle == 270)
                return Middle;
            if (angle <= 0 || angle >= 360)
                return 0;
            if (angle < 90)
                return Clamp(Middle - Middle / Math.Tan(angle * Radian));
            if (angle <= 180)
                return Clamp(Middle + Math.Tan((angle - 90) * Radian) * Middle);
            if (angle < 270)
                return Clamp(Middle + Middle / Math.Tan((angle - 180) * Radian));
            return Clamp(Middle - Math.Tan((angle - 270) * Radian) * Middle);
        }

        static int Clamp(double v)
        {
            return (int)Math.Max(0, Math.Min(Edge, v));
        }

        // The outline pulled towards the middle by `length`; texels = outline * uvScale + the frame's corner.
        static void Wedge(UiDrawList list, string image, List<int> outline, float length, int uvScale, int u, int v)
        {
            UiVertex[] fan = new UiVertex[outline.Count / 2];
            for (int i = 0; i < fan.Length; i++)
            {
                int x = outline[i * 2], y = outline[i * 2 + 1];
                fan[i] = Point(WedgeLeft + Middle + (x - Middle) * length, WedgeTop + Middle + (y - Middle) * length,
                    x * uvScale + u, y * uvScale + v);
            }
            list.Polygon(image, fan);
        }

        // The bar between two wedges and the pointer at its end.
        static void Marker(UiDrawList list, int angle, float length)
        {
            float s = (float)Math.Sin(angle * MarkerRadian), c = (float)Math.Cos(angle * MarkerRadian);
            float r = length * 64;
            Quad(list, 0, 128, 64, 10, Strip(s, c, 0, r, 4));
            Quad(list, 64, 128, 48, 32, Strip(s, c, r - 8, r + 40, 16));
        }

        // A strip outwards from the middle, between the distances r0 and r1, as four x, y pairs.
        static float[] Strip(float s, float c, float r0, float r1, float half)
        {
            return new float[] {
                s * r0 - c * half, -c * r0 - s * half, s * r1 - c * half, -c * r1 - s * half,
                s * r1 + c * half, -c * r1 + s * half, s * r0 + c * half, -c * r0 + s * half };
        }

        static void Quad(UiDrawList list, int u, int v, int w, int h, float[] xy)
        {
            list.Polygon(PartsArt, new UiVertex[] {
                Point(CentreX + xy[0], CentreY + xy[1], u, v), Point(CentreX + xy[2], CentreY + xy[3], u + w, v),
                Point(CentreX + xy[4], CentreY + xy[5], u + w, v + h), Point(CentreX + xy[6], CentreY + xy[7], u, v + h) });
        }

        static UiVertex Point(float x, float y, float u, float v)
        {
            return new UiVertex { X = x * UiRect.ArtScaleX, Y = y * UiRect.ArtScaleY, U = u, V = v };
        }
    }
}
