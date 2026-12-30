// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // UUCameraComplete: until the scripted camera reaches its goals.
    public class CameraWait : ScriptWait
    {
        public ScriptCamera Camera;

        public override bool Done(ScriptEngine engine)
        {
            return Camera.Settled();
        }

        public override void FastForward(ScriptEngine engine)
        {
            Camera.Finish();
        }
    }
}
