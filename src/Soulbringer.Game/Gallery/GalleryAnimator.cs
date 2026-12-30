// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Animation;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.IO;
using Soulbringer.Maths;

namespace Soulbringer.Gallery
{
    // Plays one motion clip in a loop for the gallery. Humanoid skeletons (35 points) go through the game's
    // AnimationPlayer (fractional-frame sampling, the clip file as listed); other skeletons (spider,
    // dove ...) step the raw clip frames at the same 120 frames per second.
    // Points come back in the clip's frame (x forward, y up, z right), the y-up space CharacterPoser uses.
    public class GalleryAnimator
    {
        public string ClipName;
        public bool Paused;
        AnimationPlayer player;
        MotionClip raw;
        float rawTime;
        int pointCount;
        float[] pose;

        public GalleryAnimator(IFileSystem fs, string type, LimbSkeleton skeleton, string clip)
        {
            ClipName = clip;
            pointCount = skeleton.PointCount;
            int slash = clip.IndexOf('/');
            string set = clip.Substring(0, slash);
            string name = clip.Substring(slash + 1);
            string path = "mcap/" + type + "/" + set + "/" + name;
            if (string.Equals(type, "spider", StringComparison.OrdinalIgnoreCase))
                raw = new MotionLibrary(fs, type).Resolve(set, name, false).Clip;
            else if (fs.Exists(path + ".mpb"))
                raw = MotionClip.ReadMpb(fs.ReadAllBytes(path + ".mpb"), fs.Exists(path + ".trk") ? fs.ReadAllBytes(path + ".trk") : null);
            else
                raw = MotionClip.ReadCc0(fs.ReadAllBytes(path + ".cc0"), pointCount);
            if (pointCount == MotionLibrary.HumanoidPoints && raw.PointCount == MotionLibrary.HumanoidPoints)
            {
                // The file itself (not its Derive.txt name): the gallery shows what is on disk.
                ClipRef r = new ClipRef();
                r.Name = clip;
                r.Clip = raw;
                if (fs.Exists(path + ".rft"))
                    r.Feet = MotionDistanceTable.ReadRft(fs.ReadAllBytes(path + ".rft"));
                if (r.Feet == null || r.Feet.FrameCount != raw.FrameCount)
                    r.Feet = MotionDistanceTable.FromClip(raw, MotionDistanceTable.HumanoidFootPoints, MotionDistanceTable.GeneratedScale);
                player = new AnimationPlayer();
                player.Play(r, 0);
                pose = new float[MotionLibrary.HumanoidPoints * 3];
                raw = null;
            }
            else
            {
                pose = new float[3];
            }
        }

        public int FrameCount()
        {
            return player != null ? player.Current.FrameCount : raw.FrameCount;
        }

        public float Frame()
        {
            return player != null ? player.Time : rawTime;
        }

        // Moves the playhead by dt seconds (when not paused), looping at the clip end.
        public void Advance(float dt)
        {
            if (Paused)
                return;
            Step(dt * AnimationPlayer.FramesPerSecond);
        }

        // Moves the playhead by a number of frames (may be negative), wrapping around.
        public void Step(float frames)
        {
            float last = Math.Max(1, FrameCount() - 1);
            float t = Frame() + frames;
            while (t >= last)
                t -= last;
            while (t < 0)
                t += last;
            if (player != null)
            {
                player.Time = t;
                player.Ended = false;
            }
            else
            {
                rawTime = t;
            }
        }

        public Vec3[] Points()
        {
            if (player != null)
            {
                player.SamplePose(pose);
                Vec3[] p = new Vec3[MotionLibrary.HumanoidPoints];
                for (int i = 0; i < p.Length; i++)
                    p[i] = new Vec3(pose[i * 3], pose[i * 3 + 1], pose[i * 3 + 2]);
                return p;
            }
            Vec3[] r = new Vec3[raw.PointCount];
            int frame = Math.Min((int)rawTime, raw.FrameCount - 1);
            for (int i = 0; i < r.Length; i++)
            {
                raw.GetPoint(frame, i, pose);
                r[i] = new Vec3(pose[0], pose[1], pose[2]);
            }
            return r;
        }
    }
}
