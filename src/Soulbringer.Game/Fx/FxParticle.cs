// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Fx
{
    public class FxParticle
    {
        public ParticleDefinition Definition;
        public float X, Y, Height, Vx, Vy, Vz, Age, Size;
        public Soulbringer.Maths.Vec3 Destination;
        public float TrailFraction, OrbitTime, LimitX, LimitY;
        public Soulbringer.Combat.Fighter Owner;
        public int SourcePoint = -1;
        public bool Expired;          // DeferExpiry: aged out this step, removed after its hit test
        public bool SkipFirstUpdate; // original descriptor +0x35 (used by scripted fire)
        // Set for the original's world-space quads (upright 0x52c880 / 0x56c5c0, roof 0x56a5f0): four
        // corners (X, Y = map position, Z = height) in the UV order (u,v) (u+w,v) (u+w,v+h) (u,v+h).
        // The renderer draws them instead of a camera-facing billboard.
        public Soulbringer.Maths.Vec3[] Corners;

        public float Countdown;       // a per-particle timer (FX_LockDoor's +0x48)

        // The scripted effects' extra state (ScriptFxParticles.cs, ScriptFxCreatures.cs).
        public float Ax, Ay, Az;      // +0x18 / +0x1c / +0x20 acceleration of its own (added to the definition's Gravity)
        public int Variant;           // spirit element, frame-set index, beehive chain index ...
        public float Heading;         // a ground creature's heading (+0x18 once landed)
        public float State;           // a creature's state (+0x1c / +0x48 flag)
        public float HomeX, HomeY, HomeZ; // +0x24 / +0x28 / +0x2c: target, home or the box's far corner
        public float Half;            // +0x2c as a float: a wander box's half size
        public float FramePos, FrameStep; // +0x38 / +0x3c driven by the owner (ParticleDefinition.ManualFrame)

        public int Frame()
        {
            if (Definition.ManualFrame)
                return (int)FramePos;
            if (Definition.PingPong && Definition.Frames > 1)
            {
                int last = Definition.Frames - 1;
                float t = (Age * Definition.FrameRate) % (2 * last);
                return (int)(t <= last ? t : 2 * last - t);
            }
            int frame = (int)(Age * Definition.FrameRate);
            return Definition.Loop ? frame % Definition.Frames : System.Math.Min(Definition.Frames - 1, frame);
        }
    }
}
