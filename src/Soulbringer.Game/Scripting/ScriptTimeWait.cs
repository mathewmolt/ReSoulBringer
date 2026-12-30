// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // Waits until the game clock (g_game_time, 1.5 x real seconds) reaches End. `Wait n`: n * 0.0015 game units,
    // i.e. n milliseconds of real time. was: "Wait" in script_handler_character_dialog_door_commands (0x5eb490)
    public class ScriptTimeWait : ScriptWait
    {
        public double End;

        public ScriptTimeWait(double end)
        {
            End = end;
        }

        public override bool Done(ScriptEngine engine)
        {
            return engine.GameTime >= End;
        }

        public override void FastForward(ScriptEngine engine)
        {
            End = engine.GameTime;
        }
    }
}
