// SPDX-License-Identifier: GPL-3.0-or-later
using System;

namespace Soulbringer.Formats.Character
{
    // Per-foot cumulative travel distance of a motion clip: Values[track * FrameCount + frame].
    // Track t follows skeleton point FootPoints[t] (humanoids: 20 = left foot, 19 = right foot), in
    // 0.6 x capture units. Transitions and steering spread their pose corrections over this distance, so a
    // planted foot (no travel) is never corrected and does not slide. See docs/mechanics/animation.md.
    public class MotionDistanceTable
    {
        // The two tracked points of the humanoid index map. was: ai_index_map_init_humanoid (ai 0x10044060)
        public static readonly int[] HumanoidFootPoints = { 20, 19 };
        // Capture-to-table scale of the generated tables. was: constant 0x3f19999a in
        // ai_motion_load_resource_and_distance_table (ai 0x1003eb20)
        public const float GeneratedScale = 0.6f;

        public int TrackCount;
        public int FrameCount;
        public float[] Values;

        public float Get(int track, int frame)
        {
            return Values[track * FrameCount + frame];
        }

        // .rft: int32 track count, int32 frame count, then tracks x frames floats (track-major).
        // was: ai_gated_block_data_constructor (ai 0x10045b90)
        public static MotionDistanceTable ReadRft(byte[] d)
        {
            MotionDistanceTable t = new MotionDistanceTable();
            t.TrackCount = BitConverter.ToInt32(d, 0);
            t.FrameCount = BitConverter.ToInt32(d, 4);
            if (t.TrackCount < 0 || t.FrameCount < 0 || 8 + t.TrackCount * t.FrameCount * 4 != d.Length)
                throw new FormatException("rft: " + t.TrackCount + " x " + t.FrameCount + " does not match size " + d.Length);
            t.Values = new float[t.TrackCount * t.FrameCount];
            for (int i = 0; i < t.Values.Length; i++)
                t.Values[i] = BitConverter.ToSingle(d, 8 + i * 4);
            return t;
        }

        // The table ai.dll builds for .mpb clips (which have no .rft): per frame, scale x |foot delta + root
        // delta|, where the root delta uses channels 0 and 2 only. Negative or NaN steps count as 0.
        // The shipped .rft files were made by the exporter with the same scale, but they also zero the steps
        // of a foot that is planted (small motion); that gate is not in the game code, see the spec.
        // was: ai_trk_distance_table_ctor (ai 0x10045cb0)
        public static MotionDistanceTable FromClip(MotionClip clip, int[] footPoints, float scale)
        {
            MotionDistanceTable t = new MotionDistanceTable();
            t.TrackCount = footPoints.Length;
            t.FrameCount = clip.FrameCount;
            t.Values = new float[t.TrackCount * t.FrameCount];
            for (int k = 0; k < t.TrackCount; k++)
            {
                int p = footPoints[k];
                int o = k * t.FrameCount;
                t.Values[o] = 0;
                for (int j = 1; j < clip.FrameCount; j++)
                {
                    int a = (j * clip.PointCount + p) * 3;
                    int b = ((j - 1) * clip.PointCount + p) * 3;
                    float dx = clip.Points[a] - clip.Points[b];
                    float dy = clip.Points[a + 1] - clip.Points[b + 1];
                    float dz = clip.Points[a + 2] - clip.Points[b + 2];
                    dx = clip.Root[j * 3] - clip.Root[(j - 1) * 3] + dx;
                    dz = clip.Root[j * 3 + 2] - clip.Root[(j - 1) * 3 + 2] + dz;
                    double v = Math.Sqrt((double)dz * dz + (double)dy * dy + (double)dx * dx) * scale;
                    if (!(v >= 0.0))
                        v = 0.0;
                    t.Values[o + j] = (float)(v + t.Values[o + j - 1]);
                }
            }
            return t;
        }
    }
}
