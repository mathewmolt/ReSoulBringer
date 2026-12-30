// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    // The UI's output for one frame: quads in draw order, in the virtual space, plus which VirtualScreen
    // placement to use (menus centre, the widescreen HUD anchors right).
    public class UiDrawList
    {
        public List<UiDrawCmd> Cmds = new List<UiDrawCmd>();
        public bool RightAnchored;

        public void Clear()
        {
            Cmds.Clear();
            RightAnchored = false;
        }

        public void Image(string image, int u, int v, int w, int h, UiRect dst)
        {
            UiDrawCmd c = new UiDrawCmd();
            c.Kind = UiDrawKind.Image;
            c.Image = image;
            c.U = u;
            c.V = v;
            c.W = w;
            c.H = h;
            c.Dst = dst;
            Cmds.Add(c);
        }

        public void Image(string image, int u, int v, int w, int h, UiRect dst, Color32 color)
        {
            Image(image, u, v, w, h, dst);
            Cmds[Cmds.Count - 1].Color = color;
        }

        // Part of an image on a free polygon: a triangle fan around the first corner.
        public void Polygon(string image, UiVertex[] fan)
        {
            UiDrawCmd c = new UiDrawCmd();
            c.Kind = UiDrawKind.Polygon;
            c.Image = image;
            c.Fan = fan;
            Cmds.Add(c);
        }

        // An item model centred in dst (virtual space).
        public void Mesh(ItemIconMesh mesh, UiRect dst)
        {
            if (mesh == null)
                return;
            UiDrawCmd c = new UiDrawCmd();
            c.Kind = UiDrawKind.Mesh;
            c.Dst = dst;
            c.Mesh = mesh;
            Cmds.Add(c);
        }

        public void Fill(UiRect dst, Color32 color)
        {
            UiDrawCmd c = new UiDrawCmd();
            c.Kind = UiDrawKind.Fill;
            c.Dst = dst;
            c.Color = color;
            Cmds.Add(c);
        }

        public static readonly Color32 BackdropShade = new Color32(0, 0, 0, 160);

        // was: ui_text_list_draw_padded_backdrop (0x617020): integer screen W/200, H/154.
        public void TooltipBackdrop(UiRect textRect)
        {
            int padX = (int)VirtualScreen.Width / 200;
            int padY = (int)VirtualScreen.Height / 154;
            Fill(new UiRect(textRect.X0 - padX, textRect.Y0 - padY,
                textRect.X1 + padX, textRect.Y1 + padY), BackdropShade);
        }

        // Rebuild modal backdrop: the tooltip's dark look, over the whole window below the popup.
        public void ModalBackdrop()
        {
            Fill(new UiRect(0, 0, VirtualScreen.Width, VirtualScreen.Height), BackdropShade);
            Cmds[Cmds.Count - 1].FullScreen = true;
        }
    
        // TrueType text (the inventory's Cinzel, docs/mechanics/inventory.md), vertically centred in dst.
        public void Text(string text, float size, UiRect dst, Color32 color, UiAlign align)
        {
            if (string.IsNullOrEmpty(text))
                return;
            UiDrawCmd c = new UiDrawCmd();
            c.Kind = UiDrawKind.Text;
            c.Text = text;
            c.Size = size;
            c.Dst = dst;
            c.Color = color;
            c.Align = align;
            Cmds.Add(c);
        }
    }
}
