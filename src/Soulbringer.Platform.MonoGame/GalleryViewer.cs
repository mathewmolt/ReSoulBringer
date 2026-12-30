// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Soulbringer.Character;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Gallery;
using Soulbringer.Maths;

namespace Soulbringer.Platform.MonoGame
{
    // Asset gallery: browse every .ob model, character (.ty7/.ty9 parts posed on mocap clips) and texture page,
    // all of them or one group (global = data/, or a level directory). Loaded straight from the game files.
    // Controls: Up/Down select (PgUp/PgDn 20, Home/End), Left/Right or Tab kind, G / Shift+G group,
    // right-drag orbit, wheel zoom, R reset view, characters: C / Shift+C clip, Space pause, , and . step a frame,
    // F12 save a shot to build/shots/gallery/, Esc quit.
    // ShotPath set: renders the selected item once to that PNG and exits (headless sample shots).
    public class GalleryViewer : Game
    {
        static readonly string[] KindNames = { "models", "characters", "textures" };

        GraphicsDeviceManager graphics;
        IFileSystem fs;
        Palette palette;
        List<GalleryItem> all;
        List<string> groups = new List<string>();
        int group;                                   // 0 = all groups
        GalleryKind kind = GalleryKind.Model;
        List<GalleryItem> visible = new List<GalleryItem>();
        int[] selected = new int[3];
        GalleryItem current;
        string loadError;

        // Loaded item
        GalleryModel model;
        VertexBuffer[] modelBuffers = new VertexBuffer[GalleryModel.PageCount];
        Texture2D[] modelPages = new Texture2D[GalleryModel.PageCount];
        GalleryCharacter character;
        Texture2D atlas;
        CharacterRenderer characterRenderer;
        float wingSeconds;
        GalleryAnimator animator;
        int clip = -1;
        GalleryTexture texture;
        Texture2D textureTex;
        float textureZoom = 1;

        public OrbitCamera Camera = new OrbitCamera();
        AlphaTestEffect effect;
        BasicEffect lineEffect;
        Texture2D white;
        Texture2D missing;
        SpriteBatch batch;
        GalleryFont font;

        KeyboardState lastKeys;
        int lastWheel;
        bool dragging;
        int dragX, dragY;
        Keys repeatKey = Keys.None;
        float repeatTime;

        public string ShotPath;                      // render once and exit
        public string ShotDir = "build/shots/gallery";
        public string StartSelect;                   // initial selection: first visible item whose source contains it
        public string StartClip;                     // initial clip name (substring) for a character
        public float StartFrame = -1;
        public float StartYaw = float.NaN;
        public float StartPitch = float.NaN;
        public string Error;
        int shotIndex;
        int framesDrawn;

        public GalleryViewer(IFileSystem fs, List<GalleryItem> items, int width, int height)
        {
            this.fs = fs;
            all = items;
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = width;
            graphics.PreferredBackBufferHeight = height;
            graphics.GraphicsProfile = GraphicsProfile.HiDef;
            graphics.HardwareModeSwitch = false;
            IsMouseVisible = true;
            Window.AllowUserResizing = true;
            Window.ClientSizeChanged += OnResize;
            Window.Title = "ReSoulBringer - asset gallery";
            groups.Add("all");
            foreach (GalleryItem it in items)
            {
                if (!groups.Contains(it.Group))
                    groups.Add(it.Group);
            }
            groups.Sort(1, groups.Count - 1, StringComparer.Ordinal);
            palette = Palette.Read(fs.ReadAllBytes("data/RPG.PAL"));
        }

        public void SetKind(GalleryKind k)
        {
            kind = k;
        }

        void OnResize(object sender, EventArgs e)
        {
            Rectangle r = Window.ClientBounds;
            if (r.Width <= 0 || r.Height <= 0)
                return;
            if (r.Width == graphics.PreferredBackBufferWidth && r.Height == graphics.PreferredBackBufferHeight)
                return;
            graphics.PreferredBackBufferWidth = r.Width;
            graphics.PreferredBackBufferHeight = r.Height;
            graphics.ApplyChanges();
        }

        protected override void LoadContent()
        {
            effect = new AlphaTestEffect(GraphicsDevice);
            effect.AlphaFunction = CompareFunction.Greater;
            effect.ReferenceAlpha = 128;
            lineEffect = new BasicEffect(GraphicsDevice);
            lineEffect.VertexColorEnabled = true;
            white = new Texture2D(GraphicsDevice, 1, 1);
            white.SetData(new Color[] { Color.White });
            missing = new Texture2D(GraphicsDevice, 1, 1);
            missing.SetData(new Color[] { Color.Magenta });
            batch = new SpriteBatch(GraphicsDevice);
            font = new GalleryFont(GraphicsDevice);
            Rebuild();
            if (StartSelect != null)
            {
                for (int i = 0; i < visible.Count; i++)
                {
                    if (visible[i].Source.IndexOf(StartSelect, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        selected[(int)kind] = i;
                        break;
                    }
                }
            }
            LoadSelected();
            if (StartClip != null && character != null)
            {
                for (int i = 0; i < character.Clips.Count; i++)
                {
                    if (character.Clips[i].IndexOf(StartClip, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        SetClip(i);
                        break;
                    }
                }
            }
            if (animator != null && StartFrame >= 0)
            {
                animator.Step(StartFrame - animator.Frame());
                animator.Paused = true;
                FrameCharacter();
            }
            if (!float.IsNaN(StartYaw))
                Camera.Yaw = MathHelper.ToRadians(StartYaw);
            if (!float.IsNaN(StartPitch))
                Camera.Pitch = MathHelper.ToRadians(StartPitch);
        }

        // The visible list: items of the current kind in the current group.
        void Rebuild()
        {
            visible.Clear();
            foreach (GalleryItem it in all)
            {
                if (it.Kind != kind)
                    continue;
                if (group != 0 && it.Group != groups[group])
                    continue;
                visible.Add(it);
            }
            int k = (int)kind;
            if (selected[k] >= visible.Count)
                selected[k] = visible.Count - 1;
            if (selected[k] < 0)
                selected[k] = 0;
        }

        void Unload()
        {
            for (int p = 0; p < GalleryModel.PageCount; p++)
            {
                if (modelBuffers[p] != null)
                    modelBuffers[p].Dispose();
                modelBuffers[p] = null;
                if (modelPages[p] != null)
                    modelPages[p].Dispose();
                modelPages[p] = null;
            }
            if (characterRenderer != null) characterRenderer.Dispose();
            characterRenderer = null;
            if (atlas != null)
                atlas.Dispose();
            atlas = null;
            if (textureTex != null)
                textureTex.Dispose();
            textureTex = null;
            model = null;
            character = null;
            animator = null;
            texture = null;
            loadError = null;
        }

        void LoadSelected()
        {
            Unload();
            current = visible.Count == 0 ? null : visible[selected[(int)kind]];
            if (current == null)
                return;
            try
            {
                if (current.Kind == GalleryKind.Model)
                    LoadModel();
                else if (current.Kind == GalleryKind.Character)
                    LoadCharacter();
                else
                    LoadTexture();
            }
            catch (Exception e)
            {
                loadError = e.Message;
            }
            Window.Title = "ReSoulBringer - asset gallery - " + current.Source;
        }

        Texture2D MakeTexture(int w, int h, byte[] rgba)
        {
            Texture2D t = new Texture2D(GraphicsDevice, w, h, false, SurfaceFormat.Color);
            t.SetData(rgba);
            return t;
        }

        void LoadModel()
        {
            model = GalleryModel.Load(fs, current.Source);
            for (int p = 0; p < GalleryModel.PageCount; p++)
            {
                List<GalleryVertex> tris = model.Triangles[p];
                if (tris.Count == 0)
                    continue;
                VertexPositionTexture[] v = new VertexPositionTexture[tris.Count];
                for (int i = 0; i < tris.Count; i++)
                {
                    GalleryVertex g = tris[i];
                    v[i] = new VertexPositionTexture(new Vector3(g.Position.X, g.Position.Y, g.Position.Z), new Vector2(g.U, g.V));
                }
                modelBuffers[p] = new VertexBuffer(GraphicsDevice, VertexPositionTexture.VertexDeclaration, v.Length, BufferUsage.WriteOnly);
                modelBuffers[p].SetData(v);
                if (model.PageRgba[p] != null)
                    modelPages[p] = MakeTexture(256, 256, model.PageRgba[p]);
            }
            Vec3 c = new Vec3((model.Min.X + model.Max.X) / 2, (model.Min.Y + model.Max.Y) / 2, (model.Min.Z + model.Max.Z) / 2);
            float dx = model.Max.X - model.Min.X, dy = model.Max.Y - model.Min.Y, dz = model.Max.Z - model.Min.Z;
            float radius = Math.Max(20.0f, (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) / 2);
            Frame(c, radius);
        }

        void LoadCharacter()
        {
            character = GalleryCharacter.Load(fs, current.Source);
            atlas = MakeTexture(character.Asset.AtlasWidth, character.Asset.AtlasHeight, character.AtlasRgba);
            characterRenderer = new CharacterRenderer(GraphicsDevice, character.Asset, atlas, character.Skeleton);
            characterRenderer.DepthPull = 0;
            wingSeconds = 0;
            SetClip(character.DefaultClip());
            FrameCharacter();
        }

        // Frames the posed skeleton points of the current frame (a character without clips gets a default box).
        void FrameCharacter()
        {
            if (animator == null)
            {
                Frame(new Vec3(0, 90, 0), 110);
                return;
            }
            Vec3[] p = animator.Points();
            Vec3 min = p[0], max = p[0];
            foreach (Vec3 q in p)
            {
                min = new Vec3(Math.Min(min.X, q.X), Math.Min(min.Y, q.Y), Math.Min(min.Z, q.Z));
                max = new Vec3(Math.Max(max.X, q.X), Math.Max(max.Y, q.Y), Math.Max(max.Z, q.Z));
            }
            if (character.Asset.Wing != null)
            {
                foreach (uint phase in new uint[] { 0, 64, 128 })
                foreach (SkirtQuad wing in WingMesh.Quads(character.Asset, character.Skeleton, p, new Vec3(0, 200, 1000), phase))
                foreach (Vec3 q in wing.Corners)
                {
                    min = new Vec3(Math.Min(min.X, q.X), Math.Min(min.Y, q.Y), Math.Min(min.Z, q.Z));
                    max = new Vec3(Math.Max(max.X, q.X), Math.Max(max.Y, q.Y), Math.Max(max.Z, q.Z));
                }
            }
            float dx = max.X - min.X, dy = max.Y - min.Y, dz = max.Z - min.Z;
            float radius = Math.Max(40.0f, (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) / 2 * 1.2f);
            Frame(new Vec3((min.X + max.X) / 2, (min.Y + max.Y) / 2, (min.Z + max.Z) / 2), radius);
        }

        void SetClip(int index)
        {
            clip = index;
            animator = null;
            characterRenderer.ResetViews();
            if (index < 0)
                return;
            animator = new GalleryAnimator(fs, character.Type, character.Skeleton, character.Clips[index]);
        }

        void LoadTexture()
        {
            texture = GalleryTexture.Load(fs, current, palette);
            textureTex = MakeTexture(texture.Width, texture.Height, texture.Rgba);
            textureZoom = 1;
        }

        // Points the orbit camera at `centre` (render space x, up, z) from a distance that shows `radius`.
        void Frame(Vec3 centre, float radius)
        {
            Camera.TargetX = centre.X;
            Camera.TargetY = centre.Z;
            Camera.TargetZ = centre.Y;
            Camera.Distance = radius / (float)Math.Tan(Camera.FovY / 2) * 1.15f;
            Camera.Yaw = MathHelper.ToRadians(35);
            Camera.Pitch = MathHelper.ToRadians(20);
            Camera.TopDown = false;
        }

        bool Pressed(KeyboardState k, Keys key)
        {
            return k.IsKeyDown(key) && !lastKeys.IsKeyDown(key);
        }

        // Pressed, or held long enough to repeat (list navigation).
        bool Repeating(KeyboardState k, Keys key, float dt)
        {
            if (Pressed(k, key))
            {
                repeatKey = key;
                repeatTime = 0.35f;
                return true;
            }
            if (repeatKey == key && k.IsKeyDown(key))
            {
                repeatTime -= dt;
                if (repeatTime <= 0)
                {
                    repeatTime = 0.04f;
                    return true;
                }
            }
            return false;
        }

        protected override void Update(GameTime gameTime)
        {
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            if (characterRenderer != null && (animator == null || !animator.Paused))
            {
                wingSeconds += dt;
                characterRenderer.WingPhase = (uint)(wingSeconds * 100) & 511;
            }
            if (ShotPath != null)
            {
                base.Update(gameTime);
                return;
            }
            KeyboardState k = Keyboard.GetState();
            bool shift = k.IsKeyDown(Keys.LeftShift) || k.IsKeyDown(Keys.RightShift);
            if (k.IsKeyDown(Keys.Escape))
                Exit();
            int sel = selected[(int)kind];
            int before = sel;
            if (Repeating(k, Keys.Down, dt)) sel++;
            if (Repeating(k, Keys.Up, dt)) sel--;
            if (Repeating(k, Keys.PageDown, dt)) sel += 20;
            if (Repeating(k, Keys.PageUp, dt)) sel -= 20;
            if (Pressed(k, Keys.Home)) sel = 0;
            if (Pressed(k, Keys.End)) sel = visible.Count - 1;
            sel = Math.Max(0, Math.Min(visible.Count - 1, sel));
            bool reload = false;
            if (sel != before)
            {
                selected[(int)kind] = sel;
                reload = true;
            }
            int kindStep = 0;
            if (Pressed(k, Keys.Right) || (Pressed(k, Keys.Tab) && !shift)) kindStep = 1;
            if (Pressed(k, Keys.Left) || (Pressed(k, Keys.Tab) && shift)) kindStep = 2;
            if (kindStep != 0)
            {
                kind = (GalleryKind)(((int)kind + kindStep) % 3);
                Rebuild();
                reload = true;
            }
            if (Pressed(k, Keys.G))
            {
                group = (group + (shift ? groups.Count - 1 : 1)) % groups.Count;
                Rebuild();
                reload = true;
            }
            if (reload)
                LoadSelected();
            if (Pressed(k, Keys.R) && current != null)
                LoadSelected();
            if (character != null && character.Clips.Count > 0)
            {
                if (Repeating(k, Keys.C, dt))
                    SetClip((clip + (shift ? character.Clips.Count - 1 : 1)) % character.Clips.Count);
            }
            if (animator != null)
            {
                if (Pressed(k, Keys.Space))
                    animator.Paused = !animator.Paused;
                if (Repeating(k, Keys.OemPeriod, dt)) { animator.Paused = true; animator.Step(1); }
                if (Repeating(k, Keys.OemComma, dt)) { animator.Paused = true; animator.Step(-1); }
                animator.Advance(dt);
            }
            if (Pressed(k, Keys.F12))
            {
                Directory.CreateDirectory(ShotDir);
                string name = string.Format("gallery_{0:yyyyMMdd_HHmmss}_{1:D2}.png", DateTime.Now, shotIndex++);
                SaveShot(Path.Combine(ShotDir, name));
            }
            lastKeys = k;

            MouseState m = Mouse.GetState();
            if (IsActive)
            {
                if (m.RightButton == ButtonState.Pressed)
                {
                    if (dragging)
                    {
                        Camera.Yaw += (m.X - dragX) * 0.008f;
                        Camera.Pitch += (m.Y - dragY) * 0.008f;
                        Camera.Pitch = Math.Max(-1.5f, Math.Min(1.5f, Camera.Pitch));
                    }
                    dragging = true;
                    dragX = m.X;
                    dragY = m.Y;
                }
                else
                {
                    dragging = false;
                }
                int wheel = m.ScrollWheelValue - lastWheel;
                if (wheel != 0)
                {
                    float f = (float)Math.Pow(0.9, wheel / 120.0);
                    Camera.Distance = Math.Max(20.0f, Camera.Distance * f);
                    textureZoom = Math.Max(0.25f, Math.Min(16.0f, textureZoom / f));
                }
            }
            lastWheel = m.ScrollWheelValue;
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            int w = GraphicsDevice.PresentationParameters.BackBufferWidth;
            int h = GraphicsDevice.PresentationParameters.BackBufferHeight;
            DrawScene(w, h);
            framesDrawn++;
            if (ShotPath != null && framesDrawn >= 2)
            {
                SaveShot(ShotPath);
                Exit();
            }
            base.Draw(gameTime);
        }

        void SaveShot(string path)
        {
            int w = GraphicsDevice.PresentationParameters.BackBufferWidth;
            int h = GraphicsDevice.PresentationParameters.BackBufferHeight;
            RenderTarget2D target = new RenderTarget2D(GraphicsDevice, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            GraphicsDevice.SetRenderTarget(target);
            DrawScene(w, h);
            GraphicsDevice.SetRenderTarget(null);
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(dir);
            using (FileStream f = File.Create(path))
                target.SaveAsPng(f, w, h);
            target.Dispose();
            Console.WriteLine("gallery shot " + path);
        }

        const int ListWidth = 360;

        void DrawScene(int w, int h)
        {
            GraphicsDevice.Clear(new Color(58, 64, 74));
            // 3D in the area right of the list.
            Viewport full = GraphicsDevice.Viewport;
            int vw = Math.Max(1, w - ListWidth);
            GraphicsDevice.Viewport = new Viewport(Math.Min(ListWidth, w - 1), 0, vw, h);
            Matrix view = Camera.View();
            Matrix projection = Camera.Projection(vw, h);
            if (model != null || character != null)
                DrawGround(view, projection);
            if (model != null)
                DrawModel(view, projection);
            if (character != null && animator != null)
                DrawCharacter(view, projection);
            GraphicsDevice.Viewport = full;
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            if (texture != null)
                DrawTexture(w, h);
            DrawHud(w, h);
            batch.End();
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.BlendState = BlendState.Opaque;
        }

        void DrawModel(Matrix view, Matrix projection)
        {
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.BlendState = BlendState.Opaque;
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.SamplerStates[0] = SamplerState.PointClamp;
            effect.VertexColorEnabled = false;
            effect.World = Matrix.Identity;
            effect.View = view;
            effect.Projection = projection;
            for (int p = 0; p < GalleryModel.PageCount; p++)
            {
                if (modelBuffers[p] == null)
                    continue;
                effect.Texture = modelPages[p] != null ? modelPages[p] : missing;
                GraphicsDevice.SetVertexBuffer(modelBuffers[p]);
                foreach (EffectPass pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    GraphicsDevice.DrawPrimitives(PrimitiveType.TriangleList, 0, modelBuffers[p].VertexCount / 3);
                }
            }
        }

        // Posed parts as billboard quads (CharacterPoser), far to near with depth test and no depth write.
        void DrawCharacter(Matrix view, Matrix projection)
        {
            characterRenderer.Draw(animator.Points(), Camera.Eye(), view, projection);
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        }

        // A ground grid at height 0 (one line per 64 units, 512 brighter) under the target.
        void DrawGround(Matrix view, Matrix projection)
        {
            float span = Math.Max(256.0f, Camera.Distance);
            float step = span > 4096 ? 512.0f : 64.0f;
            int lines = (int)(span / step);
            float cx = (float)Math.Round(Camera.TargetX / step) * step;
            float cz = (float)Math.Round(Camera.TargetY / step) * step;
            List<VertexPositionColor> v = new List<VertexPositionColor>();
            for (int i = -lines; i <= lines; i++)
            {
                float o = i * step;
                Color c = Math.Abs((cx + o) % 512.0f) < 1 ? new Color(110, 118, 130) : new Color(80, 87, 98);
                v.Add(new VertexPositionColor(new Vector3(cx + o, 0, cz - span), c));
                v.Add(new VertexPositionColor(new Vector3(cx + o, 0, cz + span), c));
                Color d = Math.Abs((cz + o) % 512.0f) < 1 ? new Color(110, 118, 130) : new Color(80, 87, 98);
                v.Add(new VertexPositionColor(new Vector3(cx - span, 0, cz + o), d));
                v.Add(new VertexPositionColor(new Vector3(cx + span, 0, cz + o), d));
            }
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.BlendState = BlendState.Opaque;
            lineEffect.World = Matrix.Identity;
            lineEffect.View = view;
            lineEffect.Projection = projection;
            foreach (EffectPass pass in lineEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, v.ToArray(), 0, v.Count / 2);
            }
        }

        // The page centred in the area right of the list, on a checkerboard so transparent texels show.
        void DrawTexture(int w, int h)
        {
            int top = (GalleryFont.CellHeight * 2 + 4) * 3 + 14;
            int areaX = ListWidth, areaW = w - ListWidth, areaY = top, areaH = h - top - 40;
            float fit = Math.Min((float)areaW / texture.Width, (float)areaH / texture.Height);
            float scale = Math.Max(1.0f, (float)Math.Floor(fit)) * textureZoom;
            if (fit < 1)
                scale = fit * textureZoom;
            int dw = (int)(texture.Width * scale), dh = (int)(texture.Height * scale);
            int x = areaX + (areaW - dw) / 2, y = areaY + (areaH - dh) / 2;
            int cell = 16;
            for (int cy = 0; cy < dh; cy += cell)
            {
                for (int cx = 0; cx < dw; cx += cell)
                {
                    bool dark = ((cx / cell) + (cy / cell)) % 2 == 0;
                    batch.Draw(white, new Rectangle(x + cx, y + cy, Math.Min(cell, dw - cx), Math.Min(cell, dh - cy)),
                        dark ? new Color(90, 90, 90) : new Color(120, 120, 120));
                }
            }
            batch.Draw(textureTex, new Rectangle(x, y, dw, dh), Color.White);
        }

        void DrawHud(int w, int h)
        {
            int s = 2;
            int line = GalleryFont.CellHeight * s + 4;
            Color text = new Color(230, 230, 230);
            Color dim = new Color(160, 165, 175);
            Color hi = new Color(255, 214, 120);
            batch.Draw(white, new Rectangle(0, 0, ListWidth, h), new Color(20, 22, 26, 210));
            // Kind tabs and group
            int x = 8;
            for (int k = 0; k < 3; k++)
                x += font.Draw(batch, KindNames[k] + "  ", x, 8, s, k == (int)kind ? hi : dim);
            font.Draw(batch, "group: " + groups[group] + "  (" + visible.Count + ")", 8, 8 + line, s, text);
            // The list around the selection
            int top = 8 + line * 3;
            int rows = Math.Max(1, (h - top - line * 2) / line);
            int sel = selected[(int)kind];
            int first = Math.Max(0, Math.Min(sel - rows / 2, visible.Count - rows));
            for (int r = 0; r < rows && first + r < visible.Count; r++)
            {
                int i = first + r;
                GalleryItem it = visible[i];
                string label = (group == 0 ? it.Group + "/" : "") + it.Name;
                int max = (ListWidth - 16) / (GalleryFont.CellWidth * s);
                if (label.Length > max)
                    label = label.Substring(0, max - 1) + "~";
                if (i == sel)
                    batch.Draw(white, new Rectangle(0, top + r * line - 2, ListWidth, line), new Color(70, 60, 30, 230));
                font.Draw(batch, label, 8, top + r * line, s, i == sel ? hi : text);
            }
            // Name, source and details
            int ix = ListWidth + 12;
            batch.Draw(white, new Rectangle(ListWidth, 0, w - ListWidth, line * 3 + 10), new Color(20, 22, 26, 180));
            if (current != null)
            {
                font.Draw(batch, current.Name + "   [" + (sel + 1) + "/" + visible.Count + "]", ix, 8, 3, hi);
                font.Draw(batch, current.Source + (current.PackPage >= 0 ? "  page " + current.PackPage : ""), ix, 8 + 3 * GalleryFont.CellHeight + 6, s, text);
                font.Draw(batch, Details(), ix, 8 + 3 * GalleryFont.CellHeight + 6 + line, s, dim);
            }
            else
            {
                font.Draw(batch, "nothing in this group", ix, 8, 3, hi);
            }
            string help = "Up/Down select  Left/Right kind  G group  RMB-drag orbit  wheel zoom  R reset  F12 shot  Esc quit";
            if (character != null)
                help = "C/Shift+C clip  Space pause  , . frame  " + help;
            batch.Draw(white, new Rectangle(ListWidth, h - line - 8, w - ListWidth, line + 8), new Color(20, 22, 26, 180));
            font.Draw(batch, help, ix, h - line - 4, s, dim);
        }

        string Details()
        {
            if (loadError != null)
                return "LOAD FAILED: " + loadError;
            if (model != null)
            {
                string pages = "";
                for (int p = 0; p < GalleryModel.PageCount; p++)
                {
                    if (model.Triangles[p].Count > 0)
                        pages += (pages.Length == 0 ? "" : ",") + p;
                }
                return string.Format("{0} objects, {1} vertices, {2} triangles, pages {3}{4}  size {5:F0}x{6:F0}x{7:F0}",
                    model.Model.Objects.Length, model.Model.Vertices.Length, model.TriangleCount(), pages,
                    model.MissingPages.Count > 0 ? " (missing " + string.Join(",", model.MissingPages) + ")" : "",
                    model.Max.X - model.Min.X, model.Max.Y - model.Min.Y, model.Max.Z - model.Min.Z);
            }
            if (character != null)
            {
                string c = animator == null ? "no clips" : string.Format("clip {0} ({1}/{2})  frame {3:F0}/{4}{5}",
                    animator.ClipName, clip + 1, character.Clips.Count, animator.Frame(), animator.FrameCount() - 1, animator.Paused ? " paused" : "");
                return string.Format("type {0}, {1} parts, atlas {2}x{3}  {4}", character.Type, character.DrawableParts,
                    character.Asset.AtlasWidth, character.Asset.AtlasHeight, c);
            }
            if (texture != null)
                return string.Format("{0}x{1}{2}  zoom {3:F2}", texture.Width, texture.Height,
                    current.Entry != null ? "  " + current.Entry.Kind : (current.Pack16 ? "  16-bit pack" : "  8-bit pack"), textureZoom);
            return "";
        }
    }
}
