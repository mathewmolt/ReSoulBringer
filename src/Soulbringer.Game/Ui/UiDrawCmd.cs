// SPDX-License-Identifier: GPL-3.0-or-later
using Soulbringer.Maths;

namespace Soulbringer.Ui
{
    public enum UiDrawKind
    {
        Image = 0,   // a texel rectangle of an imported UI image, stretched to Dst
        Fill = 1,    // a solid colour rectangle
        Mesh = 2,    // an item model (ItemIconMesh) centred at Dst's centre
        Text = 3,    // TrueType text (UiVectorFont), rasterized at the screen's native resolution
        Polygon = 4  // an image drawn on a free polygon (Fan)
    }

    public enum UiAlign
    {
        Left = 0,
        Centre = 1,
        Right = 2
    }

    // One quad for the platform layer. Dst is in the 640x480 virtual space (the renderer applies VirtualScreen).
    public class UiDrawCmd
    {
        public UiDrawKind Kind;
        public bool HasClip;
        public UiRect Clip;       // virtual-space scissor, applied to bitmap and vector text alike
        public bool FullScreen;    // Fill: cover the physical window, including outside the virtual menu space
        public string Image;       // asset name below assets/ui, without .png (e.g. "hud/panel", "fonts/page78")
        public int U, V, W, H;     // source texels
        public UiRect Dst;
        public Color32 Color = new Color32(255, 255, 255, 255);
        public ItemIconMesh Mesh;  // Kind Mesh: art-space triangles around the centre of Dst
        public UiVertex[] Fan;     // Kind Polygon: the corners, drawn as a triangle fan around the first
        public string Text;        // Kind Text: the string, vertically centred in Dst, aligned by Align
        public float Size;         // Kind Text: font size (line height) in virtual px
        public UiAlign Align;
        public bool FlipX;         // Kind Image: mirrored left to right (the trade screen's portrait)
        public float Angle;        // Kind Image: rotation in radians about Dst's centre, clockwise on screen (0 = none)
    }
}
