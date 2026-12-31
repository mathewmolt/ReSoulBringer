// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using Soulbringer.Formats.IO;
using Soulbringer.Formats.Level;
using Soulbringer.Platform.MonoGame;
using Soulbringer.Play;
using Soulbringer.Render;
using Soulbringer.World;

namespace Soulbringer.Host
{
    // Without arguments: the title screen (after the first-start setup). For checks and development:
    // Soulbringer.Host [level] [shot] [--view] [--script KEYS] [--shots DIR] [--size WxH] [--speed X] [--always-run]
    // --speed scales the hero's walk/run speed (1 = original), --always-run swaps Shift/Caps Lock to walk
    // (the original's "Always run" option, default off). Also from SB_SPEED / SB_ALWAYS_RUN=1.
    // Opens a level (default eriv) in a 1920x1080 resizable window. With the game files (SB_GAME_DIR) the hero
    // starts at the level's start point and walks with WASD under the follow camera (F1: free camera); --view, or
    // no game files, opens the terrain viewer at the cam.dat shot (default `jetty`).
    // --gallery opens the asset gallery instead (GalleryHost.cs).
    // --script runs a fixed key sequence ("W:2,RWD:1,y300:0.5", see ScriptStep) at 1/60 s steps, saves shots to
    // --shots (default build/shots/play) and prints a log; used to check play without a person.
    // --console "cmd;cmd" runs developer-console commands at start and leaves the console open (§ or ` toggles it).
    // --load N loads save slot N; --menu title|options|pause|save|load|inventory|character|journal|map|combo|credits|licensing|remake-credits|original-credits|game picks the first screen (default title; game with --script);
    // --hud widescreen|classic the HUD mode (docs/mechanics/hud.md). Esc in game opens the in-game menu.
    // --original-bodies turns OB-023 off (docs/original-bug-fixes.md): tert1's and efens's corpses float as in the original.
    // The options live in options.ini (SB_OPTIONS_FILE; scripted runs ignore the default file). --hud, --always-run and
    // SB_MUSIC / SB_EFFECTS (volumes 0..10) hold for one run; `--console "retro 16bit"` turns the retro look on.
    public static class Program
    {
        // The level's liquid from the SetLiquid lines of data/script/<level>.s (docs/formats/water.md).
        static WaterSurface LoadWater(GameFileSystem fs, LevelTerrain level, LevelObjects objects)
        {
            WaterSurface w = WaterSurface.Load(fs, level, objects == null ? null : objects.Areas);
            if (w == null)
                return null;
            Console.WriteLine("water: {0} liquid(s), {1} cells, level {2}", w.Liquids.Count, w.MarkedCells, w.Liquids[0].Level);
            return w;
        }

        public static int Main(string[] args)
        {
            try
            {
                return Start(args);
            }
            catch (Exception e) when (!System.Diagnostics.Debugger.IsAttached)
            {
                FatalError.Show(e, Array.IndexOf(args, "--script") >= 0 || Array.IndexOf(args, "--setup-auto") >= 0);
                return 1;
            }
        }

        static int Start(string[] args)
        {
            if (Array.IndexOf(args, "--gallery") >= 0)
                return GalleryHost.Run(args);
            // The first start converts the player's files (SetupWindow); --setup shows it again. Scripted runs never
            // wait for it, except with --setup-auto DIR, which runs it by itself and keeps its pictures.
            int auto = Array.IndexOf(args, "--setup-auto");
            bool asked = Array.IndexOf(args, "--setup") >= 0;
            if (asked || ((auto >= 0 || Array.IndexOf(args, "--script") < 0) && SetupWindow.Needed()))
            {
                using (SetupWindow setup = new SetupWindow())
                {
                    if (auto >= 0)
                        setup.AutoDir = args[auto + 1];
                    setup.Run();
                    if (!setup.Completed)
                        return 0;
                }
            }
            GameFileSystem fs = GameFileSystem.FromEnvironment();
            string levelDir = "eriv";
            string shot = "jetty";
            bool viewOnly = false;
            string script = null;
            string shotDir = "build/shots/play";
            float shotEvery = 0;   // --shot-every s: script shot interval (default 0.5)
            int width = 1920, height = 1080;
            int positional = 0;
            float speedMul = 1.0f;
            string envSpeed = Environment.GetEnvironmentVariable("SB_SPEED");
            if (!string.IsNullOrEmpty(envSpeed))
                speedMul = float.Parse(envSpeed, System.Globalization.CultureInfo.InvariantCulture);
            bool alwaysRun = Environment.GetEnvironmentVariable("SB_ALWAYS_RUN") == "1";
            string[] consoleLines = null;
            string menu = null;
            string hudMode = null;
            int loadSlot = -1;
            bool originalBodies = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--view") viewOnly = true;
                else if (a == "--setup") { }
                else if (a == "--setup-auto") i++;
                else if (a == "--script") script = args[++i];
                else if (a == "--shots") shotDir = args[++i];
                else if (a == "--shot-every") shotEvery = float.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
                else if (a == "--speed") speedMul = float.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
                else if (a == "--always-run") alwaysRun = true;
                else if (a == "--console") consoleLines = args[++i].Split(';');
                else if (a == "--menu") menu = args[++i];
                else if (a == "--hud") hudMode = args[++i];
                else if (a == "--original-saves")
                {
                    // list the original game's saves (slots 0-4) while the rebuild's save folder is empty; optional DIR
                    Soulbringer.World.SaveService.OriginalSavesOption = true;
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", System.StringComparison.Ordinal))
                        Soulbringer.World.SaveService.OriginalSavesDirOption = args[++i];
                }
                else if (a == "--original-bodies") originalBodies = true;
                else if (a == "--load") loadSlot = int.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
                else if (a == "--size")
                {
                    string[] wh = args[++i].Split('x');
                    width = int.Parse(wh[0]);
                    height = int.Parse(wh[1]);
                }
                else if (positional == 0) { levelDir = a; positional++; }
                else { shot = a; positional++; }
            }
            LevelTerrain level;
            try
            {
                level = LevelLoader.Load(fs, levelDir);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                Console.Error.WriteLine("Run `sbtool import terrain` with SB_GAME_DIR set to the Soulbringer install, or set SB_GAME_DIR.");
                return 1;
            }
            PointRecord start = level.StartPoint();
            byte region = start == null ? (byte)0 : level.RegionAt(start.X, start.Y);
            TerrainMesh mesh = TerrainMeshBuilder.Build(level, region);
            ObjectMesh objectMesh = null;
            LevelObjects objects = null;
            if (fs != null)
            {
                objects = LevelObjects.Load(fs, levelDir, null);
                objectMesh = ObjectMeshBuilder.Build(level, objects, new ObModelCache(fs, levelDir), region);
            }
            using (TerrainViewer viewer = new TerrainViewer(level, mesh, width, height))
            {
                viewer.Objects = objectMesh;
                viewer.Nodes = level.CameraNodes;
                viewer.Water = LoadWater(fs, level, objects);
                if (fs != null && !viewOnly)
                {
                    // Playtest log (docs/playlog.md): interactive runs only, installed before the session starts (first level / --load events); off with SB_PLAYLOG=0 or playlog=0 in options.ini.
                    if (script == null && Soulbringer.Play.PlayLogWriter.Enabled(Soulbringer.Ui.GameSettingsStore.DefaultPath()))
                    {
                        Soulbringer.Play.PlayEvents.Global = new Soulbringer.Play.PlayLogWriter(Soulbringer.Play.PlayLogWriter.DefaultPath());
                        Soulbringer.Play.PlayEvents.Emit("session", "start", menu);
                        AppDomain.CurrentDomain.ProcessExit += (o, e) => Soulbringer.Play.PlayEvents.Close(1000);
                        // A crash: one "crash" line in the log and the full exception in crash-<time>.txt beside it.
                        AppDomain.CurrentDomain.UnhandledException += (o, e) =>
                        {
                            try
                            {
                                Exception x = e.ExceptionObject as Exception;
                                Soulbringer.Play.PlayEvents.Emit("crash", x != null ? x.GetType().Name : "unknown", x != null ? x.Message : null);
                                Soulbringer.Play.PlayEvents.Close(1000);
                                string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Soulbringer.Play.PlayLogWriter.DefaultPath()));
                                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".txt"),
                                    e.ExceptionObject.ToString());
                            }
                            catch (Exception) { }
                        };
                    }
                    PlaySession play = PlaySession.Start(fs, level, objects);
                    viewer.Play = play;
                    play.OriginalFloatingBodies = originalBodies;
                    // Door parts are drawn in their pose by the door, never also as static objects.
                    viewer.Objects = play.BuildStaticObjects(region);
                    play.Hero.Params.SpeedMultiplier = speedMul;
                    Console.WriteLine("play: {0} start {1} hero ({2:F0},{3:F0},{4:F0}) heading {5:F3}, {6} collision shapes",
                        levelDir, level.StartPointName, play.Hero.X, play.Hero.Y, play.Hero.Z, play.Hero.Heading, play.ShapeCount);
                    Console.WriteLine("play: {0} doors ({1} part meshes)", play.Doors.Doors.Count, play.DoorMeshes.Count);
                    StartOptions(viewer, script != null, hudMode, alwaysRun);
                    AudioHost.Start(viewer, play, level, objects);
                    // The level scripts (docs/mechanics/scripting.md): eriv's SETUP places the hero and Allis, TempSetup
                    // lights the fires and cues the weather, ErivFerryVig plays the ferry arrival on a new game.
                    if (Environment.GetEnvironmentVariable("SB_NO_SCRIPTS") != "1")
                    {
                        Soulbringer.Scripting.ScriptWorld scripts = new Soulbringer.Scripting.ScriptWorld(play);
                        scripts.Weather = viewer.Weather;
                        scripts.SetAudio(AudioHost.Current());
                        scripts.EnterLevel();
                        foreach (string line in scripts.Engine.Log)
                            Console.WriteLine(line);
                        scripts.Engine.Log.Clear();
                    }
                    if (loadSlot >= 0)
                        LoadSlot(play, fs, loadSlot);
                    viewer.Files = fs;
                    viewer.TexturesDir = Path.Combine(LevelLoader.AssetsDir(), "textures");
                    viewer.LevelEntered = OnLevelEntered;
                    viewer.StartScreen = StartScreen(menu, script != null);
                    viewer.StartQuitConfirm = menu == "quit";
                    viewer.StartCreditsPage = menu == "licensing" ? "licensing" : menu == "remake-credits" ? "remake"
                        : menu == "original-credits" ? "original" : null;
                    if (consoleLines != null)
                        viewer.ConsoleCommands = new System.Collections.Generic.List<string>(consoleLines);
                    if (script != null)
                    {
                        viewer.Script = ScriptStep.Parse(script);
                        viewer.ScriptShotDir = shotDir;
                        if (shotEvery > 0)
                            viewer.ScriptShotEvery = shotEvery;
                        viewer.ShotWidth = width;
                        viewer.ShotHeight = height;
                    }
                }
                else
                {
                    StartFreeCamera(viewer, level, start, shot);
                }
                viewer.Run();
                Soulbringer.Play.PlayEvents.Emit("session", "end");
                Soulbringer.Play.PlayEvents.Close(1000);
                foreach (string line in viewer.ScriptLog)
                    Console.WriteLine(line);
                if (viewer.Error() != null)
                {
                    Console.Error.WriteLine(viewer.Error());
                    return 1;
                }
            }
            return 0;
        }

        // The saved options, then the start switches, which hold for this run only. Scripted runs keep the defaults
        // (screenshots must not depend on the user's file) unless SB_OPTIONS_FILE names one.
        static void StartOptions(TerrainViewer viewer, bool scripted, string hudMode, bool alwaysRun)
        {
            Soulbringer.Ui.GameSettings s = viewer.Settings;
            if (!scripted || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Soulbringer.Ui.GameSettingsStore.FileVariable)))
            {
                viewer.OptionsPath = Soulbringer.Ui.GameSettingsStore.DefaultPath();
                Soulbringer.Ui.GameSettingsStore.Load(s, viewer.OptionsPath);
            }
            if (hudMode != null)
            {
                s.Hud = Soulbringer.Ui.GameSettingsStore.Hud(hudMode, Soulbringer.Ui.HudMode.Widescreen);
                s.ThisRun.Add("hud");
            }
            if (alwaysRun)
            {
                s.AlwaysRun = true;
                s.ThisRun.Add("alwaysrun");
            }
            s.Music = StartVolume(s, "music", "SB_MUSIC", s.Music);
            s.SoundFx = StartVolume(s, "sfx", "SB_EFFECTS", s.SoundFx);
        }

        // SB_MUSIC / SB_EFFECTS (0..10) as the slider's 0..100.
        static int StartVolume(Soulbringer.Ui.GameSettings s, string row, string variable, int saved)
        {
            string v = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrEmpty(v))
                return saved;
            s.ThisRun.Add(row);
            float volume = float.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
            return (int)Math.Round(Math.Clamp(volume, 0.0f, 10.0f) * 10.0f);
        }

        // After a level exit / --gotomap: Allis stands at the docks again when eriv is entered at its start point;
        // the level's sound follows.
        static void OnLevelEntered(PlaySession play)
        {
            Console.WriteLine("level: {0} hero ({1:F0},{2:F0}) heading {3:F3}", play.Level.Directory, play.Hero.X, play.Hero.Y, play.Hero.Heading);
            AudioHost.LevelChanged(play);
        }

        // --menu title|quit|options|pause|save|load|game (quit = the title with its Quit confirmation up); default: the title screen, or straight into the game for --script.
        // --load N: the save/load menu's slot N (SB_SAVE_DIR, else the install's data/save, read only) replaces the new
        // game; the viewer then switches to its level (docs/formats/savegame.md 6).
        static void LoadSlot(PlaySession play, GameFileSystem fs, int slot)
        {
            Soulbringer.World.SaveService saves = Soulbringer.World.SaveService.FromEnvironment(fs);
            string error;
            Soulbringer.World.WorldState w = saves.Load(fs, play.Items, slot, out error);
            if (w == null)
            {
                Console.Error.WriteLine(error);
                return;
            }
            play.LoadWorld(w);
            Console.WriteLine("load: slot {0} from {1}: {2} at ({3:F0},{4:F0}) gold {5}, {6} items, {7} flags, {8} quests",
                slot, saves.ReadDir(), w.Level, w.X, w.Y, w.Player.Gold, w.Player.UsedSlots(), w.Flags.Values.Count, w.Quests.Entries.Count);
        }

        static Soulbringer.Ui.UiScreen StartScreen(string menu, bool scripted)
        {
            switch (menu)
            {
                case "title": return Soulbringer.Ui.UiScreen.Title;
                case "quit": return Soulbringer.Ui.UiScreen.Title;
                case "options": return Soulbringer.Ui.UiScreen.Options;
                case "pause": return Soulbringer.Ui.UiScreen.Options;   // the in-game options screen is the game menu
                case "save": return Soulbringer.Ui.UiScreen.Save;
                case "load": return Soulbringer.Ui.UiScreen.Load;
                case "inventory": return Soulbringer.Ui.UiScreen.Inventory;
                case "character": return Soulbringer.Ui.UiScreen.Character;
                case "journal": return Soulbringer.Ui.UiScreen.Journal;
                case "combo": return Soulbringer.Ui.UiScreen.Combo;
                case "map": return Soulbringer.Ui.UiScreen.Map;
                case "game": return Soulbringer.Ui.UiScreen.Game;
                case "credits":
                case "licensing":
                case "remake-credits":
                case "original-credits": return Soulbringer.Ui.UiScreen.Credits;   // NF-034
            }
            return scripted ? Soulbringer.Ui.UiScreen.Game : Soulbringer.Ui.UiScreen.Title;
        }

        static void StartFreeCamera(TerrainViewer viewer, LevelTerrain level, PointRecord start, string shot)
        {
            CameraNode first = CameraNode.Find(level.CameraNodes, shot);
            if (first != null)
                viewer.UseNode(level.CameraNodes.IndexOf(first));
            else if (level.CameraNodes.Count > 0)
                viewer.UseNode(0);
            else if (start != null)
            {
                viewer.Camera.TargetX = start.X;
                viewer.Camera.TargetY = start.Y;
                viewer.Camera.Yaw = start.Angle;
            }
            else
            {
                viewer.Camera.TargetX = level.Map.Width * 128;
                viewer.Camera.TargetY = level.Map.Height * 128;
            }
        }
    }
}
