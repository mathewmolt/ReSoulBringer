// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;

namespace Soulbringer.Formats.Character
{
    // A motion-capture clip of mcap/<type>/<set>/: per frame, the positions of the skeleton's capture
    // points (x forward, y up, z sideways; capture units) plus a root track. Two storage forms:
    //   <name>.cc0 (+ .rft distance table): keyframed linear tracks
    //   <name>.mpb + <name>.trk: raw frames (memory-mapped by ai.dll)
    // was: ai_motion_load_resource_and_distance_table (ai 0x1003eb20), ai_load_capture_by_name (ai 0x100391b0)
    public class MotionClip
    {
        public int FrameCount;
        public int PointCount;
        public float[] Points;   // [frame][point][xyz]
        public float[] Root;     // [frame][fwd, heading rad, side]: cc0 track 0 / trk columns 1..3 (docs/mechanics/animation.md)

        // Left/right point mirror map of the humanoid skeletons (male, female, girl).
        // was: ai_index_map_init_humanoid (ai 0x10044060)
        public static readonly int[] HumanoidMirror = {
            0, 1, 2, 3, 4, 6, 5, 8, 7, 10, 9, 14, 13, 12, 11, 16, 15, 18, 17,
            20, 19, 22, 21, 24, 23, 26, 25, 28, 27, 32, 33, 34, 29, 30, 31
        };

        // The clip yawed by `yaw` radians (positive left, as the heading): every point and the root step (channels
        // 0 forward and 2 side) turn about the vertical; the heading channel is unchanged. Points are (forward, height,
        // side). was: ai_rotated_offset_get_component (ai 0x10049820): fwd' = side sin y + fwd cos y,
        // side' = side cos y - fwd sin y.
        public static MotionClip Yaw(MotionClip src, float yaw)
        {
            MotionClip m = new MotionClip();
            m.FrameCount = src.FrameCount;
            m.PointCount = src.PointCount;
            m.Points = (float[])src.Points.Clone();
            m.Root = (float[])src.Root.Clone();
            float sn = (float)Math.Sin(yaw), cs = (float)Math.Cos(yaw);
            for (int o = 0; o + 2 < m.Points.Length; o += 3)
            {
                float f = src.Points[o], sd = src.Points[o + 2];
                m.Points[o] = sd * sn + f * cs;
                m.Points[o + 2] = sd * cs - f * sn;
            }
            for (int o = 0; o + 2 < m.Root.Length; o += 3)
            {
                float f = src.Root[o], sd = src.Root[o + 2];
                m.Root[o] = sd * sn + f * cs;
                m.Root[o + 2] = sd * cs - f * sn;
            }
            return m;
        }

        // The `<flip>` tag of Derive.txt: point i takes the data of mirror[i] with z negated; the root's
        // heading (channel 1) and sideways (channel 2) channels are negated. Forward (channel 0) stays.
        // was: ai_obj_call_indexed_then_negate_z (ai 0x10040450), ai_child_query_negate_if_flag (ai 0x10040420)
        public static MotionClip Flip(MotionClip src, int[] mirror)
        {
            MotionClip m = new MotionClip();
            m.FrameCount = src.FrameCount;
            m.PointCount = src.PointCount;
            m.Points = new float[src.Points.Length];
            m.Root = new float[src.Root.Length];
            for (int f = 0; f < src.FrameCount; f++)
            {
                for (int i = 0; i < src.PointCount; i++)
                {
                    int to = (f * src.PointCount + i) * 3;
                    int from = (f * src.PointCount + mirror[i]) * 3;
                    m.Points[to] = src.Points[from];
                    m.Points[to + 1] = src.Points[from + 1];
                    m.Points[to + 2] = -src.Points[from + 2];
                }
                m.Root[f * 3] = src.Root[f * 3];
                m.Root[f * 3 + 1] = -src.Root[f * 3 + 1];
                m.Root[f * 3 + 2] = -src.Root[f * 3 + 2];
            }
            return m;
        }

        // <stafffix>, ai:0x10049770; constants at ai:0x1007ead0/4.
        // Rebase the authored staff markers before the actor's weapon-length wrapper.
        public static MotionClip StaffFix(MotionClip src)
        {
            MotionClip m = new MotionClip();
            m.FrameCount = src.FrameCount;
            m.PointCount = src.PointCount;
            m.Points = (float[])src.Points.Clone();
            m.Root = (float[])src.Root.Clone();
            for (int f = 0; f < m.FrameCount; f++)
            {
                int a = (f * m.PointCount + 29) * 3;
                int b = (f * m.PointCount + 30) * 3;
                for (int k = 0; k < 3; k++)
                {
                    float d = src.Points[a + k] - src.Points[b + k];
                    m.Points[a + k] = src.Points[b + k] + 2.179999828338623f * d;
                    m.Points[b + k] = src.Points[b + k] + 1.1799999475479126f * d;
                }
            }
            return m;
        }

        public void GetPoint(int frame, int point, float[] out3)
        {
            int o = (frame * PointCount + point) * 3;
            out3[0] = Points[o];
            out3[1] = Points[o + 1];
            out3[2] = Points[o + 2];
        }

        // .cc0: int32 frame count, then (points + 1) tracks (track 0 = root, track i = point i - 1), each:
        // uint32 n, n x int16 frame steps between keys (sum = frames - 1), (n + 1) x 3 float keys.
        // Frames between keys are linear (ai_paired_array_find_linear_run_length built them that way).
        // was: ai_paired_array_data_constructor (ai 0x10044d70)
        public static MotionClip ReadCc0(byte[] d, int pointCount)
        {
            MotionClip m = new MotionClip();
            int at = 0;
            m.FrameCount = BitConverter.ToInt32(d, at);
            at += 4;
            m.PointCount = pointCount;
            m.Points = new float[m.FrameCount * pointCount * 3];
            m.Root = new float[m.FrameCount * 3];
            for (int track = 0; track <= pointCount; track++)
            {
                int n = BitConverter.ToInt32(d, at);
                at += 4;
                int[] keyFrame = new int[n + 1];
                for (int k = 0; k < n; k++)
                {
                    keyFrame[k + 1] = keyFrame[k] + BitConverter.ToInt16(d, at);
                    at += 2;
                }
                float[] keys = new float[(n + 1) * 3];
                for (int k = 0; k < keys.Length; k++)
                {
                    keys[k] = BitConverter.ToSingle(d, at);
                    at += 4;
                }
                if (keyFrame[n] != m.FrameCount - 1)
                    throw new FormatException("cc0: track " + track + " covers " + (keyFrame[n] + 1) + " of " + m.FrameCount + " frames");
                int seg = 0;
                for (int f = 0; f < m.FrameCount; f++)
                {
                    while (seg < n - 1 && f > keyFrame[seg + 1])
                        seg++;
                    float t = 0;
                    int span = n == 0 ? 0 : keyFrame[seg + 1] - keyFrame[seg];
                    if (span > 0)
                        t = (float)(f - keyFrame[seg]) / span;
                    for (int c = 0; c < 3; c++)
                    {
                        float a = keys[seg * 3 + c];
                        float b = n == 0 ? a : keys[(seg + 1) * 3 + c];
                        float v = a + (b - a) * t;
                        if (track == 0)
                            m.Root[f * 3 + c] = v;
                        else
                            m.Points[(f * pointCount + track - 1) * 3 + c] = v;
                    }
                }
            }
            if (at != d.Length)
                throw new FormatException("cc0: " + (d.Length - at) + " trailing bytes");
            return m;
        }

        // .mpb: frames of (float point count, count x 3 floats). .trk: per frame 4 floats
        // (1.0, forward distance, unknown, unknown). was: ai_construct_mapped_mpb_trk_resource (ai 0x10044380)
        public static MotionClip ReadMpb(byte[] mpb, byte[] trk)
        {
            MotionClip m = new MotionClip();
            m.PointCount = (int)BitConverter.ToSingle(mpb, 0);
            int frameSize = 4 + m.PointCount * 12;
            if (m.PointCount <= 0 || mpb.Length % frameSize != 0)
                throw new FormatException("mpb: size " + mpb.Length + " is not a whole number of frames");
            m.FrameCount = mpb.Length / frameSize;
            m.Points = new float[m.FrameCount * m.PointCount * 3];
            m.Root = new float[m.FrameCount * 3];
            for (int f = 0; f < m.FrameCount; f++)
            {
                for (int i = 0; i < m.PointCount * 3; i++)
                    m.Points[f * m.PointCount * 3 + i] = BitConverter.ToSingle(mpb, f * frameSize + 4 + i * 4);
                if (trk != null && (f + 1) * 16 <= trk.Length)
                {
                    for (int c = 0; c < 3; c++)
                        m.Root[f * 3 + c] = BitConverter.ToSingle(trk, f * 16 + 4 + c * 4);
                }
            }
            return m;
        }
    }
}
