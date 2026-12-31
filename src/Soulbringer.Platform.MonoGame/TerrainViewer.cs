// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Soulbringer.Formats.IO;
using System.Collections.Generic;
using Soulbringer.Formats.Level;
using Soulbringer.Actors;
using Soulbringer.Camera;
using Soulbringer.Audio;
using Soulbringer.DevTools;
using Soulbringer.Interaction;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;

namespace Soulbringer.Platform.MonoGame
{
    // MonoGame app showing a level's terrain and placed objects with a free camera, or rendering one PNG and exiting.
    // Window: 1920x1080 resizable, F11 or Alt+Enter toggles borderless fullscreen at the desktop resolution.
    // Free camera controls: WASD pan, Q/E or right-drag rotate, R/F pitch, mouse wheel zoom, T top-down,
    // Tab / Shift+Tab next/previous cam.dat shot (C back to the first), Esc quit.
    // With a PlaySession (Play): WASD walks the hero relative to the camera, Shift runs, Caps Lock toggles run,
    // holding the right mouse button turns the follow camera (cursor hidden and held), F1 toggles the free camera.
    // Script (headless check): a fixed WASD sequence at a fixed 1/60 s step, shots saved to ScriptShotDir.
    public class TerrainViewer : Game
    {
        GraphicsDeviceManager graphics;
        LevelTerrain level;
        TerrainMesh mesh;
        TerrainRenderer renderer;
        TerrainRenderer objectsOneSided;
        TerrainRenderer objectsTwoSided;
        public ObjectMesh Objects;   // placed models drawn on top of the terrain; may be null
        public OrbitCamera Camera = new OrbitCamera();
        public List<CameraNode> Nodes;   // the level's cam.dat shots; may be null
        int node = -1;
        public string ShotPath;
        public int ShotWidth = 1280;
        public int ShotHeight = 960;
        public Color Clear = new Color(0, 0, 0);
        // Options-screen settings shared with the UI (Ui.Flow.Settings) and the console; the host loads the persisted
        // ones (GameSettingsStore) into it. NF-030 retro look reads RetroLook / RetroHeight / Retro16Bit.
        public Soulbringer.Ui.GameSettings Settings = new Soulbringer.Ui.GameSettings();
        // Where the persisted options are written when they change (null: not saved, e.g. scripted runs).
        public string OptionsPath;
        RetroLookPass retroPass;
        bool lastF4;
        int lastWheel;
        int lastMouseX;
        bool lastT;
        bool lastTab;
        bool lastFull;
        string error;

        public PlaySession Play;           // null: terrain viewer only
        public WaterSurface Water;         // null: no liquid in the level
        WaterRenderer waterRenderer;
        CharacterRenderer heroRenderer;
        string heroDataDir;                // the hero stage heroRenderer was made for ("data/pcstage1/pcstage1")
        bool freeCam;
        bool lastF1;
        bool lastF6, lastF9;
        bool lastCaps;
        bool runToggle;
        bool dragging;
        int dragX, dragY;
        public List<ScriptStep> Script;     // scripted run; null for interactive play
        public string ScriptShotDir;
        public float ScriptShotEvery = 0.5f;
        int scriptStep;
        float scriptTime;
        float scriptTotal;
        float nextShot;
        int shotIndex;
        public List<string> ScriptLog = new List<string>();
        // Developer console (§ / `, docs/mechanics/console.md); play mode only. ConsoleCommands run at start
        // (--console) and leave the console open.
        public DevConsole DevConsole;
        public DevOptions Options = new DevOptions();
        public Soulbringer.Physics.CollisionWorld ShotCollision;
        CollisionOverlay collOverlay;
        public List<string> ConsoleCommands;
        ConsoleOverlay overlay;
        SpriteBatch hudBatch;
        bool lastEsc;
        // F2 / F3 brightness (DisplayGamma), applied to the finished frame in ApplyGamma.
        readonly DisplayGamma gamma = new DisplayGamma();
        BlendState gammaDarken, gammaBrighten;
        bool lastSpaceFf;
        float fpsTime;
        int fpsFrames;
        // Atmosphere (docs/mechanics/atmosphere.md): black distance fade and snow, play mode only; switched by
        // Options.FogEnabled / Options.SnowEnabled (--togglefog / --togglesnow).
        public Soulbringer.Atmosphere.DistanceFade Fade = new Soulbringer.Atmosphere.DistanceFade();
        public Soulbringer.Atmosphere.Weather Weather = new Soulbringer.Atmosphere.Weather();
        Texture2D white;   // letterbox bars and the script fade
        SnowRenderer snowRenderer;
        WeatherRenderer weatherRenderer;
        System.Diagnostics.Stopwatch frameClock = System.Diagnostics.Stopwatch.StartNew();
        int weatherOneSec;
        SparkleRenderer sparkleRenderer;
        // HUD and menus (UiOverlay, docs/mechanics/hud.md); play mode only. StartScreen: the first screen
        // (Title for interactive play, Game for scripted runs; --menu).
        public UiOverlay Ui;
        // Speech, portraits, choices, subtitles (DialogueOverlay, docs/mechanics/dialogue.md); play mode only.
        public DialogueOverlay Dialogue;
        AudioComponent dialogueAudio;
        // NF-034 / NF-035: the credits menu's movie (null when none plays) and the frontend music.
        MoviePlayer movie;
        Soulbringer.Audio.MenuMusic menuMusic = new Soulbringer.Audio.MenuMusic();
        string trailerWhy;
        bool trailerChecked;
        KeyboardState movieKeys;
        MouseState movieMouse;
        public Soulbringer.Ui.UiScreen StartScreen = Soulbringer.Ui.UiScreen.Game;
        public string StartCreditsPage;   // --menu licensing|remake-credits|original-credits: that credits page (NF-034)
        public bool StartQuitConfirm;   // --menu quit: open the title with the Quit confirmation up (shots)
        // Interaction, level exits, cursor, wheel zoom (docs/mechanics/interaction.md). LevelEntered runs after a
        // level switch has rebuilt the view (the host rebinds audio and places NPCs); Files loads the next level.
        public Soulbringer.Formats.IO.GameFileSystem Files;
        public Action<PlaySession> LevelEntered;
        public string TexturesDir = "assets/textures";
        CursorRenderer cursor;
        TerrainRenderer doorsOneSided;
        TerrainRenderer doorsTwoSided;
        Texture2D[] levelPages = new Texture2D[TerrainMesh.PageCount];
        int doorRevision = -1;
        TerrainRenderer itemsOneSided;
        TerrainRenderer itemsTwoSided;
        int itemRevision = -1;
        byte itemRegion;
        int levelRevision;
        int regionRevision;
        // Terrain quads are one-sided: the original drops a feature face whose screen-space winding is reversed
        // (gfx_fill_quad_triangles_from_points_lit_cull 0x50e870), so the back of a wall is never drawn.
        static readonly RasterizerState GroundItemCull = new RasterizerState {
            CullMode = CullMode.CullCounterClockwiseFace, DepthBias = -0.00001f, SlopeScaleDepthBias = -1
        };
        static readonly RasterizerState GroundItemTwoSided = new RasterizerState {
            CullMode = CullMode.None, DepthBias = -0.00001f, SlopeScaleDepthBias = -1
        };
        static readonly RasterizerState TerrainCull = RasterizerState.CullCounterClockwise;
        byte builtRegion;          // the region the terrain/object meshes were built for (Play.CurrentRegion)
        public InteractTarget Hover;
        bool lastLeft;
        bool lastE;
        int lastPlayWheel;
        // Script mouse: a virtual (640x480) cursor position and one-shot E / left-click presses.
        int scriptMouseX = -1, scriptMouseY = -1;
        int scriptPressedStep = -1;

        public TerrainViewer(LevelTerrain level, TerrainMesh mesh, int width, int height)
        {
            this.level = level;
            this.mesh = mesh;
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = width;
            graphics.PreferredBackBufferHeight = height;
            graphics.GraphicsProfile = GraphicsProfile.HiDef;
            graphics.PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8;   // stencil: TerrainRenderer second pass
            graphics.HardwareModeSwitch = false;   // fullscreen = borderless window at the desktop resolution
            IsMouseVisible = true;
            Window.AllowUserResizing = true;
            Window.ClientSizeChanged += OnResize;
            Window.Title = PlayerFolder.ProjectName + " - " + level.Directory;
        }

        // Jumps to a cam.dat shot: the free camera then orbits its look-at point.
        public void UseNode(int index)
        {
            CameraNode n = Nodes[index];
            node = index;
            Camera.SetLookAt(n.EyeX, n.EyeY, n.EyeZ, n.TargetX, n.TargetY, n.TargetZ);
            Camera.Lift = n.TargetZ - TerrainHeight.OnGround(level.Map, n.TargetX, n.TargetY);
            Window.Title = PlayerFolder.ProjectName + " - " + level.Directory + " - " + n.Name;
        }

        void OnResize(object sender, EventArgs e)
        {
            Rectangle r = Window.ClientBounds;
            if (graphics.IsFullScreen || r.Width <= 0 || r.Height <= 0)
                return;
            if (r.Width == graphics.PreferredBackBufferWidth && r.Height == graphics.PreferredBackBufferHeight)
                return;
            graphics.PreferredBackBufferWidth = r.Width;
            graphics.PreferredBackBufferHeight = r.Height;
            graphics.ApplyChanges();
        }

        void ToggleFullscreen()
        {
            if (graphics.IsFullScreen)
            {
                graphics.IsFullScreen = false;
                graphics.PreferredBackBufferWidth = 1920;
                graphics.PreferredBackBufferHeight = 1080;
            }
            else
            {
                graphics.PreferredBackBufferWidth = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Width;
                graphics.PreferredBackBufferHeight = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode.Height;
                graphics.IsFullScreen = true;
            }
            graphics.ApplyChanges();
        }

        // F11 / Alt+Enter: the same as the options screen's row, and saved like it.
        void FullscreenKey()
        {
            ToggleFullscreen();
            Settings.Fullscreen = graphics.IsFullScreen;
            Settings.ThisRun.Remove("fullscreen");
            SaveOptions();
            ShowDisplayOptions();
        }

        void ShowDisplayOptions()
        {
            Soulbringer.Ui.OptionsMenu menu = Ui != null ? Ui.Flow.Menu as Soulbringer.Ui.OptionsMenu : null;
            if (menu != null)
                menu.ShowDisplay();
        }

        // The window is still hidden here: a saved fullscreen starts without a smaller window first.
        protected override void Initialize()
        {
            if (Settings.Fullscreen)
                ToggleFullscreen();
            base.Initialize();
        }

        public string Error()
        {
            return error;
        }

        protected override void LoadContent()
        {
            renderer = new TerrainRenderer(GraphicsDevice, level, mesh);
            renderer.Rasterizer = TerrainCull;
            if (Objects != null)
            {
                // The original's faces are wound clockwise when seen from outside (Direct3D default).
                objectsOneSided = new TerrainRenderer(GraphicsDevice, level, Objects.OneSided);
                objectsOneSided.Rasterizer = RasterizerState.CullCounterClockwise;
                objectsTwoSided = new TerrainRenderer(GraphicsDevice, level, Objects.TwoSided);
            }
            if (Water != null)
                waterRenderer = new WaterRenderer(GraphicsDevice, renderer.LoadPage(level, WaterSurface.TexturePage));
            lastWheel = Mouse.GetState().ScrollWheelValue;
            if (Play != null)
            {
                SyncHeroModel();
                Play.HasShopUi = true;   // before the console's start commands (ShopPanel)
                Play.HasMapUi = true;    // DoHexStone opens the travel map
                StartConsole();
                StartUi();
                cursor = new CursorRenderer(GraphicsDevice, TexturesDir);
                if (cursor.Loaded())
                    IsMouseVisible = false;
                levelRevision = Play.LevelRevision;
                regionRevision = Play.RegionRevision;
                lastPlayWheel = Mouse.GetState().ScrollWheelValue;
                snowRenderer = new SnowRenderer(GraphicsDevice, renderer.LoadPage(level, Soulbringer.Atmosphere.Weather.TexturePage));
                weatherRenderer = new WeatherRenderer(GraphicsDevice, renderer.LoadPage(level, Soulbringer.Atmosphere.Weather.TexturePage),
                    renderer.LoadPage(level, Soulbringer.Atmosphere.Weather.StreakPage));
                sparkleRenderer = new SparkleRenderer(GraphicsDevice, renderer.LoadPage(level, Soulbringer.Items.GroundSparkles.TexturePage));
            }
        }

        void StartConsole()
        {
            AudioComponent audio = null;
            foreach (IGameComponent c in Components)
            {
                AudioComponent a = c as AudioComponent;
                if (a != null)
                    audio = a;
            }
            DevConsole = new DevConsole();
            // The component's LevelAudio is replaced on every level switch: commands look it up each time.
            GameCommands commands = GameCommands.Register(DevConsole, Play, () => audio != null ? audio.Audio : null, Options);
            commands.Settings = Settings;
            commands.SettingsChanged = SaveOptions;
            Dialogue = new DialogueOverlay(GraphicsDevice, LevelLoader.AssetsDir(), "english");
            if (Play.Script != null)
                Play.Script.Dialogue = Dialogue.Dialogue;
            dialogueAudio = audio;
            Soulbringer.Dialogue.DialogueCommands.Register(DevConsole, Dialogue.Dialogue);
            overlay = new ConsoleOverlay(Window, DevConsole);
            hudBatch = new SpriteBatch(GraphicsDevice);
            DevConsole.Print(PlayerFolder.ProjectName + " console. --help lists the commands; Esc or the key left of 1 closes.");
            if (ConsoleCommands != null)
            {
                foreach (string line in ConsoleCommands)
                {
                    if (line.StartsWith("@"))
                        deferredConsole.Add(line.Substring(1));   // run by a script step C, in order
                    else
                        DevConsole.Submit(line);
                }
                if (Script != null)
                {
                    foreach (string line in DevConsole.Lines)
                        System.Console.WriteLine("console: " + line);
                }
                if (Script == null)   // a scripted run would stay paused behind the open console
                    DevConsole.Open();
            }
        }

        void StartUi()
        {
            Ui = new UiOverlay(GraphicsDevice, LevelLoader.AssetsDir());
            Window.TextInput += Ui.OnTextInput;
            if (overlay != null) overlay.SuppressInput = () => Ui.Flow.IsEditingSaveName();
            Ui.Flow.Settings = Settings;
            ApplyUiSettings();
            Ui.Flow.TrailerUnavailable = TrailerUnavailable;
            Ui.Flow.SaveUnavailable = () => Soulbringer.World.SaveBlock.Reason(Play);
            Ui.Flow.OriginalCredits = OriginalCredits;
            Play.HasShopUi = true;
            if (StartScreen != Soulbringer.Ui.UiScreen.Game)
            {
                SyncUiData();
                if (StartScreen == Soulbringer.Ui.UiScreen.Credits)
                    Ui.Flow.Open(Soulbringer.Ui.UiScreen.Title);   // the credits menu sits on the title (Back, music)
                Ui.Flow.Open(StartScreen);
                Soulbringer.Ui.CreditsMenu credits = Ui.Flow.Menu as Soulbringer.Ui.CreditsMenu;
                if (credits != null && StartCreditsPage == "licensing")
                    credits.OpenLicensing();
                if (credits != null && StartCreditsPage == "remake")
                    credits.StartRoll(Soulbringer.Ui.FrontendData.ParseRoll(Soulbringer.Ui.FrontendData.Read(Soulbringer.Ui.FrontendData.RemakeCreditsFile),
                        Soulbringer.Ui.CreditsMenu.RollLineHeight), Soulbringer.Ui.CreditsMenu.Page.RemakeRoll);
                if (credits != null && StartCreditsPage == "original")
                {
                    Soulbringer.Dialogue.Epilogue o = OriginalCredits();
                    if (o != null)
                        credits.StartRoll(o, Soulbringer.Ui.CreditsMenu.Page.OriginalRoll);
                }
            }
            Soulbringer.Ui.TitleMenu title = Ui.Flow.Menu as Soulbringer.Ui.TitleMenu;
            if (StartQuitConfirm && title != null)
                title.Confirming = true;
        }

        // NF-034: the intro movie for the credits menu's Opening Cinematic (checked once).
        string TrailerPath()
        {
            return Files != null ? Files.Resolve("data/intro.bik") : null;
        }

        string TrailerUnavailable()
        {
            if (!trailerChecked)
            {
                trailerWhy = MoviePlayer.Unavailable(TrailerPath(), MoviePlayer.FindFfmpeg());
                trailerChecked = true;
            }
            return trailerWhy;
        }

        Soulbringer.Dialogue.Epilogue OriginalCredits()
        {
            if (Files == null)
                return null;
            Soulbringer.Dialogue.Epilogue e = new Soulbringer.Dialogue.Epilogue();
            e.LoadOriginalCredits(Files);
            return e;
        }

        void StartTrailer()
        {
            if (movie != null)
                movie.Dispose();
            movie = new MoviePlayer(GraphicsDevice, TrailerPath(), MoviePlayer.FindFfmpeg(), Settings.Music / 100.0f);
            movieKeys = Keyboard.GetState();
            movieMouse = Mouse.GetState();
            Log("trailer: " + (movie.Error ?? (movie.Width + "x" + movie.Height + " " + movie.Fps + " fps")));
        }

        // The movie runs until its end, a newly pressed key or a mouse button (video_bink_play_intro's key check).
        void UpdateMovie(float dt, KeyboardState k, MouseState m)
        {
            bool key = false;
            foreach (Keys pressed in k.GetPressedKeys())
            {
                if (!movieKeys.IsKeyDown(pressed))
                    key = true;
            }
            bool click = (m.LeftButton == ButtonState.Pressed && movieMouse.LeftButton == ButtonState.Released)
                || (m.RightButton == ButtonState.Pressed && movieMouse.RightButton == ButtonState.Released);
            movieKeys = k;
            movieMouse = m;
            if (key || click)
                movie.Skip();
            movie.Update(dt);
            if (!movie.Done)
                return;
            movie.Dispose();
            movie = null;
            Ui.Flow.TrailerDone();
        }

        // NF-035: rpg02 while a frontend screen is up and the note toggle is on (not under the movie).
        void UpdateMenuMusic(float dt)
        {
            if (Ui == null || dialogueAudio == null || dialogueAudio.Audio == null)
                return;
            dialogueAudio.Audio.FrontendHeld = Ui.Flow.InFrontend();
            menuMusic.Update(dt, dialogueAudio.Audio.Audio, dialogueAudio.Audio, Ui.Flow.InFrontend(),
                Settings.MenuMusic && movie == null, Settings.Music / 100.0f);
        }

        // HUD and menus: input (not while the console has the keyboard), settings, quit. True while a menu is up
        // (the game is paused then).
        bool UpdateUi(float dt, KeyboardState k, MouseState m, bool consoleBusy)
        {
            if (Ui == null)
                return false;
            if (movie != null)
            {
                UpdateMovie(dt, k, m);
                return true;
            }
            bool editingSaveName = Ui.Flow.IsEditingSaveName();
            SyncUiData();
            // GameOver (the end of the epilogue and of the bad ending): back to the front-end menu once the vignette has finished.
            if (Play != null && Play.Script != null && Play.Script.GameOverDue())
            {
                Play.Script.GameOverDone();
                Ui.Flow.ShowTitle();
                Log("gameover: title");
            }
            if (Ui.Flow.Screen != Soulbringer.Ui.UiScreen.Game)
                Play.World.Compass.Update(dt, Play.Level, new Soulbringer.Maths.Vec3(Play.Hero.X, Play.Hero.Y, Play.Hero.Z), Play.Camera.Eye, Play.Camera.Target);
            if (Script == null && !consoleBusy)
            {
                Viewport vp = GraphicsDevice.Viewport;
                Ui.HudHidden = !Options.HudEnabled;
                // I opens / closes the inventory screen.
                bool inv = k.IsKeyDown(Keys.I) || k.IsKeyDown(Keys.Tab);   // I or Tab toggle the inventory
                if (inv && !lastI)
                {
                    if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Game)
                        Ui.Flow.Open(Soulbringer.Ui.UiScreen.Inventory);
                    else if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Inventory)
                        Ui.Flow.Back();
                }
                lastI = inv;
                // C opens / closes the character screen (the original's key 0x202f55a = DIK_C, screen 2)
                bool chr = k.IsKeyDown(Keys.C);
                if (chr && !lastC)
                {
                    if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Game)
                        Ui.Flow.Open(Soulbringer.Ui.UiScreen.Character);
                    else if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Character)
                        Ui.Flow.Back();
                }
                lastC = chr;
                // J opens / closes the journal (manual p. 11)
                bool jr = k.IsKeyDown(Keys.J);
                if (jr && !lastJ)
                {
                    if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Game)
                        Ui.Flow.Open(Soulbringer.Ui.UiScreen.Journal);
                    else if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Journal)
                        Ui.Flow.Back();
                }
                lastJ = jr;
                // M opens / closes the world map (rebuild key, docs/mechanics/map.md B1)
                bool mp = k.IsKeyDown(Keys.M);
                if (mp && !lastM)
                {
                    if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Game)
                        Ui.Flow.OpenMap(null);
                    else if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Map && Ui.Flow.Menu is Soulbringer.Ui.MapScreen
                        && !((Soulbringer.Ui.MapScreen)Ui.Flow.Menu).IsTravel)
                    {
                        Soulbringer.Interaction.ItemActions.UiSound(Play, Soulbringer.Ui.MapScreen.SndClose);
                        Ui.Flow.Back();
                    }
                }
                lastM = mp;
                // K opens / closes the combo screen (NF-033; the original's key was M, which the world map took, NF-019)
                bool ck = k.IsKeyDown(Keys.K);
                if (ck && !lastK && !editingSaveName)
                {
                    if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Game)
                        Ui.Flow.OpenCombo(-1);
                    else if (Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Combo)
                        Ui.Flow.Back();
                }
                lastK = ck;
                // F6 quicksave / F9 quickload (rebuild feature NF-013, docs/formats/ui.md; the original's F5 / F6
                // opened the save / load screens, which stay reachable from the Esc game menu)
                bool f6 = k.IsKeyDown(Keys.F6), f9 = k.IsKeyDown(Keys.F9);
                // F4: NF-030 retro look on / off (saved like the options screen's row).
                bool f4 = k.IsKeyDown(Keys.F4);
                if (f4 && !lastF4 && !editingSaveName)
                {
                    Settings.RetroLook = !Settings.RetroLook;
                    Soulbringer.Play.PlayEvents.Emit("retro", Settings.RetroMode.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    SaveOptions();
                    ShowDisplayOptions();
                    Play.Post("Retro look " + (Settings.RetroLook ? "on" : "off"));
                }
                lastF4 = f4;
                if (saves != null && !editingSaveName)
                {
                    if (f6 && !lastF6)
                        QuickSaveNow();
                    else if (f9 && !lastF9)
                        QuickLoadNow();
                }
                lastF6 = f6;
                lastF9 = f9;
                Ui.Flow.DefaultSaveName = Play.Level.Directory + " " + DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
                Soulbringer.Ui.UiAction a = Ui.Update(dt, k, m, vp.Width, vp.Height, IsActive);
                if (a == Soulbringer.Ui.UiAction.QuitGame)
                    Exit();
                if (a == Soulbringer.Ui.UiAction.SettingsChanged)
                    OptionChanged();
                if (a == Soulbringer.Ui.UiAction.NewGame)
                    Play.NewGame();
                if (a == Soulbringer.Ui.UiAction.PlayTrailer)
                    StartTrailer();
                if (a == Soulbringer.Ui.UiAction.SaveGame || a == Soulbringer.Ui.UiAction.LoadGame)
                    SaveOrLoad(a == Soulbringer.Ui.UiAction.SaveGame, Ui.Flow.PendingSlot);
            }
            else if (Script != null && scriptStep < Script.Count && (Ui.Flow.Screen != Soulbringer.Ui.UiScreen.Game || ScriptPointerOnHud()))
            {
                // Script in a menu: the virtual cursor and the left button (L press, H held) drive the UI, so drag and
                // drop can be shot: "M500/40H:0.1,M560/40H:0.1,M560/40:0.1".
                ScriptStep st = Script[scriptStep];
                if (st.MouseX >= 0)
                {
                    scriptMouseX = st.MouseX;
                    scriptMouseY = st.MouseY;
                }
                int mx, my;
                ScriptMousePixels(out mx, out my);
                ButtonState b = st.Click || st.Hold ? ButtonState.Pressed : ButtonState.Released;
                // G (right button) and K (Esc) are held through the step: the UI reacts to the press edge once
                ButtonState rb = st.RightClick ? ButtonState.Pressed : ButtonState.Released;
                MouseState sm = new MouseState(mx, my, 0, b, ButtonState.Released, rb, ButtonState.Released, ButtonState.Released);
                List<Keys> keys = new List<Keys>();
                if (st.Shift)
                    keys.Add(Keys.LeftShift);
                if (st.Escape)
                    keys.Add(Keys.Escape);
                if (Ui.Update(PlaySession.TickSeconds, new KeyboardState(keys.ToArray()), sm, ShotWidth, ShotHeight, true) == Soulbringer.Ui.UiAction.SettingsChanged)
                    OptionChanged();
            }
            return editingSaveName || Ui.Paused();
        }

        // A level texture page for the UI's item models (shared with the item renderers).
        Texture2D UiPage(int page)
        {
            page &= TerrainMesh.PageCount - 1;
            if (levelPages[page] == null && renderer != null)
                levelPages[page] = renderer.LoadPage(level, page);
            return levelPages[page];
        }

        bool lastI, lastC, lastJ, lastM, lastK;
        Soulbringer.World.PlaceNames placeNames;
        Soulbringer.World.SaveService saves;

        // What the inventory and save screens show: the hero's inventory, the item names, the save slots.
        // The target's shown name: its archetype's cinfo.uni name (hud_draw_target_name 0x422590 -> npc_get_name
        // 0x44d064); missing text leaves the label empty.
        string TargetName(Soulbringer.Combat.Fighter f)
        {
            return Soulbringer.Dialogue.DialogueText.PersonName(f, Dialogue != null ? Dialogue.Dialogue.Text : null);
        }

        void SyncUiData()
        {
            if (Ui == null || Play == null)
                return;
            Ui.Flow.Inventory = Play.World.Player;
            Ui.Flow.World = Play.World;
            Ui.Flow.Hud.Compass = Play.World.Compass;
            Play.World.Compass.Refresh(Play.World.Player);
            // the HUD bars show the hero's HP / mana (the save's values; eating and potions change them)
            Ui.Flow.Hud.Vitals.Hp = Play.World.Hp;
            Ui.Flow.Hud.Vitals.HpMax = Play.World.HpMax;
            Ui.Flow.Hud.Vitals.Mana = Play.World.Mana;
            Ui.Flow.Hud.Vitals.ManaMax = Play.World.ManaMax;
            // the target bar: the hero's current melee target (combat-melee.md B4)
            Soulbringer.Combat.Fighter target = Play.Combat != null ? Play.Combat.Hero.Target : null;
            Ui.Flow.Hud.Vitals.HasTarget = target != null && !target.Dead;
            if (Ui.Flow.Hud.Vitals.HasTarget)
            {
                Ui.Flow.Hud.Vitals.TargetHp = target.Hp;
                Ui.Flow.Hud.Vitals.TargetHpMax = target.HpMax;
                Ui.Flow.Hud.Vitals.TargetName = TargetName(target);
            }
            Ui.Flow.Messages = Play.Messages;
            Ui.Flow.Items = Play.Items;
            Ui.Flow.ComboDamage = Play.Combat != null && Play.Combat.Moves != null ? Play.Combat.Moves.Damage : null;
            if (Dialogue != null && Dialogue.Dialogue.Text != null)
            {
                Soulbringer.Dialogue.DialogueText dt = Dialogue.Dialogue.Text;
                Ui.Flow.QuestText = delegate(string key) { string v; return dt.QuestLog.TryGetValue(key, out v) ? v : null; };
            }
            Soulbringer.Play.PlaySession play = Play;
            Ui.Flow.InventorySound = delegate(int id) { Soulbringer.Interaction.ItemActions.UiSound(play, id); };
            Ui.Flow.InventoryDrop = delegate(Soulbringer.Items.Item it) { Soulbringer.Interaction.ItemActions.DropAtHero(play, it); };
            Ui.Flow.HexStoreOpen = delegate() { return Soulbringer.Interaction.ItemActions.HexStoreOpen(play); };
            Ui.Flow.SendToHexStore = delegate(Soulbringer.Items.Item it) { return Soulbringer.Interaction.ItemActions.SendToHexStore(play, it); };
            Ui.Flow.CanCarry = delegate(Soulbringer.Items.Item it) { return Soulbringer.Interaction.ItemActions.CanCarry(play, it); };
            Ui.Flow.PostMessage = delegate(string t) { play.Post(t); };
            Ui.Flow.CarryLimit = delegate() { return Soulbringer.Interaction.ItemActions.CarryLimit(play.World.EffectiveStrength()); };
            // the HUD item selector and action column (docs/mechanics/hud-actions.md)
            Soulbringer.Ui.Hud hud = Ui.Flow.Hud;
            hud.Inv = Play.World.Player;
            hud.Catalog = Play.Items;
            hud.Flags = Play.World.Flags;
            if (hud.Items != Play.World.HudItems)
            {
                hud.Items = Play.World.HudItems;   // the selection saves with the world (ADSTART)
                hud.Refresh();
            }
            hud.Icons = Ui.Flow.Icons;
            hud.Mana = Play.World.Mana;
            hud.Vitals.Placeholder = false;   // the bars show the hero's real hp / mana
            hud.Cancel = delegate() { play.ArmedAction = null; if (play.Combat != null) { play.Combat.PendingRanged = null; play.Combat.PendingSpell = null; } };
            hud.RunCombo = delegate(int slot)
            {
                bool done = play.Combat != null && play.Combat.HeroRunCombo(slot);
                Log("combo " + slot + (done ? " queued " + play.Combat.Hero.Queue.Count : " refused"));
                return done;
            };
            hud.Run = delegate(Soulbringer.Formats.Items.ActionDef a)
            {
                bool done = Soulbringer.Interaction.HudActions.Run(play, a);
                Log("hud action " + a.Id + " " + a.Item + (done ? " done: hp " + play.World.Hp + "/" + play.World.HpMax + ", mana " + play.World.Mana + (play.ArmedAction != null ? ", armed" : "") : " not usable yet"));
                return done;
            };
            if (Soulbringer.Interaction.KeyUse.SfxTypes.Count == 0 && Files != null && Files.Exists("data/doorsfx.dat"))
                Soulbringer.Interaction.KeyUse.LoadSfxTypes(Files.ReadAllText("data/doorsfx.dat"));
            Ui.Flow.UseItemAction = delegate(Soulbringer.Formats.Items.ActionDef a)
            {
                bool done = Soulbringer.Interaction.HudActions.Run(play, a);
                Log("item action " + a.Id + " " + a.Item + (done ? " used: hp " + play.World.Hp + "/" + play.World.HpMax + ", mana " + play.World.Mana : " not ported"));
                return done;
            };
            Ui.Flow.ItemInfoOpened = delegate(Soulbringer.Items.Item it)
            {
                if (Soulbringer.Interaction.ReadScreen.Open(play, it))
                    Log("read screen " + it.Def.Name + ": " + Soulbringer.Interaction.ReadScreen.VignetteFor(it.Def.Name));
            };
            Play.HasShopUi = true;
            if (Ui.Flow.Fig == null && Files != null && Files.Exists("data/fig.dat"))
                Ui.Flow.Fig = Soulbringer.Ui.PaperDoll.Parse(Files.ReadAllText("data/fig.dat"));
            if (Ui.Flow.DollOutlines == null && Files != null)
                Ui.Flow.DollOutlines = Soulbringer.Ui.PaperDollOutline.FromFiles(Files);
            if (Ui.Flow.Icons == null && Files != null)
            {
                Ui.Flow.Icons = new Soulbringer.Ui.ItemIcons(Files, Play.Models);
                Ui.SetPageSource(UiPage);
            }
            if (Ui.Flow.Icons != null)
                Ui.Flow.Icons.Models = Play.Models;
            Ui.Flow.MapSetup = SetupMap;
            if (Ui.Flow.ShopPortrait == null && Dialogue != null)
                Ui.Flow.ShopPortrait = npc => Dialogue.Dialogue.Speakers.PortraitForPerson(npc);
            if (Play.PendingHexStone != null && Play.PendingLevel == null)   // after a pending level switch (a load)
            {
                Ui.Flow.OpenMap(Play.PendingHexStone);
                Play.PendingHexStone = null;
            }
            Play.HexMapOpen = Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Map;
            if (Ui.Flow.MapTravel != null)
            {
                Log("map: travel " + Ui.Flow.MapTravel);
                Play.UseTeleMessage(Ui.Flow.MapTravel);
                Ui.Flow.MapTravel = null;
            }
            if (Play.PendingSpellPanel >= 0)
            {
                Ui.Flow.OpenSpellBook(Play.PendingSpellPanel);
                Play.PendingSpellPanel = -1;
            }
            if (Play.PendingShop != null)
            {
                Ui.Flow.OpenShop(Play.PendingShop, Play.PendingShopNpc, Play.PendingShopMode);
                Play.PendingShop = null;
            }
            Play.ShopOpen = Ui.Flow.Screen == Soulbringer.Ui.UiScreen.Shop;
            if (saves == null && Files != null)
            {
                saves = Soulbringer.World.SaveService.FromEnvironment(Files);
                Ui.Flow.Slots = saves.ReadIndex();
                Ui.Flow.SaveEntries = saves.ReadEntries();
                Ui.Flow.NextSaveSlot = saves.NextSlot();
            }
        }

        // The map's level-dependent parts: the hero marker (WorldMapPlacement), place names, panel tips.
        void SetupMap(Soulbringer.Ui.MapScreen map)
        {
            if (placeNames == null)
                placeNames = Soulbringer.World.PlaceNames.Load(Files);
            Soulbringer.Play.PlaySession play = Play;
            map.PlaceName = placeNames.Of;
            map.Panel = play.PanelString;
            map.CurrentLevel = play.Level != null ? play.Level.Directory : null;
            Soulbringer.World.HexStone own = play.World.HexStones.OnLevel(map.CurrentLevel);
            Soulbringer.Formats.Level.PointRecord sp = own != null ? play.FindPoint(own.Point) : null;
            Soulbringer.Ui.WorldMapPlacement.Spot at = Soulbringer.Ui.WorldMapPlacement.Locate(play.World.HexStones, map.CurrentLevel,
                play.Hero.X, play.Hero.Y, play.Hero.Heading, sp != null, sp != null ? sp.X + sp.W * 0.5f : 0, sp != null ? sp.Y + sp.H * 0.5f : 0);
            if (at.Found)
            {
                map.HeroShown = true;
                map.HeroEarth = at.Earth;
                map.HeroX = at.X;
                map.HeroY = at.Y;
                map.HeroHeading = at.Angle;
                string name = placeNames.Of(at.Stone.Point) ?? at.Stone.Name;
                map.HeroPlace = at.AtOwnStone ? name : "Near " + name;
                if (!map.IsTravel)
                    map.Earth = at.Earth;
                map.CentreOn(at.X, at.Y);
            }
            Log("map: " + (map.IsTravel ? "travel at " + map.AtStone : "world map") + ", level " + map.CurrentLevel
                + (at.Found ? string.Format(System.Globalization.CultureInfo.InvariantCulture, ", hero at {0:F0},{1:F0} ({2})", at.X, at.Y, map.HeroPlace) : ", hero not placed"));
        }

        // Script in game with the virtual cursor on the HUD frame: the HUD gets the clicks (item selector, actions).
        bool ScriptPointerOnHud()
        {
            if (scriptMouseX < 0 && (scriptStep >= Script.Count || Script[scriptStep].MouseX < 0))
                return false;
            int mx, my;
            int sx = scriptMouseX, sy = scriptMouseY;
            if (Script[scriptStep].MouseX >= 0)
            {
                scriptMouseX = Script[scriptStep].MouseX;
                scriptMouseY = Script[scriptStep].MouseY;
            }
            ScriptMousePixels(out mx, out my);
            scriptMouseX = sx;
            scriptMouseY = sy;
            return Ui.PointerOnHud(ShotWidth, ShotHeight, mx, my);
        }

        // Save / load menu slot clicked (docs/formats/savegame.md 6).
        void SaveOrLoad(bool save, int slot)
        {
            if (saves == null || slot < 0)
                return;
            string error;
            if (save)
            {
                string name = Ui.Flow.PendingSaveName;
                if (saves.Save(Play, slot, name, out error))
                    Play.Post("Game saved");
                else
                    Play.Post(error);
                Log(error != null ? error : "saved slot " + slot + " to " + saves.SaveDir);
            }
            else
            {
                Soulbringer.World.WorldState w = saves.Load(Play.Files, Play.Items, slot, out error);
                if (w == null)
                    Play.Post(error);
                else
                    Play.LoadWorld(w);
                Log(error != null ? error : "loading slot " + slot + ": " + w.Level);
            }
            RefreshSaveLists();
        }

        void RefreshSaveLists()
        {
            Ui.Flow.Slots = saves.ReadIndex();
            Ui.Flow.SaveEntries = saves.ReadEntries();
            Ui.Flow.NextSaveSlot = saves.NextSlot();
        }

        // Options -> the game, at the start and after a change: always run, volumes, fullscreen.
        void ApplyUiSettings()
        {
            Soulbringer.Ui.GameSettings s = Ui.Flow.Settings;
            Play.Hero.Params.AlwaysRun = s.AlwaysRun;
            foreach (IGameComponent c in Components)
            {
                AudioComponent a = c as AudioComponent;
                if (a != null && a.Audio != null && a.Audio.Settings != null)
                {
                    s.ApplyVolumes(a.Audio.Settings);
                    a.Audio.SettingsChanged();   // the music that is playing too
                }
            }
            if (s.Fullscreen != graphics.IsFullScreen)
                ToggleFullscreen();
        }

        // A row of the options screen, or the title's music note.
        void OptionChanged()
        {
            ApplyUiSettings();
            SaveOptions();
        }

        // Writes options.ini when the host gave a path.
        void SaveOptions()
        {
            if (OptionsPath != null)
                Soulbringer.Ui.GameSettingsStore.Save(Settings, OptionsPath);
        }

        // The 3D scene into the UI's world viewport (all of the screen, or the Classic frame's view); nothing
        // while a menu covers the screen.
        void DrawScene3D(int width, int height)
        {
            if (Ui != null && Ui.Paused())
                return;
            Viewport full = GraphicsDevice.Viewport;
            Rectangle r = Ui != null ? Ui.WorldViewport(width, height) : new Rectangle(0, 0, width, height);
            // NF-030 retro look: the view into a low-resolution target, point-scaled back over r (RetroLookPass).
            bool retro = Settings.RetroLook && r.Width > 0 && r.Height > 0;
            if (retro)
            {
                if (retroPass == null)
                    retroPass = new RetroLookPass(GraphicsDevice);
                retroPass.Begin(r, Settings.RetroHeight, Clear);
            }
            else
                GraphicsDevice.Viewport = new Viewport(r.X, r.Y, r.Width, r.Height);
            Matrix view, projection;
            Vector3 eye;
            CameraMatrices(r.Width, r.Height, out view, out projection, out eye);
            DrawWorld(view, projection);
            DrawCharacters(eye, view, projection);
            DrawWater(view, projection);
            DrawFadedOccluders(view, projection);
            if (retro)
                retroPass.End(Settings.Retro16Bit, Clear);
            GraphicsDevice.Viewport = full;
            // game_run_frame (0x5edbd4): widescreen hides widgets, not their FX simulation.
            if (Play != null && Play.Combat != null && (Ui == null || !Ui.Paused()) &&
                (Play.Script == null || !Play.Script.Widescreen))
            {
                if (floatingNumberRenderer == null)
                    floatingNumberRenderer = new FloatingNumberRenderer(GraphicsDevice, LevelLoader.AssetsDir());
                floatingNumberRenderer.Draw(hudBatch, Play.Combat.Numbers, new Viewport(r.X, r.Y, r.Width, r.Height),
                    view, projection, width, height);
            }
        }

        FloatingNumberRenderer floatingNumberRenderer;

        // Freecam on/off from F1 or the console's --freecam.
        void SyncFreeCam()
        {
            if (Options.FreeCam == freeCam)
                return;
            freeCam = Options.FreeCam;
            if (freeCam)
            {
                Camera.SetLookAt(Play.Camera.Eye.X, Play.Camera.Eye.Y, Play.Camera.Eye.Z,
                    Play.Camera.Target.X, Play.Camera.Target.Y, Play.Camera.Target.Z);
                Camera.Lift = 100;
            }
        }

        // Play controls: keyboard/mouse (or the script) into the PlaySession.
        void UpdatePlay(float dt, KeyboardState k, MouseState m)
        {
            MoveInput move = new MoveInput();
            CameraInput cam = new CameraInput();
            if (Script != null)
            {
                dt = PlaySession.TickSeconds;
                ScriptStep step = Script[scriptStep];
                move = step.Move;
                ScriptInteract(step);
                cam.YawDelta = step.YawCountsPerSecond * dt;
                scriptTime += dt;
                scriptTotal += dt;
                if (scriptTime >= step.Seconds)
                {
                    scriptTime -= step.Seconds;
                    scriptStep++;
                    if (scriptStep >= Script.Count)
                    {
                        Play.Update(dt, move, cam);
                        if (Water != null) Water.Update(dt);
                        Log("end");
                        Exit();
                        return;
                    }
                }
                Play.Update(dt, move, cam);
                if (Water != null) Water.Update(dt);
                FollowLevel();
                return;
            }
            if (k.IsKeyDown(Keys.W)) move.Forward += 1;
            if (k.IsKeyDown(Keys.S)) move.Forward -= 1;
            if (k.IsKeyDown(Keys.D)) move.Right += 1;
            if (k.IsKeyDown(Keys.A)) move.Right -= 1;
            bool caps = k.IsKeyDown(Keys.CapsLock);
            if (caps && !lastCaps)
                runToggle = !runToggle;
            lastCaps = caps;
            move.Run = (k.IsKeyDown(Keys.LeftShift) || k.IsKeyDown(Keys.RightShift)) != runToggle;
            // The original camera keys (manual p. 8-9): numpad 2 behind, 8 in front, 4 / 6 turn, Z zoom while held.
            cam.Behind = k.IsKeyDown(Keys.NumPad2);
            cam.Front = k.IsKeyDown(Keys.NumPad8);
            cam.TurnLeft = k.IsKeyDown(Keys.NumPad4);
            cam.TurnRight = k.IsKeyDown(Keys.NumPad6);
            cam.ZoomHeld = k.IsKeyDown(Keys.Z);
            UpdateInteraction(k, m);
            // Right button held: turn the camera; the cursor is hidden and held where the drag started.
            if (m.RightButton == ButtonState.Pressed && IsActive)
            {
                if (!dragging)
                {
                    dragging = true;
                    dragX = m.X;
                    dragY = m.Y;
                    IsMouseVisible = false;
                }
                else
                {
                    cam.YawDelta = m.X - dragX;
                    if (m.X != dragX || m.Y != dragY)
                        Mouse.SetPosition(dragX, dragY);
                }
            }
            else if (dragging)
            {
                dragging = false;
                IsMouseVisible = cursor == null || !cursor.Loaded();
            }
            Play.Update(dt, move, cam);
            FollowLevel();
        }

        Soulbringer.Ui.VirtualScreen TagPlacement(int width, int height)
        {
            Soulbringer.Ui.VirtualScreen v = Soulbringer.Ui.VirtualScreen.Centred(width, height);
            v.OffsetX = v.OffsetY = 0;
            return v;
        }

        InteractTarget UpdateItemTags(MouseState mouse)
        {
            if (Ui == null) return new InteractTarget();
            Ui.ItemTags.Begin(Play, Ui.Input, dragging || freeCam || !IsActive || Ui.Paused() ||
                (Dialogue != null && Dialogue.TakesMouse()));
            int width = GraphicsDevice.Viewport.Width, height = GraphicsDevice.Viewport.Height;
            Rectangle r = Ui.WorldViewport(width, height);
            Soulbringer.Ui.VirtualScreen v = TagPlacement(width, height);
            Soulbringer.Ui.UiRect bounds = new Soulbringer.Ui.UiRect(r.X / v.Scale, r.Y / v.Scale,
                r.Right / v.Scale, r.Bottom / v.Scale);
            if (!Ui.HudHidden)
            {
                Soulbringer.Ui.VirtualScreen hud = Ui.Placement(width, height);
                float hx = hud.ToScreenX(536) / v.Scale, hy = hud.ToScreenY(420) / v.Scale;
                Ui.ItemTags.Reserved.Add(new Soulbringer.Ui.UiRect(hx, 0, width / v.Scale, height / v.Scale));
                Ui.ItemTags.Reserved.Add(new Soulbringer.Ui.UiRect(0, hy, width / v.Scale, height / v.Scale));
            }
            Viewport vp = new Viewport(r);
            Matrix view = Matrix.CreateLookAt(TerrainRenderer.ToXna(Play.Camera.Eye),
                TerrainRenderer.ToXna(Play.Camera.Target), Vector3.Up);
            Matrix projection = Matrix.CreatePerspectiveFieldOfView(CameraSettings.FovY,
                (float)r.Width / r.Height, CameraSettings.Near, CameraSettings.Far);
            if (Ui.ItemTags.Enabled)
                foreach (WorldThingMesh mesh in Play.ItemMeshes)
                {
                    Vector3 point = vp.Project(new Vector3((mesh.MinX + mesh.MaxX) / 2,
                        mesh.MaxZ, (mesh.MinY + mesh.MaxY) / 2), projection, view, Matrix.Identity);
                    if (point.Z < 0 || point.Z > 1 || !float.IsFinite(point.X) || !float.IsFinite(point.Y)) continue;
                    if (Ui.PointerOnHud(width, height, (int)point.X, (int)point.Y)) continue;
                    Ui.ItemTags.Add(Play, mesh, point.X / v.Scale, point.Y / v.Scale, bounds,
                        Ui.Flow.Fonts.Get(Soulbringer.Ui.UiFonts.Hud), Options.FogEnabled ? Fade : null);
                }
            Soulbringer.Ui.UiInput input = Ui.Input;
            input.PointerX = mouse.X / v.Scale;
            input.PointerY = mouse.Y / v.Scale;
            return Ui.ItemTags.Hit(input);
        }

        // Hover, left click, E and the wheel (interactive play).
        void UpdateInteraction(KeyboardState k, MouseState m)
        {
            int wheel = m.ScrollWheelValue;
            if (wheel != lastPlayWheel && IsActive)
                Play.Camera.StepZoom((wheel - lastPlayWheel) / 120 != 0 ? (wheel - lastPlayWheel) / 120 : Math.Sign(wheel - lastPlayWheel));
            lastPlayWheel = wheel;
            Hover = dragging || !IsActive ? new InteractTarget() : PickAt(m.X, m.Y);
            Play.PickUpOne = k.IsKeyDown(Keys.LeftShift) || k.IsKeyDown(Keys.RightShift);
            bool left = m.LeftButton == ButtonState.Pressed && IsActive;
            bool worldInput = !dragging && IsActive &&
                (Play.Script == null || !Play.Script.WorldClicksLocked()) &&
                (Ui == null || (!Ui.Paused() && !Ui.PointerOnHud(GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height, m.X, m.Y)));
            // A press the UI (menu, popup, HUD, dialogue) consumed never reaches the world, even once it closed.
            if (!left) dialogueCaptured = false;
            if ((Ui != null && Ui.Flow.PointerCaptured) || dialogueCaptured)
                Play.GroundClick.BlockPress(left);
            InteractTarget tag = UpdateItemTags(m);
            // An armed spell/missile aims at persons or the ground: an item label over a corpse must not take the click.
            bool aiming = Play.Combat != null && (Play.Combat.PendingSpell != null || Play.Combat.PendingRanged != null);
            InteractTarget clickTarget = tag.IsNone() || aiming ? Hover : tag;
            Play.GroundClick.Pointer(Play, left, worldInput, clickTarget,
                Environment.TickCount64 / 1000.0, Play.PickUpOne, k.CapsLock);
            if (left && !lastLeft && worldInput && !Play.GroundClick.PressBlocked && !clickTarget.IsNone() &&
                (clickTarget.Kind != InteractKind.Ground || Interactor.CursorFor(Play, clickTarget) != CursorMode.Normal))
                ClickWorld(clickTarget);
            lastLeft = left;
            bool e = k.IsKeyDown(Keys.E);
            if (e && !lastE)
                Interactor.Activate(Play, Interactor.Nearest(Play));
            lastE = e;
            CombatKeys(k);
            if (cursor != null)
            {
                cursor.Update((float)TargetElapsedTime.TotalSeconds, Interactor.CursorFor(Play, Hover), left);
                cursor.Label = Hover.IsNone() ? null : Hover.Name;
            }
        }

        // Melee keys (docs/mechanics/combat-melee.md B4; rebindable defaults): Q draws / sheathes, F runs the HUD's
        // selected action slot (the original's "used by default in combat"), Ctrl+1..0 run combo slots 0..9.
        // 1..5 (the HUD's action slots) are handled by the UI.
        void CombatKeys(KeyboardState k)
        {
            if (Play.Combat == null || !IsActive)
                return;
            bool q = k.IsKeyDown(Keys.Q), f = k.IsKeyDown(Keys.F);
            if (q && !lastQ)
                Play.Combat.HeroToggleDraw();
            if (f && !lastF && Ui != null)
            {
                Ui.Flow.Hud.Refresh();
                Ui.Flow.Hud.Activate(Ui.Flow.Hud.SelectedSlot);
            }
            lastQ = q;
            lastF = f;
            // Targeting, the original's arrow keys (combat_target_poll_keys 0x463920): Up nearest enemy, Down clear,
            // Left / Right previous / next by bearing.
            bool up = k.IsKeyDown(Keys.Up), down = k.IsKeyDown(Keys.Down);
            bool lk = k.IsKeyDown(Keys.Left), rk = k.IsKeyDown(Keys.Right);
            if (up && !lastUp) Play.Combat.SelectNearest();
            if (down && !lastDown) Play.Combat.ClearTarget();
            if (lk && !lastLeftKey) Play.Combat.CycleTarget(-1);
            if (rk && !lastRightKey) Play.Combat.CycleTarget(1);
            lastUp = up; lastDown = down; lastLeftKey = lk; lastRightKey = rk;
            bool ctrl = k.IsKeyDown(Keys.LeftControl) || k.IsKeyDown(Keys.RightControl);
            Keys[] digits = { Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0 };
            for (int i = 0; i < digits.Length; i++)
            {
                bool d = ctrl && k.IsKeyDown(digits[i]);
                if (d && !lastCombo[i] && Ui != null)
                    Ui.Flow.Hud.ActivateSequence(i);   // hud_hotkey_slot(5 + i): run, then select
                lastCombo[i] = d;
            }
        }

        // A world click. A person in combat: the first click targets it, a click on the current target uses the
        // HUD's selected action slot on it (ui_handle_world_mouse_click 0x58a820).
        void ClickWorld(InteractTarget t)
        {
            if (t.Kind == InteractKind.Fighter && Play.Combat != null && Play.Combat.Hero.Target == t.Fighter && Play.Combat.PendingRanged == null && Play.Combat.PendingSpell == null && Ui != null)
            {
                Ui.Flow.Hud.Refresh();
                Ui.Flow.Hud.Activate(Ui.Flow.Hud.SelectedSlot);
                return;
            }
            Interactor.Activate(Play, t);
        }

        bool lastQ, lastF, lastUp, lastDown, lastLeftKey, lastRightKey;
        List<string> deferredConsole = new List<string>();   // --console lines starting with @
        bool[] lastCombo = new bool[10];

        // Script: M<x>/<y> moves the virtual cursor, E uses the nearest thing, L clicks at the cursor (once per step).
        void ScriptInteract(ScriptStep step)
        {
            if (step.MouseX >= 0)
            {
                scriptMouseX = step.MouseX;
                scriptMouseY = step.MouseY;
            }
            int mx, my;
            ScriptMousePixels(out mx, out my);
            Hover = scriptMouseX >= 0 ? PickAt(mx, my, ShotWidth, ShotHeight) : new InteractTarget();
            if (cursor != null)
            {
                cursor.Update(PlaySession.TickSeconds, Interactor.CursorFor(Play, Hover), step.Click);
                cursor.Label = Hover.IsNone() ? null : Hover.Name;
            }
            if (scriptPressedStep == scriptStep)
                return;
            scriptPressedStep = scriptStep;
            if (step.Console && deferredConsole.Count > 0)
            {
                string line = deferredConsole[0];
                deferredConsole.RemoveAt(0);
                int before = DevConsole.Lines.Count;
                DevConsole.Submit(line);
                for (int i = before; i < DevConsole.Lines.Count; i++)
                    Log("console: " + DevConsole.Lines[i]);
            }
            if (step.Draw && Play.Combat != null)
            {
                Log("draw/sheathe");
                Play.Combat.HeroToggleDraw();
            }
            if (step.Slot >= 0 && Ui != null)
            {
                Ui.Flow.Hud.Refresh();
                Ui.Flow.Hud.Activate(step.Slot);
                Log("slot " + (step.Slot + 1) + " queue=" + (Play.Combat != null ? Play.Combat.Hero.Queue.Count : 0));
            }
            if (step.Interact)
            {
                InteractTarget t = Interactor.Nearest(Play);
                Log("E -> " + (t.IsNone() ? "nothing" : t.Name));
                Interactor.Activate(Play, t);
            }
            if (step.Click)
            {
                Log("click -> " + (Hover.IsNone() ? "nothing" : Hover.Name));
                ClickWorld(Hover);
            }
            if (step.SkipCutscene && Play.Script != null)
            {
                Log("skip cutscene");
                Play.Script.Skip();
            }
            if (step.Inventory && Ui != null)
            {
                SyncUiData();
                Ui.Flow.Open(Soulbringer.Ui.UiScreen.Inventory);
                Log("inventory: gold " + Play.World.Player.Gold + ", " + Play.World.Player.UsedSlots() + " items");
            }
            if (step.Map && Ui != null)
            {
                SyncUiData();
                Ui.Flow.OpenMap(null);
            }
            if (step.QuickSave && saves != null)
                QuickSaveNow();
            if (step.QuickLoad && saves != null)
                QuickLoadNow();
        }

        void QuickSaveNow()
        {
            string msg = Soulbringer.World.QuickSave.Save(saves, Play, Ui.Flow);
            if (msg == null)
                return;
            Play.Post(msg);
            Log(msg + " (" + saves.SaveDir + ")");
            RefreshSaveLists();
        }

        void QuickLoadNow()
        {
            string msg;
            Soulbringer.World.WorldState w = Soulbringer.World.QuickSave.Load(saves, Play, Ui.Flow, out msg);
            if (w != null)
            {
                Play.LoadWorld(w);
                Log("quickload: " + w.Level);
            }
            else if (msg != null)
                Play.Post(msg);
        }

        void ScriptMousePixels(out int x, out int y)
        {
            if (Ui != null && (Ui.Flow.Screen != Soulbringer.Ui.UiScreen.Game || Soulbringer.Ui.Hud.OnFrame(scriptMouseX, scriptMouseY)))
            {
                // menus, and in game a point on the HUD frame (x >= 536 or y >= 420): the virtual cursor maps through
                // the UI's own placement (bottom-aligned panels, the right-anchored widescreen HUD)
                Soulbringer.Ui.VirtualScreen v = Ui.Placement(ShotWidth, ShotHeight);
                x = (int)v.ToScreenX(scriptMouseX);
                y = (int)v.ToScreenY(scriptMouseY);
                return;
            }
            float s = Math.Min((float)ShotWidth / ConsoleOverlay.VirtualWidth, (float)ShotHeight / ConsoleOverlay.VirtualHeight);
            x = (int)((ShotWidth - ConsoleOverlay.VirtualWidth * s) * 0.5f + scriptMouseX * s);
            y = (int)((ShotHeight - ConsoleOverlay.VirtualHeight * s) * 0.5f + scriptMouseY * s);
        }

        InteractTarget PickAt(int x, int y)
        {
            Viewport vp = GraphicsDevice.Viewport;
            return PickAt(x, y, vp.Width, vp.Height);
        }

        // The view ray through window pixel (x, y) of the follow camera, against doors and characters.
        // Over the HUD nothing is picked; in Classic mode the 3D view is the UI's world viewport.
        InteractTarget PickAt(int x, int y, int width, int height)
        {
            if (freeCam || Play == null)
                return new InteractTarget();
            if (Ui != null)
            {
                if (Ui.Paused() || Ui.PointerOnHud(width, height, x, y))
                    return new InteractTarget();
                Rectangle r = Ui.WorldViewport(width, height);
                return PickInView(x - r.X, y - r.Y, r.Width, r.Height);
            }
            return PickInView(x, y, width, height);
        }

        InteractTarget PickInView(int x, int y, int width, int height)
        {
            Vector3 eye = TerrainRenderer.ToXna(Play.Camera.Eye);
            Matrix view = Matrix.CreateLookAt(eye, TerrainRenderer.ToXna(Play.Camera.Target), Vector3.Up);
            Matrix proj = Matrix.CreatePerspectiveFieldOfView(CameraSettings.FovY, (float)width / height,
                CameraSettings.Near, CameraSettings.Far);
            Viewport vp = new Viewport(0, 0, width, height);
            Vector3 near = vp.Unproject(new Vector3(x, y, 0), proj, view, Matrix.Identity);
            Vector3 far = vp.Unproject(new Vector3(x, y, 1), proj, view, Matrix.Identity);
            Vector3 d = Vector3.Normalize(far - near);
            return Interactor.Pick(Play, new Soulbringer.Maths.Vec3(near.X, near.Z, near.Y), new Soulbringer.Maths.Vec3(d.X, d.Z, d.Y));
        }

        // A level exit or --gotomap asked for another level: load it and rebuild everything level-bound.
        // A same-level teleport may change the region: rebuild the meshes for the hero's region.
        void FollowLevel()
        {
            if (Play.PendingLevel != null && Files != null)
            {
                string dir = Play.PendingLevel, point = Play.PendingPoint;
                Log("level " + dir + " at " + point);
                try
                {
                    Play.EnterPendingLevel(Files);
                }
                catch (Exception e)
                {
                    Play.PendingLevel = null;
                    Play.Post("Cannot load level " + dir + ": " + e.Message);
                    return;
                }
            }
            if (Play.LevelRevision != levelRevision)
            {
                levelRevision = Play.LevelRevision;
                regionRevision = Play.RegionRevision;
                SwitchLevel();
                if (LevelEntered != null)
                    LevelEntered(Play);
            }
            else if (Play.RegionRevision != regionRevision || Play.CurrentRegion != builtRegion)
            {
                // A teleport, or the hero walked through a doorway into another region (terrain.md `.rom`).
                regionRevision = Play.RegionRevision;
                BuildLevelRenderers();
            }
        }

        // New level: terrain, objects, water, window title. (Weather keeps running: eriv and faith both cue snow.)
        void SwitchLevel()
        {
            Hover = new InteractTarget();
            dragging = false;
            level = Play.Level;
            Window.Title = PlayerFolder.ProjectName + " - " + level.Directory;
            Nodes = level.CameraNodes;
            Water = WaterSurface.Load(Files, level, Play.Objects == null ? null : Play.Objects.Areas);
            if (waterRenderer != null)
                waterRenderer = null;
            for (int i = 0; i < levelPages.Length; i++)
            {
                if (levelPages[i] != null)
                    levelPages[i].Dispose();
                levelPages[i] = null;
            }
            BuildLevelRenderers();
            if (Water != null)
                waterRenderer = new WaterRenderer(GraphicsDevice, renderer.LoadPage(level, WaterSurface.TexturePage));
            snowRenderer = new SnowRenderer(GraphicsDevice, renderer.LoadPage(level, Soulbringer.Atmosphere.Weather.TexturePage));
            weatherRenderer = new WeatherRenderer(GraphicsDevice, renderer.LoadPage(level, Soulbringer.Atmosphere.Weather.TexturePage),
                renderer.LoadPage(level, Soulbringer.Atmosphere.Weather.StreakPage));
            sparkleRenderer = new SparkleRenderer(GraphicsDevice, renderer.LoadPage(level, Soulbringer.Items.GroundSparkles.TexturePage));
        }

        // Terrain and object meshes for the hero's current region.
        void BuildLevelRenderers()
        {
            byte region = Play.CurrentRegion;
            builtRegion = region;
            mesh = TerrainMeshBuilder.Build(level, region);
            if (renderer != null) renderer.Dispose();
            renderer = new TerrainRenderer(GraphicsDevice, level, mesh);
            renderer.Rasterizer = TerrainCull;
            if (objectsOneSided != null) { objectsOneSided.Dispose(); objectsTwoSided.Dispose(); }
            objectsOneSided = objectsTwoSided = null;
            if (Play.Objects != null && Play.Models != null)
            {
                Objects = Play.BuildStaticObjects(region);
                objectsOneSided = new TerrainRenderer(GraphicsDevice, level, Objects.OneSided);
                objectsOneSided.Rasterizer = RasterizerState.CullCounterClockwise;
                objectsTwoSided = new TerrainRenderer(GraphicsDevice, level, Objects.TwoSided);
            }
            // NF-036: the drawn region's occluders (feature cells, static models) for the fade.
            Play.Occluders.SetGeometry(mesh, Objects != null ? Objects.OneSided : null, Objects != null ? Objects.TwoSided : null);
            renderer.Occluders = Play.Occluders;
            if (objectsOneSided != null)
            {
                objectsOneSided.Occluders = Play.Occluders;
                objectsTwoSided.Occluders = Play.Occluders;
            }
            doorRevision = -1;
            itemRevision = -1;
        }

        // This level's map items as two renderers (rebuilt when items appear or are picked up, or the region changes).
        void SyncItems()
        {
            if (Play == null || (Play.ItemRevision == itemRevision && Play.CurrentRegion == itemRegion))
                return;
            itemRevision = Play.ItemRevision;
            itemRegion = Play.CurrentRegion;
            if (itemsOneSided != null) { itemsOneSided.Dispose(); itemsTwoSided.Dispose(); }
            itemsOneSided = itemsTwoSided = null;
            if (Play.ItemMeshes.Count == 0 && Play.SpellMeshes.Count == 0)
                return;
            TerrainMesh one = new TerrainMesh(), two = new TerrainMesh();
            foreach (WorldThingMesh m in System.Linq.Enumerable.Concat(Play.ItemMeshes, Play.SpellMeshes))
            {
                if (!Soulbringer.Formats.Map.RomFile.RegionVisible(itemRegion, (byte)m.Region))
                    continue;
                for (int p = 0; p < TerrainMesh.PageCount; p++)
                {
                    one.Triangles[p].AddRange(m.Mesh.OneSided.Triangles[p]);
                    two.Triangles[p].AddRange(m.Mesh.TwoSided.Triangles[p]);
                }
            }
            itemsOneSided = new TerrainRenderer(GraphicsDevice, level, one, levelPages);
            // 0x505fa8 keeps ground-item faces ahead of their terrain cell in the order table.
            itemsOneSided.Rasterizer = GroundItemCull;
            itemsTwoSided = new TerrainRenderer(GraphicsDevice, level, two, levelPages);
            itemsTwoSided.Rasterizer = GroundItemTwoSided;
        }

        // The doors' current poses as two renderers (rebuilt when a door moves).
        void SyncDoors()
        {
            if (Play == null || Play.DoorRevision == doorRevision)
                return;
            doorRevision = Play.DoorRevision;
            if (doorsOneSided != null) { doorsOneSided.Dispose(); doorsTwoSided.Dispose(); }
            doorsOneSided = doorsTwoSided = null;
            if (Play.DoorMeshes.Count == 0 && Play.World.MineCarts.Carts.Count == 0)
                return;
            byte region = Play.CurrentRegion;
            TerrainMesh one = new TerrainMesh(), two = new TerrainMesh();
            foreach (DoorPartMesh m in Play.DoorMeshes)
            {
                if (!Soulbringer.Formats.Map.RomFile.RegionVisible(region, (byte)Play.Objects.Placements[m.Placement].Region))
                    continue;
                for (int p = 0; p < TerrainMesh.PageCount; p++)
                {
                    one.Triangles[p].AddRange(m.Mesh.OneSided.Triangles[p]);
                    two.Triangles[p].AddRange(m.Mesh.TwoSided.Triangles[p]);
                }
            }
            foreach (Soulbringer.World.MineCart cart in Play.World.MineCarts.Carts)
            {
                if (cart.Pose == null || !Soulbringer.Formats.Map.RomFile.RegionVisible(region, (byte)cart.Pose.Region)) continue;
                Soulbringer.Render.ObjectMesh mesh = new Soulbringer.Render.ObjectMesh();
                Soulbringer.Formats.Model.ObModel model = Play.Models.Get(Play.Objects.ModelName(cart.Pose.ModelIndex));
                if (model == null) continue;
                Soulbringer.Render.ObjectMeshBuilder.AddPlacement(mesh, level.Map, model, cart.Pose);
                for (int p = 0; p < TerrainMesh.PageCount; p++)
                {
                    one.Triangles[p].AddRange(mesh.OneSided.Triangles[p]);
                    two.Triangles[p].AddRange(mesh.TwoSided.Triangles[p]);
                }
            }
            doorsOneSided = new TerrainRenderer(GraphicsDevice, level, one, levelPages);
            doorsOneSided.Rasterizer = RasterizerState.CullCounterClockwise;
            doorsTwoSided = new TerrainRenderer(GraphicsDevice, level, two, levelPages);
        }

        // The script engine's log lines (vignettes started, unimplemented commands) into the run log.
        void DrainScriptLog()
        {
            if (Play != null && Play.Combat != null)
            {
                foreach (string line in Play.Combat.Log)
                    Log("combat: " + line);
                Play.Combat.Log.Clear();
            }
            if (Play == null || Play.Script == null)
                return;
            foreach (string line in Play.Script.Engine.Log)
                Log(line);
            Play.Script.Engine.Log.Clear();
        }

        void Log(string what)
        {
            ScriptLog.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "t={0:F2} {1} hero=({2:F1},{3:F1},{4:F1}) heading={5:F3} speed={6:F1} state={7} clip={8} frame={9:F1} footsteps={10} camYaw={11:F3} feet={12:F1}",
                scriptTotal, what, Play.Hero.X, Play.Hero.Y, Play.Hero.Z, Play.Hero.Heading, Play.Hero.Speed, Play.Hero.State,
                Play.HeroAnim.Player.Current.Name, Play.HeroAnim.Player.Time, Play.HeroAnim.Footsteps, Play.Camera.Yaw, FootClearance()));
        }

        // Lowest foot point (skeleton points 17..20: ankles and toes) above the ground under it, for the log.
        float FootClearance()
        {
            float min = float.MaxValue;
            for (int i = 17; i <= 20; i++)
            {
                Soulbringer.Maths.Vec3 p = Play.HeroAnim.World[i];
                min = Math.Min(min, p.Y - Play.Ground.GroundHeight(p.X, p.Z));
            }
            return min;
        }

        protected override void Update(GameTime gameTime)
        {
            if (ShotPath != null)
                return;
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            KeyboardState k = Keyboard.GetState();
            MouseState m = Mouse.GetState();
            fpsTime += dt;
            fpsFrames++;
            if (fpsTime >= 0.5f)
            {
                Options.Fps = fpsFrames / fpsTime;
                fpsTime = 0;
                fpsFrames = 0;
            }
            // The console takes the keyboard and pauses the simulation while open.
            bool wasOpen = DevConsole != null && DevConsole.IsOpen;
            if (overlay != null && Script == null)
                overlay.Update(dt, k);
            bool consoleOpen = DevConsole != null && DevConsole.IsOpen;
            // F2 darker / F3 brighter, in every frame the console does not own (input_poll_global_hotkeys 0x58d900).
            if (!consoleOpen)
                gamma.Update(dt, k.IsKeyDown(Keys.F2), k.IsKeyDown(Keys.F3));
            // '.' (the manual's "Skip entire cut scene"): while a vignette runs and no talk menu is open, the vignette
            // runs out unrendered (ScriptWorld.FastSkip). Read while held, as the original (0x202f560).
            if (Play != null && Play.Script != null && !consoleOpen && (Ui == null || !Ui.Paused()) && k.IsKeyDown(Keys.OemPeriod))
                Play.Script.StartFastSkip();
            if (Play != null && Play.Script != null && Play.Script.FastSkip)
                SuppressDraw();   // game_run_frame draws nothing while 0x2b92004 is set: the last frame stays up
            // Esc during a letterboxed vignette ends every wait at once (rebuild, NF-027: the original's dev-only ','
            // skip 0x355910c behind the `keys` console toggle; the original's Esc does nothing in a vignette).
            // Space still advances the current speech line (dialogue).
            if (Play != null && Play.Script != null && Play.Script.CutsceneActive() && !consoleOpen && (Ui == null || !Ui.Paused()))
            {
                bool escNow = k.IsKeyDown(Keys.Escape);
                if (escNow && !lastEsc)
                    Play.Script.Skip();
                // Space while no speech line is up (a walk, clip, Wait, fade or camera move): that wait jumps to its end.
                bool spaceNow = k.IsKeyDown(Keys.Space);
                if (spaceNow && !lastSpaceFf && Dialogue != null && !Dialogue.Dialogue.Speaking && !Dialogue.Dialogue.Choosing)
                    Play.Script.FastForward();
                lastSpaceFf = spaceNow;
                if (escNow)
                {
                    List<Keys> keys = new List<Keys>(k.GetPressedKeys());
                    keys.Remove(Keys.Escape);
                    k = new KeyboardState(keys.ToArray());
                    lastEsc = true;
                }
            }
            bool uiPaused = UpdateUi(dt, k, m, consoleOpen || wasOpen);
            UpdateMenuMusic(dt);
            if (Dialogue != null && !consoleOpen && !uiPaused)
                UpdateDialogue(Script != null ? PlaySession.TickSeconds : dt, k, m);
            if (Play != null)
            {
                Play.Paused = consoleOpen || uiPaused;
                if (consoleOpen || uiPaused)
                {
                    lastLeft = m.LeftButton == ButtonState.Pressed;
                    Play.GroundClick.Pointer(Play, lastLeft, false, new InteractTarget(),
                        Environment.TickCount64 / 1000.0, false, k.CapsLock);
                }
            }
            if (Play != null && !consoleOpen && !uiPaused)
                UpdateAtmosphere(Script != null ? PlaySession.TickSeconds : dt);
            if (Options.QuitRequested)
                Exit();
            if (Water != null && Script == null && !consoleOpen)
                Water.Update(dt * (Play != null ? Play.TimeScale : 1.0f));
            bool esc = k.IsKeyDown(Keys.Escape);
            if (esc && !lastEsc && !wasOpen && !consoleOpen && Script == null && Ui == null)
                Exit();
            lastEsc = esc;
            // In a menu F11 only: Enter would pick the focused row too.
            bool full = k.IsKeyDown(Keys.F11) || (!uiPaused && k.IsKeyDown(Keys.Enter) && (k.IsKeyDown(Keys.LeftAlt) || k.IsKeyDown(Keys.RightAlt)));
            if (full && !lastFull && !consoleOpen && Script == null)
                FullscreenKey();
            lastFull = full;
            if (uiPaused && !consoleOpen && Script == null)
            {
                lastF1 = k.IsKeyDown(Keys.F1);
                base.Update(gameTime);
                return;
            }
            if (consoleOpen && Script == null)
            {
                if (Play != null)
                {
                    SyncFreeCam();
                    FollowLevel();
                }
                lastF1 = k.IsKeyDown(Keys.F1);
                base.Update(gameTime);
                return;
            }
            DrainScriptLog();
            if (Play != null)
            {
                bool f1 = k.IsKeyDown(Keys.F1);
                if (f1 && !lastF1)
                    Options.FreeCam = !Options.FreeCam;
                lastF1 = f1;
                SyncFreeCam();
                if (!freeCam || Script != null)
                {
                    UpdatePlay(dt, k, m);
                    lastMouseX = m.X;
                    base.Update(gameTime);
                    return;
                }
            }
            float speed = Camera.Distance * 1.0f * dt;
            if (k.IsKeyDown(Keys.LeftShift))
                speed *= 3.0f;
            if (k.IsKeyDown(Keys.W)) Camera.Pan(speed, 0);
            if (k.IsKeyDown(Keys.S)) Camera.Pan(-speed, 0);
            if (k.IsKeyDown(Keys.D)) Camera.Pan(0, speed);
            if (k.IsKeyDown(Keys.A)) Camera.Pan(0, -speed);
            if (k.IsKeyDown(Keys.Q)) Camera.Yaw -= 1.5f * dt;
            if (k.IsKeyDown(Keys.E)) Camera.Yaw += 1.5f * dt;
            if (k.IsKeyDown(Keys.R)) Camera.Pitch = Math.Min(1.55f, Camera.Pitch + dt);
            if (k.IsKeyDown(Keys.F)) Camera.Pitch = Math.Max(0.05f, Camera.Pitch - dt);
            bool t = k.IsKeyDown(Keys.T);
            if (t && !lastT)
                Camera.TopDown = !Camera.TopDown;
            lastT = t;
            if (m.RightButton == ButtonState.Pressed)
                Camera.Yaw += (m.X - lastMouseX) * 0.01f;
            lastMouseX = m.X;
            int wheel = m.ScrollWheelValue;
            if (wheel != lastWheel)
            {
                float f = (float)Math.Pow(0.999, wheel - lastWheel);
                Camera.Distance = Math.Clamp(Camera.Distance * f, 200.0f, 60000.0f);
                Camera.OrthoUnitsPerPixel = Math.Clamp(Camera.OrthoUnitsPerPixel * f, 1.0f, 64.0f);
                lastWheel = wheel;
            }
            bool tab = k.IsKeyDown(Keys.Tab);
            if (tab && !lastTab && Nodes != null && Nodes.Count > 0)
            {
                int step = k.IsKeyDown(Keys.LeftShift) || k.IsKeyDown(Keys.RightShift) ? -1 : 1;
                UseNode((node + step + Nodes.Count) % Nodes.Count);
            }
            lastTab = tab;
            if (k.IsKeyDown(Keys.C) && Nodes != null && Nodes.Count > 0)
                UseNode(0);
            bool moved = k.IsKeyDown(Keys.W) || k.IsKeyDown(Keys.A) || k.IsKeyDown(Keys.S) || k.IsKeyDown(Keys.D);
            if (moved || node < 0)
                Camera.TargetZ = TerrainHeight.OnGround(level.Map, Camera.TargetX, Camera.TargetY) + Camera.Lift;
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            if (ShotPath != null)
            {
                try
                {
                    RenderShot();
                }
                catch (Exception e)
                {
                    error = e.ToString();
                }
                Exit();
                return;
            }
            if (Script != null && Play != null)
            {
                try
                {
                    ScriptDraw();
                }
                catch (Exception e)
                {
                    error = e.ToString();
                    Exit();
                }
                ApplyGamma();
                base.Draw(gameTime);
                return;
            }
            if (movie != null && hudBatch != null)
            {
                Viewport mv = GraphicsDevice.Viewport;
                movie.Draw(hudBatch, mv.Width, mv.Height);
                base.Draw(gameTime);
                return;
            }
            GraphicsDevice.Clear(Clear);
            Viewport vp = GraphicsDevice.Viewport;
            HideHudInScenes();   // before the 3D view: its size depends on it (UiOverlay.WorldViewport)
            DrawScene3D(vp.Width, vp.Height);
            DrawHud(vp.Width, vp.Height);
            ApplyGamma();
            base.Draw(gameTime);
        }

        // The F2 / F3 brightness over the whole finished frame (the original scales the display gamma ramp): the
        // back buffer is multiplied by DisplayGamma.Scale, clamped per channel. Below 1 one pass dest * s; above 1
        // passes of dest * (1 + c), c <= 1 (blend DestinationColor, One).
        void ApplyGamma()
        {
            float s = gamma.Scale;
            if (s == 1.0f)
                return;
            if (white == null)
            {
                white = new Texture2D(GraphicsDevice, 1, 1);
                white.SetData(new Color[] { Color.White });
            }
            if (gammaDarken == null)
            {
                gammaDarken = new BlendState
                {
                    ColorSourceBlend = Blend.Zero, ColorDestinationBlend = Blend.SourceColor,
                    AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
                };
                gammaBrighten = new BlendState
                {
                    ColorSourceBlend = Blend.DestinationColor, ColorDestinationBlend = Blend.One,
                    AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
                };
            }
            Rectangle all = new Rectangle(0, 0, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height);
            if (s < 1.0f)
            {
                hudBatch.Begin(SpriteSortMode.Immediate, gammaDarken);
                hudBatch.Draw(white, all, new Color(s, s, s, 1.0f));
                hudBatch.End();
                return;
            }
            hudBatch.Begin(SpriteSortMode.Immediate, gammaBrighten);
            for (int i = 0; i < 16 && s > 1.0001f; i++)
            {
                float f = Math.Min(s, 2.0f);
                float c = f - 1.0f;
                hudBatch.Draw(white, all, new Color(c, c, c, 1.0f));
                s /= f;
            }
            hudBatch.End();
        }

        bool dialogueCaptured;

        void UpdateDialogue(float dt, KeyboardState k, MouseState m)
        {
            Soulbringer.Dialogue.DialogueSystem d = Dialogue.Dialogue;
            d.Audio = dialogueAudio != null && dialogueAudio.Audio != null ? dialogueAudio.Audio.Audio : null;
            if (Ui != null)
            {
                d.SpeechVolume = Ui.Flow.Settings.Speech / 100.0f;
                d.Delay = Soulbringer.Dialogue.DialogueSettings.Delay(Ui.Flow.Settings.TextDelay);
            }
            Viewport vp = GraphicsDevice.Viewport;
            int w = vp.Width, h = vp.Height;
            if (Script != null && scriptStep < Script.Count)
            {
                // scripted run: the virtual cursor and L click answer dialogue menus (shot-size placement)
                int mx, my;
                ScriptMousePixels(out mx, out my);
                ButtonState b = Script[scriptStep].Click ? ButtonState.Pressed : ButtonState.Released;
                m = new MouseState(mx, my, 0, b, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
                w = ShotWidth;
                h = ShotHeight;
            }
            bool simulated = Play != null && Play.Script != null && Play.Script.Dialogue == d;
            // A press that answers (or ends) a dialogue belongs to the dialogue until released.
            if (m.LeftButton != ButtonState.Pressed) dialogueCaptured = false;
            else if (Dialogue.TakesMouse()) dialogueCaptured = true;
            Dialogue.Update(dt, k, m, Ui != null ? Ui.Placement(w, h) : Soulbringer.Ui.VirtualScreen.Centred(w, h), simulated);
        }

        // Console and fps counter on top of the 3D view.
        // Script screen effects over the 3D view: the fade to black (Fade/SetFade) and the letterbox bars
        // (Widescreen TRUE). Bar height: an eighth of the screen each (the original's exact bar size is open).
        void DrawScriptScreen(int width, int height, bool letterbox)
        {
            if (Play == null || Play.Script == null)
                return;
            float fade = Play.Script.FadeAlpha;
            Soulbringer.Ui.DeathDrops drops = Play.Script.Drops;
            if (fade <= 0 && !letterbox && !drops.Shown)
                return;
            if (white == null)
            {
                white = new Texture2D(GraphicsDevice, 1, 1);
                white.SetData(new Color[] { Color.White });
            }
            hudBatch.Begin();
            if (fade > 0)
                hudBatch.Draw(white, new Rectangle(0, 0, width, height), Color.Black * Math.Min(1.0f, fade));
            if (letterbox)
            {
                int bar = height / 8;
                hudBatch.Draw(white, new Rectangle(0, 0, width, bar), Color.Black);
                hudBatch.Draw(white, new Rectangle(0, height - bar, width, bar), Color.Black);
            }
            if (drops.Shown)
                DrawDrops(drops, width, height, letterbox);
            hudBatch.End();
        }

        // The game is lost: red drops that tint the picture, half see-through (seen in the original).
        // was: ui_death_screen_update (0x456650)
        void DrawDrops(Soulbringer.Ui.DeathDrops drops, int width, int height, bool letterbox)
        {
            for (int i = 0; i < Soulbringer.Ui.DeathDrops.Columns; i++)
            {
                int x0, x1, top, bottom;
                drops.Column(i, width, height, letterbox, out x0, out x1, out top, out bottom);
                if (x1 > x0)
                    hudBatch.Draw(white, new Rectangle(x0, top, x1 - x0, bottom - top), Color.Red * 0.5f);
            }
        }

        // The letterbox hides the HUD, also the Classic one: the view fills the whole screen, with the bars over it.
        // was: gfx_update_screen_projection_and_logo (0x4dc540), which centres the projection then
        void HideHudInScenes()
        {
            if (Ui != null)
                Ui.HudHidden = !Options.HudEnabled || (Play != null && Play.Script != null && Play.Script.Widescreen && !Ui.Paused());
        }

        void DrawHud(int width, int height)
        {
            if (overlay == null)
                return;
            bool letterbox = Play != null && Play.Script != null && Play.Script.Widescreen;
            DrawScriptScreen(width, height, letterbox);
            if (Ui != null)
            {
                HideHudInScenes();
                Ui.CentreTexts = Play != null && Play.Script != null && Play.Script.DeathScreen != 0;
                Ui.Draw(hudBatch, width, height);
                if (IsActive && !dragging && !freeCam && !Ui.Paused() && (Play.Script == null || !Play.Script.WorldClicksLocked()) &&
                    (Dialogue == null || !Dialogue.TakesMouse()) && Ui.Input.LeftAlt)
                    Ui.DrawItemTags(hudBatch, TagPlacement(width, height));
            }
            if (Dialogue != null && (Ui == null || !Ui.Paused()))
                Dialogue.Draw(hudBatch, Ui != null ? Ui.Placement(width, height) : Soulbringer.Ui.VirtualScreen.Centred(width, height),
                    Play != null && Play.Script != null ? Play.Script.Epilogue : null, letterbox);
            overlay.Draw(GraphicsDevice, hudBatch, width, height);
            if (Options.ShowFps)
                overlay.DrawFps(GraphicsDevice, hudBatch, width, height, Options.Fps);
            // The message line is part of the UI draw list (UiFlow.BuildMessage); without a UI, the console font.
            if (Ui == null && Play != null && Play.Messages.Current() != null)
                overlay.DrawMessage(GraphicsDevice, hudBatch, width, height, Play.Messages.Current().Text);
            // HideMouse (0x6b83b8 = 0): no pointer in game (the epilogue's credits); menus still show it.
            bool scriptHidesMouse = Play != null && Play.Script != null && !Play.Script.MouseShown && (Ui == null || !Ui.Paused());
            if (cursor != null && cursor.Loaded() && !dragging && !(DevConsole != null && DevConsole.IsOpen) && !scriptHidesMouse)
            {
                int mx, my;
                if (Script != null)
                {
                    if (scriptMouseX < 0)
                        return;
                    ScriptMousePixels(out mx, out my);
                }
                else
                {
                    MouseState ms = Mouse.GetState();
                    mx = ms.X;
                    my = ms.Y;
                }
                if (Ui != null && Ui.Paused())
                {
                    cursor.Mode = CursorMode.Hud;   // menus: the plain pointer, no hover label
                    cursor.Label = null;
                }
                cursor.Draw(hudBatch, mx, my, width, height);
            }
        }

        // The follow camera's matrices in play mode, else the free camera's.
        void CameraMatrices(int width, int height, out Matrix view, out Matrix projection, out Vector3 eye)
        {
            if (Play != null)
            {
                Soulbringer.Maths.Vec3 e, t;
                Play.PoseForDraw(out e, out t);
                BindFade(freeCam ? Camera.TargetX : t.X, freeCam ? Camera.TargetY : t.Y);
                if (!freeCam)
                {
                    eye = TerrainRenderer.ToXna(e);
                    view = Matrix.CreateLookAt(eye, TerrainRenderer.ToXna(t), Vector3.Up);
                    // The drunken roll about the view axis (ale / booze; gfx_build_camera_view_matrix_look_at 0x67c920).
                    if (Play.Camera.Shake.Roll != 0)
                        view *= Matrix.CreateRotationZ(Play.Camera.Shake.Roll);
                    // Letterboxed cutscenes scale the image by 0.9375 (sx, sy *= 0.9375, camera.md A10).
                    float fovY = CameraSettings.FovY;
                    if (Play.Script != null && Play.Script.Widescreen)
                        fovY = 2.0f * (float)Math.Atan(Math.Tan(fovY * 0.5f) / 0.9375f);
                    projection = Matrix.CreatePerspectiveFieldOfView(fovY, (float)width / height,
                        CameraSettings.Near, CameraSettings.Far);
                    return;
                }
            }
            eye = Camera.Eye();
            view = Camera.View();
            projection = Camera.Projection(width, height);
        }

        // The imported art of a hero stage (assets/characters/data/<stage>/<stage>: character.json + atlas.png, the
        // stage's parts on its tpage55..59), or null when it is not imported.
        public static string HeroAssetDir(string stage)
        {
            string d = Path.Combine(LevelLoader.AssetsDir(), "characters",
                Soulbringer.Character.HeroStage.DataDir(stage).Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(Path.Combine(d, "character.json")) ? d : null;
        }

        // SetPCModel / ClearPCModel / a loaded save change World.HeroStage; the hero's model and pages follow at the
        // next frame, as the original reloads them in the command. A stage without imported art keeps the old one.
        // was: model_reload_stage_model_and_tpages (0x5949a0)
        void SyncHeroModel()
        {
            string want = Soulbringer.Character.HeroStage.DataDir(Play.World.HeroStage);
            if (want == heroDataDir)
                return;
            heroDataDir = want;
            string dir = HeroAssetDir(Play.World.HeroStage);
            if (dir == null)
            {
                Console.WriteLine("hero: " + want + " is not imported (run `sbtool import characters`)");
                return;
            }
            CharacterRenderer r = new CharacterRenderer(GraphicsDevice, dir, Play.Skeleton);
            if (heroRenderer != null)
            {
                r.Lights = heroRenderer.Lights;
                r.Fade = heroRenderer.Fade;
                r.ShadeOffset = heroRenderer.ShadeOffset;
                heroRenderer.Dispose();
            }
            heroRenderer = r;
        }

        void DrawCharacters(Vector3 eye, Matrix view, Matrix projection)
        {
            if (Play == null)
                return;
            SyncHeroModel();
            int shadeOffset = Play.Script != null ? Play.Script.HexVanish.ShadeOffset : 0;
            if (heroRenderer != null)
            {
                heroRenderer.ShadeOffset = shadeOffset;
                heroRenderer.OriginalBlackTiles = Play.OriginalBlackTiles;
            }
            float heroShade = heroRenderer != null ? heroRenderer.Shade(Play.HeroAnim.World) :
                TerrainMeshBuilder.LightOf(shadeOffset).R / 128.0f;
            if (heroRenderer != null && (Play.Script == null || !Play.Script.HeroInvisible))
                heroRenderer.Draw(Play.HeroAnim.World, eye, view, projection);
            if (combatRenderer == null || combatLevel != Play.LevelRevision)
            {
                combatRenderer = new CombatRenderer(GraphicsDevice, Play, level, levelPages);
                combatLevel = Play.LevelRevision;
            }
            combatRenderer.Fade = heroRenderer != null ? heroRenderer.Fade : null;
            combatRenderer.Lights = heroRenderer != null ? heroRenderer.Lights : null;
            combatRenderer.HeroShade = Play.Script != null && Play.Script.HeroInvisible ? 0 : heroShade;
            combatRenderer.Draw(eye, view, projection);
            if (Play.Files != null && (doveRenderer == null || doveLevel != Play.LevelRevision))
            {
                if (doveRenderer != null)
                    doveRenderer.Dispose();
                doveRenderer = new DoveRenderer(GraphicsDevice, Play.Files, Play.Level.Directory);
                doveLevel = Play.LevelRevision;
            }
            if (doveRenderer != null)
            {
                // the dove is lit like a character standing in its cell (dove_draw_all: terrain_cell_shade_distance_faded)
                Soulbringer.Maths.Vec3[] at = new Soulbringer.Maths.Vec3[5];
                Func<float, float, float> shade = (x, y) =>
                {
                    if (heroRenderer == null) return 1.0f;
                    at[4] = new Soulbringer.Maths.Vec3(x, 0, y);
                    return heroRenderer.Shade(at);
                };
                if (heroRenderer != null)
                    heroRenderer.OriginalBlackTiles = true;   // OB-027 is for characters: the dove vanishes in the dark (pDOVE_VANISH)
                doveRenderer.CartTexture = UiPage(87);
                doveRenderer.Fade = Options.FogEnabled ? Fade : null;
                doveRenderer.Draw(Play.Doves, Play.Strikes, shade, eye, view, projection);
            }
        }

        HexDustRenderer hexDustRenderer;
        GlowFountainRenderer glowFountainRenderer;
        CarranParticleRenderer carranCloudRenderer, carranBurstRenderer, carranBloodRenderer;
        int carranRevision = -1;
        int glowFountainLevel = -1;
        int hexDustLevel = -1;
        DoveRenderer doveRenderer;
        int doveLevel = -1;
        CombatRenderer combatRenderer;
        TargetMarkerRenderer markerRenderer;
        int markerLevel = -1;
        int combatLevel = -1;

        void ScriptDraw()
        {
            if (scriptTotal + 1e-4f < nextShot)
                return;
            nextShot += ScriptShotEvery;
            RenderTarget2D target = new RenderTarget2D(GraphicsDevice, ShotWidth, ShotHeight, false, SurfaceFormat.Color, DepthFormat.Depth24Stencil8);
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(Clear);
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            DrawScene3D(ShotWidth, ShotHeight);
            double sceneMs = sw.Elapsed.TotalMilliseconds;
            DrawHud(ShotWidth, ShotHeight);
            double hudMs = sw.Elapsed.TotalMilliseconds - sceneMs;
            GraphicsDevice.SetRenderTarget(null);
            Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "frame cost: scene {0:F2} ms, hud/ui {1:F2} ms", sceneMs, hudMs));
            Directory.CreateDirectory(ScriptShotDir);
            string path = Path.Combine(ScriptShotDir, string.Format("play_{0:D3}.png", shotIndex++));
            using (FileStream f = File.Create(path))
                target.SaveAsPng(f, ShotWidth, ShotHeight);
            target.Dispose();
            Log("shot " + path);
        }

        // Translucent, so after everything opaque; the snow last.
        void DrawWater(Matrix view, Matrix projection)
        {
            if (Play != null && Play.Script != null && Play.Script.Carran.Particles.Count > 0)
            {
                if (carranCloudRenderer == null || carranRevision != Play.LevelRevision)
                {
                    if (carranCloudRenderer != null) { carranCloudRenderer.Dispose(); carranBurstRenderer.Dispose(); carranBloodRenderer.Dispose(); }
                    carranCloudRenderer = new CarranParticleRenderer(GraphicsDevice, UiPage(68));
                    carranBurstRenderer = new CarranParticleRenderer(GraphicsDevice, UiPage(65));
                    carranBloodRenderer = new CarranParticleRenderer(GraphicsDevice, UiPage(88));
                    carranRevision = Play.LevelRevision;
                }
                carranCloudRenderer.Fade = Play != null && Options.FogEnabled ? Fade : null;
                carranCloudRenderer.Draw(Play.Script.Carran.Particles, 4, view, projection);
                carranBurstRenderer.Fade = Play != null && Options.FogEnabled ? Fade : null;
                carranBurstRenderer.Draw(Play.Script.Carran.Particles, 1, view, projection);
                carranBloodRenderer.Fade = Play != null && Options.FogEnabled ? Fade : null;
                carranBloodRenderer.Draw(Play.Script.Carran.Particles, -1, view, projection);
            }
            if (Play != null && Play.World.GlowFountains.Particles.Count > 0)
            {
                if (glowFountainRenderer == null || glowFountainLevel != Play.LevelRevision)
                {
                    if (glowFountainRenderer != null) glowFountainRenderer.Dispose();
                    glowFountainRenderer = new GlowFountainRenderer(GraphicsDevice, UiPage(91));
                    glowFountainLevel = Play.LevelRevision;
                }
                glowFountainRenderer.Fade = Play != null && Options.FogEnabled ? Fade : null;
                glowFountainRenderer.Draw(Play.World.GlowFountains.Particles, view, projection);
            }
            if (waterRenderer != null)
                waterRenderer.Draw(Water, level.Map, view, projection);
            // While the region's weather byte is 0 the weather particles are not drawn (fx_render_particles_and_weapon_trails
            // 0x4def90 skips +0x40 = 0xff entries).
            if (snowRenderer != null && Options.SnowEnabled && Weather.Enable != 0)
                snowRenderer.Draw(Weather, Play.Ground, view, projection);
            if (weatherRenderer != null && Weather.Enable != 0)
            {
                weatherRenderer.Fade = Options.FogEnabled ? Fade : null;
                weatherRenderer.Draw(Weather, view, projection);
            }
            if (sparkleRenderer != null && Play != null)
            {
                sparkleRenderer.Fade = Options.FogEnabled ? Fade : null;
                sparkleRenderer.Draw(Play.Sparkles.Active, view, projection);
            }
            if (Play != null && Play.Script != null && levelPages != null && levelPages.Length > 91)
            {
                if (hexDustRenderer == null || hexDustLevel != Play.LevelRevision)
                {
                    if (hexDustRenderer != null) hexDustRenderer.Dispose();
                    hexDustRenderer = new HexDustRenderer(GraphicsDevice, levelPages[91]);
                    hexDustLevel = Play.LevelRevision;
                }
                hexDustRenderer.Fade = Play != null && Options.FogEnabled ? Fade : null;
                hexDustRenderer.Draw(Play.Script.HexDust.Particles, view, projection);
            }
            if (Play != null && Play.Combat != null && Play.Combat.Hero.Target != null)
            {
                if (markerRenderer == null || markerLevel != Play.LevelRevision)
                {
                    markerRenderer = new TargetMarkerRenderer(GraphicsDevice, renderer.LoadPage(level, TargetMarkerRenderer.TexturePage));
                    markerLevel = Play.LevelRevision;
                }
                markerRenderer.Draw(Play.Combat, Play.Ground, Play != null && Options.FogEnabled ? Fade : null, view, projection);
            }
            if (ShotCollision != null)
            {
                if (collOverlay == null) collOverlay = new CollisionOverlay(GraphicsDevice);
                // A whole-map shot moves the target to the map centre. Its overlay must cover the map,
                // rather than a 3000-unit patch there (which misses stemple's altar entirely).
                collOverlay.Draw(ShotCollision, new LevelGround(level), Camera.TargetX, Camera.TargetY, 32, view, projection,
                    Camera.TopDown ? float.MaxValue : 3000);
            }
            if (Play != null && Options.ShowCollision)
            {
                if (collOverlay == null)
                    collOverlay = new CollisionOverlay(GraphicsDevice);
                collOverlay.Draw(Play.Collision, Play.Ground, Play.Hero.X, Play.Hero.Y, Play.Hero.Params.Radius, view, projection);
            }
        }

        // Weather and fade radii advance in the original's 30 ms ticks of game time.
        void UpdateAtmosphere(float seconds)
        {
            double ticks = seconds * PlaySession.GameTimeScale * Play.TimeScale / Soulbringer.Atmosphere.Weather.TickSeconds;
            Soulbringer.Maths.Vec3 b = Play.Camera.Target;
            if (Play.Script != null)
            {
                Play.Script.Fade = Fade;   // Set/RestoreInside/OutsideLightRadius
                if (Water != null)
                    Water.TileSpeed = Play.Script.WaterAnimSpeed;
            }
            Fade.Update(ticks, b.X, b.Y);
            Soulbringer.Atmosphere.MapWindow window = Soulbringer.Atmosphere.MapWindow.Around(b.X, b.Y, Weather.RangeCells,
                level.Map.Width, level.Map.Height);
            // FPS for the spawn gate (0x6b83c8, the last frame's real rate; the fixed script clock in scripted runs) and
            // the script's ONESEC pulse for the thunderstorm roll.
            double real = frameClock.Elapsed.TotalSeconds;
            frameClock.Restart();
            Weather.FramesPerSecond = Script != null ? (float)(1.0 / PlaySession.TickSeconds) : (real > 0 ? (float)(1.0 / real) : 1000.0f);
            if (Play.Script != null)
            {
                int pulses = Play.Script.Engine.Pulses.OneSecCount;
                Weather.OneSecond = pulses != weatherOneSec;
                weatherOneSec = pulses;
            }
            Weather.Update(ticks, b.X, b.Y, b.Z, level.RegionAt((int)Play.Hero.X, (int)Play.Hero.Y), window, Play.Ground);
            Weather.ApplyLightning(window, Play.Lights, Play.Strikes, Play.Sounds);
            Play.Sparkles.UpdateItems(ticks, GroundItemsInView());
        }

        // The map items drawn in the current region (only those twinkle, as in the original, where the roll sat in
        // the item's draw).
        IEnumerable<Soulbringer.Items.Item> GroundItemsInView()
        {
            foreach (WorldThingMesh m in Play.ItemMeshes)
                if (m.Item != null && Soulbringer.Formats.Map.RomFile.RegionVisible(Play.CurrentRegion, (byte)m.Region))
                    yield return m.Item;
        }

        // Points every renderer at the fade (or none) for this frame, centred on the drawn look-at point.
        void BindFade(float centreX, float centreY)
        {
            if (Play != null && Play.Combat != null)
            {
                Play.Combat.NumberRangeCells = Fade.RangeCells;
                Play.Combat.Blood = Settings.Blood;
            }
            Soulbringer.Atmosphere.DistanceFade f = Play != null && Options.FogEnabled ? Fade : null;
            if (f != null)
            {
                f.CentreX = centreX;
                f.CentreY = centreY;
            }
            renderer.Fade = f;
            Soulbringer.World.LightGrid lights = Play != null && Options.LightsEnabled ? Play.Lights : null;
            renderer.Lights = lights;
            if (objectsOneSided != null)
            {
                objectsOneSided.Fade = f;
                objectsTwoSided.Fade = f;
                objectsOneSided.Lights = lights;
                objectsTwoSided.Lights = lights;
            }
            if (heroRenderer != null) heroRenderer.Lights = lights;
            if (waterRenderer != null) waterRenderer.Fade = f;
            if (heroRenderer != null) heroRenderer.Fade = f;
        }

        // NF-036: faded occluders last, over the characters and water they were hiding.
        void DrawFadedOccluders(Matrix view, Matrix projection)
        {
            renderer.DrawFaded(view, projection);
            if (objectsOneSided != null)
            {
                objectsOneSided.DrawFaded(view, projection);
                objectsTwoSided.DrawFaded(view, projection);
            }
        }

        void DrawWorld(Matrix view, Matrix projection)
        {
            renderer.Draw(view, projection);
            if (objectsOneSided != null)
            {
                objectsOneSided.Draw(view, projection);
                objectsTwoSided.Draw(view, projection);
            }
            SyncDoors();
            if (doorsOneSided != null)
            {
                doorsOneSided.Fade = renderer.Fade;
                doorsTwoSided.Fade = renderer.Fade;
                doorsOneSided.Lights = renderer.Lights;
                doorsTwoSided.Lights = renderer.Lights;
                doorsOneSided.Draw(view, projection);
                doorsTwoSided.Draw(view, projection);
            }
            SyncItems();
            if (itemsOneSided != null)
            {
                itemsOneSided.Fade = renderer.Fade;
                itemsTwoSided.Fade = renderer.Fade;
                itemsOneSided.Lights = renderer.Lights;
                itemsTwoSided.Lights = renderer.Lights;
                itemsOneSided.Draw(view, projection);
                itemsTwoSided.Draw(view, projection);
            }
        }

        // Scenario shots (--spell-fx / --ranged-fx) draw with the session's light grid, so effect point lights
        // (Flare 0x5b6850, lighting.md A9) show; the distance fade stays off as in other shots.
        void BindShotLights()
        {
            Soulbringer.World.LightGrid lights = Options.LightsEnabled ? Play.Lights : null;
            renderer.Lights = lights;
            if (objectsOneSided != null)
            {
                objectsOneSided.Lights = lights;
                objectsTwoSided.Lights = lights;
            }
            if (heroRenderer != null) heroRenderer.Lights = lights;
        }

        void RenderShot()
        {
            if (Play != null)
                BindShotLights();
            RenderTarget2D target = new RenderTarget2D(GraphicsDevice, ShotWidth, ShotHeight, false, SurfaceFormat.Color, DepthFormat.Depth24Stencil8);
            GraphicsDevice.SetRenderTarget(target);
            GraphicsDevice.Clear(Clear);
            DrawWorld(Camera.View(), Camera.Projection(ShotWidth, ShotHeight));
            // Scenario shots (--spell-fx / --ranged-fx) carry a session: draw its characters, missiles and FX.
            if (Play != null)
                DrawCharacters(Camera.Eye(), Camera.View(), Camera.Projection(ShotWidth, ShotHeight));
            DrawWater(Camera.View(), Camera.Projection(ShotWidth, ShotHeight));
            DrawFadedOccluders(Camera.View(), Camera.Projection(ShotWidth, ShotHeight));
            GraphicsDevice.SetRenderTarget(null);
            using (FileStream f = File.Create(ShotPath))
                target.SaveAsPng(f, ShotWidth, ShotHeight);
            target.Dispose();
        }
    }
}
