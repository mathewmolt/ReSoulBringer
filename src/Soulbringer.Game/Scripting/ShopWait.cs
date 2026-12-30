// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Scripting
{
    // ShopPanel blocks the script until the trade screen closes (the original runs the screen loop inline).
    public class ShopWait : ScriptWait
    {
        public Soulbringer.Play.PlaySession Play;

        public override bool Interactive { get { return true; } }

        public override bool Done(ScriptEngine engine)
        {
            return Play.PendingShop == null && !Play.ShopOpen;
        }
    }
}
