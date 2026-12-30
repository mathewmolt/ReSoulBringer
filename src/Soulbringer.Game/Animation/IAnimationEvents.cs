// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Animation
{
    // Callbacks of an AnimationPlayer (docs/mechanics/animation.md A9). ClipEnded may call Play to chain the
    // next clip; the leftover time then carries into it.
    public interface IAnimationEvents
    {
        // One per walk-type clip, at its end: `foot` is the foot track that just landed (0 = point 20 left,
        // 1 = point 19 right). was: fx_footstep_print_and_sound_if_near_camera (0x5335d0)
        void Footstep(AnimationPlayer player, int foot);
        void ClipEnded(AnimationPlayer player);
    }
}
