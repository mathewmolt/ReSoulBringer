// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Soulbringer.Render;

namespace Soulbringer.Platform.MonoGame
{
    // NF-030 retro look (Game/Render/RetroLook.cs): the 3D view is drawn into a low-resolution target (Hor+:
    // RetroHeight lines, the view's aspect) and copied to the view rectangle with point sampling. With 16-bit on,
    // the copy goes through an RGB565 target first, after a 4x4 ordered dither has been blended into an 8-bit
    // copy (scene + Bayer offset, then minus half a step; the 565 write rounds to nearest), which is what the
    // original's 16-bit back buffer with D3DRENDERSTATE_DITHERENABLE looked like. No shaders: SpriteBatch and
    // blend states only, so it runs wherever the rest of the renderer does. The HUD stays at full resolution.
    public sealed class RetroLookPass : IDisposable
    {
        readonly GraphicsDevice device;
        readonly SpriteBatch batch;
        RenderTarget2D scene, dithered, rgb565;
        Texture2D bayer, white;
        RenderTargetBinding[] previous;
        Rectangle view;
        bool active;
        int quantiseChecked;   // 0 unknown, 1 the 565 target really quantises, -1 it does not (16-bit then skipped)

        static readonly BlendState Subtract = new BlendState
        {
            ColorBlendFunction = BlendFunction.ReverseSubtract, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
            AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
        };
        static readonly BlendState Add = new BlendState
        {
            ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
            AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
        };

        public RetroLookPass(GraphicsDevice device)
        {
            this.device = device;
            batch = new SpriteBatch(device);
        }

        public int Width { get { return scene != null ? scene.Width : 0; } }
        public int Height { get { return scene != null ? scene.Height : 0; } }

        // Redirects drawing to the low-resolution scene target, cleared to `clear`, with a full-target viewport.
        // Returns the target size; the caller builds its projection for the view's aspect as usual.
        public void Begin(Rectangle viewRect, int height, Color clear)
        {
            int w, h;
            RetroLook.TargetSize(viewRect.Width, viewRect.Height, height, out w, out h);
            if (scene == null || scene.Width != w || scene.Height != h)
            {
                DisposeTargets();
                scene = new RenderTarget2D(device, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24Stencil8);
                dithered = new RenderTarget2D(device, w, h, false, SurfaceFormat.Color, DepthFormat.None);
                rgb565 = new RenderTarget2D(device, w, h, false, SurfaceFormat.Bgr565, DepthFormat.None);
            }
            previous = device.GetRenderTargets();
            view = viewRect;
            device.SetRenderTarget(scene);
            device.Viewport = new Viewport(0, 0, w, h);
            device.Clear(clear);
            active = true;
        }

        // Back to the previous target: re-cleared to `clear` (MonoGame may discard a target on switch; nothing but
        // the clear was drawn on it before the 3D view), then the scene copied to the view rectangle.
        public void End(bool sixteenBit, Color clear)
        {
            if (!active)
                return;
            active = false;
            Texture2D source = scene;
            if (sixteenBit && QuantiseWorks())
            {
                Dither(scene, dithered);
                device.SetRenderTarget(rgb565);
                batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
                batch.Draw(dithered, Vector2.Zero, Color.White);
                batch.End();
                source = rgb565;
            }
            Restore();
            device.Clear(clear);
            device.Viewport = new Viewport(0, 0, TargetWidth(), TargetHeight());
            batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            batch.Draw(source, view, Color.White);
            batch.End();
        }

        void Restore()
        {
            if (previous == null || previous.Length == 0)
                device.SetRenderTarget(null);
            else
                device.SetRenderTargets(previous);
        }

        int TargetWidth()
        {
            if (previous != null && previous.Length > 0)
                return ((Texture2D)previous[0].RenderTarget).Width;
            return device.PresentationParameters.BackBufferWidth;
        }

        int TargetHeight()
        {
            if (previous != null && previous.Length > 0)
                return ((Texture2D)previous[0].RenderTarget).Height;
            return device.PresentationParameters.BackBufferHeight;
        }

        // dst = src + Bayer offset - half a step, per channel (5/6/5 bits: steps 1/31, 1/63, 1/31), in 8 bits.
        void Dither(Texture2D src, RenderTarget2D dst)
        {
            EnsureTextures();
            device.SetRenderTarget(dst);
            batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            batch.Draw(src, Vector2.Zero, Color.White);
            batch.End();
            batch.Begin(SpriteSortMode.Immediate, Add, SamplerState.PointWrap, DepthStencilState.None, RasterizerState.CullNone);
            batch.Draw(bayer, Vector2.Zero, new Rectangle(0, 0, dst.Width, dst.Height), Color.White);
            batch.End();
            batch.Begin(SpriteSortMode.Immediate, Subtract, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            batch.Draw(white, new Rectangle(0, 0, dst.Width, dst.Height), HalfStep);
            batch.End();
        }

        static readonly Color HalfStep = new Color(Bits(0.5f / 31), Bits(0.5f / 63), Bits(0.5f / 31), 0);

        static int Bits(float v)
        {
            return (int)Math.Round(v * 255);
        }

        void EnsureTextures()
        {
            if (bayer != null)
                return;
            Color[] tile = new Color[16];
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    // (b + 0.5) / 16 of a step: with the half step subtracted, offsets (b - 7.5) / 16 (RetroLook.DitherOffset).
                    float u = (RetroLook.Bayer4[y * 4 + x] + 0.5f) / 16.0f;
                    tile[y * 4 + x] = new Color(Bits(u / 31), Bits(u / 63), Bits(u / 31), 0);
                }
            }
            bayer = new Texture2D(device, 4, 4, false, SurfaceFormat.Color);
            bayer.SetData(tile);
            white = new Texture2D(device, 1, 1, false, SurfaceFormat.Color);
            white.SetData(new[] { Color.White });
        }

        // Once: does an 8-bit 128 written to the Bgr565 target come back as a 5-bit step (132)? Some drivers keep an
        // unsized GL_RGB target at 8 bits; then the 16-bit part is skipped rather than drawn wrong.
        bool QuantiseWorks()
        {
            if (quantiseChecked != 0)
                return quantiseChecked > 0;
            EnsureTextures();
            RenderTargetBinding[] keep = device.GetRenderTargets();
            using (RenderTarget2D probe = new RenderTarget2D(device, 1, 1, false, SurfaceFormat.Bgr565, DepthFormat.None))
            using (RenderTarget2D back = new RenderTarget2D(device, 1, 1, false, SurfaceFormat.Color, DepthFormat.None))
            {
                device.SetRenderTarget(probe);
                batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
                batch.Draw(white, new Rectangle(0, 0, 1, 1), new Color(128, 128, 128, 255));
                batch.End();
                device.SetRenderTarget(back);
                batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
                batch.Draw(probe, Vector2.Zero, Color.White);
                batch.End();
                device.SetRenderTarget(null);
                Color[] got = new Color[1];
                back.GetData(got);
                quantiseChecked = got[0].R != 128 ? 1 : -1;
                Console.WriteLine("retro look: RGB565 target read back R=" + got[0].R + (quantiseChecked > 0 ? " (16-bit ok)" : " (not quantised; 16-bit off)"));
            }
            if (keep == null || keep.Length == 0)
                device.SetRenderTarget(null);
            else
                device.SetRenderTargets(keep);
            return quantiseChecked > 0;
        }

        void DisposeTargets()
        {
            if (scene != null) scene.Dispose();
            if (dithered != null) dithered.Dispose();
            if (rgb565 != null) rgb565.Dispose();
            scene = dithered = rgb565 = null;
        }

        public void Dispose()
        {
            DisposeTargets();
            if (bayer != null) bayer.Dispose();
            if (white != null) white.Dispose();
            batch.Dispose();
        }
    }
}
