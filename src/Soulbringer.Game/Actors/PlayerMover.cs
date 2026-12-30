// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Soulbringer.Physics;
using Soulbringer.World;

namespace Soulbringer.Actors
{
    // The hero's WASD movement (docs/mechanics/movement.md B3), one call per fixed 60 Hz tick. Position in world
    // units (x east, y south, z up); Heading in radians with forward = (sin h, cos h) (h 0 = facing south,
    // positive turns left), the convention of the clips' root motion (animation.md A4).
    // was: misc_update_mouse_move_command (0x556e60) -- replaced (click-to-walk)
    public class PlayerMover
    {
        public float X, Y, Z;
        public float Heading;
        public float Speed;
        public bool Blocked;                // last tick's step was rejected by a wall (MoveBy) or another character (PlaySession.SeparateActors); cleared by Tick
        public MoveState State = MoveState.Idle;
        public bool Running;
        public MoveParams Params = new MoveParams();

        // World direction of the wish (camera.md B3): rotate((x, y), yaw) = (x cos yaw + y sin yaw, -x sin yaw + y cos yaw)
        // with wish = (right - left, back - forward).
        public static void WishDirection(MoveInput input, float cameraYaw, out float wx, out float wy)
        {
            float x = input.Right;
            float y = -input.Forward;
            float c = (float)Math.Cos(cameraYaw);
            float s = (float)Math.Sin(cameraYaw);
            wx = x * c + y * s;
            wy = -x * s + y * c;
            float l = (float)Math.Sqrt(wx * wx + wy * wy);
            if (l > 0)
            {
                wx /= l;
                wy /= l;
            }
        }

        // Heading that faces world direction (dx, dy).
        public static float HeadingOf(float dx, float dy)
        {
            return (float)Math.Atan2(dx, dy);
        }

        public static float AngleDiff(float to, float from)
        {
            float d = (to - from) % (float)(2 * Math.PI);
            if (d > Math.PI) d -= (float)(2 * Math.PI);
            if (d < -Math.PI) d += (float)(2 * Math.PI);
            return d;
        }

        public void Tick(float dt, MoveInput input, float cameraYaw, CollisionWorld world, IGroundHeight ground)
        {
            movementWorld = world;
            movementGround = ground;
            // A new step: the block of the previous one has been read by its go-to (GroundClick, ScriptActor) before
            // this tick; walls (MoveBy) and bodies (PlaySession.SeparateActors) set it again for this step.
            Blocked = false;
            float wx, wy;
            WishDirection(input, cameraYaw, out wx, out wy);
            bool wants = wx != 0 || wy != 0;
            bool run = input.Run != Params.AlwaysRun;
            Running = run;
            float target = wants ? (run ? Params.RunSpeed : Params.WalkSpeed) * Params.SpeedMultiplier : 0;
            if (wants)
            {
                float error = AngleDiff(HeadingOf(wx, wy), Heading);
                float turn = Params.TurnRate * dt;
                if (Math.Abs(error) <= turn)
                    Heading += error;
                else
                    Heading += Math.Sign(error) * turn;
                float remaining = Math.Abs(AngleDiff(HeadingOf(wx, wy), Heading));
                if (remaining > Math.PI / 2)
                    Speed = 0;
                else
                    Speed = Math.Min(target, Speed + target * dt / Params.AccelTime);
                Speed = Math.Min(Speed, target * Math.Max(0.0f, (float)Math.Cos(remaining)));
                // A goal at distance d and heading error e drifts round the hero at Speed * sin(e) / d rad/s; capping
                // that at half the turn rate means the heading always closes on the goal, so it is reached instead of
                // circled (the original picks turn-in-place or walk clips by angle and distance, ai 0x10026080, and
                // never orbits). Keyboard input has no goal and is unaffected.
                if (input.GoalDistance > 0)
                {
                    float sin = Math.Abs((float)Math.Sin(remaining));
                    if (sin > 1e-4f)
                        Speed = Math.Min(Speed, 0.5f * Params.TurnRate * input.GoalDistance / sin);
                }
                State = Speed <= 0 ? MoveState.TurnInPlace : (run ? MoveState.Run : MoveState.Walk);
            }
            else
            {
                float max = (Running ? Params.RunSpeed : Params.WalkSpeed) * Params.SpeedMultiplier;
                Speed = Math.Max(0, Speed - max * dt / Params.StopTime);
                if (Speed == 0)
                    State = MoveState.Idle;
            }
            Heading = Animation.AnimationPlayer.NormalizeAngle(Heading);
            if (Speed > 0)
            {
                float mx = (float)Math.Sin(Heading) * Speed * dt;
                float my = (float)Math.Cos(Heading) * Speed * dt;
                MoveBy(mx, my, world, ground, input.RejectCollision);
            }
            if (ground != null)
                Z = ground.GroundHeight(X, Y);
        }

        CollisionWorld movementWorld;
        IGroundHeight movementGround;

        // Root motion uses the same environment as locomotion, including on idle/action ticks.
        public void MoveBy(float mx, float my)
        {
            MoveBy(mx, my, movementWorld, movementGround);
        }

        // was: ai_update_entity_movement (0x1001a4b0): all body displacements go through collision.
        // StepUp is an optional restriction; live heroes and NPCs use no height cap (movement.md B2).
        public void MoveBy(float mx, float my, CollisionWorld world, IGroundHeight ground, bool rejectCollision = false)
        {
            float originalX = X, originalY = Y;
            float length = (float)Math.Sqrt(mx * mx + my * my);
            // Ground lookup truncates to integer coordinates; sample at world-unit spacing even for thin strips.
            int steps = Math.Max(1, (int)Math.Ceiling(length));
            mx /= steps;
            my /= steps;
            for (int i = 0; i < steps; i++)
            {
                // A sub-step below float resolution at these coordinates rounds back to the same position: that is
                // no movement, not a collision (a go-to starting at a near-right heading error was cancelled as
                // blocked on open ground). Only a real collision or wall marks Blocked.
                if (X + mx == X && Y + my == Y)
                    continue;
                float nx = X, ny = Y;
                if (world != null && !Params.NoClip)
                {
                    if (rejectCollision)
                    {
                        float hit, normalX, normalY;
                        if (!world.Sweep(X, Y, Params.Radius, mx, my, out hit, out normalX, out normalY)
                            && PathPlanner.Clear(world, X, Y, X + mx, Y + my, Params.Radius))
                        { nx += mx; ny += my; }
                        else
                        { Blocked = true; Speed = 0; }
                    }
                    else
                        world.MoveAndSlide(ref nx, ref ny, Params.Radius, mx, my);
                }
                else
                {
                    nx += mx;
                    ny += my;
                }
                if (ground != null && !Params.NoClip && ground.GroundHeight(nx, ny) - ground.GroundHeight(X, Y) > Params.StepUp)
                {
                    // A higher feature top is a wall: try each axis alone (slide along it).
                    if (rejectCollision)
                    {
                        nx = X; ny = Y; Blocked = true; Speed = 0;
                    }
                    else if (CanStepTo(nx, Y, world, ground))
                        ny = Y;
                    else if (CanStepTo(X, ny, world, ground))
                        nx = X;
                    else
                    {
                        nx = X;
                        ny = Y;
                    }
                }
                if ((mx != 0 || my != 0) && nx == X && ny == Y)
                {
                    Blocked = true;
                    if (rejectCollision)
                    {
                        // Click/script go-to inputs reject the complete displacement, including earlier samples.
                        X = originalX;
                        Y = originalY;
                        Speed = 0;
                        if (ground != null) Z = ground.GroundHeight(X, Y);
                        return;
                    }
                }
                X = nx;
                Y = ny;
            }
            if (ground != null)
                Z = ground.GroundHeight(X, Y);
        }

        bool CanStepTo(float x, float y, CollisionWorld world, IGroundHeight ground)
        {
            if (ground.GroundHeight(x, y) - ground.GroundHeight(X, Y) > Params.StepUp)
                return false;
            if (world == null)
                return true;
            float hit, normalX, normalY;
            return !world.Sweep(X, Y, Params.Radius, x - X, y - Y, out hit, out normalX, out normalY)
                && PathPlanner.Clear(world, X, Y, x, y, Params.Radius);
        }
    }
}
