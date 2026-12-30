// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Actors
{
    // Movement constants (docs/mechanics/movement.md B3).
    public class MoveParams
    {
        public float WalkSpeed = 273.0f;     // units/s: NORM walk cycle at rate 1 (animation.md A4)
        public float RunSpeed = 552.6f;      // units/s: RUN cycle at rate 1
        // Player setting on top of the original: scales WalkSpeed and RunSpeed (and so the clip rate). 1 = original.
        public float SpeedMultiplier = 1.0f;
        // Player setting "Always run" (the original's options entry 0x6b80fc, default off): Shift then walks.
        public bool AlwaysRun = false;
        // Debug (console --noclip): walk through collision shapes and walls of any height.
        public bool NoClip = false;
        public bool IgnoreActors;            // authored script walks pass through people, but NPCs still collide with the level
        public float AccelTime = 0.3f;       // s from rest to the target speed
        public float StopTime = 0.15f;       // s from full speed to rest
        public float TurnRate = 2.0f * (float)System.Math.PI;   // rad/s
        public float Radius = 32.0f;
        public int StepUp = 64;
    }
}
