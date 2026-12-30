// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Combat;
namespace Soulbringer.Platform.MonoGame
{
    public class MagicRenderer : System.IDisposable
    {
        public Soulbringer.Atmosphere.DistanceFade Fade;
        SpiderRenderer spiders;
        SpellRenderer spells;
        public MagicRenderer(GraphicsDevice device)
        {
            spiders = new SpiderRenderer(device);
            spells = new SpellRenderer(device);
        }
        public void Draw(CombatSystem combat, Matrix view, Matrix projection)
        {
            spiders.Draw(combat, view, projection);
            spells.Fade = Fade;
            spells.Draw(combat, view, projection);
        }
        public void Dispose() { spiders.Dispose(); spells.Dispose(); }
    }
}
