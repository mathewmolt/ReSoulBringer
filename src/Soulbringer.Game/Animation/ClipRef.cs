// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Formats.Character;

namespace Soulbringer.Animation
{
    // A resolved clip name of a motion set: the frames (with a `<flip>` already applied) and the foot-travel
    // table (docs/mechanics/animation.md A2.3: track 0 = point 20 left foot, track 1 = point 19 right foot).
    public class ClipRef
    {
        public string Name;              // "norm/walkr", "<flip>norm/walkr" ...
        public MotionClip Clip;
        public MotionDistanceTable Feet;

        public int FrameCount { get { return Clip.FrameCount; } }

        // Root heading channel at a frame (radians, cumulative; positive turns left).
        public float Heading(int frame)
        {
            return Clip.Root[frame * 3 + 1];
        }

        // Foot travel of `track` at a fractional frame (lerp between the integer frames).
        public float FootTravel(int track, float frame)
        {
            int last = Feet.FrameCount - 1;
            if (frame <= 0)
                return Feet.Get(track, 0);
            if (frame >= last)
                return Feet.Get(track, last);
            int f0 = (int)frame;
            float u = frame - f0;
            float a = Feet.Get(track, f0);
            return a + (Feet.Get(track, f0 + 1) - a) * u;
        }

        // The foot track that travels most in this clip: the foot that lands at the clip end.
        public int SwingFoot()
        {
            int last = Feet.FrameCount - 1;
            return Feet.Get(1, last) > Feet.Get(0, last) ? 1 : 0;
        }
    }
}
