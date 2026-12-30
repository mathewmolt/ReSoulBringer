// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // What a blocking command (Wait, Say, UUSay, UUComplete, UUFade, UUCameraComplete, UUDoorStill ...) waits for.
    // The original pumps whole game frames inside the command (game_run_frame(2)) until the condition holds; the
    // rebuild suspends the vignette instead and asks Done() once per game tick. A skip (cutscene skip key) ends every
    // wait at once, as SKIP_SCRIPT_WAITS (0x355910c) does.
    public abstract class ScriptWait
    {
        public abstract bool Done(ScriptEngine engine);

        // Jumps to the end state the wait is waiting for (the speech key fast-forward, the watchdog). Default: none.
        public virtual void FastForward(ScriptEngine engine) { }

        // A player menu (getchoice, shop, hex map): never fast-forwarded nor ended by the watchdog.
        public virtual bool Interactive { get { return false; } }

        public virtual string Describe() { return GetType().Name; }
    }
}
