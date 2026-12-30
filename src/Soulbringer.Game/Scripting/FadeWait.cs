// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // UUFade: until the screen fade reaches its target.
    public class FadeWait : ScriptWait
    {
        public ScriptWorld World;

        public override bool Done(ScriptEngine engine)
        {
            return World.FadeTicksLeft <= 0;
        }

        public override void FastForward(ScriptEngine engine)
        {
            World.FinishFade();
        }
    }
}
