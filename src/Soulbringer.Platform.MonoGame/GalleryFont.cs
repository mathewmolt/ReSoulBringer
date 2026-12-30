// SPDX-License-Identifier: GPL-3.0-or-later
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Soulbringer.Platform.MonoGame
{
    // A tiny built-in 5x7 bitmap font (ASCII 32..126) for the gallery's labels: no content pipeline needed.
    // Glyphs are 5 column bytes each, bit 0 at the top; the texture holds them in 6x8 cells.
    public class GalleryFont
    {
        public const int CellWidth = 6;
        public const int CellHeight = 8;

        static readonly string Glyphs =
            "0000000000" + "00005f0000" + "0007000700" + "147f147f14" + "242a7f2a12" + "2313086462" + "3649552250" + "0005030000" +
            "001c224100" + "0041221c00" + "082a1c2a08" + "08083e0808" + "0050300000" + "0808080808" + "0060600000" + "2010080402" +
            "3e5149453e" + "00427f4000" + "4261514946" + "2141454b31" + "1814127f10" + "2745454539" + "3c4a494930" + "0171090503" +
            "3649494936" + "064949291e" + "0036360000" + "0056360000" + "0008142241" + "1414141414" + "4122140800" + "0201510906" +
            "324979413e" + "7e1111117e" + "7f49494936" + "3e41414122" + "7f4141221c" + "7f49494941" + "7f09090101" + "3e41415132" +
            "7f0808087f" + "00417f4100" + "2040413f01" + "7f08142241" + "7f40404040" + "7f0204027f" + "7f0408107f" + "3e4141413e" +
            "7f09090906" + "3e4151215e" + "7f09192946" + "4649494931" + "01017f0101" + "3f4040403f" + "1f2040201f" + "7f2018207f" +
            "6314081463" + "0304780403" + "6151494543" + "00007f4141" + "0204081020" + "41417f0000" + "0402010204" + "4040404040" +
            "0001020400" + "2054545478" + "7f48444438" + "3844444420" + "384444487f" + "3854545418" + "087e090102" + "081454543c" +
            "7f08040478" + "00447d4000" + "2040443d00" + "007f102844" + "00417f4000" + "7c04180478" + "7c08040478" + "3844444438" +
            "7c14141408" + "081414187c" + "7c08040408" + "4854545420" + "043f444020" + "3c4040207c" + "1c2040201c" + "3c4030403c" +
            "4428102844" + "0c5050503c" + "4464544c44" + "0008364100" + "00007f0000" + "0041360800" + "08082a1c08";

        Texture2D texture;

        public GalleryFont(GraphicsDevice device)
        {
            int count = Glyphs.Length / 10;
            int w = count * CellWidth;
            Color[] pixels = new Color[w * CellHeight];
            for (int g = 0; g < count; g++)
            {
                for (int col = 0; col < 5; col++)
                {
                    int bits = System.Convert.ToInt32(Glyphs.Substring(g * 10 + col * 2, 2), 16);
                    for (int row = 0; row < 7; row++)
                    {
                        if ((bits & (1 << row)) != 0)
                            pixels[row * w + g * CellWidth + col] = Color.White;
                    }
                }
            }
            texture = new Texture2D(device, w, CellHeight);
            texture.SetData(pixels);
        }

        // Draws `text` at (x, y) with each font pixel `scale` screen pixels; returns the width drawn.
        public int Draw(SpriteBatch batch, string text, int x, int y, int scale, Color color)
        {
            int startX = x;
            int count = Glyphs.Length / 10;
            foreach (char ch in text)
            {
                int g = ch - 32;
                if (g < 0 || g >= count)
                    g = '?' - 32;
                batch.Draw(texture, new Rectangle(x, y, CellWidth * scale, CellHeight * scale),
                    new Rectangle(g * CellWidth, 0, CellWidth, CellHeight), color);
                x += CellWidth * scale;
            }
            return x - startX;
        }

        public static int Width(string text, int scale)
        {
            return text.Length * CellWidth * scale;
        }
    }
}
