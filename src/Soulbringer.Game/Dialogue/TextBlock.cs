// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Ui;

namespace Soulbringer.Dialogue
{
    // A laid out text widget: the wrapped lines and the block's box in the 640x480 space.
    public class TextBlock
    {
        public List<string> Lines = new List<string>();
        public List<int> LineWidths = new List<int>();
        public int LineHeight;
        public UiRect Box;
        public int Align;   // 0 left, 1 right, 2 centred (GfxObject +0x1c0)
    }
}
