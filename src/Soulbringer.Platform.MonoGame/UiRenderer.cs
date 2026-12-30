// SPDX-License-Identifier: GPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Ui;
using Soulbringer.Formats.Gfx;

namespace Soulbringer.Platform.MonoGame
{
    // Draws a UiDrawList: images from assets/ui/<name>.png (loaded on first use; a missing image draws a dark
    // placeholder quad), fills, all through one VirtualScreen transform. Font pages are sampled with point
    // filtering (crisp pixels like the original), art with linear filtering (the original's D3D stretch).
    // Premultiply image pixels before filtering so transparent background RGB cannot bleed into edges.
    public class UiRenderer
    {
        GraphicsDevice device;
        string root;
        Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        Texture2D white;
        BasicEffect meshEffect, polygonEffect;
        RasterizerState clipped = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };
        // The current level's texture page by id (item models use the level's pages); set by the host.
        public System.Func<int, Texture2D> Page;
        // Kind Text commands (null: they are skipped).
        public VectorFont Vector;

        public UiRenderer(GraphicsDevice device, string uiDir)
        {
            this.device = device;
            root = uiDir;
            white = new Texture2D(device, 1, 1);
            white.SetData(new Color[] { Color.White });
        }

        Texture2D Get(string name)
        {
            Texture2D t;
            if (textures.TryGetValue(name, out t))
                return t;
            t = null;
            string path = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar) + ".png");
            if (File.Exists(path))
            {
                using (FileStream f = File.OpenRead(path))
                    t = Texture2D.FromStream(device, f);
                byte[] pixels = new byte[t.Width * t.Height * 4];
                t.GetData(pixels);
                if (name == "map/tpage89")
                    Soulbringer.World.OriginalBugFixes.ClearCompassBackground(pixels);
                UiSpritePixels.Prepare(pixels);
                t.SetData(pixels);
            }
            textures[name] = t;
            return t;
        }

        public void Draw(SpriteBatch batch, UiDrawList list, VirtualScreen v)
        {
            if (list.Cmds.Count == 0)
                return;
            Rectangle savedScissor = device.ScissorRectangle;
            Rectangle activeClip = device.Viewport.Bounds;
            bool point = false;
            bool premultiplied = false;
            bool open = false;
            for (int i = 0; i < list.Cmds.Count; i++)
            {
                UiDrawCmd c = list.Cmds[i];
                bool wantPoint = c.Kind == UiDrawKind.Image && c.Image.StartsWith("fonts/");
                Rectangle clip = c.HasClip ? Rectangle.Intersect(ToScreen(c.Clip, v), device.Viewport.Bounds) : device.Viewport.Bounds;
                bool wantPremultiplied = c.Kind == UiDrawKind.Image;
                if (!open || wantPoint != point || wantPremultiplied != premultiplied || clip != activeClip)
                {
                    if (open)
                        batch.End();
                    device.ScissorRectangle = clip;
                    activeClip = clip;
                    batch.Begin(SpriteSortMode.Deferred, wantPremultiplied ? BlendState.AlphaBlend : BlendState.NonPremultiplied, wantPoint ? SamplerState.PointClamp : SamplerState.LinearClamp, DepthStencilState.None, clipped);
                    open = true;
                    point = wantPoint;
                    premultiplied = wantPremultiplied;
                }
                if (c.Kind == UiDrawKind.Mesh)
                {
                    batch.End();
                    open = false;
                    DrawMesh(c, v);
                    continue;
                }
                if (c.Kind == UiDrawKind.Polygon)
                {
                    batch.End();
                    open = false;
                    DrawPolygon(c, v);
                    continue;
                }
                Rectangle dst = ToScreen(c.Dst, v);
                if (c.Kind == UiDrawKind.Fill && c.FullScreen)
                    dst = new Rectangle(0, 0, v.ScreenWidth, v.ScreenHeight);
                if (c.Kind == UiDrawKind.Text)
                {
                    if (Vector != null)
                        Vector.Draw(batch, c.Text, c.Size * v.Scale, dst, new Color(c.Color.R, c.Color.G, c.Color.B, c.Color.A), c.Align);
                    continue;
                }
                Color tint = premultiplied
                    ? Color.FromNonPremultiplied(c.Color.R, c.Color.G, c.Color.B, c.Color.A)
                    : new Color(c.Color.R, c.Color.G, c.Color.B, c.Color.A);
                if (c.Kind == UiDrawKind.Fill)
                {
                    batch.Draw(white, dst, tint);
                    continue;
                }
                Texture2D t = Get(c.Image);
                if (t == null)
                {
                    batch.Draw(white, dst, new Color(40, 30, 20, 200));
                    continue;
                }
                if (c.Angle != 0)
                {
                    // rotated about the centre of dst (the map's hero marker)
                    Vector2 centre = new Vector2(dst.X + dst.Width * 0.5f, dst.Y + dst.Height * 0.5f);
                    Vector2 scale = new Vector2((float)dst.Width / c.W, (float)dst.Height / c.H);
                    batch.Draw(t, centre, new Rectangle(c.U, c.V, c.W, c.H), tint, c.Angle, new Vector2(c.W * 0.5f, c.H * 0.5f), scale, SpriteEffects.None, 0);
                    continue;
                }
                if (c.FlipX)
                {
                    batch.Draw(t, dst, new Rectangle(c.U, c.V, c.W, c.H), tint, 0, Vector2.Zero, SpriteEffects.FlipHorizontally, 0);
                    continue;
                }
                batch.Draw(t, dst, new Rectangle(c.U, c.V, c.W, c.H), tint);
            }
            if (open)
                batch.End();
            device.ScissorRectangle = savedScissor;
        }

        // An item model: its art-space triangles (ItemIconMesh, already back to front) around the centre of Dst,
        // textured with the level page, tinted by the flat shade, no depth test.
        void DrawMesh(UiDrawCmd c, VirtualScreen v)
        {
            ItemIconMesh m = c.Mesh;
            if (m.Vertices.Count == 0)
                return;
            if (meshEffect == null)
            {
                meshEffect = new BasicEffect(device);
                meshEffect.VertexColorEnabled = true;
            }
            Viewport vp = device.Viewport;
            meshEffect.World = Matrix.Identity;
            meshEffect.View = Matrix.Identity;
            meshEffect.Projection = Matrix.CreateOrthographicOffCenter(0, vp.Width, vp.Height, 0, -1, 1);
            float cx = (c.Dst.X0 + c.Dst.X1) * 0.5f, cy = (c.Dst.Y0 + c.Dst.Y1) * 0.5f;
            device.BlendState = BlendState.AlphaBlend;
            device.DepthStencilState = DepthStencilState.None;
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.PointClamp;
            int tris = m.Pages.Count;
            VertexPositionColorTexture[] buf = new VertexPositionColorTexture[3];
            for (int t = 0; t < tris; t++)
            {
                Texture2D page = Page != null ? Page(m.Pages[t]) : null;
                meshEffect.TextureEnabled = page != null;
                meshEffect.Texture = page;
                byte s = m.Shades[t];
                Color col = new Color(s, s, s, (byte)255);
                for (int k = 0; k < 3; k++)
                {
                    ItemIconMesh.Vertex iv = m.Vertices[t * 3 + k];
                    float x = v.ToScreenX(cx + iv.X * UiRect.ArtScaleX), y = v.ToScreenY(cy + iv.Y * UiRect.ArtScaleY);
                    buf[k] = new VertexPositionColorTexture(new Vector3(x, y, 0), col, new Vector2(iv.U, iv.V));
                }
                meshEffect.CurrentTechnique.Passes[0].Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, buf, 0, 1);
            }
        }

        // An image on a free polygon (the Seculorum's wedges and pointers), filtered like the other art.
        void DrawPolygon(UiDrawCmd c, VirtualScreen v)
        {
            Texture2D image = Get(c.Image);
            if (image == null || c.Fan.Length < 3)
                return;
            if (polygonEffect == null)
            {
                polygonEffect = new BasicEffect(device);
                polygonEffect.VertexColorEnabled = true;
                polygonEffect.TextureEnabled = true;
            }
            Viewport vp = device.Viewport;
            polygonEffect.Projection = Matrix.CreateOrthographicOffCenter(0, vp.Width, vp.Height, 0, -1, 1);
            polygonEffect.Texture = image;
            device.BlendState = BlendState.AlphaBlend;
            device.DepthStencilState = DepthStencilState.None;
            device.RasterizerState = clipped;
            device.SamplerStates[0] = SamplerState.LinearClamp;
            Color tint = Color.FromNonPremultiplied(c.Color.R, c.Color.G, c.Color.B, c.Color.A);
            VertexPositionColorTexture[] buf = new VertexPositionColorTexture[(c.Fan.Length - 2) * 3];
            for (int i = 0; i < buf.Length; i++)
            {
                UiVertex p = c.Fan[i % 3 == 0 ? 0 : i / 3 + i % 3];
                buf[i] = new VertexPositionColorTexture(new Vector3(v.ToScreenX(p.X), v.ToScreenY(p.Y), 0), tint,
                    new Vector2(p.U / image.Width, p.V / image.Height));
            }
            polygonEffect.CurrentTechnique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, buf, 0, buf.Length / 3);
        }

        // Float edges rounded independently so adjacent quads meet without gaps.
        static Rectangle ToScreen(UiRect r, VirtualScreen v)
        {
            int x0 = (int)System.Math.Round(v.ToScreenX(r.X0));
            int y0 = (int)System.Math.Round(v.ToScreenY(r.Y0));
            int x1 = (int)System.Math.Round(v.ToScreenX(r.X1));
            int y1 = (int)System.Math.Round(v.ToScreenY(r.Y1));
            return new Rectangle(x0, y0, x1 - x0, y1 - y0);
        }
    }
}
