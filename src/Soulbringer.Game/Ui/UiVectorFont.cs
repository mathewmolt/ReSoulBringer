// SPDX-License-Identifier: GPL-3.0-or-later
namespace Soulbringer.Ui
{
    // Metrics of the TrueType UI font (Cinzel), in virtual px for a size in virtual px. The platform implements it
    // with the real rasterizer; layout code (fitting names into cells) measures through it.
    public interface IUiVectorFont
    {
        float Measure(string text, float size);
    }

    // Used without a platform (tests): Cinzel's capitals average about 0.72 em wide.
    public class ApproxVectorFont : IUiVectorFont
    {
        public float Measure(string text, float size)
        {
            return text == null ? 0 : text.Length * size * 0.72f;
        }
    }
}
