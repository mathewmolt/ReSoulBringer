// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Soulbringer.Formats.Gfx;
using Soulbringer.Formats.IO;
using Soulbringer.Import;
using Soulbringer.Ui;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // The first start: finds the player's copy of the original (or asks for its folder), converts its files once
    // (AssetImport) with a progress bar, then closes with Completed set and the game begins. Uses only what the rebuild
    // brings itself, as nothing of the original is converted yet.
    public class SetupWindow : Game
    {
        enum Step { Missing, Found, Converting, Failed, Finished }

        class Button
        {
            public string Text;
            public Action Press;
            public Rectangle Box;
        }

        static readonly Color Back = new Color(16, 14, 20), Panel = new Color(30, 27, 38), Line = new Color(96, 80, 48),
            Gold = new Color(226, 192, 112), Plain = new Color(214, 208, 196), Dim = new Color(150, 144, 134), Lit = new Color(70, 58, 38);

        static readonly Dictionary<string, string> PartNames = new Dictionary<string, string> {
            { "terrain", "Landscapes" }, { "textures", "Pictures" }, { "characters", "People and creatures" },
            { "ui", "Menus and fonts" }, { "audio", "Sounds and music" }, { "dialogue", "Dialogue" } };

        public bool Completed;
        // Tests: presses the first button by itself and saves a picture of each step here.
        public string AutoDir;

        readonly GraphicsDeviceManager graphics;
        SpriteBatch batch;
        Texture2D white;
        VectorFont font;
        Step step;
        string folder, source, message;
        string typed = "";
        List<Button> buttons = new List<Button>();
        int focus;
        AssetImport import;
        ImportJob job;
        volatile Exception fault;
        volatile bool converted;
        volatile bool asking;
        volatile string picked;   // from the folder window's thread; "" = cancelled
        KeyboardState keysBefore;
        MouseState mouseBefore;
        float stepTime;
        int pictures;

        public SetupWindow()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 960;
            graphics.PreferredBackBufferHeight = 600;
            IsMouseVisible = true;
            Window.Title = PlayerFolder.ProjectName;
            Window.AllowUserResizing = true;
        }

        // The game cannot begin yet: no copy of the original, or it is not converted.
        public static bool Needed()
        {
            return InstallLocator.Find() == null || !AssetImport.Finished();
        }

        protected override void LoadContent()
        {
            batch = new SpriteBatch(GraphicsDevice);
            white = new Texture2D(GraphicsDevice, 1, 1);
            white.SetData(new Color[] { Color.White });
            font = VectorFont.Load();
            if (font == null)
                throw new FileNotFoundException("The Fonts folder beside the program is missing. Unpack the whole download again.");
            Window.TextInput += Typed;
            Window.FileDrop += (o, e) => { if (e.Files.Length > 0) Pick(e.Files[0]); };
            Look();
        }

        void Look()
        {
            folder = InstallLocator.Find();
            source = InstallLocator.LastSource;
            Go(folder != null ? Step.Found : Step.Missing);
        }

        void Go(Step next)
        {
            step = next;
            stepTime = 0;
            focus = 0;
            buttons = new List<Button>();
            if (step == Step.Found)
            {
                Add("Start", Convert);
                Add("Other folder", Browse);
                Add("Quit", Exit);
            }
            else if (step == Step.Missing)
            {
                Add("Choose folder", Browse);
                Add("Quit", Exit);
            }
            else if (step == Step.Converting)
                Add("Cancel", () => job.Cancelled = true);
            else if (step == Step.Failed)
            {
                Add("Try again", Convert);
                Add("Other folder", Browse);
                Add("Quit", Exit);
            }
        }

        void Add(string text, Action press)
        {
            buttons.Add(new Button { Text = text, Press = press });
        }

        void Browse()
        {
            if (asking)
                return;
            asking = true;
            Thread t = new Thread(() =>
            {
                try
                {
                    picked = FolderDialog.Show("Where is Soulbringer installed?") ?? "";
                }
                catch (NotSupportedException)
                {
                    message = "Drag the folder onto this window, or type its path and press Enter.";
                }
                asking = false;
            });
            t.IsBackground = true;
            t.Start();
        }

        void Pick(string path)
        {
            if (step == Step.Converting || step == Step.Finished)
                return;
            string install = InstallLocator.FromPicked(path);
            if (install == null)
            {
                message = "That is not a Soulbringer folder. It must hold the folders data and levels.";
                return;
            }
            message = null;
            typed = "";
            folder = install;
            source = "your choice";
            InstallLocator.Choose(InstallLocator.ChosenFile(), install);
            Go(Step.Found);
        }

        void Typed(object sender, TextInputEventArgs e)
        {
            if (step != Step.Missing && step != Step.Found)
                return;
            if (e.Character != '\r')
                message = null;
            if (e.Character == '\b')
                typed = typed.Length > 0 ? typed.Substring(0, typed.Length - 1) : "";
            else if (!char.IsControl(e.Character) && (typed.Length > 0 || e.Character != ' '))
                typed += e.Character;
        }

        void Convert()
        {
            message = null;
            string dir = LevelLoader.AssetsDir();
            try
            {
                Directory.CreateDirectory(dir);
                long free = new DriveInfo(Path.GetFullPath(dir)).AvailableFreeSpace;
                if (free < AssetImport.NeededBytes)
                {
                    message = string.Format("The converted files need {0} GB, but only {1:F1} GB are free in {2}.",
                        AssetImport.NeededBytes >> 30, free / (double)(1L << 30), dir);
                    Go(Step.Failed);
                    return;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                message = e.Message;
                Go(Step.Failed);
                return;
            }
            fault = null;
            converted = false;
            import = new AssetImport();
            job = new ImportJob();
            AssetImport running = import;
            ImportJob messages = job;
            string game = folder;
            Thread t = new Thread(() =>
            {
                try
                {
                    // the log beside the converted files says what could not be read
                    using (StreamWriter log = new StreamWriter(Path.Combine(dir, "import.log")))
                    {
                        messages.Say = line => { lock (log) log.WriteLine(line); };
                        running.Run(new GameFileSystem(game), messages);
                    }
                }
                catch (Exception e)
                {
                    fault = e;
                }
                converted = true;
            });
            t.IsBackground = true;
            t.Start();
            Go(Step.Converting);
        }

        protected override void Update(GameTime time)
        {
            stepTime += (float)time.ElapsedGameTime.TotalSeconds;
            string p = picked;
            if (p != null)
            {
                picked = null;
                if (p.Length > 0)
                    Pick(p);
            }
            if (step == Step.Converting && converted)
            {
                converted = false;
                if (fault == null)
                {
                    Completed = true;
                    Go(Step.Finished);
                }
                else if (fault is OperationCanceledException)
                    Go(Step.Found);
                else
                {
                    message = fault.Message;
                    Go(Step.Failed);
                }
            }
            if (step == Step.Finished && stepTime > (AutoDir != null ? 0.4f : 0))
                Exit();

            KeyboardState keys = Keyboard.GetState();
            MouseState mouse = Mouse.GetState();
            if (IsActive)
            {
                for (int i = 0; i < buttons.Count; i++)
                    if (buttons[i].Box.Contains(mouse.Position) && mouse.Position != mouseBefore.Position)
                        focus = i;
                if (Hit(keys, Keys.Right) || Hit(keys, Keys.Tab))
                    focus = Math.Min(focus + 1, buttons.Count - 1);
                if (Hit(keys, Keys.Left))
                    focus = Math.Max(focus - 1, 0);
                Button pressed = null;
                if (Hit(keys, Keys.Enter) && !keys.IsKeyDown(Keys.LeftAlt) && buttons.Count > 0)
                {
                    if (typed.Length > 0)
                        Pick(typed);
                    else
                        pressed = buttons[focus];
                }
                if (mouse.LeftButton == ButtonState.Released && mouseBefore.LeftButton == ButtonState.Pressed)
                    pressed = buttons.Find(b => b.Box.Contains(mouse.Position));
                if (pressed != null)
                    pressed.Press();
            }
            keysBefore = keys;
            mouseBefore = mouse;
            if (AutoDir != null && stepTime > 0.6f && step == Step.Found)
                Convert();
            if (AutoDir != null && stepTime > 0.6f && (step == Step.Missing || step == Step.Failed))
                Exit();
            base.Update(time);
        }

        bool Hit(KeyboardState now, Keys k)
        {
            return now.IsKeyDown(k) && !keysBefore.IsKeyDown(k);
        }

        protected override void Draw(GameTime time)
        {
            int w = GraphicsDevice.PresentationParameters.BackBufferWidth, h = GraphicsDevice.PresentationParameters.BackBufferHeight;
            float u = Math.Min(w / 960f, h / 600f);
            GraphicsDevice.Clear(Back);
            batch.Begin();
            Rectangle panel = new Rectangle((int)(w / 2 - 420 * u), (int)(h / 2 - 250 * u), (int)(840 * u), (int)(500 * u));
            Box(panel, Panel, Line);
            float y = panel.Y + 26 * u;
            Text(PlayerFolder.ProjectName, 34, ref y, panel, Gold, u);
            y += 22 * u;
            if (step == Step.Missing)
            {
                Text("Your copy of Soulbringer was not found.", 21, ref y, panel, Plain, u);
                y += 12 * u;
                Text("This program plays the original game from its own files, so you need Soulbringer installed, for example from Steam or GOG.", 17, ref y, panel, Dim, u);
                y += 12 * u;
                Text("Choose the folder it is in, or drag that folder onto this window.", 17, ref y, panel, Plain, u);
            }
            else if (step == Step.Found)
            {
                Text("Your copy of Soulbringer was found (" + source + "):", 21, ref y, panel, Plain, u);
                y += 4 * u;
                Text(folder, 17, ref y, panel, Gold, u);
                y += 14 * u;
                Text("Its files are converted once before the first game. This takes a minute or so and " + (AssetImport.NeededBytes >> 30) + " GB of free space.", 17, ref y, panel, Dim, u);
                y += 8 * u;
                Text("Your original files are only read, never changed.", 17, ref y, panel, Dim, u);
            }
            else if (step == Step.Converting || step == Step.Finished)
            {
                string part;
                float done = step == Step.Finished ? 1 : import.Progress();
                if (step == Step.Finished || import.Current == null || !PartNames.TryGetValue(import.Current, out part))
                    part = step == Step.Finished ? "Ready" : "Starting";
                Text("Converting the game's files", 21, ref y, panel, Plain, u);
                y += 40 * u;
                Rectangle bar = new Rectangle(panel.X + (int)(60 * u), (int)y, panel.Width - (int)(120 * u), (int)(26 * u));
                Box(bar, Back, Line);
                int edge = Math.Max(2, (int)(3 * u));
                batch.Draw(white, new Rectangle(bar.X + edge, bar.Y + edge, (int)((bar.Width - 2 * edge) * done), bar.Height - 2 * edge), Gold);
                y += 44 * u;
                Text(part + ", " + (int)(done * 100) + " %", 17, ref y, panel, Dim, u);
            }
            else
                Text("The files could not be converted.", 21, ref y, panel, Plain, u);
            y += 16 * u;
            if (typed.Length > 0)
                Text("Folder: " + typed + "_", 17, ref y, panel, Gold, u);
            if (message != null)
                Text(message, 17, ref y, panel, new Color(236, 140, 110), u);

            float x = panel.X + panel.Width / 2f - (buttons.Count * 210 - 20) * u / 2;
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].Box = new Rectangle((int)x, (int)(panel.Bottom - 74 * u), (int)(190 * u), (int)(46 * u));
                Box(buttons[i].Box, i == focus ? Lit : Back, i == focus ? Gold : Line);
                font.Draw(batch, buttons[i].Text, 18 * u, buttons[i].Box, i == focus ? Gold : Plain, UiAlign.Centre);
                x += 210 * u;
            }
            batch.End();
            base.Draw(time);
            if (AutoDir != null)
                Picture(w, h);
        }

        void Box(Rectangle r, Color fill, Color edge)
        {
            batch.Draw(white, r, edge);
            batch.Draw(white, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), fill);
        }

        // Centred lines, broken at spaces (a path at any character) to the panel's width.
        void Text(string text, float size, ref float y, Rectangle panel, Color color, float u)
        {
            float width = panel.Width / u - 80;
            List<string> lines = new List<string>();
            string line = "";
            foreach (string word in text.Split(' '))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && font.Measure(longer, size) > width)
                {
                    lines.Add(line);
                    longer = word;
                }
                while (font.Measure(longer, size) > width)
                {
                    int n = longer.Length - 1;
                    while (n > 1 && font.Measure(longer.Substring(0, n), size) > width)
                        n--;
                    lines.Add(longer.Substring(0, n));
                    longer = longer.Substring(n);
                }
                line = longer;
            }
            lines.Add(line);
            foreach (string l in lines)
            {
                int height = (int)(size * 1.4f * u);
                font.Draw(batch, l, size * u, new Rectangle(panel.X, (int)y, panel.Width, height), color, UiAlign.Centre);
                y += height;
            }
        }

        // Test pictures: one per step, and one while the bar is under way.
        void Picture(int w, int h)
        {
            string name = step == Step.Converting ? (import.Progress() > 0.35f ? "converting" : null) : stepTime > 0.3f ? step.ToString().ToLowerInvariant() : null;
            if (name == null || (pictures & (1 << (int)step)) != 0)
                return;
            pictures |= 1 << (int)step;
            Color[] pixels = new Color[w * h];
            GraphicsDevice.GetBackBufferData(pixels);
            byte[] rgba = new byte[w * h * 4];
            for (int i = 0; i < pixels.Length; i++)
            {
                rgba[i * 4] = pixels[i].R;
                rgba[i * 4 + 1] = pixels[i].G;
                rgba[i * 4 + 2] = pixels[i].B;
                rgba[i * 4 + 3] = 255;
            }
            Directory.CreateDirectory(AutoDir);
            PngWriter.Write(Path.Combine(AutoDir, name + ".png"), w, h, rgba);
        }

        protected override void Dispose(bool disposing)
        {
            if (job != null)
                job.Cancelled = true;   // the window was closed under way: no stamp, so the next start converts again
            base.Dispose(disposing);
        }
    }
}
