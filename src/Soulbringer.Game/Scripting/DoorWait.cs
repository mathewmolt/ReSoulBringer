// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Interaction;

namespace Soulbringer.Scripting
{
    // UUDoorStill door: until the door stops moving.
    public class DoorWait : ScriptWait
    {
        public Door Door;

        public override bool Done(ScriptEngine engine)
        {
            return !Door.IsMoving();
        }

        public override void FastForward(ScriptEngine engine)
        {
            for (int i = 0; i < 1000 && Door.IsMoving(); i++)
                Door.Update(10);
        }
    }
}
