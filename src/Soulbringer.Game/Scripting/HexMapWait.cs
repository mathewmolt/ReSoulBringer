// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // DoHexStone blocks the script until the travel map closes (the original runs screen 6 inline).
    public class HexMapWait : ScriptWait
    {
        public Soulbringer.Play.PlaySession Play;

        public override bool Interactive { get { return true; } }

        public override bool Done(ScriptEngine engine)
        {
            return Play.PendingHexStone == null && !Play.HexMapOpen;
        }
    }
}
