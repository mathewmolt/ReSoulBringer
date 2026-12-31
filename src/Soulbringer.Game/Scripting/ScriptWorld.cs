// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Actors;
using Soulbringer.Animation;
using Soulbringer.Atmosphere;
using Soulbringer.Audio;
using Soulbringer.Dialogue;
using Soulbringer.Formats.Character;
using Soulbringer.Formats.Level;
using Soulbringer.Interaction;
using Soulbringer.Maths;
using Soulbringer.Play;
using Soulbringer.World;

namespace Soulbringer.Scripting
{
    // The command binding layer (IScriptHost): connects the interpreter's world commands and queries to the rebuild's
    // systems — weather, lights, music, doors, camera, characters, dialogue, screen fade and letterbox. Commands not
    // bound here log once ("not implemented") and the script goes on. docs/mechanics/scripting.md B.
    public partial class ScriptWorld : IScriptHost
    {
        public const float DegreesToRadians = 0.0174514433f;   // the original's slightly-off pi/180 (0x3697848)
        public const double CompleteTimeout = 45.0;             // UUComplete default: 45 game units = 30 s (0x3697678)
        public const double CompleteUnitsPerSecond = 1.5;       // UUComplete person t: t * 1.5 (0x3697680)
        public const float FadeTicksPerUnit = 33.0f;            // Fade a t: t * 33 ticks of 30 ms (~1 s) (0x3694160)

        public PlaySession Play;
        public ScriptEngine Engine;
        public Weather Weather;               // the viewer's; null: weather commands do nothing
        public LevelAudio Audio;              // current level's sound; set by the host (null until then)
        public DialogueSystem Dialogue;       // the viewer's dialogue; null: speech is skipped
        public ScriptCamera Camera = new ScriptCamera();
        public bool Widescreen;               // letterbox flag 0x357dba4
        public bool PlayerControl = true;     // 0x6b84e8
        public float FadeAlpha;               // 0 clear .. 1 black (g_screen_fade_alpha)
        public float FadeTarget;
        public float FadeTicksLeft;
        public string PendingMusic;           // a request made while there is no Audio; SetAudio starts it
        public bool PendingMusicLoop;
        public ScriptActor Hero;
        public Soulbringer.Fx.CarranEffect Carran = new Soulbringer.Fx.CarranEffect();
        public Soulbringer.Fx.HexDust HexDust = new Soulbringer.Fx.HexDust();
        public Soulbringer.Fx.HexVanish HexVanish = new Soulbringer.Fx.HexVanish();
        public bool HeroInvisible;            // FX_Invisible P (the hex-stone vanish); the renderer skips the hero
        Dictionary<string, ClipRef> captures = new Dictionary<string, ClipRef>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> mcap;     // vigmcap.dat: cM_POINT -> RS1mn1

        public ScriptWorld(PlaySession play)
        {
            Play = play;
            Engine = new ScriptEngine(this);
            Engine.BeforeWhile = AndrusDeathWait;
            Engine.AfterParse = ApplyScriptFixes;
            if (play.World != null)
            {
                Engine.Flags = play.World.Flags;   // flags save with the world state
                Engine.GameTime = play.World.GameTime;   // so does the clock (g_game_time, MISCSTART)
            }
            play.Script = this;
            if (play.Combat != null)
                play.Combat.PersonDrive = DrivePerson;
            play.LevelUp = RunCompleteQuest;
        }

        // The level-up vignette: the scripts' "CompleteQuest" VIG. was: player_award_xp_and_level_up (0x5177e4)
        void RunCompleteQuest()
        {
            const string sound = "hex-stone-activation.wav";
            if (Audio != null && Audio.IsNamedPlaying(sound))
                return;
            // Requests reach the audio device after the update; treat an already queued sound as playing.
            foreach (SoundRequest request in Play.Sounds)
                if (string.Equals(request.Name, sound, StringComparison.OrdinalIgnoreCase))
                    return;
            ScriptBlock b = Engine.FindVig("CompleteQuest");
            if (b != null)
                Engine.RunNotification(b); // 0x618fe0 starts this frame with the wait flag cleared
        }

        // The level was entered by loading a save (PlaySession.EnterLevel).
        public bool EnteredByLoad;

        // The person commands a loaded original save still takes from SETUP: its controllers are in s_ai.sav only, where
        // the rebuild does not read them, so a person without a controller record gets the routine SETUP would give.
        static readonly HashSet<string> RoutineCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AddControl", "AddFilter", "Filter", "SequenceLoops", "SequenceRandomlySelects", "SwitchOnSightOfPlayer",
            "SwitchOnScriptFlag", "Wander", "WanderNotFar", "WanderInRectangle", "RestrictedWander",
            "RestrictedWanderButAttackOnSight", "WanderButAttackOnSight", "WanderButAttackIfProvoked", "DelayControl",
            "LookAtTurn", "LookAtTurnFollow", "MoveC", "MoveCDir", "EngagePoint", "Capture", "TDCapture", "PushControl",
            "AttackDemo", "AttackDemo2",
            "MeleeAttack", "MeleeAttackBLands", "StaticMeleeAttack", "StaticMeleeAttackBLands", "AggressiveSpider",
        };

        // The doves of the level: the original saves them (0x3540560, MISCSTART), the rebuild keeps those bytes but places
        // the live ones from SETUP (docs/mechanics/doves.md).
        static bool DoveCommand(string[] w)
        {
            return Is(w[0], "PlaceDove") || Is(w[0], "RemoveDove") || Is(w[0], "CircleDove")
                || (w.Length > 1 && Is(w[1], "gd_DOVE_FLIGHT"));   // its route starts over with it (emoors)
        }

        // The SETUP lines a loaded game still takes: what the original has in its files and the rebuild's load lacks.
        bool NeededOnLoad(string[] w)
        {
            // RunS: the lines of the block it runs are judged one by one, too (faith's MadGuardPatrolAOrders)
            return Is(w[0], "RunS") || DoveCommand(w) || (!Play.World.HasControlRecords && RoutineOf(w));
        }

        bool RoutineOf(string[] w)
        {
            if (w.Length < 2 || !RoutineCommands.Contains(w[0]) || Play.Combat == null)
                return false;
            Soulbringer.Combat.Fighter f = Play.Combat.Find(w[1]);
            return f != null && f.FromSave && f.SavedControl == null && f.Alive();
        }

        // Runs the current level's entry scripts (SETUP, EnteringMap, TempSetup); PlaySession.EnterLevel calls it.
        // A loaded game runs no SETUP (save_read_game_file 0x598190): lilith's would put the hero back at the start and
        // take his equipment again (playtest 2026-12-29). The new game is entered the same way but has not started yet.
        public void EnterLevel()
        {
            if (Hero != null)
                Hero.SyncNoClip(true);
            Hero = null;
            Camera.Active = false;
            Camera.Follow = null;   // level_finish_load_and_init targets the player again (0x451654)
            EndFastSkip();   // level_finish_load_and_init clears 0x35767e4; the next poll clears 0x2b92004
            EnterLevelEnding();
            if (Audio != null)
                Audio.UnloadMusic();   // the level left; the entry scripts below may ask for this one's track
            bool resume = EnteredByLoad && Engine.Flags.Has("gd_RUN_STARTUP");
            Engine.EnterMap(Play.Level.Directory, !resume, NeededOnLoad);
        }

        // Discard controllers and presentation belonging to the replaced world (0x598190).
        public void ResetForWorld()
        {
            Engine.ResetForWorld();
            directed.Clear();
            notifies.Clear();
            controlStack.Clear();
            journalStack.Clear();
            if (Hero != null) Hero.SyncNoClip(true);
            Hero = null;
            Camera = new ScriptCamera();
            Widescreen = HeroInvisible = false;
            EndSceneFromAbove();
            PlayerControl = true;
            FadeAlpha = FadeTarget = FadeTicksLeft = 0;
            PendingMusic = null;
            if (Audio != null)
                Audio.UnloadMusic();
            ResetEnding();
            if (Weather != null)
                Weather.ClearParticles();
            HexDust = new Soulbringer.Fx.HexDust();
            Carran = new Soulbringer.Fx.CarranEffect();
            HexVanish = new Soulbringer.Fx.HexVanish();
            if (Dialogue != null)
            {
                Dialogue.StopSpeech();
                Dialogue.ClearChoices();
                Dialogue.Choosing = false;
                Dialogue.ResetChoice();
                Dialogue.HideSubtitle();
            }
        }

        // The host made the current level's audio. The entry scripts (EnterLevel) have already run by then, with the
        // level left behind's audio still set: the music they asked for moves to the new one.
        public void SetAudio(LevelAudio audio)
        {
            if (audio != null && Audio != null && audio != Audio)
                audio.TakeMusic(Audio);
            Audio = audio;
            if (Audio != null && PendingMusic != null)
            {
                Audio.PlayMusic(PendingMusic, PendingMusicLoop);
                PendingMusic = null;
            }
        }

        // One game tick, before the world moves (the original runs the trigger pass, then the frame).
        public void Tick(float realSeconds, float gameSeconds)
        {
            HexDust.Update(realSeconds, Play.Ground);
            TickKrakens(gameSeconds);   // ScriptWorldKraken.cs
            Carran.Update(realSeconds, Play.Ground);
            bool wasHidden = HexVanish.Hidden;
            HexVanish.Update(realSeconds);
            if (!wasHidden && HexVanish.Hidden)
                HexDust.Burst(Play.Hero.X, Play.Hero.Y, Play.Ground.GroundHeight(Play.Hero.X, Play.Hero.Y));
            HeroInvisible = HexVanish.Hidden;
            TickEnding(realSeconds);
            ShareArchetypes();
            if (Dialogue != null)
            {
                Dialogue.SkipWaits = Engine.Skipping;
                Dialogue.Step(realSeconds);
            }
            long profileStart = Play.Profile != null ? Play.Profile.Begin() : 0;
            // Finish notification side effects before a skipped scene continues past UUComplete.
            if (Engine.Skipping)
                TickNotifies(0);
            if (FastSkip && !Engine.Busy())
                EndFastSkip();
            TickSkornDown();
            Engine.Tick(realSeconds, FastSkip ? gameSeconds * FastClockFactor : gameSeconds);
            if (FastSkip && !Engine.Busy())
                EndFastSkip();
            if (Play.Profile != null) Play.Profile.Mark("script engine", profileStart);
            if (!Engine.Busy())
                directed.Clear();
            TickNotifies(realSeconds);
            TickControls(Hero, gameSeconds);
            if (Play.Combat != null)
            {
                foreach (Soulbringer.Combat.Fighter f in Play.Combat.Npcs)
                {
                    if (f.Actor != null && f.Alive() && !f.Frozen)
                    {
                        long actorStart = Play.Profile != null ? Play.Profile.Begin() : 0;
                        TickControls(f.Actor, gameSeconds);
                        if (Play.Profile != null) Play.Profile.Mark(f.Actor.Name, actorStart);
                    }
                    if (f.Actor != null)
                        f.Actor.SyncNoClip(!f.Alive());
                }
            }
            // MoveC_1tel walkers that reached their level exit leave for the level behind it
            if (Play.Combat != null)
            {
                List<Soulbringer.Combat.Fighter> leaving = null;
                foreach (Soulbringer.Combat.Fighter f in Play.Combat.Npcs)
                {
                    if (f.Actor != null && f.Actor.LeaveTo != null && f.Actor.Task != ScriptTask.Move)
                    {
                        if (leaving == null) leaving = new List<Soulbringer.Combat.Fighter>();
                        leaving.Add(f);
                    }
                }
                if (leaving != null)
                {
                    foreach (Soulbringer.Combat.Fighter f in leaving)
                    {
                        string to = f.Actor.LeaveTo;
                        f.Actor.LeaveTo = null;
                        Play.SendPersonToLevel(f, to, f.Actor.TeleX, f.Actor.TeleY, f.Actor.TeleHeading);
                    }
                }
            }
            // NoClip only while a walk owns the mover; the hero's always ends with the player back in control
            if (Hero != null)
                Hero.SyncNoClip(!Engine.Busy());
            RunPendingCommands();
            float ticks = realSeconds / 0.03f;
            Camera.Update(ticks);
            if (FadeTicksLeft > 0)
            {
                FadeAlpha += (FadeTarget - FadeAlpha) / FadeTicksLeft * Math.Min(ticks, FadeTicksLeft);
                FadeTicksLeft -= ticks;
                if (FadeTicksLeft <= 0)
                    FadeAlpha = FadeTarget;
            }
            else
                FadeAlpha = FadeTarget;
            if (Engine.Skipping)
                FadeAlpha = FadeTarget;
        }

        // Movement keys are ignored while a vignette runs. PlayerControl does not lock the keyboard: in the original
        // 0x6b84e8 is read only by ui_handle_world_mouse_click (0x58a820), so `PlayerControl Off` blocks world clicks
        // alone (WorldClicksLocked). Locking the keys on it left the hero unable to walk whenever a script turned it
        // off without a later On (CrucibusPowerUp after the festival, every game minute), even across loads.
        public bool InputLocked()
        {
            return Engine.Busy() || DeathScreen != 0;
        }

        // World mouse clicks (click-to-walk, click on things) are ignored while a vignette runs or PlayerControl is
        // off. was: ui_handle_world_mouse_click (0x58a820) returns early when 0x6b84e8 == 0
        public bool WorldClicksLocked()
        {
            return InputLocked() || !PlayerControl;
        }

        // A cutscene the skip key may end: a vignette is running with the letterbox up.
        public bool CutsceneActive()
        {
            return Engine.Busy() && Widescreen;
        }

        // The '.' key, "Skip entire cut scene" (manual p. 11). Not a wait-ending skip: input_poll_global_hotkeys
        // (0x58d900) sets 0x2b92004 while a vignette pumps frames (0x35767e4) and no talk menu is open (0x213f444),
        // and ends the current speech line (0x213f46c = 0). With the flag set the game runs the vignette out as fast
        // as it can: 4 ticks per frame (sys_update_frame_timing 0x589de0: steps 4, g_frame_dt 4.0, game clock +0.5),
        // nothing is drawn (game_run_frame 0x5edbd4), no speech line or new 3D sound starts (0x5444ac, 0x54ab20,
        // 0x5a6f40), UUEpi stops waiting. Every command still executes in order: walks, flags, awards, teleports,
        // fades and the closing Widescreen/camera release all happen as scripted. The flag clears when no vignette
        // runs any more, and at a talk menu (getchoice, ui_modal_choice_for_npc 0x54a8c0; UUChosen 0x5eb490): the
        // player still picks, and the rest of the scene then plays normally.
        public bool FastSkip;

        public bool StartFastSkip()
        {
            if (FastSkip || !Engine.Busy() || (Dialogue != null && Dialogue.Choosing))
                return false;
            FastSkip = true;
            if (Dialogue != null)
            {
                Dialogue.FastSkip = true;
                Dialogue.StopSpeech();
            }
            return true;
        }

        public void EndFastSkip()
        {
            FastSkip = false;
            if (Dialogue != null)
                Dialogue.FastSkip = false;
        }

        // Game-clock rate during the '.' run-out, relative to normal: per frame the original adds 0.5 to the clock
        // while the world advances 4 ticks of 30 ms (normal: 1.5 x 0.12 = 0.18), so script waits (Wait n) run
        // 0.5 / 0.18 = 2.78 times faster against the world.
        public const double FastClockFactor = 0.5 / (1.5 * 4 * 0.03);

        public void Skip()
        {
            Engine.Skip();
            if (Dialogue != null)
            {
                Dialogue.SkipWaits = true;
                Dialogue.StopSpeech();
            }
            // A walk, turn or clip the vignette started before the skip ends where it would have (the walks issued
            // after it jump at once): otherwise the hero could still be walking when control returns.
            if (Engine.Skipping)
            {
                foreach (ScriptActor a in directed)
                    a.Finish();
                FinishFade();
                Camera.Finish();
            }
        }

        // The speech key while a cutscene waits on something other than a speech line (rebuild; the original only
        // ends lines with it): the wait jumps to its end state and the vignette goes on. See ScriptEngine.FastForward.
        public bool FastForward()
        {
            // Without this a fast-forwarded UUComplete ran the scene on before its capture's notify (Jake's
            // DropCasket ran after DeleteObjectsInWorldWithID: the casket stayed on the table).
            return Engine.FastForward(() => TickNotifies(0));
        }

        // Plays the person's task and controller out at once: each task jumps to its end (ScriptActor.Finish) and
        // the controller moves on, until it completes (a never-ending one, LookAtFollow or Wander, stops the loop).
        public void FinishActor(ScriptActor a)
        {
            for (int i = 0; i < 16 && a.Busy(); i++)
            {
                a.Finish();
                if (a.Control != null && !a.ControlDone)
                    a.ControlDone = a.Control.Tick(this, a, 0);
            }
            if (a.Task == ScriptTask.Move)
                a.Finish();
        }

        // The screen fade at its target at once.
        public void FinishFade()
        {
            FadeTicksLeft = 0;
            FadeAlpha = FadeTarget;
        }

        // The persons the running vignette has given a task (the cutscene skip finishes their tasks).
        readonly HashSet<ScriptActor> directed = new HashSet<ScriptActor>();

        public byte[] ReadScript(string name)
        {
            string path = "data/script/" + name;
            if (Play.Files == null || !Play.Files.Exists(path))
                return null;
            return Play.Files.ReadAllBytes(path);
        }

        // ---- characters ----

        // "P" is the hero; the NPC slot holds the level's one placed character (Allis in eriv).
        public ScriptActor Actor(string name)
        {
            if (string.Equals(name, "P", StringComparison.OrdinalIgnoreCase))
            {
                if (Hero == null)
                {
                    Hero = new ScriptActor();
                    Hero.Name = "P";
                    Hero.Mover = Play.Hero;
                    Hero.Anim = Play.HeroAnim;
                }
                return Hero;
            }
            Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(name) : null;
            if (f == null || !f.Alive())
                return null;
            return ActorOf(f);
        }

        // A placed person's script side (made on first use, kept with the person across level changes).
        public static ScriptActor ActorOf(Soulbringer.Combat.Fighter f)
        {
            if (f.Actor == null || f.Actor.Mover != f.Mover || f.Actor.Anim != f.Anim)
            {
                f.Actor = new ScriptActor();
                f.Actor.Name = f.Name;
                f.Actor.Mover = f.Mover;
                f.Actor.Anim = f.Anim;
                f.Actor.Fighter = f;
            }
            return f.Actor;
        }

        // The combat system asks how a person that is not fighting moves this tick: its controller's task.
        MoveInput DrivePerson(Soulbringer.Combat.Fighter f, float dt)
        {
            if (f.Actor == null)
                return new MoveInput();
            return f.Actor.Drive(dt);
        }

        public bool WhereIs(string name, out float x, out float y, out float heading)
        {
            return Where(name, out x, out y, out heading);
        }

        bool Where(string name, out float x, out float y, out float heading)
        {
            x = y = heading = 0;
            ScriptActor a = Actor(name);
            if (a != null)
            {
                x = a.Mover.X;
                y = a.Mover.Y;
                heading = a.Mover.Heading;
                return true;
            }
            PointRecord p = Play.FindPoint(name);
            if (p == null)
                return false;
            x = p.X + p.W * 0.5f;
            y = p.Y + p.H * 0.5f;
            heading = p.Angle;
            return true;
        }

        public ClipRef CaptureClip(string name)
        {
            ClipRef c;
            if (captures.TryGetValue(name, out c))
                return c;
            if (mcap == null)
            {
                mcap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (Play.Files != null && Play.Files.Exists("data/vigmcap.dat"))
                {
                    foreach (string line in Play.Files.ReadAllText("data/vigmcap.dat").Split('\n'))
                    {
                        List<string> w = ScriptWords.Split(line);
                        if (w.Count >= 2)
                            mcap[w[0]] = w[1];
                    }
                }
            }
            string file;
            if (!mcap.TryGetValue(name, out file))
                file = name;
            string path = "mcap/SPECIAL/" + file;
            c = Play.Motion != null ? Play.Motion.Special(file) : null;
            if (c == null)
                Engine.NoteOnce("script: capture not found: " + name + " (" + path + ")");
            captures[name] = c;
            return c;
        }

        // ---- binding ----

        public void Bind(ScriptEngine engine, ScriptCommandTable t)
        {
            // characters (script_handler_character_dialog_door_commands 0x5eb490, person_control 0x5c4130)
            BindEnding(t);
            t.Add("PlaceC", 3, 4, CmdPlaceC);
            t.Add("RemoveC", 2, CmdRemoveC);
            t.Add("KillC", 2, CmdKillC);
            t.Add("MoveC", 3, 4, CmdMoveC);
            t.Add("MoveCDir", 3, 4, CmdMoveCDir);
            t.Add("MoveC_1tel", 4, 5, CmdMoveC1Tel);
            t.Add("LookAtTurn", 3, CmdLookAtTurn);
            t.Add("LookAt", 3, CmdLookAtTurn);
            t.Add("Face", 3, CmdLookAtTurn);
            t.Add("Capture", 3, 105, CmdCapture);
            t.Add("TDCapture", 6, 99, CmdTDCapture);
            t.Add("AddControl", 3, 99, CmdAddControl);
            // ai.dll controllers (docs/mechanics/person-control.md)
            t.Add("Wander", 2, 4, Direct);
            t.Add("WanderNotFar", 2, 4, Direct);
            t.Add("WanderInRectangle", 3, 4, Direct);
            t.Add("LookAtTurnFollow", 3, Direct);
            t.Add("LookAtFollow", 3, Direct);
            t.Add("EngagePoint", 4, Direct);
            t.Add("DelayControl", 3, 4, Direct);
            t.Add("SetScriptFlagControl", 3, CmdSetScriptFlagControl);
            t.Add("RunAwayFrom", 3, Direct);
            t.Add("SynchronizeWith", 3, Direct);
            t.Add("PlayChopCapture", 2, Direct);
            foreach (string atk in new string[] { "AttackDemo", "AttackDemo2", "MeleeAttack", "MeleeAttackBLands",
                "StaticMeleeAttack", "StaticMeleeAttackBLands", "StaticAttack", "AttackDemoIfProvoked",
                "WanderButAttackOnSight", "WanderButAttackIfProvoked", "RestrictedWanderButAttackOnSight", "BrigandControl6" })
                t.Add(atk, 2, 3, Direct);
            t.Add("FreezeC", 2, CmdFreezePerson);
            t.Add("UnFreezeC", 2, CmdFreezePerson);
            t.Add("AggressiveSpider", 2, CmdSpider);
            t.Add("spiderattack", 2, CmdSpider);
            t.Add("SpiderBite", 2, CmdSpider);
            t.Add("SequenceLoops", 2, CmdSequenceLoops);
            t.Add("SequenceRandomlySelects", 2, CmdSequenceRandomlySelects);
            t.Add("PushControl", 2, CmdPushControl);
            t.Add("PopControl", 2, CmdPopControl);
            t.Add("SwitchOnSightOfPlayer", 3, 99, CmdSwitchOnSight);
            t.Add("SwitchOnScriptFlag", 4, 99, CmdSwitchOnScriptFlag);
            t.Add("GiveSightOfPlayerTo", 2, CmdGiveSight);
            t.Add("Filter", 4, 99, CmdFilter);
            t.Add("AddFilterCompleteOnSightOfPlayer", 2, CmdAddFilterCompleteOnSight);
            t.Add("PlaySFXPerson", 3, CmdPlaySFXPerson);
            t.Add("UUComplete", 2, 3, CmdUUComplete);
            t.Add("StopC", 2, CmdStopC);
            // dialogue (docs/mechanics/dialogue.md A7)
            t.Add("Say", 2, 3, CmdSay);
            t.Add("QuickSay", 2, 3, CmdQuickSay);
            t.Add("UnimportantSay", 2, 3, CmdUnimportantSay);
            t.Add("UUSay", 1, CmdUUSay);
            t.Add("addchoice", 3, CmdAddChoice);
            t.Add("ClearChoices", 1, CmdClearChoices);
            t.Add("resetChoice", 1, CmdResetChoice);
            t.Add("SetChoiceToExit", 1, CmdSetChoiceToExit);
            t.Add("getchoice", 2, 3, CmdGetChoice);
            t.Add("EpiText", 2, CmdEpiText);
            t.Add("EpiTextHide", 1, CmdEpiTextHide);
            t.Add("UUEpi", 1, CmdUUEpi);
            t.Add("EpiAlignLeft", 1, CmdEpiAlignLeft);
            t.Add("EpiAlignRight", 1, CmdEpiAlignRight);
            t.Add("EpiAlignCentre", 1, CmdEpiAlignCentre);
            t.Add("AddCharacter", 3, CmdAddCharacter);
            t.Add("ChangeProfile", 3, CmdChangeProfile);
            t.Add("SwapModel", 3, CmdSwapModel);
            // camera (0x5f0990)
            t.Add("CamCut", 1, 3, CmdCamCut);
            t.Add("CamPan", 1, 3, CmdCamPan);
            t.Add("CamCentre", 2, CmdCamCentre);
            t.Add("SetCamMoveNormal", 1, 2, CmdSetCamMoveNormal);
            t.Add("SetCamMoveConstant", 1, 2, CmdSetCamMoveConstant);
            t.Add("UUCameraComplete", 1, CmdUUCameraComplete);
            // screen
            t.Add("Widescreen", 2, CmdWidescreen);
            t.Add("PlayerControl", 2, CmdPlayerControl);
            t.Add("Fade", 3, CmdFade);
            t.Add("SetFade", 2, CmdSetFade);
            t.Add("UUFade", 1, CmdUUFade);
            // weather, light, water, music (0x5beb90, 0x5eb490)
            t.Add("CueSnow", 3, CmdCueSnow);
            t.Add("CueWind", 4, CmdCueWind);
            t.Add("CueRain", 3, CmdCueRain);
            t.Add("CueHail", 3, CmdCueHail);
            t.Add("CueMist", 3, CmdCueMist);
            t.Add("CueSand", 3, CmdCueSand);
            t.Add("UpdateWeather", 1, CmdUpdateWeather);
            t.Add("SetWeather", 9, CmdSetWeather);
            t.Add("AddBigFire", 3, CmdAddBigFire);
            t.Add("FX_Torch", 4, CmdFxTorch);
            t.Add("FX_Lava", 3, CmdFxLava);
            t.Add("SetLiquid", 5, CmdHandledElsewhere);    // read at level load by WaterSurface.Load
            t.Add("CachePortrait", 2, CmdHandledElsewhere); // portraits load on demand
            t.Add("playmusic", 2, CmdPlayMusic);
            t.Add("PlayLoopedMusic", 2, CmdPlayLoopedMusic);
            // doors
            t.Add("IDoorOpen", 2, CmdIDoorOpen);
            t.Add("IDoorClosed", 2, CmdIDoorClosed);
            t.Add("IDoorLocked", 2, CmdIDoorLocked);
            t.Add("RDoorOpen", 2, CmdRDoorOpen);
            t.Add("RDoorClosed", 2, CmdRDoorClosed);
            t.Add("RDoorLocked", 2, CmdRDoorLocked);
            t.Add("UUDoorStill", 2, CmdUUDoorStill);
            // inventory and quest log (docs/mechanics/inventory.md 5)
            t.Add("Gold+", 3, CmdGoldPlus);
            t.Add("Gold-", 3, CmdGoldMinus);
            t.Add("AwardOb", 4, 5, CmdAwardOb);
            t.Add("AwardObjToContainerInBackpack", 6, 7, CmdAwardObjToContainerInBackpack);
            t.Add("LooseOb", 3, CmdLooseOb);
            t.Add("Reveal", 3, 3, CmdReveal);
            t.Add("SetObjInLeftHand", 3, CmdLeftHand);
            t.Add("SetNoObjInLeftHand", 2, CmdLeftHand);
            t.Add("FX_Carran_head_appears", 2, CmdCarran);
            t.Add("FX_Carran_head_explodes", 2, CmdCarran);
            t.Add("DeleteObjectsInBackpackWithID", 3, 4, CmdDeleteObjects);
            t.Add("AwardEP", 2, CmdAwardEP);
            t.Add("ChangeXP", 3, CmdChangeXP);
            // shops (docs/mechanics/shops.md)
            t.Add("Stock", 4, CmdStock);
            t.Add("Restock", 4, CmdRestock);
            t.Add("DelStock", 3, CmdDelStock);
            t.Add("ShopPanel", 6, CmdShopPanel);
            t.Add("IdentifyObject", 2, CmdIdentifyObject);
            t.Add("RememberEP", 1, CmdRememberEP);
            t.Add("QLAdd", 4, CmdQLAdd);
            t.Add("QLRemove", 2, CmdQLRemove);
            t.Add("QLDelete", 2, CmdQLDelete);
            // hex stones and the travel map (docs/mechanics/map.md)
            t.Add("AddHexStone", 7, CmdAddHexStone);
            t.Add("ActivateHexStone", 2, CmdActivateHexStone);
            t.Add("DoHexStone", 2, CmdDoHexStone);
            t.Add("HexCompass", 2, CmdHexCompass);
            t.Add("DestroyHexCompass", 2, CmdDestroyHexCompass);
            t.Add("DisableTeleport", 2, CmdDisableTeleport);
            t.Add("EnableTeleport", 2, CmdEnableTeleport);
            // person effects (script_handler_world_fx_sound_commands 0x5beb90, person_control 0x5c4130)
            t.Add("AddFilter", 3, 99, CmdAddFilter);
            t.Add("FX_Invisible", 2, CmdFxInvisible);
            t.Add("FX_Visible", 2, CmdFxVisible);
            // doves and the obelisk strike (docs/mechanics/doves.md)
            t.Add("PlaceDove", 3, CmdPlaceDove);
            t.Add("MoveDove", 3, CmdMoveDove);
            t.Add("CircleDove", 4, CmdCircleDove);
            t.Add("RemoveDove", 2, CmdRemoveDove);
            t.Add("FX_Obelisk", 2, CmdFxObelisk);
            t.Add("MoveCart", 3, CmdMoveCart);
            t.Add("DoCartEffects", 1, CmdCartEffects);
            t.Add("FX_GreenFire", 2, CmdFxFire);
            t.Add("FX_GreenFire", 3, CmdFxFire);
            t.Add("FX_BlueFire", 2, CmdFxFire);
            t.Add("FX_BlueFire", 3, CmdFxFire);
            t.Add("FX_YellowFire", 2, CmdFxFire);
            t.Add("FX_YellowFire", 3, CmdFxFire);
            t.Add("FX_BurnPerson", 2, CmdFxFire);
            t.Add("FX_BlueBurn", 2, CmdFxFire);
            t.Add("FX_GreenBurn", 2, CmdFxFire);
            t.Add("FX_YellowBurn", 2, CmdFxFire);
            t.Add("FX_BlueFireGlow", 2, CmdFxGlow);
            t.Add("FX_RedFireGlow", 2, CmdFxGlow);
            t.Add("FX_WhiteFireGlow", 2, CmdFxGlow);
            t.Add("FX_Sprinkle", 2, CmdFxSprinkle);
            t.Add("FX_HexStake", 2, CmdFxHexStake);
            t.Add("SpellPanel", 2, CmdSpellPanel);
            t.Add("PlaySFX", 2, CmdPlaySFX);
            t.Add("GainMP", 3, CmdGainMP);
            // eriv / setup chain (docs/mechanics/scripting-coverage.md)
            t.Add("EngageAndFace", 3, 4, CmdEngageAndFace);
            t.Add("Engage", 3, 4, CmdEngage);
            t.Add("UnDrawSwordRemember", 1, CmdUnDrawSwordRemember);
            t.Add("DrawSwordRemember", 1, CmdDrawSwordRemember);
            t.Add("UnDrawSword", 2, CmdUnDrawSword);
            t.Add("DrawSword", 2, CmdDrawSword);
            t.Add("MakeHeld", 3, CmdMakeHeld);
            t.Add("WaitUntilDamaged", 2, CmdWaitUntilDamaged);
            t.Add("ClearDamaged", 2, CmdClearDamaged);
            t.Add("SetGoodBad", 2, 3, CmdSetGoodBad);   // the 2-word form matches nothing in the original (exact argc)
            t.Add("ChangeProfileToIdentified", 2, CmdProfileIdentified);
            t.Add("ChangeProfileToNotIdentified", 2, CmdProfileNotIdentified);
            t.Add("ChangeProfilePortrait", 3, CmdChangeProfilePortrait);
            t.Add("SetPCModel", 2, CmdSetPCModel);
            t.Add("ClearPCModel", 1, CmdClearPCModel);
            t.Add("MessagesOff", 1, CmdMessagesOff);
            t.Add("MessagesOn", 1, CmdMessagesOn);
            t.Add("Message", 2, 3, CmdMessage);
            t.Add("MessageID", 2, 3, CmdMessageID);
            t.Add("MessagePumpLongRed", 2, CmdMessagePump);
            t.Add("MessagePumpShortRed", 2, CmdMessagePump);
            t.Add("MessagePumpLongGreen", 2, CmdMessagePump);
            t.Add("MessagePumpShorGreen", 2, CmdMessagePump);
            t.Add("HealCharacter", 2, CmdHealCharacter);
            t.Add("SetHP", 3, CmdSetHP);
            t.Add("NormalDamage", 3, CmdNormalDamage);
            t.Add("NormalDamageNA", 3, CmdNormalDamage);
            t.Add("PlaySFXPosid", 3, CmdPlaySFXPosid);
            t.Add("SetDoorSpeed", 3, CmdSetDoorSpeed);
            t.Add("SetDoorSpeedAll", 2, CmdSetDoorSpeedAll);
            t.Add("AddDoorKey", 3, CmdHandledElsewhere);         // a list the code never reads back (Interaction.KeyUse)
            t.Add("ClearCharList", 1, CmdHandledElsewhere);      // chars.s is read by CombatSystem.Create
            t.Add("SetCharSet", 3, CmdHandledElsewhere);         // character model sets: the host loads models by name
            t.Add("AddMacroEntry", 3, 4, CmdHandledElsewhere);   // macros.s is read by CombatSystem.Create (MacroFile)
            t.Add("AddMacroEntryLoop", 3, 4, CmdHandledElsewhere);
            t.Add("SetWaterType", 2, CmdSetWaterType);
            t.Add("DeleteObjectsInWorldWithID", 2, CmdDeleteObjectsInWorld);
            BindPersonObjectCommands(t);   // ScriptWorldPersons.cs
            BindPuzzleFx(t);   // ScriptWorldPuzzleFx.cs
            BindScriptFx(t);   // ScriptWorldFx.cs
            BindKraken(t);     // ScriptWorldKraken.cs
            BindSpells(t);     // ScriptWorldSpells.cs
        }

        // ---- eriv / setup-chain commands ----

        // EngageAndFace person target [distance=200]: the person walks to within `distance` of the target and faces
        // it; the script waits. Engage: the same without waiting. was: misc_obj_order_toward_named_obj_and_wait /
        // misc_obj_order_toward_named_obj (script_handler_character_dialog_door_commands 0x5eb490)
        // EngageAndFace person target [dist] (misc_obj_order_toward_named_obj_and_wait 0x5f6dec): the target person's
        // controller is deleted first (gfx_dispatch_person_by_name 0x674f60 -> ai +0x1a8 ai_obj_release_child_130
        // ai 0x100083a0: it stops; nothing suspends or resumes it), the person walks to it and waits, then both
        // turn to face each other (misc_objs_goto_each_other_and_wait 0x5f7028: obj_goto_target_by_name 0x615a4c,
        // +0x1a8 then +0x12c face-the-named-person on each) and the script waits for both. The talk vignettes put
        // the routine back themselves (TalkToEmma ends with RunS EmmaActions: it starts over).
        ScriptWait CmdEngageAndFace(string[] w)
        {
            ScriptActor t = Is(w[2], "P") ? null : Actor(w[2]);
            if (t != null && t.Fighter != null)
            {
                EndFight(t);
                t.SetControl(null);
                t.Journal = new List<ControlLine>();
            }
            ScriptActor a = EngageStart(w);
            if (a == null)
                return null;
            EngageWait wt = new EngageWait();
            wt.Actor = a;
            wt.Target = t;
            wt.World = this;
            wt.End = Engine.GameTime + CompleteTimeout;
            return wt;
        }

        // EngageAndFace's two waits: the walk, then both facing each other.
        public class EngageWait : ActorWait
        {
            public ScriptActor Target;
            public ScriptWorld World;
            bool facing;

            public override bool Done(ScriptEngine engine)
            {
                if (!facing)
                {
                    if (!base.Done(engine))
                        return false;
                    facing = true;
                    End = engine.GameTime + CompleteTimeout;
                    if (Target == null || Target.Fighter == null || !Target.Fighter.Alive())
                        return true;
                    Actor.EngageLine = null;
                    Actor.TurnToward(Target.Mover.X, Target.Mover.Y);
                    TurnControl c = new TurnControl();
                    c.Target = Actor.Name;
                    World.StartControl(Target, c);
                    World.Record(Target, new[] { "LookAtTurn", Target.Name, Actor.Name }, true);
                    return false;
                }
                return (!Actor.Busy() && (Target == null || !Target.Busy())) || engine.GameTime >= End;
            }

            public override void FastForward(ScriptEngine engine)
            {
                base.FastForward(engine);
                if (Target != null)
                    World.FinishActor(Target);
            }
        }

        ScriptWait CmdEngage(string[] w)
        {
            EngageStart(w);
            return null;
        }

        public const float EngageDistance = 200.0f;   // 0xc8, the default of EngageAndFace / Engage

        ScriptActor EngageStart(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            float tx, ty, th;
            if (a == null || !Where(w[2], out tx, out ty, out th))
                return null;
            // The walker's own controller goes: Engage is a controller of its own in the slot (renderer vfn 0x13c,
            // misc_obj_order_toward_named_obj 0x5f749c) and EngageAndFace releases the slot first (ai +0x1a8,
            // ai_obj_release_child_130 ai 0x100083a0). A routine left running (Caldor's WanderInRectangle) never
            // completes, so each UUComplete on him ran into its 30 s timeout (PotionFromCaldor, playtest 2026-11-03).
            // An attack controller goes the same way, and the fight with it: LAEN, struck by the hero after his own
            // foe was dead, took the hero as the next one and killed him during CruxDead's `EngageAndFace LAEN P`
            // (manorint, playtest 2026-12-17).
            EndFight(a);
            if (a.Control != null && a.Fighter != null)
            {
                a.SetControl(null);
                a.Journal = new List<ControlLine>();
            }
            float dist = w.Length == 4 ? ScriptEngine.Atoi(w[3]) : EngageDistance;
            float dx = tx - a.Mover.X, dy = ty - a.Mover.Y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            float face = d > 1 ? PlayerMover.HeadingOf(dx, dy) : a.Mover.Heading;
            if (d <= dist || Engine.Skipping)
            {
                if (d > dist)
                {
                    a.Mover.X = tx - dx / d * dist;
                    a.Mover.Y = ty - dy / d * dist;
                }
                if (Engine.Skipping)
                {
                    a.Mover.Heading = face;
                    a.Stop();
                }
                else
                {
                    a.TurnTo(face);
                    a.EngageLine = (string[])w.Clone();
                }
                return a;
            }
            float gx = tx - dx / d * dist, gy = ty - dy / d * dist;
            a.Run = a.Runs;
            directed.Add(a);
            a.MoveTo(gx, gy, true, face, Route(a, gx, gy));
            a.EngageLine = (string[])w.Clone();   // an AddControl now waits for this walk (ScriptActor.AppendControl)
            Chase(a, w[2], dist);
            return a;
        }

        // The Engage walk of `a` follows a living person (ScriptActor.ChaseMover); a point or a dead body stays a fixed goal.
        internal void Chase(ScriptActor a, string targetName, float dist)
        {
            ScriptActor target = Actor(targetName);   // Where's own order: a person before a point
            if (target != null && target != a && target.Mover != null && (target.Fighter == null || target.Fighter.Alive()))
            {
                a.ChaseMover = target.Mover;
                a.ChaseFighter = target.Fighter;
                a.ChaseDistance = dist;
            }
        }

        // UnDrawSwordRemember: the hero sheathes and the drawn state is kept for DrawSwordRemember.
        // was: 0x5beb90 (+0x174 held object kept in 0x21404ec, obj_clear_effect)
        bool heroWasDrawn;

        ScriptWait CmdUnDrawSwordRemember(string[] w)
        {
            Soulbringer.Combat.CombatSystem c = Play.Combat;
            heroWasDrawn = c != null && c.Hero.Drawn;
            if (heroWasDrawn)
                SheatheHero(c);
            return null;
        }

        ScriptWait CmdDrawSwordRemember(string[] w)
        {
            Soulbringer.Combat.CombatSystem c = Play.Combat;
            if (c != null && heroWasDrawn && !c.Hero.Drawn && !c.Hero.Busy())
                c.HeroToggleDraw();
            heroWasDrawn = false;
            return null;
        }

        // UnDrawSword / DrawSword person (the hero; other persons' stances are their AI's). was: obj_clear_effect_by_person_name,
        // obj_reapply_effect_by_person_name
        ScriptWait CmdUnDrawSword(string[] w)
        {
            if (Play.Combat != null && IsHeroName(w[1]) && Play.Combat.Hero.Drawn)
                SheatheHero(Play.Combat);
            return null;
        }

        ScriptWait CmdDrawSword(string[] w)
        {
            if (Play.Combat != null && IsHeroName(w[1]) && !Play.Combat.Hero.Drawn && !Play.Combat.Hero.Busy())
                Play.Combat.HeroToggleDraw();
            return null;
        }

        // MakeHeld person template: well.s puts the upgraded Messenger in the hero's hand, faith.s Renya's broadsword
        // and faith1.s Barthelago's potion in theirs. was: script_handler_character_dialog_door_commands (0x5eb490)
        // -> inv_make_held_item (0x542088)
        ScriptWait CmdMakeHeld(string[] w)
        {
            Soulbringer.Combat.CombatSystem c = Play.Combat;
            Soulbringer.Combat.Fighter f = c == null ? null : IsHeroName(w[1]) ? c.Hero : c.Find(w[1]);
            if (f == null || !Soulbringer.Combat.HeroRestore.MakeHeld(c, f, w[2]))
                Engine.NoteOnce("script: MakeHeld: " + w[1] + " has no " + w[2]);
            return null;
        }

        // Sheathe at once while a cutscene is skipped, else play the undraw.
        void SheatheHero(Soulbringer.Combat.CombatSystem c)
        {
            if (Engine.Skipping || c.Hero.Busy())
            {
                c.Hero.Queue.Clear();
                c.HeroComboStop();
                c.Hero.Drawn = false;
                c.Hero.WeaponVisible = false;
                return;
            }
            c.HeroToggleDraw();
        }

        // WaitUntilDamaged person: the person's first controller waits until it is hit (with AddFilter
        // CompletesOnSightOfPlayer also until it sees the hero). The rebuild's placed fighters already stand at their
        // post until they see the hero or are struck (CombatSystem Brain, FighterAi.Wander), so nothing to add.
        ScriptWait CmdWaitUntilDamaged(string[] w)
        {
            return Direct(w);
        }

        // ClearDamaged person: forget the hit (DAMAGED- false again). was: objmgr_clear_named_object_flag_1
        ScriptWait CmdClearDamaged(string[] w)
        {
            Soulbringer.Combat.Fighter f = FindFighter(w[1]);
            if (f != null)
                f.Damaged = false;
            return null;
        }

        // SetGoodBad person good|bad: the alignment flag; good persons are never targets. was: npc_set_alignment_by_name 0x5f6588
        ScriptWait CmdSetGoodBad(string[] w)
        {
            // stricmp "good" -> 1, "bad" -> 0, any other word changes nothing
            bool good = string.Equals(w.Length == 3 ? w[2] : null, "good", System.StringComparison.OrdinalIgnoreCase);
            bool bad = string.Equals(w.Length == 3 ? w[2] : null, "bad", System.StringComparison.OrdinalIgnoreCase);
            if ((good || bad) && Play.Combat != null)
                Play.Combat.SetGoodBad(w[1], good);
            return null;
        }

        // ChangeProfileToIdentified archetype: the profile's known flag; the target name shows its name instead of
        // its title ("Allis Ham" instead of "Ferryman"). was: script_handler_profile_quest_epilogue_commands 0x5e9d30
        ScriptWait CmdProfileIdentified(string[] w)
        {
            SetProfileKnown(w[1], 1);
            return null;
        }

        ScriptWait CmdProfileNotIdentified(string[] w)
        {
            SetProfileKnown(w[1], 0);
            return null;
        }

        void SetProfileKnown(string archetype, int known)
        {
            Soulbringer.Formats.Text.CharacterProfile p = Play.Combat != null ? Play.Combat.FindProfile(archetype) : null;
            if (p != null)
                p.Known = known;
            else
                Engine.NoteOnce("script: no profile " + archetype);
        }

        // ChangeProfilePortrait archetype file: the cinfo profile's portrait (+0x1c) becomes the file, at once; an
        // unknown archetype is ignored. The scripts change the hero's (archetype P: PC1 eriv, PC2 shadpass, PC3B thard,
        // PC4 tpalace, PC5 lilith). Every later portrait of that profile reads it: the speech portrait of its lines
        // (the hero's "Hx" lines by the HX prefix), a choice menu, a merchant's shop, the epilogue panels. It is
        // saved in the CHAR_PROFMAN record (World.Profiles via CombatSystem.ExportProfileFlags).
        // was: script_handler_profile_quest_epilogue_commands (0x5e9d30) -> misc_char_archetype_list_set_str_1c
        // (0x5f3ae4) -> misc_char_archetype_set_str_1c (0x61f894)
        ScriptWait CmdChangeProfilePortrait(string[] w)
        {
            ShareArchetypes();
            Soulbringer.Formats.Text.CharacterProfile p = Play.Combat != null ? Play.Combat.FindProfile(w[1]) : null;
            if (p == null && Dialogue != null)
                p = Dialogue.Speakers.FindProfile(w[1]);
            if (p != null)
                p.Portrait = w[2];
            else
                Engine.NoteOnce("script: no profile " + w[1]);
            return null;
        }

        // The original has one archetype list (g_char_archetype_list): the portraits read the records the scripts
        // change and a save restores. The dialogue's speaker table (speakers.json, the same cinfo.dat records) takes
        // the combat system's list, which the save round-trips, once both exist.
        public void ShareArchetypes()
        {
            if (Dialogue == null || Play.Combat == null || Play.Combat.Profiles.Count == 0)
                return;
            if (Dialogue.Speakers.Profiles != Play.Combat.Profiles)
                Dialogue.Speakers.Profiles = Play.Combat.Profiles;
        }

        // SetPCModel stage / ClearPCModel: the hero's model and texture pages switch at once (the viewer follows
        // World.HeroStage); the name is saved. A name equal but for case keeps the stored one.
        // was: script_handler_character_dialog_door_commands (0x5eb490) -> model_set_player_stage_name_and_reload (0x5f7e74)
        ScriptWait CmdSetPCModel(string[] w)
        {
            if (!Soulbringer.Character.HeroStage.Same(Play.World.HeroStage, w[1]))
                Play.World.HeroStage = w[1];
            return null;
        }

        ScriptWait CmdClearPCModel(string[] w)
        {
            Play.World.HeroStage = null;
            return null;
        }

        // MessagesOff / MessagesOn: the message panel ignores posts while off (PlaceC P at a new game, so no
        // arrival text). was: 0x6b80e8 read by ui_post_message_by_key / _by_id / ui_post_amount_message
        ScriptWait CmdMessagesOff(string[] w)
        {
            Play.Messages.Muted = true;
            return null;
        }

        // MessagePump{Long,Short}{Red,Green} id: posts panel text "pan<id>" (5000/10000 ms long, 1500/3000 short).
        // nforest's bedtime scene: MessagePumpLongGreen 223 ("The next day..."). was: ui_post_message_by_id_long
        // (0x41fc18) / ui_post_message_by_id, script_handler_message_fx_misc_commands (0x5e9790)
        ScriptWait CmdMessagePump(string[] w)
        {
            string text = Play.PanelString("pan" + ScriptEngine.Atoi(w[1]));
            if (text == null)
                return null;
            bool green = w[0].IndexOf("Green", StringComparison.OrdinalIgnoreCase) >= 0;
            if (w[0].IndexOf("Long", StringComparison.OrdinalIgnoreCase) >= 0)
                Play.Messages.Post(text, green, 5000, 10000);
            else
                Play.Messages.Post(text, green);
            return null;
        }

        // HealCharacter person: hp = hp max when alive (the night at Andrus's). was:
        // objmgr_restore_named_object_hp_if_alive (0x5f68f4)
        ScriptWait CmdHealCharacter(string[] w)
        {
            if (IsHeroName(w[1]))
            {
                if (Play.World.Hp > 0)
                    Play.World.Hp = Play.World.HpMax;
                if (Play.Combat != null && Play.Combat.Hero != null && Play.Combat.Hero.Hp > 0)
                    Play.Combat.Hero.Hp = Play.Combat.Hero.HpMax;
                return null;
            }
            Soulbringer.Combat.Fighter f = FindFighter(w[1]);
            if (f != null && f.Hp > 0)
                f.Hp = f.HpMax;
            return null;
        }

        // SetHP person hp: a living person's hp becomes hp (obj_set_hp_by_name 0x5f6968, a dead one stays dead;
        // script_handler_profile_quest_epilogue_commands 0x5e9d30).
        ScriptWait CmdSetHP(string[] w)
        {
            int hp = ScriptEngine.Atoi(w[2]);
            Soulbringer.Combat.Fighter f = FindFighter(w[1]);
            if (f == null || f.Hp <= 0)
                return null;
            f.Hp = Math.Min(hp, f.HpMax);
            if (f.IsHero)
                Play.World.Hp = f.Hp;
            return null;
        }

        // NormalDamage / NormalDamageNA person n: n points of normal damage, a death when it reaches 0
        // (game_obj_find_by_name_act 0x457ec8 / npc_find_by_name_run_action 0x457c18 -> combat_apply_damage_at_obj;
        // the NA form sets 0x3557ba4 around the call, not modelled; script_handler_world_fx_sound_commands 0x5beb90).
        ScriptWait CmdNormalDamage(string[] w)
        {
            Soulbringer.Combat.Fighter f = FindFighter(w[1]);
            if (f != null && Play.Combat != null)
                Play.Combat.Damage(f, ScriptEngine.Atoi(w[2]), null);
            return null;
        }

        ScriptWait CmdMessagesOn(string[] w)
        {
            Play.Messages.Muted = false;
            return null;
        }

        // Message text [secs] / MessageID id [secs]: text in the message panel. was: ui_message_show_timed_ansi_nofit,
        // ui_msg_panel_show_text_with_timeout (script_handler_message_fx_misc_commands 0x5e9790)
        ScriptWait CmdMessage(string[] w)
        {
            Play.Messages.Post(w[1], false);
            return null;
        }

        ScriptWait CmdMessageID(string[] w)
        {
            string text = Play.PanelString(w[1]);
            if (text == null && Dialogue != null && Dialogue.Text != null)
                Dialogue.Text.Speech.TryGetValue(w[1], out text);
            Play.Messages.Post(text ?? w[1], false);
            return null;
        }

        // PlaySFXPosid file point: a one-shot sound at a named point.
        ScriptWait CmdPlaySFXPosid(string[] w)
        {
            float x, y, h;
            if (!Where(w[2], out x, out y, out h))
            {
                x = Play.Hero.X;
                y = Play.Hero.Y;
            }
            SoundRequest r = new SoundRequest();
            r.Name = w[1];
            r.X = x;
            r.Y = y;
            Play.Sounds.Add(r);
            Engine.Note("sfx " + w[1] + " at " + w[2]);
            return null;
        }

        // SetDoorSpeed door n / SetDoorSpeedAll n: progress per tick = n * 0.0001 (300 = the shipped 0.03).
        // was: door_set_scaled_float_by_name, 0x5eb490 (scale 0x3697688)
        public const float DoorSpeedScale = 0.0001f;

        ScriptWait CmdSetDoorSpeed(string[] w)
        {
            SetDoorSpeed(w[1], ScriptEngine.Atoi(w[2]) * DoorSpeedScale);
            return null;
        }

        ScriptWait CmdSetDoorSpeedAll(string[] w)
        {
            SetDoorSpeed(null, ScriptEngine.Atoi(w[1]) * DoorSpeedScale);
            return null;
        }

        void SetDoorSpeed(string name, float speed)
        {
            foreach (Soulbringer.World.DoorEntry e in Play.World.Doors.Entries)
            {
                if (name == null || string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase))
                    e.Speed = speed;
            }
            foreach (Door d in Play.Doors.Doors)
            {
                if (name == null || string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
                    d.Speed = speed;
            }
        }

        // SetWaterType n: which water draw variant (0 everywhere in the shipped scripts, the only one the rebuild draws).
        // was: 0x1fcdbb0
        public int WaterType;

        ScriptWait CmdSetWaterType(string[] w)
        {
            WaterType = ScriptEngine.Atoi(w[1]);
            if (WaterType != 0)
                Engine.NoteOnce("script: SetWaterType " + WaterType + ": only type 0 is drawn");
            return null;
        }

        // DeleteObjectsInWorldWithID template: every item of that template lying in this level goes.
        ScriptWait CmdDeleteObjectsInWorld(string[] w)
        {
            int n = Play.World.MapItems.RemoveAll(it => it.Def != null && string.Equals(it.Def.Name, w[1], StringComparison.OrdinalIgnoreCase)
                && string.Equals(it.Level, Play.Level.Directory, StringComparison.OrdinalIgnoreCase));
            if (n > 0)
                Play.RebuildItems();
            return null;
        }

        static ScriptWait CmdHandledElsewhere(string[] w) { return null; }

        // PlaceC person point [mode]: puts the character at the point, facing its angle. Any person with an
        // AddCharacter archetype whose cinfo profile names a model is placed (docs/mechanics/person-control.md A).
        // was: misc_rect_apply_at_named_center (script_handler_character_dialog_door_commands 0x5eb490)
        ScriptWait CmdPlaceC(string[] w)
        {
            PointRecord p = Play.FindPoint(w[2]);
            if (p == null)
            {
                Engine.NoteOnce("script: PlaceC: no point " + w[2]);
                return null;
            }
            float x = p.X + p.W * 0.5f, y = p.Y + p.H * 0.5f;
            if (string.Equals(w[1], "P", StringComparison.OrdinalIgnoreCase))
            {
                Play.Teleport(x, y, p.Angle);
                return null;
            }
            OriginalBugFixes.NecromicronStepsOut(Play.OriginalNecromicronRises, Play.Level != null ? Play.Level.Directory : null,
                w[1], w[2], ref x, ref y);   // OB-032
            Soulbringer.Combat.Fighter f = Play.PlacePerson(w[1], x, y, p.Angle);
            if (f == null)
                Engine.NoteOnce("script: PlaceC: no AddCharacter profile with a model for " + w[1]);
            // The fourth word is compared with "mcap" (script_handler_person_control_commands -> use_special_mcap).
            else if (w.Length >= 4 && Is(w[3], "mcap"))
                Play.Combat.PoseMcap(f);
            return null;
        }

        // RemoveC: the person leaves the level for limbo with what it carries; a later PlaceC (any level) brings it
        // back. was: obj_send_to_limbo_by_name (0x5f61a4), script_handler_character_dialog_door_commands (0x5eb490)
        ScriptWait CmdRemoveC(string[] w)
        {
            Play.SendToLimbo(w[1], false);
            return null;
        }

        // KillC: to limbo, then deleted (a later PlaceC spawns a new one). was: obj_send_to_limbo_by_name_current_level
        // (0x4d92d4) + person_remove_by_name (0x5f5d24), script_handler_character_dialog_door_commands (0x5eb490)
        ScriptWait CmdKillC(string[] w)
        {
            Play.KillPerson(w[1]);
            return null;
        }

        ScriptWait CmdMoveC(string[] w)
        {
            return Direct(w);
        }

        ScriptWait CmdMoveCDir(string[] w)
        {
            return Direct(w);
        }

        // A command that replaces (or deletes) the person's controller ends its fight: the attack controller in the
        // slot is deleted with it (ai +0x1a8 ai_obj_release_child_130 ai 0x100083a0, the replace path of
        // script_handler_person_control_commands 0x5c4130), so the person stops attacking and the new controller
        // (LookAtTurn, Capture, MoveC ...) runs. An attack controller built next (AttackDemo2, *ButAttackOnSight)
        // turns it hostile again. Before, a MeleeAttack person kept fighting under a following LookAtTurn / Capture
        // and every UUComplete on it ran to its 30 s timeout (rockpass HR_Brig_04_Nasty).
        void EndFight(ScriptActor a)
        {
            Soulbringer.Combat.Fighter f = a.Fighter;
            if (f == null || f.IsHero)
                return;
            f.Hostile = false;
            f.FightsPeople = false;
            f.Static = false;
            if (f.Ai == Soulbringer.Combat.FighterAi.Attack || f.Ai == Soulbringer.Combat.FighterAi.Return)
            {
                f.Ai = Soulbringer.Combat.FighterAi.Wander;
                f.Queue.Clear();
                f.Target = null;
            }
        }

        // Installs the priority sequence (ai +0x134) and starts it at once; the old one is dropped.
        public void StartOverride(ScriptActor a, ScriptControl c)
        {
            if (a.Override != null)
                a.EndOverride();
            a.Override = c;
            c.Restart();
            if (c.Tick(this, a, 0))
                a.EndOverride();
        }

        // Replaces the person's controller and starts it at once (its task begins this tick).
        public void StartControl(ScriptActor a, ScriptControl c)
        {
            // A controller on the hero replaces his current order (+0x130), and with it a running combo.
            if (a.Fighter == null && a == Hero && Play.Combat != null && Play.Combat.Hero != null && Play.Combat.HeroComboOn)
            {
                Play.Combat.HeroComboStop();
                Play.Combat.Hero.Queue.Clear();
            }
            directed.Add(a);
            a.SetControl(c);
            a.ControlDone = c.Tick(this, a, 0);
        }

        // The go-to task's route around the collision shapes (docs/mechanics/scripting.md "Scripted walks").
        public List<float[]> Route(ScriptActor a, float x, float y)
        {
            return Route(a, x, y, true);
        }

        public List<float[]> Route(ScriptActor a, float x, float y, bool log)
        {
            List<float[]> r = Soulbringer.Physics.PathPlanner.Plan(Play.Collision, a.Mover.X, a.Mover.Y, x, y, a.Mover.Params.Radius);
            // beyond the grid search's reach: the level's pathfind vertex graph (PathPlanner.PlanOnGraph)
            if (r == null)
                r = Soulbringer.Physics.PathPlanner.PlanOnGraph(Play.Collision, Graph(), a.Mover.X, a.Mover.Y, x, y, a.Mover.Params.Radius);
            if (log)
                Engine.Log.Add(string.Format("route {0} -> ({1:F0},{2:F0}): {3}", a.Name, x, y,
                    r == null ? "none (straight)" : r.Count + " waypoints"));
            return r;
        }

        // MoveC_1tel person exitRecord point: walk to the record, then appear at the point. As a direct command the
        // walk replaces the person's controller; as an AddControl sub-command it is a controller of the sequence
        // (TeleMoveControl). was: script_handler_person_control_commands (0x5c4130) -> ai_assign_named_scene_record_to_person
        // (0x5ca430, ai.dll vfn 0xfc)
        ScriptWait CmdMoveC1Tel(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a != null)
                StartTeleWalk(a, w[2], w[3], w.Length > 4 && Is(w[4], "run"), true);
            return null;
        }

        // The MoveC_1tel walk of `a` to the record `exitName`, then to `pointName`; false (nothing done) when either is
        // unknown. replaceSlot: the direct command (the controller slot is emptied and the walk is a directed one).
        public bool StartTeleWalk(ScriptActor a, string exitName, string pointName, bool run, bool replaceSlot)
        {
            float x, y, h, tx, ty, th;
            if (!Where(exitName, out x, out y, out h))
                return false;
            // Through a level exit (`t_` record) to a point of the level behind it (shadow1.s: the assassins leave the
            // inn for pC_3A in the town; diamond.s: the freed farmers go home): the person walks to the exit, then
            // leaves this map for that level (PlaySession.SendPersonToLevel). Before, the unknown point made the
            // command do nothing and the person stayed (playtest 2026-11-03: the "armed strangers" stood idle).
            string leaveTo = null;
            if (!Where(pointName, out tx, out ty, out th))
            {
                PointRecord exit = Play.FindPoint(exitName);
                if (a.Fighter == null || exit == null || exit.Message == null || exit.Message.Length < 4
                    || !exit.Message.StartsWith("t_", StringComparison.OrdinalIgnoreCase))
                    return false;
                leaveTo = Play.LevelOfCode(exit.Message.Substring(2));
                PointRecord there = leaveTo != null ? Play.FindPointIn(leaveTo, pointName) : null;
                if (there == null)
                    return false;
                tx = there.X + there.W / 2;
                ty = there.Y + there.H / 2;
                th = there.Angle;
            }
            if (replaceSlot)
            {
                a.SetControl(null);
                a.Journal = new List<ControlLine>();
                directed.Add(a);
            }
            a.Run = a.Runs = run;   // its own way of walking, as MoveC's (the last word of 0x5ca430)
            a.MoveTo(x, y, false, h, Route(a, x, y));
            a.TeleportAtEnd = true;
            // like MoveC, the walk passes through people and walls (person-control.md E): the hero standing in the
            // inn doorway no longer holds Barthelago back until the stuck timeout teleports him
            a.BeginScriptNoClip();
            a.TeleX = tx;
            a.TeleY = ty;
            a.TeleHeading = th;
            a.LeaveTo = leaveTo;
            if (leaveTo != null)
            {
                a.TeleportAtEnd = false;   // it stops at the exit; (TeleX, TeleY) is the point in the other level
                if (Engine.Skipping)
                {
                    if (replaceSlot)
                        Play.SendPersonToLevel(a.Fighter, leaveTo, tx, ty, th);
                    else
                    {
                        // a controller runs inside the pass over the level's persons: it is at the exit now and
                        // leaves after that pass (the MoveC_1tel walkers' check in Tick)
                        a.Mover.X = x;
                        a.Mover.Y = y;
                        a.Task = ScriptTask.None;
                    }
                }
                return true;
            }
            // An `m_` teleport record: the person comes out at the record's destination and walks on from there to
            // the point (the staged ai.dll go-to, see ScriptActor.WalkAfterTeleport). MeetJake's `while
            // !INAREA-p-justinside` waits for the hero to cross the house's entry on that walk; appearing straight
            // at P_GoInsideAndWait (outside justinside) left the vignette looping forever.
            PointRecord rec = Play.FindPoint(exitName);
            PointRecord dest = null;
            if (rec != null && rec.Message != null && rec.Message.Length > 2 &&
                rec.Message.StartsWith("m_", StringComparison.OrdinalIgnoreCase))
                dest = Play.FindPoint(rec.Message.Substring(2));
            if (dest != null)
            {
                int ax, ay;
                TelePoints.ArrivalPoint(dest, out ax, out ay);
                a.TeleX = ax;
                a.TeleY = ay;
                a.TeleHeading = dest.Angle;
                a.WalkAfterTeleport = true;
                a.TeleWalk = true;
                a.AfterX = tx;
                a.AfterY = ty;
                a.AfterHeading = th;
                a.AfterRoute = Soulbringer.Physics.PathPlanner.Plan(Play.Collision, ax, ay, tx, ty, a.Mover.Params.Radius);
            }
            if (Engine.Skipping)
            {
                a.Mover.X = tx;
                a.Mover.Y = ty;
                a.Mover.Heading = th;
                a.Stop();
            }
            return true;
        }

        ScriptWait CmdLookAtTurn(string[] w)
        {
            return Direct(w);
        }

        ScriptWait CmdCapture(string[] w)
        {
            return Direct(w);
        }

        // A command that replaces the person's controller (MoveC, Capture, LookAtTurn, Wander, DelayControl,
        // AttackDemo2 ...): built by BuildControl and started at once.
        ScriptWait Direct(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
            {
                Engine.NoteOnce("script: " + w[0] + ": person not in the level: " + w[1]);
                return null;
            }
            EndFight(a);
            ScriptControl c = BuildControl(a, w, 0);
            if (c != null)
            {
                StartControl(a, c);
                Record(a, w, true);
            }
            return null;
        }

        // ---- saving the controllers (rebuild choice: ControlRecord, person-control.md G) ----

        // The person's journal: `w` built (replaces) or extended its controller.
        internal void Record(ScriptActor a, string[] w, bool replaces)
        {
            if (replaces)
                a.Journal = new List<ControlLine>();
            if (popped != null)
            {
                // `sub` was PopControl: the lines of the popped controller and its push go first, so that the replay has
                // it on the stack again (emoors' WM_BRIG_HUNT_3: SwitchOnSightOfPlayer ... PopControl)
                a.Journal = new List<ControlLine>(a.Journal);
                a.Journal.InsertRange(0, popped);
                a.Journal.Insert(popped.Count, LineOf(a, new[] { "PushControl", w[1] }));
                popped = null;
            }
            a.Journal.Add(LineOf(a, w));
            a.Stopped = false;
        }

        ControlLine LineOf(ScriptActor a, string[] w)
        {
            ControlLine l = new ControlLine();
            l.Words = (string[])w.Clone();
            l.X = a.Mover.X;
            l.Y = a.Mover.Y;
            l.Assumed = Engine.RunsEntryOrders;
            return l;
        }

        // The completed one-shot capture a level's placement block gives a person: `PlaceC NAME point` followed in
        // the same block by `Capture NAME clip` (no controller lines in between for NAME). The original restores that
        // capture's finished playback from s_ai.sav (ai_actor_load_from_file 0x10051a60); without a rebuild control
        // record this is the same state. Null when the script has no such pair.
        public ControlRecord AuthoredCapture(string level, string name)
        {
            string path = "data/script/" + level + ".s";
            if (Play.Files == null || !Play.Files.Exists(path))
                return null;
            bool placed = false;
            foreach (string raw in Play.Files.ReadAllText(path).Split('\n'))
            {
                List<string> w = ScriptWords.Split(raw);
                if (w.Count == 0 || w[0].StartsWith("//", StringComparison.Ordinal))
                    continue;
                if (Is(w[0], "PlaceC") && w.Count >= 3 && Is(w[1], name))
                {
                    placed = true;
                    continue;
                }
                if (!placed)
                    continue;
                if (Is(w[0], "Capture") && w.Count >= 3 && Is(w[1], name))
                {
                    ControlRecord r = new ControlRecord();
                    ControlLine l = new ControlLine();
                    l.Words = new[] { w[0], w[1], w[2] };
                    l.Assumed = true;
                    r.Lines.Add(l);
                    r.Done = true;
                    return r;
                }
                if (w.Count >= 2 && Is(w[1], name) || Is(w[0], "ENDIF") || Is(w[0], "END"))
                    placed = false;
            }
            return null;
        }

        // A loaded person's controller: its recorded lines run again (each from where the person stood when it
        // first ran), then the saved progress is put back. The person stays where the save left it.
        public void RestoreControl(Soulbringer.Combat.Fighter f, ControlRecord r)
        {
            if (f == null || r == null || !f.Alive())
                return;
            ScriptActor a = ActorOf(f);
            float x = a.Mover.X, y = a.Mover.Y, h = a.Mover.Heading;
            a.SetControl(null);
            a.Journal = new List<ControlLine>();
            foreach (ControlLine l in r.Lines)
            {
                if (l.Words == null || l.Words.Length < 2)
                    continue;
                a.Mover.X = l.X;
                a.Mover.Y = l.Y;
                ReplayControlLine(l.Words);
            }
            // A completed capture holds its last frame (ai_actor_load_from_file 0x10051a60 restores the playback):
            // replaying it from frame 0 stood Elsbeth's body (ravint1 cF_TALK_THEN_DIE) up again after every load,
            // the standing idle blended into the whole clip. The saved position already includes its root motion.
            if (r.Done && a.Task == ScriptTask.Capture && a.Capture != null && a.Anim != null && a.Anim.Player.Current == a.Capture)
            {
                a.Anim.RootMotionClip = null;
                a.Anim.Player.Time = a.Capture.FrameCount - 1;
                a.Anim.Player.Ended = true;
                a.Anim.Player.Blend.Active = false;
                a.Anim.FaceMover();
            }
            a.Stopped = r.Lines.Count == 0;
            foreach (ControlLine l in a.Journal)
                l.Assumed = r.Assumed;
            a.Mover.X = x;
            a.Mover.Y = y;
            a.Mover.Heading = h;
            a.Mover.Params.NoClip = false;
            a.Stop();
            a.TaskOwner = null;
            directed.Remove(a);
            if (a.Control != null)
            {
                int i = 0;
                a.Control.LoadState(r.State, ref i);
                a.ControlDone = r.Done;
            }
        }

        void ReplayControlLine(string[] w)
        {
            switch (w[0].ToLowerInvariant())
            {
                case "addcontrol": CmdAddControl(w); break;
                case "addfilter": CmdAddFilter(w); break;
                case "addfiltercompleteonsightofplayer": CmdAddFilterCompleteOnSight(w); break;
                case "sequenceloops": CmdSequenceLoops(w); break;
                case "sequencerandomlyselects": CmdSequenceRandomlySelects(w); break;
                case "setscriptflagcontrol": CmdSetScriptFlagControl(w); break;
                case "switchonsightofplayer": CmdSwitchOnSight(w); break;
                case "switchonscriptflag": CmdSwitchOnScriptFlag(w); break;
                case "filter": CmdFilter(w); break;
                case "pushcontrol": CmdPushControl(w); break;
                default: Direct(w); break;
            }
        }

        // A TDCapture in progress: its notify frames (vignettes to run) and an AddControl flag for its end.
        public class CaptureNotify
        {
            public ScriptActor Actor;
            public ClipRef Clip;
            public float Frames;                                   // elapsed, at FramesPerSecond
            public List<KeyValuePair<float, string>> Notifies = new List<KeyValuePair<float, string>>();
            public string EndFlag;
        }

        public const float NotifyFramesPerSecond = 30.0f;
        readonly List<CaptureNotify> notifies = new List<CaptureNotify>();

        // TDCapture who clip point a b [notify frame vig | notifies n (frame vig)*]: the actor turns to the point and
        // plays the capture; each listed frame (the capture's playhead) runs the vignette once; any left when the
        // capture ends run then; with no clip the frames count at 30/s. Seen: eriv bell (cM_RING_BELL2 pRING_BELL 120 9 notifies 3 150
        // AllisBellRing ...), the blacksmith's anvil. a / b (120 9): the clip frame and point (9 = right hand) that meet the point.
        ScriptWait CmdTDCapture(string[] w)
        {
            return Direct(w);
        }

        CaptureControl BuildTDCapture(string[] w, int k)
        {
            CaptureNotify n = BuildCaptureNotify(w, k + 6);
            CaptureControl c = new CaptureControl();
            c.Clip = w[k + 2];
            c.Notify = n;
            PointRecord p = Play.FindPoint(w[k + 3]);
            if (p != null)
            {
                float x = p.X + p.W * 0.5f, y = p.Y + p.H * 0.5f;
                // TDCapture a b: stand where the clip's point b at frame a lands on the point, facing its angle
                // (ai_obj_motion_get_heading_and_distance ai 0x100595f0 -> start = point - (sin, cos)(heading +
                // angle) * distance; ai 0x10008f40 / 0x10009360). The original reads the root's forward travel where
                // the sideways travel belongs (PickMotion.CaptureOffset): Allis's bell ringer stands 24 units further
                // to the side than an exact hand-on-point stand. TCapture has no angle: kept on the point.
                if (Is(w[k], "tdcapture") && k + 5 < w.Length)
                {
                    ClipRef clip = CaptureClip(w[k + 2]);
                    int a = Math.Max(0, ScriptEngine.Atoi(w[k + 4])), b = Math.Max(0, ScriptEngine.Atoi(w[k + 5]));
                    if (clip != null && clip.FrameCount > 0 && b < Soulbringer.Animation.MotionLibrary.HumanoidPoints)
                    {
                        Soulbringer.Interaction.PickEntry e = new Soulbringer.Interaction.PickEntry();
                        Soulbringer.Interaction.PickMotion.CaptureOffset(clip, Math.Min(a, clip.FrameCount - 1), b, out e.Forward, out e.Right);
                        Soulbringer.Interaction.PickMotion.StandPoint(e, x, y, p.Angle, out x, out y);
                    }
                }
                c.Heading = p.Angle;
                c.Walk = new MoveControl(x, y, true, p.Angle, false);
            }
            return c;
        }

        // Both Capture and TDCapture use ai.dll's frame notifications (0x5c4130).
        CaptureNotify BuildCaptureNotify(string[] w, int i)
        {
            CaptureNotify n = new CaptureNotify();
            if (i < w.Length && string.Equals(w[i], "notify", StringComparison.OrdinalIgnoreCase) && i + 2 < w.Length)
                n.Notifies.Add(new KeyValuePair<float, string>(Math.Max(0, ScriptEngine.Atoi(w[i + 1])), w[i + 2]));
            else if (i + 1 < w.Length && string.Equals(w[i], "notifies", StringComparison.OrdinalIgnoreCase))
            {
                int count = ScriptEngine.Atoi(w[i + 1]);
                for (int q = 0, j = i + 2; q < count && j + 1 < w.Length; q++, j += 2)
                    n.Notifies.Add(new KeyValuePair<float, string>(Math.Max(0, ScriptEngine.Atoi(w[j])), w[j + 1]));
            }
            return n;
        }

        public void StartNotify(CaptureNotify n, ScriptActor a)
        {
            n.Actor = a;
            n.Frames = 0;
            n.Clip = null;
            if (!notifies.Contains(n))
                notifies.Add(n);
        }

        public bool NotifyRunning(CaptureNotify n)
        {
            return notifies.Contains(n);
        }

        // ---- person controllers (docs/mechanics/person-control.md) ----

        // AddControl who sub...: the sub-command is built on an empty slot (`sub person args`) and appended to the
        // person's controller. was: script_handler_person_control_commands (0x5c4130) addcontrol -> +0x1cc / +0x1d0 / +0x1d4
        ScriptWait CmdAddControl(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
                return null;
            ScriptControl c = BuildControl(a, SubCommand(w, 2), 0);
            if (c != null)
            {
                a.AppendControl(c);
                Record(a, w, false);
            }
            return null;
        }

        // words[k..] as a command line of its own with the person after the keyword ("Capture MG_PATA cM_GUARD_STAND1").
        static string[] SubCommand(string[] w, int k)
        {
            string[] s = new string[w.Length - k + 1];
            s[0] = w[k];
            s[1] = w[1];
            Array.Copy(w, k + 1, s, 2, w.Length - k - 1);
            return s;
        }

        static bool Is(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        // RestrictedWander* (game 0x5cafa0 / 0x5cac20): DontGoFar(post, 350, 2800) on the wander half; the attack
        // half's DontGoFar(post, 350, 3920) (...ButAttackOnSight, 0x45750000) / (post, 350, 3930) (...IfProvoked,
        // 0x4575a000) is the combat brain's per-fighter leash (Fighter.Leashed, CombatSystem.Brain).
        public const float RestrictedNear = 350.0f, RestrictedFar = 2800.0f;
        public const float RestrictedAttackFar = 3920.0f, RestrictedProvokedAttackFar = 3930.0f;
        public const float WanderCell = 256.0f;   // WanderNotFar a b: map cells (a << 8, b << 8; 0x5f7c3c)
        public const int WanderNotFarNear = 15, WanderNotFarFar = 5;   // the 2-word form's defaults (0x5eb490)

        // A controller from a command line `keyword person args...` (w[k] = keyword). Null: not a controller the
        // rebuild knows (logged once).
        ScriptWait CmdFreezePerson(string[] w)
        {
            Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(w[1]) : null;
            if (f != null) f.Frozen = Is(w[0], "FreezeC");
            return null;
        }

        ScriptWait CmdSpider(string[] w)
        {
            Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(w[1]) : null;
            if (f == null || !f.Anim.Library.IsSpider) return null;
            if (Is(w[0], "SpiderBite")) Play.Combat.SpiderBite(f, true);
            else return Direct(w);
            return null;
        }

        public ScriptControl BuildControl(ScriptActor a, string[] w, int k)
        {
            string kw = w[k];
            int n = w.Length - k;   // words including keyword and person
            float x, y, h;
            switch (kw.ToLowerInvariant())
            {
                case "aggressivespider":
                case "spiderattack":
                    return new SpiderAttackControl();
                case "movec":
                case "movecdir":
                    if (n < 3 || !Where(w[k + 2], out x, out y, out h))
                        return null;
                    return new MoveControl(x, y, Is(kw, "movecdir"), h, n >= 4 && Is(w[k + 3], "run")) { SetsWalkType = true };
                case "follow":   // Follow person [target]: the 2-word form follows "P" (0x36971d0)
                    {
                        FollowControl fc = new FollowControl();
                        fc.Target = n >= 3 ? w[k + 2] : "P";
                        return fc;
                    }
                case "lookat":
                case "lookatfollow":
                    {
                        if (n < 3)
                            return null;
                        GlanceControl g = new GlanceControl();
                        g.Target = w[k + 2];
                        g.Follow = Is(kw, "lookatfollow");
                        return g;
                    }
                case "lookatturn":
                case "face":
                case "lookatturnfollow":
                    {
                        if (n < 3)
                            return null;
                        TurnControl t = new TurnControl();
                        t.Target = w[k + 2];
                        t.Follow = kw.EndsWith("follow", StringComparison.OrdinalIgnoreCase);
                        return t;
                    }
                case "capture":
                    {
                        if (n < 3)
                            return null;
                        CaptureControl c = new CaptureControl();
                        c.Clip = w[k + 2];
                        if (n > 3)
                            c.Notify = BuildCaptureNotify(w, k + 3);
                        return c;
                    }
                case "tdcapture":
                case "tcapture":
                    return n >= 4 ? BuildTDCapture(w, k) : null;
                case "delaycontrol":
                    {
                        DelayControl d = new DelayControl();
                        d.Base = n >= 3 ? ParseFloat(w[k + 2]) : 0;
                        d.Random = n >= 4 ? ParseFloat(w[k + 3]) : 0;
                        return d;
                    }
                case "setscriptflagcontrol":
                    {
                        FlagControl f = new FlagControl();
                        f.Flag = w[k + 2];
                        return f;
                    }
                case "wander":
                    return new WanderControl();
                case "wandernotfar":
                    {
                        int near = n == 4 ? ScriptEngine.Atoi(w[k + 2]) : WanderNotFarNear;
                        int far = n == 4 ? ScriptEngine.Atoi(w[k + 3]) : WanderNotFarFar;
                        return DontGoFar(new WanderControl(), a.Mover.X, a.Mover.Y, near * WanderCell, far * WanderCell);
                    }
                case "wanderinrectangle":
                    {
                        // One rectangle from the centre of the first record to the centre of the second (the
                        // corners, e.g. pCALDOR_A / pCALDOR_B); refused unless the first is below-left of the second.
                        // was: script_handler_person_control_commands (0x5c4130) "wanderinrectangle", AI vfn 0x18c
                        if (w.Length < k + 4)
                            return null;
                        PointRecord a0 = Play.FindPoint(w[k + 2]), b0 = Play.FindPoint(w[k + 3]);
                        if (a0 == null || b0 == null)
                            return null;
                        int x1 = (ushort)(a0.X + (a0.W >> 1)), y1 = (ushort)(a0.Y + (a0.H >> 1));
                        int x2 = (ushort)(b0.X + (b0.W >> 1)), y2 = (ushort)(b0.Y + (b0.H >> 1));
                        if (!(x1 < x2 && y1 < y2))
                            return null;
                        WanderControl wc = new WanderControl();
                        wc.Rects = new List<int[]> { new int[] { x1, y1, x2, y2 } };
                        return wc;
                    }
                case "movec_1tel":
                    {
                        // AddControl person MoveC_1tel record point [mode] (faith.s StartBartsAssault: Allis runs past
                        // two points, then into Elric's house through FS_ELRIC_1). The sub-command builds its go-to on
                        // the empty slot (script_execute_sub_command 0x5cb610) and AddControl appends it (+0x1d4).
                        // Before, the rebuild knew no such controller and dropped the line: Allis stayed outside.
                        if (n != 4 && n != 5)
                            return null;
                        TeleMoveControl tm = new TeleMoveControl();
                        tm.Exit = w[k + 2];
                        tm.Point = w[k + 3];
                        tm.Run = n == 5 && Is(w[k + 4], "run");
                        return tm;
                    }
                case "engage":
                case "engagepoint":
                    {
                        if (n < 3)
                            return null;
                        MoveControl m = new MoveControl(0, 0, Is(kw, "engagepoint"), 0, false);
                        m.Target = w[k + 2];
                        m.Within = n >= 4 ? ScriptEngine.Atoi(w[k + 3]) : EngageDistance;
                        return m;
                    }
                case "runawayfrom":
                    {
                        RunAwayControl r = new RunAwayControl();
                        r.From = n >= 3 ? w[k + 2] : "P";
                        return r;
                    }
                case "popcontrol":
                    {
                        if (controlStack.Count == 0)
                        {
                            Engine.NoteOnce("script: PopControl: null control popped");
                            return null;
                        }
                        ScriptControl c = controlStack[controlStack.Count - 1];
                        controlStack.RemoveAt(controlStack.Count - 1);
                        popped = c != null ? journalStack[journalStack.Count - 1] : null;
                        journalStack.RemoveAt(journalStack.Count - 1);
                        return c;
                    }
                case "filter":
                    {
                        int argc;
                        FilterKind fk;
                        if (n < 4 || !FilterArgs(w[k + 2], out fk, out argc) || k + 2 + argc >= w.Length)
                            return null;
                        ScriptControl inner = BuildControl(a, SubCommandAt(w, k + 2 + argc, w[k + 1]), 0);
                        return MakeFilter(a, inner, w, k + 2);
                    }
                case "waituntildamaged":
                    {
                        FilterControl f = new FilterControl();
                        f.Kind = FilterKind.CompletesOnDamaged;
                        return f;
                    }
                case "synchronizewith":
                    {
                        if (n < 3)
                            return null;
                        SynchronizeControl s = new SynchronizeControl();
                        s.Partner = w[k + 2];
                        return s;
                    }
                case "playchopcapture":
                    return new ChopControl();
                case "notificationcontrol":
                case "tostancecontrol":
                case "toscriptstancecontrol":
                case "captureinscriptstance":
                    {
                        Engine.NoteOnce("script: controller " + kw + " completes at once (not modelled)");
                        DoneControl d = new DoneControl();
                        d.Name = kw;
                        return d;
                    }
            }
            if (kw.IndexOf("attack", StringComparison.OrdinalIgnoreCase) >= 0 || Is(kw, "BrigandControl6"))
            {
                AttackControl at = new AttackControl();
                at.Name = kw;
                // *Wander*AttackOnSight: wanders (restricted near its post) until it sees the hero
                if (kw.IndexOf("wander", StringComparison.OrdinalIgnoreCase) >= 0 && a.Fighter != null)
                {
                    a.Fighter.Hostile = true;
                    if (kw.StartsWith("restricted", StringComparison.OrdinalIgnoreCase))
                    {
                        Leash(a.Fighter, a.Mover.X, a.Mover.Y, kw.EndsWith("ifprovoked", StringComparison.OrdinalIgnoreCase)
                            ? RestrictedProvokedAttackFar : RestrictedAttackFar);
                        return DontGoFar(new WanderControl(), a.Mover.X, a.Mover.Y, RestrictedNear, RestrictedFar);
                    }
                    return new WanderControl();
                }
                return at;
            }
            if (kw.StartsWith("restrictedwander", StringComparison.OrdinalIgnoreCase))
                return DontGoFar(new WanderControl(), a.Mover.X, a.Mover.Y, RestrictedNear, RestrictedFar);
            Engine.NoteOnce("script: controller not implemented: " + kw);
            return null;
        }

        // The attack half's DontGoFar around the person's place when the command ran (the actor's map_x / map_y).
        static void Leash(Soulbringer.Combat.Fighter f, float x, float y, float far)
        {
            f.Leashed = true;
            f.LeashX = x;
            f.LeashY = y;
            f.LeashNear = RestrictedNear;
            f.LeashFar = far;
            f.LeashThreshold = far;
        }

        static string[] SubCommandAt(string[] w, int k, string person)
        {
            string[] s = new string[w.Length - k + 1];
            s[0] = w[k];
            s[1] = person;
            Array.Copy(w, k + 1, s, 2, w.Length - k - 1);
            return s;
        }

        static FilterControl DontGoFar(ScriptControl inner, float x, float y, float near, float far)
        {
            FilterControl f = new FilterControl();
            f.Kind = FilterKind.DontGoFar;
            f.Inner = inner;
            f.X = x;
            f.Y = y;
            f.Near = near;
            f.Far = far;
            f.Threshold = far;
            return f;
        }

        // The modifier word of AddFilter / Filter and its word count (keyword + person + modifier + args), as 0x5c4130.
        static bool FilterArgs(string m, out FilterKind kind, out int words)
        {
            words = 1;
            kind = FilterKind.Permanent;
            switch (m.ToLowerInvariant())
            {
                case "filtertostart": kind = FilterKind.FilterToStart; return true;
                case "permanent": kind = FilterKind.Permanent; return true;
                case "untilsuccess": kind = FilterKind.UntilSuccess; return true;
                case "failcompletes": kind = FilterKind.FailCompletes; return true;
                case "keepposition": kind = FilterKind.KeepPosition; words = 2; return true;
                case "keeppositiond": kind = FilterKind.KeepPositionD; words = 2; return true;
                case "dontgofar": kind = FilterKind.DontGoFar; words = 3; return true;
                case "dontgofarfrom": kind = FilterKind.DontGoFar; words = 4; return true;
                case "completesonsightofplayer": kind = FilterKind.CompletesOnSightOfPlayer; return true;
                case "completesondamaged": kind = FilterKind.CompletesOnDamaged; return true;
                case "completesonscriptflag": kind = FilterKind.CompletesOnScriptFlag; words = 2; return true;
                case "timeout": kind = FilterKind.Timeout; words = 2; return true;
            }
            return false;
        }

        // A filter from `modifier args` at w[m..] around `inner`.
        FilterControl MakeFilter(ScriptActor a, ScriptControl inner, string[] w, int m)
        {
            FilterKind kind;
            int words;
            if (!FilterArgs(w[m], out kind, out words) || m + words > w.Length)
                return null;
            FilterControl f = new FilterControl();
            f.Kind = kind;
            f.Inner = inner;
            string mod = w[m].ToLowerInvariant();
            if (kind == FilterKind.Timeout)
                f.Seconds = ParseFloat(w[m + 1]);
            else if (kind == FilterKind.CompletesOnScriptFlag)
                f.Flag = w[m + 1];
            else if (kind == FilterKind.KeepPosition || kind == FilterKind.KeepPositionD)
            {
                PointRecord p = Play.FindPoint(w[m + 1]);
                if (p == null)
                    return null;
                f.X = p.X + p.W * 0.5f;
                f.Y = p.Y + p.H * 0.5f;
                f.Heading = p.Angle;
                f.Near = FilterControl.KeepNear;
                f.Far = f.Threshold = FilterControl.KeepFar;
            }
            else if (kind == FilterKind.DontGoFar)
            {
                // dontgofar d1 d2 (from the person's place now) / dontgofarfrom d1 d2 point: units as given (strtod)
                f.X = a.Mover.X;
                f.Y = a.Mover.Y;
                if (mod == "dontgofarfrom")
                {
                    PointRecord p = Play.FindPoint(w[m + 3]);
                    if (p == null)
                        return null;
                    f.X = p.X + p.W * 0.5f;
                    f.Y = p.Y + p.H * 0.5f;
                }
                f.Near = ParseFloat(w[m + 1]);
                f.Far = f.Threshold = ParseFloat(w[m + 2]);
            }
            return f;
        }

        // AddFilter person modifier [args]: wraps the person's controller (0x5c4130 addfilter: +0x1cc take, +0x1d0
        // put back, then the modifier's wrap).
        ScriptWait CmdAddFilter(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
                return null;
            if (a.Control == null)
            {
                Engine.NoteOnce("script: AddFilter: " + w[1] + " has no controller");
                return null;
            }
            FilterControl f = MakeFilter(a, a.Control, w, 2);
            if (f == null)
            {
                Engine.NoteOnce("script: AddFilter " + w[2] + " not understood");
                return null;
            }
            a.Control = f;
            if (a.ControlDone)
            {
                a.ControlDone = false;
                f.Restart();
            }
            Record(a, w, false);
            return null;
        }

        // AddFilterCompleteOnSightOfPlayer person: the 2-word form (objmgr_invoke_render_method_1bc_by_name).
        ScriptWait CmdAddFilterCompleteOnSight(string[] w)
        {
            return CmdAddFilter(new string[] { "AddFilter", w[1], "CompletesOnSightOfPlayer" });
        }

        // Filter person modifier [args] sub...: a new controller built from sub, wrapped, replaces the slot.
        ScriptWait CmdFilter(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
                return null;
            EndFight(a);
            ScriptControl c = BuildControl(a, w, 0);
            if (c != null)
            {
                StartControl(a, c);
                Record(a, w, true);
            }
            return null;
        }

        ScriptWait CmdSequenceLoops(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a != null && a.Control != null)
            {
                a.SetSequenceMode(1);
                Record(a, w, false);
            }
            return null;
        }

        ScriptWait CmdSequenceRandomlySelects(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a != null && a.Control != null)
            {
                a.SetSequenceMode(2);
                Record(a, w, false);
            }
            return null;
        }

        // SetScriptFlagControl person flag: the flag node wraps the person's controller (+0x294): set once it completes.
        ScriptWait CmdSetScriptFlagControl(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
                return null;
            FlagControl f = new FlagControl();
            f.Flag = w[2];
            a.AppendControl(f);
            Record(a, w, false);
            return null;
        }

        // PushControl / PopControl: one global stack of controllers (misc_id_list_push_capped / misc_int_stack_pop).
        // Push takes the person's controller off it (the slot is left empty).
        readonly List<ScriptControl> controlStack = new List<ScriptControl>();
        readonly List<List<ControlLine>> journalStack = new List<List<ControlLine>>();   // the pushed controllers' lines
        List<ControlLine> popped;   // the lines of the controller BuildControl has just taken from the stack, for Record

        ScriptWait CmdPushControl(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
                return null;
            controlStack.Add(a.Control);
            journalStack.Add(a.Journal);
            a.Journal = new List<ControlLine>();
            if (controlStack.Count > 50)
            {
                controlStack.RemoveAt(0);
                journalStack.RemoveAt(0);
            }
            a.Control = null;
            a.ControlDone = true;
            a.TaskOwner = null;
            return null;
        }

        ScriptWait CmdPopControl(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
                return null;
            ScriptControl c = BuildControl(a, w, 0);
            a.Journal = c != null ? popped : new List<ControlLine>();
            popped = null;
            a.Control = c;
            a.ControlDone = c == null;
            a.TaskOwner = null;
            return null;
        }

        // SwitchOnSightOfPlayer person sub... / SwitchOnScriptFlag person flag sub...: (+0x174 / +0x298)
        ScriptWait CmdSwitchOnSight(string[] w)
        {
            return Switch(w, null, 2);
        }

        ScriptWait CmdSwitchOnScriptFlag(string[] w)
        {
            return Switch(w, w[2], 3);
        }

        ScriptWait Switch(string[] w, string flag, int k)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
                return null;
            if (a.Control == null)
            {
                Engine.NoteOnce("script: " + w[0] + ": " + w[1] + " has no controller");
                return null;
            }
            ScriptControl sub = BuildControl(a, SubCommand(w, k), 0);
            if (sub == null)
                return null;
            SwitchControl s = new SwitchControl();
            s.Normal = a.Control;
            s.Sub = sub;
            s.Flag = flag;
            if (a.ControlDone)
                s.Normal.Restart();
            a.Control = s;
            a.ControlDone = false;
            Record(a, w, false);
            return null;
        }

        // GiveSightOfPlayerTo / a sighting: the person's memory record {"P", now} counts as seeing for 15 s
        // (ai_append_named_context_record ai 0x1005a6f0, ai_obj_accept_entry_with_recent_cache ai 0x1005a4e0).
        public const float GivenSightSeconds = Soulbringer.Combat.CombatSystem.SightMemory;

        // GiveSightOfPlayerTo person (+0x2cc = ai 0x10006e80): the memory record, as if the person had just seen him.
        ScriptWait CmdGiveSight(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a != null)
                a.SightGiven = GivenSightSeconds;
            return null;
        }

        // The person sees the hero, or did in the last GivenSightSeconds (CombatSystem.SeesNow has the rule).
        // A sighting refreshes the memory.
        public bool Sees(ScriptActor a)
        {
            return a != Hero && Sees(Play, a);
        }

        public static bool Sees(PlaySession play, ScriptActor a)
        {
            if (play.World.Hp <= 0)
                return false;
            if (Soulbringer.Combat.CombatSystem.SeesNow(play, a.Mover, play.Hero, a.Anim != null && a.Anim.Library.IsKraken))
                a.SightGiven = GivenSightSeconds;
            return a.SightGiven > 0;
        }

        // ---- the level's pathfind graph (pathfind.tyy / .tyz) for wandering ----
        Soulbringer.Formats.Level.PathfindGraph graph;
        string graphLevel;

        public Soulbringer.Formats.Level.PathfindGraph Graph()
        {
            string lv = Play.Level != null ? Play.Level.Directory : null;
            if (lv == graphLevel)
                return graph;
            graphLevel = lv;
            graph = null;
            string d = "levels/" + lv + "/";
            if (lv != null && Play.Files != null && Play.Files.Exists(d + "pathfind.tyy") && Play.Files.Exists(d + "pathfind.tyz"))
            {
                try { graph = Soulbringer.Formats.Level.PathfindGraph.Parse(Play.Files.ReadAllBytes(d + "pathfind.tyy"), Play.Files.ReadAllBytes(d + "pathfind.tyz")); }
                catch (FormatException e) { Engine.NoteOnce("pathfind: " + e.Message); }
            }
            return graph;
        }

        public int RandomIndex(int n)
        {
            return n <= 1 ? 0 : (int)((long)Play.Rand.Next() * n / 32768);
        }

        public float RandomFloat(float scale)
        {
            return Play.Rand.Next() * scale / 32768.0f;
        }

        // A wander leg's end: inside the map, outside the collision shapes, reachable on a straight line.
        public bool Walkable(ScriptActor a, float x, float y)
        {
            Soulbringer.Physics.CollisionWorld c = Play.Collision;
            float r = a.Mover.Params.Radius;
            if (x < c.MinX + r || y < c.MinY + r || x > c.MaxX - r || y > c.MaxY - r || c.Overlaps(x, y, r))
                return false;
            return Soulbringer.Physics.PathPlanner.Clear(c, a.Mover.X, a.Mover.Y, x, y, r);
        }

        internal static float ParseFloat(string s)
        {
            float f;
            float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f);
            return f;
        }

        // Runs the person's controller one tick (all at once while a cutscene is skipped).
        void TickControls(ScriptActor a, float dt)
        {
            if (a == null)
                return;
            if (a.SightGiven > 0)
                a.SightGiven -= dt;
            if (a.Override != null)
            {
                if (a.Override.Tick(this, a, dt))
                    a.EndOverride();
                return;
            }
            for (int i = 0; i < (Engine.Skipping ? 64 : 1); i++)
            {
                if (a.Control == null || a.ControlDone)
                    return;
                a.ControlDone = a.Control.Tick(this, a, dt);
            }
        }

        // The posted commands among the script messages (PostMsg t_NX_HEXSTONE, PostMsg i_FAITH_HEXSTONE): t_/m_
        // travel as a tele record does, i_ re-posts the name for MSG-i conditions, f_/r_/x_ as an object click.
        // Other messages ("iALLIS", "c_o_dALLIS") stay for the MSG- conditions until a trigger pass has seen them
        // (ScriptMessages.EndPass).
        // was: misc_strtab_process_pending_commands (0x5468d0)
        void RunPendingCommands()
        {
            List<string> q = Engine.Messages.Queue;
            for (int i = 0; i < q.Count; i++)
            {
                string m = q[i];
                if (!ScriptMessages.IsCommand(m))
                    continue;
                q.RemoveAt(i);
                i--;
                switch (m[0])
                {
                    case 't':
                    case 'm':
                        if (Play.World.Hp > 0)
                            Play.UseTeleMessage(m);
                        break;
                    case 'i':
                        if (!q.Contains(m.Substring(2)))
                            Engine.Messages.Post(m.Substring(2));
                        break;
                    case 'f':
                    case 'r':
                    case 'x':
                        Soulbringer.Interaction.Interactor.RunCommand(Play, m);
                        break;
                    default:
                        Engine.NoteOnce("script: posted command not implemented: " + m);
                        break;
                }
                if (Play.PendingLevel != null)
                    return;
            }
        }

        // DisableTeleport / EnableTeleport record: a tele record's "t_"/"m_" becomes "tx"/"mx" (no trigger) and back.
        // was: misc_rect_record_restore_tx_by_name (0x546394), misc_rect_record_mark_tx_by_name (0x546304)
        ScriptWait CmdDisableTeleport(string[] w)
        {
            SetTeleportEnabled(w[1], false);
            return null;
        }

        ScriptWait CmdEnableTeleport(string[] w)
        {
            SetTeleportEnabled(w[1], true);
            return null;
        }

        void SetTeleportEnabled(string name, bool on)
        {
            if (Play.Objects == null)
                return;
            foreach (PointRecord r in Play.Objects.Tele)
            {
                if (!string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                string m = r.Message;
                if (m != null && m.Length >= 2 && (m[0] == 't' || m[0] == 'm'))
                {
                    if (on && m[1] == 'x')
                        r.Message = m[0] + "_" + m.Substring(2);
                    else if (!on && m[1] == '_')
                        r.Message = m[0] + "x" + m.Substring(2);
                }
                return;
            }
        }

        ScriptWait CmdFxInvisible(string[] w)
        {
            if (Actor(w[1]) == Hero && Hero != null)
            {
                HexVanish.Start(false);
                HeroInvisible = false;
                Play.Sounds.Add(new SoundRequest { Index = 0x2d6, X = Play.Hero.X, Y = Play.Hero.Y });
            }
            return null;
        }

        // A map position's centre as the dove commands take it: x + w/2, y + h/2, integer-halved.
        bool DovePoint(string name, string command, out int x, out int y)
        {
            x = y = 0;
            PointRecord p = Play.FindPoint(name);
            if (p == null)
            {
                Engine.Note("warning, " + command + "() - Map position " + name + " not found");
                return false;
            }
            x = p.X + p.W / 2;
            y = p.Y + p.H / 2;
            return true;
        }

        // PlaceDove name point. was: dove_place_at_map_position (0x477c68) -> dove_spawn_at_ground (0x47bdbc)
        ScriptWait CmdPlaceDove(string[] w)
        {
            int x, y;
            if (Play.Doves != null && DovePoint(w[2], "PlaceDove", out x, out y))
                Play.Doves.Place(w[1], x, y);
            return null;
        }

        // MoveDove name point. was: dove_move_to_map_position (0x4775b8)
        ScriptWait CmdMoveDove(string[] w)
        {
            int x, y;
            if (Play.Doves != null && DovePoint(w[2], "MoveDove", out x, out y) && !Play.Doves.Move(w[1], x, y))
                Engine.Note("warning, MoveDove() - no bird with name " + w[1] + " found");
            return null;
        }

        // CircleDove name point dz. was: dove_circle_at_map_position (0x476ecc) -> dove_circle (0x4774fc)
        ScriptWait CmdCircleDove(string[] w)
        {
            int x, y;
            if (Play.Doves != null && DovePoint(w[2], "CircleDove", out x, out y) && !Play.Doves.Circle(w[1], x, y, Atoi(w[3])))
                Engine.Note("warning, CircleDove() - no bird with name " + w[1] + " found");
            return null;
        }

        // RemoveDove name. was: misc_remove_named_record_by_name (0x476e34)
        ScriptWait CmdRemoveDove(string[] w)
        {
            if (Play.Doves != null)
                Play.Doves.Remove(w[1]);
            return null;
        }

        // was: world FX handler 0x5beb90, YellowFire x/y in 0x5e9790.
        ScriptWait CmdFxFire(string[] w)
        {
            if (Play.Combat == null) return null;
            string command = w[0].ToLowerInvariant();
            int colour = command.Contains("green") ? 2 : command.Contains("blue") ? 1 : 0;
            bool burn = command.EndsWith("burn", StringComparison.Ordinal);
            bool personBurn = command == "fx_burnperson";
            float x, y;
            if (w.Length == 3) { x = Atoi(w[1]); y = Atoi(w[2]); }
            else {
                Soulbringer.Combat.Fighter person = FindFighter(w[1]);
                if (person != null) { x = person.Mover.X; y = person.Mover.Y; }
                else {
                    if (burn || personBurn || colour == 2) return null;
                    PointRecord point = Play.FindPoint(w[1]);
                    if (point == null) return null;
                    x = (int)(point.X + point.W * 0.5f); y = (int)(point.Y + point.H * 0.5f);
                }
            }
            int sound = personBurn ? 0x2cf : colour == 2 ? 0x2d4 : colour == 1 ? 0x2d3 : 0x2e6;
            if (!burn) Play.Sounds.Add(new SoundRequest { Index = sound, X = (int)x, Y = (int)y, TrackPosition = true });
            Play.Combat.Particles.Fire(x, y, Play.Ground, colour, personBurn ? 500 : burn ? 33 : 40);
            return null;
        }

        // was: fx_spawn_ground_effect_pair_at_named_target (0x5289a8).
        ScriptWait CmdFxGlow(string[] w)
        {
            float x, y, heading;
            // The original resolves rectangles before people for this command.
            PointRecord p = Play.FindPoint(w[1]);
            if (p != null) { x = p.X + p.W / 2; y = p.Y + p.H / 2; }
            else if (!Where(w[1], out x, out y, out heading)) return null;
            Soulbringer.Fx.GlowColour colour = Soulbringer.Fx.GlowColour.White;
            int sound = 0x2e5;
            if (string.Equals(w[0], "FX_BlueFireGlow", StringComparison.OrdinalIgnoreCase))
            { colour = Soulbringer.Fx.GlowColour.Blue; sound = 0x2cd; }
            else if (string.Equals(w[0], "FX_RedFireGlow", StringComparison.OrdinalIgnoreCase))
            { colour = Soulbringer.Fx.GlowColour.Red; sound = 0x2de; }
            if (Play.World.GlowFountains.Spawn(x, y, Play.Ground.GroundHeight((int)x, (int)y), colour))
                Play.Sounds.Add(new SoundRequest { Index = sound, X = x, Y = y, TrackPosition = true });
            return null;
        }

        // was: MoveCart command dispatch (0x5eb490) -> 0x482d18.
        ScriptWait CmdMoveCart(string[] w)
        {
            Play.World.MineCarts.Move(Play, Atoi(w[1]), w[2]);
            return null;
        }

        ScriptWait CmdCartEffects(string[] w)
        {
            Play.World.MineCarts.Effects();
            return null;
        }

        // FX_Obelisk point: thunder, a flash, a bolt onto the point's centre and three pairs of glow emitters above it.
        // Nothing when the point is unknown.
        // was: fx_spawn_lightning_strike_at_named_rect (0x525134)
        ScriptWait CmdFxObelisk(string[] w)
        {
            PointRecord p = Play.FindPoint(w[1]);
            if (p == null)
                return null;
            float cx = p.X + p.W * 0.5f, cy = p.Y + p.H * 0.5f;
            SoundRequest r = new SoundRequest();
            r.Index = LightningStrike.ThunderSound;
            r.X = (int)cx;
            r.Y = (int)cy;
            Play.Sounds.Add(r);
            int ground = (int)Play.Ground.GroundHeight((int)cx, (int)cy);   // map_get_height_at at the truncated centre
            Play.Strikes.Add(LightningStrike.At(cx, cy, ground, Play.FxRandom));
            Play.World.GlowFountains.SpawnObelisk(cx, cy, ground);
            Engine.Note("FX_Obelisk at " + w[1]);
            return null;
        }

        // FX_Sprinkle person: wavs.dat sound 0x2e0 at the person and a 100-particle sprinkle burst on it
        // (fx_spawn_particle_by_obj_name, template 0x2b8cafc; 0x5beb90). Shared hand emitter, also used at lecterns.
        public const int SprinkleSound = 0x2e0;

        // was: fx_spawn_burst_fountain_at_named_obj (0x5185f4). The script owns the
        // permanent-death flag, reward and stake consumption; the body remains on the map.
        ScriptWait CmdFxHexStake(string[] w)
        {
            Soulbringer.Combat.Fighter f = FindFighter(w[1]);
            if (f == null || Play.Combat == null) return null;
            Play.Sounds.Add(new SoundRequest { Index = 0x281, X = f.Mover.X, Y = f.Mover.Y });
            Play.Combat.Particles.HexStake(f, Play.Skeleton, Play.Ground);
            return null;
        }

        ScriptWait CmdFxSprinkle(string[] w)
        {
            float x, y, h;
            if (!WhereIs(w[1], out x, out y, out h))
                return null;
            SoundRequest r = new SoundRequest();
            r.Index = SprinkleSound;
            r.X = x;
            r.Y = y;
            Play.Sounds.Add(r);
            if (Play.Combat != null)
                Play.Combat.Particles.Sprinkle(FindFighter(w[1]));
            Engine.Note("FX_Sprinkle at " + w[1]);
            return null;
        }

        // SpellPanel school: opens the magic (spell book) screen on that school (misc_set_item_category_index_by_name
        // 0x5a8044: ARROWS 0 .. TRINKETS 12 into 0x6b810c, ui_run_ingame_screen_loop(3)). The rebuild has no magic
        // screen yet: the request waits in PlaySession.PendingSpellPanel for the host.
        public static readonly string[] SpellSchools = { "ARROWS", "BREATHS", "CLOAKS", "CORPSES", "DREAMS", "FEARS",
            "GLYPHS", "KNIVES", "MANIPULATIONS", "MEDICINES", "STONES", "STORMS", "TRINKETS" };

        ScriptWait CmdSpellPanel(string[] w)
        {
            int idx = Array.FindIndex(SpellSchools, n => string.Equals(n, w[1], StringComparison.OrdinalIgnoreCase));
            Play.PendingSpellPanel = idx < 0 ? 0 : idx;
            Engine.Note("SpellPanel " + SpellSchools[Play.PendingSpellPanel]);
            return null;
        }

        ScriptWait CmdFxVisible(string[] w)
        {
            if (Actor(w[1]) == Hero && Hero != null)
            {
                HexVanish.Start(true);
                HexDust.Burst(Play.Hero.X, Play.Hero.Y, Play.Ground.GroundHeight(Play.Hero.X, Play.Hero.Y));
                HeroInvisible = false;
                Play.Sounds.Add(new SoundRequest { Index = 0x2e3, X = Play.Hero.X, Y = Play.Hero.Y });
            }
            return null;
        }

        // PlaySFX wav: the wav once (at the hero; the original plays it unpositioned).
        ScriptWait CmdPlaySFX(string[] w)
        {
            SoundRequest r = new SoundRequest();
            r.Name = w[1];
            r.X = Play.Hero.X;
            r.Y = Play.Hero.Y;
            Play.Sounds.Add(r);
            Engine.Note("sfx " + w[1]);
            return null;
        }

        // GainMP P n: the hero's mana up by n, capped at the maximum.
        ScriptWait CmdGainMP(string[] w)
        {
            if (!string.Equals(w[1], "P", StringComparison.OrdinalIgnoreCase))
                return null;
            Play.World.Mana = Math.Min(Play.World.ManaMax, Play.World.Mana + ScriptEngine.Atoi(w[2]));
            return null;
        }

        void TickNotifies(float seconds)
        {
            for (int i = 0; i < notifies.Count; i++)
            {
                CaptureNotify n = notifies[i];
                bool playing = n.Clip != null && n.Actor.Task == ScriptTask.Capture && n.Actor.Capture == n.Clip;
                // notify frames are the capture's own frames (its playhead); without a clip, 30 per second
                n.Frames = playing ? n.Actor.Anim.Player.Time : n.Frames + seconds * NotifyFramesPerSecond;
                // without a clip the capture "lasts" until its last notify frame
                if (n.Clip == null && n.Notifies.Count > 0)
                    playing = n.Frames < n.Notifies[n.Notifies.Count - 1].Key;
                if (Engine.Skipping)
                    playing = false;
                while (n.Notifies.Count > 0 && (!playing || n.Notifies[0].Key <= n.Frames))
                {
                    string vig = n.Notifies[0].Value;
                    n.Notifies.RemoveAt(0);
                    ScriptBlock b = Engine.FindVig(vig);
                    if (b != null)
                        Engine.RunNotification(b);
                    else
                        Engine.NoteOnce("script: capture: no vignette " + vig);
                }
                if (!playing)
                {
                    if (n.EndFlag != null)
                        Engine.Flags.Set(n.EndFlag, 1);
                    notifies.RemoveAt(i);
                    i--;
                }
            }
        }

        // PlaySFXPerson wav person: the wav once at the person. was: script_handler_world_fx_sound_commands (0x5beb90)
        ScriptWait CmdPlaySFXPerson(string[] w)
        {
            ScriptActor a = Actor(w[2]);
            SoundRequest r = new SoundRequest();
            r.Name = w[1];
            r.X = a != null && a.Mover != null ? a.Mover.X : Play.Hero.X;
            r.Y = a != null && a.Mover != null ? a.Mover.Y : Play.Hero.Y;
            Play.Sounds.Add(r);
            Engine.Note("sfx " + w[1] + " at " + w[2]);
            return null;
        }

        ScriptWait CmdStopC(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a != null)
            {
                EndFight(a);
                a.SetControl(null);
                a.Journal = new List<ControlLine>();
                a.Stopped = true;
            }
            return null;
        }

        ScriptWait CmdUUComplete(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a == null)
                return null;
            double t = w.Length == 3 ? ScriptEngine.Atoi(w[2]) * CompleteUnitsPerSecond : CompleteTimeout;
            ActorWait wt = new ActorWait();
            wt.Actor = a;
            wt.End = Engine.GameTime + t;
            return wt;
        }

        // ---- dialogue ----

        ScriptWait CmdSay(string[] w)
        {
            if (Dialogue == null) return null;
            SyncSkip();
            Dialogue.Say(w[1], w.Length == 3 ? w[2] : null, true);
            return new SpeechWait(Dialogue);
        }

        ScriptWait CmdQuickSay(string[] w)
        {
            if (Dialogue != null)
            {
                SyncSkip();
                Dialogue.Say(w[1], w.Length == 3 ? w[2] : null, true);
            }
            return null;
        }

        ScriptWait CmdUnimportantSay(string[] w)
        {
            if (Dialogue != null)
            {
                SyncSkip();
                Dialogue.Say(w[1], w.Length == 3 ? w[2] : null, false);
            }
            return null;
        }

        ScriptWait CmdUUSay(string[] w)
        {
            return Dialogue != null ? new SpeechWait(Dialogue) : null;
        }

        ScriptWait CmdAddChoice(string[] w)
        {
            if (Dialogue != null) Dialogue.AddChoice(ScriptEngine.Atoi(w[1]), w[2]);
            return null;
        }

        ScriptWait CmdClearChoices(string[] w) { if (Dialogue != null) Dialogue.ClearChoices(); return null; }
        ScriptWait CmdResetChoice(string[] w) { if (Dialogue != null) Dialogue.ResetChoice(); return null; }
        ScriptWait CmdSetChoiceToExit(string[] w) { if (Dialogue != null) Dialogue.SetChoiceToExit(); return null; }

        // The dialogue's skip flag follows the engine's at once: the engine clears Skipping when the skipped vignette
        // ends, and a vignette it triggers in the same pass (MeetAndrus -> gt_JUST_MET_ANDRUS -> TalkToAndrus) must
        // not inherit it (its menu then closed at once with CHOICE 0, and the Sleep choice was never offered).
        void SyncSkip()
        {
            if (Dialogue != null)
                Dialogue.SkipWaits = Engine.Skipping;
        }

        ScriptWait CmdGetChoice(string[] w)
        {
            if (Dialogue == null)
                return null;
            // any person in the level: Andrus in nforest is a placed fighter (staff), not the NPC slot; checking only
            // the slot made TalkToAndrus's menu exit at once (no Sleep choice, the story stuck)
            bool present = PersonOnMap(w[1]);
            EndFastSkip();
            SyncSkip();
            if (!Dialogue.BeginChoice(w[1], w.Length == 3 ? w[2] : null, present))
            {
                Engine.Choice = Dialogue.Choice;
                return null;
            }
            ChoiceWait c = new ChoiceWait();
            c.Dialogue = Dialogue;
            return c;
        }

        // EpiText id: the subtitle widget's text file is panel.uni (gfx_subtitle_setup 0x672fe0), where eplog1.. live.
        ScriptWait CmdEpiText(string[] w)
        {
            if (Dialogue == null) return null;
            string text = Play.PanelString(w[1]);
            if (text != null && text.Trim().Length > 0) Dialogue.ShowSubtitleText(text);
            else Dialogue.ShowSubtitle(w[1]);
            return null;
        }
        ScriptWait CmdEpiTextHide(string[] w) { if (Dialogue != null) Dialogue.HideSubtitle(); return null; }
        ScriptWait CmdEpiAlignLeft(string[] w) { if (Dialogue != null) Dialogue.SubtitleAlign = 0; return null; }
        ScriptWait CmdEpiAlignRight(string[] w) { if (Dialogue != null) Dialogue.SubtitleAlign = 1; return null; }
        ScriptWait CmdEpiAlignCentre(string[] w) { if (Dialogue != null) Dialogue.SubtitleAlign = 2; return null; }

        ScriptWait CmdUUEpi(string[] w)
        {
            if (Dialogue == null) return null;
            SubtitleWait s = new SubtitleWait();
            s.Dialogue = Dialogue;
            return s;
        }

        // was: obj_set_model_by_names (0x616538). Appearance changes never replace the
        // person's name, profile/reaction, HP or controls. The named override survives saves.
        ScriptWait CmdSwapModel(string[] w)
        {
            Soulbringer.Combat.Fighter f = FindFighter(w[1]);
            if (f == null || !HasPersonModel(w[2])) return null;
            f.Model = w[2];
            foreach (var swap in Play.World.ModelSwaps) {
                if (!string.Equals(swap.Person, w[1], StringComparison.OrdinalIgnoreCase)) continue;
                swap.Model = w[2];
                return null;
            }
            Play.World.ModelSwaps.Insert(0, new Soulbringer.Formats.Save.SaveModelSwap { Person = w[1], Model = w[2] });
            return null;
        }

        // The original ignores names absent from the loaded model table. Character models
        // come from this level's state directories or the shared data directories.
        bool HasPersonModel(string name)
        {
            if (Play.Files == null) return false;
            if (CharacterDir.IsCharacterDir(Play.Files, "data/" + name) ||
                CharacterDir.IsCharacterDir(Play.Files, "data/" + name + "/" + name)) return true;
            if (Play.Level == null) return false;
            string root = "levels/" + Play.Level.Directory;
            if (CharacterDir.IsCharacterDir(Play.Files, root + "/" + name)) return true;
            foreach (string state in Play.Files.ListDirectories(root))
                if (CharacterDir.IsCharacterDir(Play.Files, root + "/" + state + "/" + name)) return true;
            return false;
        }

        // was: npc_info_list_set_archetype, dispatched at 0x5e9d30. Does not swap the live model.
        ScriptWait CmdChangeProfile(string[] w)
        {
            if (Dialogue != null) Dialogue.Speakers.AddCharacter(w[1], w[2]);
            if (Play.Combat != null)
            {
                Play.Combat.Characters[w[1]] = w[2];
                Soulbringer.Combat.Fighter f = FindFighter(w[1]);
                if (f != null) f.Profile = Play.Combat.FindProfile(w[2]);
            }
            return null;
        }

        ScriptWait CmdAddCharacter(string[] w)
        {
            if (Dialogue != null) Dialogue.Speakers.AddCharacter(w[1], w[2]);
            return null;
        }

        // ---- camera ----

        // CamCut / CamPan [name [deg]], names matched in the original's order: a person first (the follow camera now
        // tracks that person at the follow distance and height: CamPan smooths there, CamCut jumps; with `deg` the eye
        // at its heading + deg), then a cam.dat node (the scripted camera on that node). "P" is the hero: no name or "P"
        // = back to the follow camera on the hero.
        // was: gfx_camera_focus_on_named_target (0x44e094), gfx_camera_snap_to_named_target (0x44e254),
        //      gfx_camera_set_target_by_name_yaw_offset[_and_settle] (0x44dbb8 / 0x44dda8)
        ScriptWait CamCommand(string[] w, bool cut)
        {
            if (w.Length == 1 || string.Equals(w[1], "P", StringComparison.OrdinalIgnoreCase))
            {
                float yaw = PlaySession.YawBehind(Play.Hero.Heading);
                if (w.Length == 3)
                    yaw = Play.Hero.Heading + ScriptEngine.Atoi(w[2]) * DegreesToRadians;
                ReleaseCamera(cut, w.Length >= 2, yaw, null);
                return null;
            }
            Soulbringer.Combat.Fighter person = Play.Combat != null ? Play.Combat.Find(w[1]) : null;
            if (person != null)
            {
                // the dead too: the original's person table keeps them (the rockpass farmer dies on camera)
                bool setYaw = w.Length == 3;
                float yaw = setYaw ? person.Mover.Heading + ScriptEngine.Atoi(w[2]) * DegreesToRadians : 0;
                ReleaseCamera(cut, setYaw, yaw, person);
                return null;
            }
            // An imported terrain asset may predate the cam.dat import: read the game's file then.
            if ((Play.Level.CameraNodes == null || Play.Level.CameraNodes.Count == 0) && Play.Files != null
                && Play.Files.Exists("levels/" + Play.Level.Directory + "/cam.dat"))
                Play.Level.CameraNodes = CameraNode.Parse(Play.Files.ReadAllText("levels/" + Play.Level.Directory + "/cam.dat"));
            CameraNode n = CameraNode.Find(Play.Level.CameraNodes, w[1]);
            if (n == null)
            {
                Engine.NoteOnce("script: camera target not found: " + w[1]);
                return null;
            }
            Vec3 eye = new Vec3(n.EyeX, n.EyeY, n.EyeZ);
            Vec3 target = new Vec3(n.TargetX, n.TargetY, n.TargetZ);
            if (cut || Engine.Skipping)
                Camera.Cut(eye, target);
            else
                Camera.Pan(Play.Camera.Eye, Play.Camera.Target, eye, target);
            return null;
        }

        // Hands the view to the follow camera on `follow` (null = the hero). A cut jumps there (the original's 10
        // settle passes with cur := goal); a pan lets the follow camera's smoothing carry the view over, from the
        // scripted view when a cam.dat shot held it, else from where the follow camera stands.
        void ReleaseCamera(bool cut, bool setYaw, float yaw, Soulbringer.Combat.Fighter follow)
        {
            Camera.Follow = follow;
            if (cut || Engine.Skipping)
            {
                Camera.Active = false;
                Play.Camera.SnapTo(Play.CameraFocus(), setYaw ? yaw : Play.Camera.Yaw, Play.Ground);
                return;
            }
            if (!Camera.Active)
            {
                if (setYaw)
                    Play.Camera.SetGoalYaw(yaw);
                return;
            }
            // A pan back: the follow camera starts from the scripted view and smooths onto its target.
            Camera.Active = false;
            Play.Camera.Target = Camera.Target;
            float dx = Camera.Eye.X - Camera.Target.X, dy = Camera.Eye.Y - Camera.Target.Y;
            Play.Camera.Yaw = (float)Math.Atan2(dx, dy);
            Play.Camera.GoalYaw = setYaw ? yaw : Play.Camera.Yaw;
        }

        ScriptWait CmdCamCut(string[] w) { return CamCommand(w, true); }
        ScriptWait CmdCamPan(string[] w) { return CamCommand(w, false); }

        // CamCentre name: follow that person with the 10-pass settle (a cut). The shipped scripts use it once, on P.
        // was: gfx_camera_set_target_by_name_and_settle (0x451654)
        ScriptWait CmdCamCentre(string[] w)
        {
            Soulbringer.Combat.Fighter person = null;
            if (!IsHeroName(w[1]) && Play.Combat != null)
            {
                person = Play.Combat.Find(w[1]);
                if (person == null)
                    return null;
            }
            ReleaseCamera(true, false, 0, person);
            return null;
        }

        ScriptWait CmdSetCamMoveNormal(string[] w)
        {
            Camera.Constant = false;
            if (w.Length == 2)
                Camera.Fraction = Math.Max(1, Math.Min(100, ScriptEngine.Atoi(w[1]))) * 0.01f;
            return null;
        }

        ScriptWait CmdSetCamMoveConstant(string[] w)
        {
            Camera.Constant = true;
            if (w.Length == 2)
                Camera.Speed = ScriptEngine.Atoi(w[1]);
            return null;
        }

        ScriptWait CmdUUCameraComplete(string[] w)
        {
            CameraWait c = new CameraWait();
            c.Camera = Camera;
            return c;
        }

        // ---- screen ----

        ScriptWait CmdWidescreen(string[] w)
        {
            if (string.Equals(w[1], "TRUE", StringComparison.OrdinalIgnoreCase))
            {
                if (!Widescreen && Soulbringer.World.OriginalBugFixes.ShowHeroForScene(Play.OriginalHexArrivalHidden,
                        HeroInvisible, Engine.Flags.Has("gg_PLAYER_INVIS") || Engine.Flags.Has("gg_READY_FOR_VIS")))
                {
                    Engine.Flags.Remove("gg_PLAYER_INVIS");
                    Engine.Flags.Remove("gg_READY_FOR_VIS");
                    CmdFxVisible(new[] { "FX_Visible", "P" });   // OB-030
                }
                // The bars leave the drawn weapon in the hero's hand, as in the original: only the scripts' own
                // UnDrawSword / UnDrawSwordRemember put it away. (2026-10-23 to 2026-12-29 the rebuild sheathed it
                // here.) Rebuild: moves still queued and a running combo end, so nobody swings on into the talk.
                if (!Widescreen && Play.Combat != null && Play.Combat.Hero.Drawn)
                    Play.Combat.HeroDropOrders();
                Widescreen = true;
                Soulbringer.Scripting.ScriptBlock scene = Engine.RunningBlock();
                if (scene != null && Soulbringer.World.OriginalBugFixes.WellSceneFromAbove(Play.OriginalWellSceneCamera,
                        Play.Level != null ? Play.Level.Directory : null, scene.Name))
                {
                    sceneFromAbove = true;
                    Play.Camera.GoalPitch = Soulbringer.World.OriginalBugFixes.WellScenePitch;   // OB-033
                }
            }
            else if (string.Equals(w[1], "FALSE", StringComparison.OrdinalIgnoreCase))
            {
                Widescreen = false;
                EndSceneFromAbove();
                if (Hero != null)
                    Hero.SyncNoClip(true);   // control returns to the player: never left walking through walls
            }
            return null;
        }

        bool sceneFromAbove;   // OB-033: the follow camera is raised until the letterbox ends

        void EndSceneFromAbove()
        {
            if (!sceneFromAbove)
                return;
            sceneFromAbove = false;
            Play.Camera.GoalPitch = Soulbringer.Camera.CameraSettings.DefaultPitch;
        }

        ScriptWait CmdPlayerControl(string[] w)
        {
            if (string.Equals(w[1], "off", StringComparison.OrdinalIgnoreCase)) PlayerControl = false;
            else if (string.Equals(w[1], "on", StringComparison.OrdinalIgnoreCase)) PlayerControl = true;
            return null;
        }

        // Fade target time: target 0..100 % black, over time * 33 ticks of 30 ms. was: gfx_screen_fade_step (0x517c80)
        ScriptWait CmdFade(string[] w)
        {
            FadeTarget = ScriptEngine.Atoi(w[1]) * 0.01f;
            FadeTicksLeft = ScriptEngine.Atoi(w[2]) * FadeTicksPerUnit;
            if (FadeTicksLeft <= 0)
                FadeAlpha = FadeTarget;
            return null;
        }

        ScriptWait CmdSetFade(string[] w)
        {
            FadeAlpha = FadeTarget = ScriptEngine.Atoi(w[1]) * 0.01f;
            FadeTicksLeft = 0;
            return null;
        }

        ScriptWait CmdUUFade(string[] w)
        {
            FadeWait f = new FadeWait();
            f.World = this;
            return f;
        }

        // ---- weather, lights, music ----

        ScriptWait CmdCueSnow(string[] w)
        {
            if (Weather != null) Weather.CueSnow(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]));
            return null;
        }

        ScriptWait CmdCueWind(string[] w)
        {
            if (Weather != null) Weather.CueWind(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]), ScriptEngine.Atoi(w[3]));
            return null;
        }

        // CueRain / CueHail / CueMist / CueSand level duration (misc_set_scalar_transition_preset_d/_c/_b/- 0x55fc28,
        // 0x55fb48, 0x55f9d8, 0x55f8f8)
        ScriptWait CmdCueRain(string[] w)
        {
            if (Weather != null) Weather.CueRain(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]));
            return null;
        }

        ScriptWait CmdCueHail(string[] w)
        {
            if (Weather != null) Weather.CueHail(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]));
            return null;
        }

        ScriptWait CmdCueMist(string[] w)
        {
            if (Weather != null) Weather.CueMist(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]));
            return null;
        }

        ScriptWait CmdCueSand(string[] w)
        {
            if (Weather != null) Weather.CueSand(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]));
            return null;
        }

        ScriptWait CmdUpdateWeather(string[] w)
        {
            if (Weather != null) Weather.UpdateWeather();
            return null;
        }

        ScriptWait CmdSetWeather(string[] w)
        {
            if (Weather != null)
            {
                for (int i = 0; i < 8; i++)
                    Weather.RegionEnabled[i] = (byte)ScriptEngine.Atoi(w[i + 1]);
            }
            return null;
        }

        // AddBigFire x y: a permanent yellow fire box (ground+5..ground+45) whose callback adds a flickering light at
        // ground + 25. was: fx_spawn_ground_fire_at_c (0x561468), callbacks 0x4f3470 / 0x4f3fc0 (lighting.md)
        ScriptWait CmdAddBigFire(string[] w)
        {
            int x = ScriptEngine.Atoi(w[1]), y = ScriptEngine.Atoi(w[2]);
            if (Play.Combat != null && OriginalBugFixes.BigFireAlreadyBurning(Play.OriginalBigFireDuplicates,
                    Play.Combat.Particles, x, y)) return null;
            if (Play.Combat != null && Play.Combat.Particles.BigFire(x, y, Play.Ground) == null) return null;
            if (Play.Lights == null) return null;
            int z = TerrainHeight.HeightAt(Play.Level.Map, Play.Level.Features, x, y) + LightGrid.FireHeight;
            Play.Lights.Lights.Add(new PointLight(x, y, z, LightGrid.FireIntensity, true, "AddBigFire"));
            Play.Lights.Apply();
            return null;
        }

        ScriptWait CmdFxTorch(string[] w)
        {
            if (Play.Lights == null) return null;
            Play.Lights.Lights.Add(new PointLight(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]), ScriptEngine.Atoi(w[3]),
                LightGrid.FireIntensity, true, "FX_Torch"));
            Play.Lights.Apply();
            return null;
        }

        // FX_Lava rect z: a spawner entry at the named rect's centre, ground + z, with a flickering 0x20 light that lasts
        // 10 + trunc(rand * 10 / 32768) frame units. Only rect records are searched (no persons); unknown names do
        // nothing. Its lava sparks (init 0x5195a0, rate 0.5) are not drawn yet.
        // was: fx_spawn_particle_at_named_rect_ground (0x518df8), light 0x4f3d70
        public const float LavaLightTime = 10.0f;          // 0x368889c (10.0), times 0x36888a0 (1/32768), plus 10
        ScriptWait CmdFxLava(string[] w)
        {
            PointRecord p = Play.FindPoint(w[1]);
            if (p == null || Play.Lights == null) return null;
            int x = (int)(p.X + p.W * 0.5), y = (int)(p.Y + p.H * 0.5);
            int z = TerrainHeight.HeightAt(Play.Level.Map, Play.Level.Features, x, y) + ScriptEngine.Atoi(w[2]);
            int r = (int)(Play.Rand.Next() * LavaLightTime * (1.0f / 32768));
            PointLight l = new PointLight(x, y, z, LightGrid.FireIntensity, true, "FX_Lava");
            l.Remaining = r + 10;
            Play.Lights.Lights.Add(l);
            return null;
        }

        void RequestMusic(string name, bool loop)
        {
            if (Audio != null)
            {
                Audio.PlayMusic(name, loop);
                return;
            }
            PendingMusic = name;
            PendingMusicLoop = loop;
        }

        ScriptWait CmdPlayMusic(string[] w)
        {
            RequestMusic(w[1], false);
            Engine.Note("music: " + w[1]);
            return null;
        }

        ScriptWait CmdPlayLoopedMusic(string[] w)
        {
            RequestMusic(w[1], true);
            return null;
        }

        // ---- doors ----

        ScriptWait Door(string[] w, DoorState state, bool instant)
        {
            bool found = instant ? Play.SetDoorsByName(w[1], state) : Play.SetDoor(w[1], state);
            if (!found)
                Engine.NoteOnce("script: no door " + w[1] + " in " + Play.Level.Directory);
            return null;
        }

        ScriptWait CmdIDoorOpen(string[] w) { return Door(w, DoorState.Open, true); }   // all levels (WorldState)
        ScriptWait CmdIDoorClosed(string[] w) { return Door(w, DoorState.Closed, true); }
        ScriptWait CmdIDoorLocked(string[] w) { return Door(w, DoorState.Locked, true); }
        ScriptWait CmdRDoorOpen(string[] w) { return Door(w, DoorState.Opening, Engine.Skipping); }
        ScriptWait CmdRDoorClosed(string[] w) { return Door(w, DoorState.Closing, Engine.Skipping); }
        ScriptWait CmdRDoorLocked(string[] w) { return Door(w, DoorState.Locking, Engine.Skipping); }

        ScriptWait CmdUUDoorStill(string[] w)
        {
            Door d = Play.Doors.Find(w[1]);
            if (d == null) return null;
            DoorWait dw = new DoorWait();
            dw.Door = d;
            return dw;
        }

        // Only the hero has an inventory in the rebuild so far; other persons' items are logged.
        bool IsHero(string name, string cmd)
        {
            if (string.Equals(name, "P", StringComparison.OrdinalIgnoreCase))
                return true;
            Engine.NoteOnce("script: " + cmd + ": inventory of " + name + " not modelled");
            return false;
        }

        // Gold+ person amount. was: script_gain_gold (0x5396d5)
        ScriptWait CmdGoldPlus(string[] w)
        {
            if (IsHero(w[1], "Gold+"))
            {
                int n = ScriptEngine.Atoi(w[2]);
                Play.World.Player.Gold += n;
                Play.Post((Play.PanelString("pan208") ?? "Gold gained: ") + n, true);   // ui_post_amount_message(0xd0, n, 1)
            }
            return null;
        }

        // Gold- person amount: subtracts without a floor, like the original. was: obj_lose_gold_by_name (0x539768)
        ScriptWait CmdGoldMinus(string[] w)
        {
            if (IsHero(w[1], "Gold-"))
            {
                int n = ScriptEngine.Atoi(w[2]);
                Play.World.Player.Gold -= n;
                Play.Post((Play.PanelString("pan209") ?? "Gold lost: ") + n, false);   // ui_post_amount_message(0xd1, n, 0)
            }
            return null;
        }

        // AwardOb person template label [count]: a new item (full condition) given to the person, count times.
        // was: game_obj_checked_template_action (4 words), script_handler_world_fx_sound_commands AwardOb (5 words)
        ScriptWait CmdAwardOb(string[] w)
        {
            Soulbringer.Combat.Fighter carrier = Play.Combat != null ? Play.Combat.Find(w[1]) : null;
            if (carrier != null && Play.Items != null && Play.Items.Find(w[2]) != null)
            {
                // a fighter's items drop when it dies ("AwardOb ER_BRIG_2 brignote")
                carrier.Carried.Add(Soulbringer.Items.Item.Create(Play.Items.Find(w[2]), w[3], 1));
                return null;
            }
            if (Play.Items == null || !IsHero(w[1], "AwardOb"))
                return null;
            Soulbringer.Formats.Items.ItemDef def = Play.Items.Find(w[2]);
            if (def == null)
            {
                Engine.NoteOnce("script: AwardOb: unknown object " + w[2]);
                return null;
            }
            int times = w.Length > 4 ? ScriptEngine.Atoi(w[4]) : 1;
            for (int i = 0; i < times; i++)
            {
                Soulbringer.Items.Item it = Soulbringer.Items.Item.Create(def, w[3], 1);
                Soulbringer.Interaction.ItemActions.GiveToHero(Play, it);   // full backpack: dropped at the feet
            }
            return null;
        }

        // AwardObjToContainerInBackpack template label count person container-template container-label (7 words), or
        // without the count (6 words, one unit): a new item (condition 100 %, quantity = the count as a word) merged
        // into / added to that container in the person's backpack. Nothing happens for an unknown person, template or
        // container, and nothing when the container is full (the original's new entity is simply not linked).
        // emoors.s stage 8 fills the brigand trade squads' "trade-sack" sacks with three diingot each; demo.s fills
        // the hero's "freebag". was: script_handler_world_fx_sound_commands (0x5beb90) ->
        // inv_person_add_new_item_to_container (0x539d0c): inv_person_find_item_by_template_label (0x53a69c),
        // map_entity_create_from_template (0x53b5dc), inv_try_merge_or_add_item (0x542458)
        ScriptWait CmdAwardObjToContainerInBackpack(string[] w)
        {
            if (Play.Items == null)
                return null;
            bool counted = w.Length == 7;
            int count = counted ? ScriptEngine.Atoi(w[3]) : 1;
            string person = w[counted ? 4 : 3], containerName = w[counted ? 5 : 4], containerLabel = w[counted ? 6 : 5];
            System.Collections.Generic.IList<Soulbringer.Items.Item> backpack = null;
            if (IsHeroName(person))
                backpack = Play.World.Player.Backpack;
            else
            {
                Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(person) : null;
                if (f != null)
                    backpack = f.Carried;
            }
            if (backpack == null)
            {
                Engine.NoteOnce("script: AwardObjToContainerInBackpack: no person " + person);
                return null;
            }
            Soulbringer.Formats.Items.ItemDef containerDef = Play.Items.Find(containerName);
            Soulbringer.Formats.Items.ItemDef def = Play.Items.Find(w[1]);
            if (containerDef == null || def == null)
                return null;
            Soulbringer.Items.Item container = FindContainerInBackpack(backpack, containerDef, containerLabel);
            if (container == null || container.Contents == null)
                return null;
            Soulbringer.Items.Item it = Soulbringer.Items.Item.Create(def, w[2], 1);
            it.Quantity = count & 0xffff;   // +0x4a = (ushort)strtol
            Soulbringer.Items.Inventory.AddInto(container, it);
            return null;
        }

        // A backpack slot of the template whose label matches (stricmp), else the first item of the template inside a
        // container slot, any label: its direct contents first, then depth-first. was: inv_person_find_item_by_template_label (0x53a69c)
        static Soulbringer.Items.Item FindContainerInBackpack(System.Collections.Generic.IList<Soulbringer.Items.Item> slots,
            Soulbringer.Formats.Items.ItemDef def, string label)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Soulbringer.Items.Item s = slots[i];
                if (s != null && s.Def == def && string.Equals(s.Label ?? "", label, StringComparison.OrdinalIgnoreCase))
                    return s;
            }
            for (int i = 0; i < slots.Count; i++)
            {
                Soulbringer.Items.Item s = slots[i];
                if (s == null || s.Contents == null)
                    continue;
                Soulbringer.Items.Item r = FindTemplateIn(s.Contents, def);
                if (r != null)
                    return r;
            }
            return null;
        }

        // was: objmgr_container_find_item (0x48a93c)
        static Soulbringer.Items.Item FindTemplateIn(System.Collections.Generic.IList<Soulbringer.Items.Item> slots, Soulbringer.Formats.Items.ItemDef def)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null && slots[i].Def == def)
                    return slots[i];
            }
            for (int i = 0; i < slots.Count; i++)
            {
                Soulbringer.Items.Item s = slots[i];
                if (s == null || s.Contents == null)
                    continue;
                Soulbringer.Items.Item r = FindTemplateIn(s.Contents, def);
                if (r != null)
                    return r;
            }
            return null;
        }

        // 0x5f8d58: modifies the archetype for future spawns, never an existing GameObj.
        ScriptWait CmdChangeXP(string[] w)
        {
            Soulbringer.Formats.Text.CharacterProfile p = Play.Combat.FindProfile(w[1]);
            if (p != null && Engine.Flags.Has(w[2]))
                p.Numbers[0] = (short)Engine.Flags.Get(w[2]);
            return null;
        }

        // AwardEP flag: signed 16-bit flag value; missing flags do nothing. 0x5f69d4.
        ScriptWait CmdAwardEP(string[] w)
        {
            if (Engine.Flags.Has(w[1]))
                Play.AwardExperience(Engine.Flags.Get(w[1]));
            return null;
        }

        // Stock shop item qty. was: shop_add_item_by_name (0x5a861c)
        ScriptWait CmdStock(string[] w)
        {
            if (Play.Items == null)
                return null;
            if (!Play.World.Shops.Stock(w[1], Play.Items.Find(w[2]), ScriptEngine.Atoi(w[3])))
                Engine.NoteOnce("script: Stock: no shop " + w[1] + " or item " + w[2]);
            return null;
        }

        // Restock shop item min (scripts write ReStock). was: shop_add_item_by_name_if_stock_below (0x5a7d2c)
        ScriptWait CmdRestock(string[] w)
        {
            if (Play.Items == null)
                return null;
            if (!Play.World.Shops.Restock(w[1], Play.Items.Find(w[2]), ScriptEngine.Atoi(w[3])))
                Engine.NoteOnce("script: Restock: no shop " + w[1] + " or item " + w[2]);
            return null;
        }

        // DelStock shop item. was: shop_remove_item_by_name (0x5a7eb8)
        ScriptWait CmdDelStock(string[] w)
        {
            if (Play.Items != null)
                Play.World.Shops.DelStock(w[1], Play.Items.Find(w[2]));
            return null;
        }

        // IdentifyObject template: the first carried item of that template becomes identified (the hero's own
        // slots, then containers). "Identify template" is a no-op in the original (inv_player_touch_item_by_name).
        // was: script_handler_world_fx_sound_commands (0x5beb90) IdentifyObject
        ScriptWait CmdIdentifyObject(string[] w)
        {
            Soulbringer.Items.Item it = FindCarried(Play.World.Player.Backpack, w[1]);
            if (it != null)
                it.Flags |= Soulbringer.Items.Item.FlagIdentified;
            return null;
        }

        static Soulbringer.Items.Item FindCarried(System.Collections.Generic.IList<Soulbringer.Items.Item> slots, string name)
        {
            foreach (Soulbringer.Items.Item s in slots)
            {
                if (s != null && string.Equals(s.Def.Name, name, System.StringComparison.OrdinalIgnoreCase))
                    return s;
            }
            foreach (Soulbringer.Items.Item s in slots)
            {
                if (s != null && s.Contents != null)
                {
                    Soulbringer.Items.Item f = FindCarried(s.Contents, name);
                    if (f != null)
                        return f;
                }
            }
            return null;
        }

        // ShopPanel shop buyPct sellPct npc MODE: sets the multipliers (percent x 0.01) and opens the trade screen in
        // BUYSELL (2), IDENTIFY (3), REPAIR (4) or GIVETAKE (6). was: shop_begin_trade_session (0x5a8200)
        ScriptWait CmdShopPanel(string[] w)
        {
            Soulbringer.Items.Shop sh = Play.World.Shops.Find(w[1]);
            if (sh == null)
            {
                Engine.NoteOnce("script: ShopPanel: no shop " + w[1]);
                return null;
            }
            sh.BuyMult = (float)(ScriptEngine.Atoi(w[2]) * 0.01);
            sh.SellMult = (float)(ScriptEngine.Atoi(w[3]) * 0.01);
            int mode = 2;
            if (string.Equals(w[5], "IDENTIFY", StringComparison.OrdinalIgnoreCase)) mode = 3;
            else if (string.Equals(w[5], "REPAIR", StringComparison.OrdinalIgnoreCase)) mode = 4;
            else if (string.Equals(w[5], "GIVETAKE", StringComparison.OrdinalIgnoreCase)) mode = 6;
            Play.OpenShop(sh, w[4], mode);
            ShopWait wait = new ShopWait();
            wait.Play = Play;
            return wait;
        }

        // RememberEP: caches the hero's experience (0x1e786a0); nothing in the shipped game reads the copy back.
        // was: misc_cache_player_field34 (0x5f68d0)
        ScriptWait CmdRememberEP(string[] w)
        {
            Play.World.RememberedExperience = Play.World.Experience;
            return null;
        }

        // was: obj_find_item_and_enable_render_slot (0x41bbec), second sword limb.
        ScriptWait CmdLeftHand(string[] w)
        {
            ScriptActor a = Actor(w[1]);
            if (a != null)
                a.LeftHand = w.Length == 3 && a == Hero ? FindCarried(Play.World.Player.Backpack, w[2]) : null;
            return null;
        }

        // was: 0x51ef44 and the 0xfd explosion branch of 0x5beb90.
        ScriptWait CmdCarran(string[] w)
        {
            if (string.Equals(w[0], "FX_Carran_head_explodes", StringComparison.OrdinalIgnoreCase))
                Carran.Explode();
            else
            {
                PointRecord p = Play.FindPoint(w[1]);
                if (p == null) return null;
                float x = p.X + p.W * 0.5f, y = p.Y + p.H * 0.5f;
                Carran.Appear(x, y, Play.Ground.GroundHeight(x, y));
                Play.Sounds.Add(new SoundRequest { Index = 0x2d0, X = x, Y = y, TrackPosition = true });
            }
            return null;
        }

        // Reveal template label: enables that nwobj.dat object and spawns this level's enabled, unplaced objects.
        // was: script_handler_character_dialog_door_commands "Reveal" -> misc_list_mark_entry_by_name_pair (0x4d9a04),
        // world_obj_list_spawn_for_level (0x5f36c4)
        ScriptWait CmdReveal(string[] w)
        {
            Soulbringer.Items.WorldObject o = Play.World.WorldObjects.Find(w[1], w[2]);
            if (o != null)
                o.Enabled = 1;
            if (Play.Level != null)
            {
                Play.World.WorldObjects.SpawnForLevel(Play.Level.Directory, Play.Items, Play.Ground, Play.World.MapItems);
                Play.RebuildItems();
            }
            return null;
        }

        // LooseOb person item: the person drops the first carried item of that template at its feet (shadow1: the
        // drunk assassin's contract as he leaves the inn; hadesrim: the Necronom's ghost cloak). Nothing when the
        // person is not on the level or does not carry one. was: obj_loose_item_attach_by_name (0x546d68) ->
        // inv_drop_item_by_name (0x546de8): inv_actor_detach_item + inv_drop_item_at_person
        ScriptWait CmdLooseOb(string[] w)
        {
            Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(w[1]) : null;
            if (f == null || f.IsHero)
            {
                Engine.NoteOnce("script: LooseOb: no person " + w[1] + " on the level");
                return null;
            }
            Soulbringer.Items.Item it = null;
            if (f.Weapon != null && string.Equals(f.Weapon.Def.Name, w[2], StringComparison.OrdinalIgnoreCase))
            {
                it = f.Weapon;
                f.Weapon = null;
                f.Carried.Remove(it);   // taken in hand from the backpack (CombatSystem.TakeMacroWeapon): listed there too
            }
            else
            {
                it = f.Carried.Find(c => string.Equals(c.Def.Name, w[2], StringComparison.OrdinalIgnoreCase));
                if (it != null)
                    f.Carried.Remove(it);
            }
            if (it != null)
                Play.Combat.DropAt(it, f.Mover.X, f.Mover.Y);
            return null;
        }

        ScriptWait CmdDeleteObjects(string[] w)
        {
            // script_handler_world_fx_sound_commands (0x5beb90): three words remove all (0x53a208),
            // four remove the requested count (0x539b0c). Mel consumes one facedown card per seeing. Any person:
            // Andrus loses his Dreams rune as he gives it to the hero (nforest.s:455), else his body holds a second one.
            int count = w.Length == 3 ? 0 : ScriptEngine.Atoi(w[3]);
            if (w.Length > 3 && count <= 0)
                return null;
            if (!IsHeroName(w[1]))
            {
                Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(w[1]) : null;
                if (f != null)
                    f.Remove(w[2], count);
                else
                    Engine.NoteOnce("script: DeleteObjectsInBackpackWithID: no person " + w[1] + " on the level");
            }
            else
            {
                Play.World.Player.Remove(w[2], count);
                // inv_actor_detach_item (0x48a9e8) also disables the scripted render slot.
                if (Hero != null && Hero.LeftHand != null &&
                    FindCarried(Play.World.Player.Backpack, Hero.LeftHand.Def.Name) != Hero.LeftHand)
                    Hero.LeftHand = null;
            }
            return null;
        }

        // QLAdd id title body; posts the "quest log updated" message (0xdd) when new.
        ScriptWait CmdQLAdd(string[] w)
        {
            if (Play.World.Quests.Add(w[1], w[2], w[3]))
                Play.Messages.Post(Play.PanelString("pan221") ?? "A new quest has been added to your journal.", true, 5000, 10000);   // ui_post_message_by_id_long(0xdd, 1)
            return null;
        }

        ScriptWait CmdQLRemove(string[] w)
        {
            if (Play.World.Quests.Complete(w[1]))
            {
                Play.Messages.Post(Play.PanelString("pan222") ?? "A quest has been completed.", true, 5000, 10000);   // 0xde
                RunCompleteQuest();   // the CompleteQuest VIG unless hex-stone-activation.wav plays (0x5e9d30)
            }
            return null;
        }

        ScriptWait CmdQLDelete(string[] w)
        {
            Play.World.Quests.Delete(w[1]);
            return null;
        }

        ScriptWait CmdHexCompass(string[] w)
        {
            Play.World.Compass.Add(w[1]);
            return null;
        }

        ScriptWait CmdDestroyHexCompass(string[] w)
        {
            Play.World.Compass.Remove(w[1], Play.Level);
            return null;
        }

        // AddHexStone name earth|elemental x y text point. was: misc_hex_stone_record_list_add (0x5f3260)
        ScriptWait CmdAddHexStone(string[] w)
        {
            Play.World.HexStones.Add(w[1], w[2], Atoi(w[3]), Atoi(w[4]), w[5], w[6], Play.LevelOfCode(w[6]));
            return null;
        }

        ScriptWait CmdActivateHexStone(string[] w)
        {
            Play.World.HexStones.Activate(w[1]);
            return null;
        }

        // DoHexStone name: the travel map at that stone (screen 6); blocks until it closes (without a map UI it
        // does nothing). was: script_handler_character_dialog_door_commands -> ui_run_ingame_screen_loop(6)
        ScriptWait CmdDoHexStone(string[] w)
        {
            if (!Play.RequestHexMap(w[1]))
                return null;
            HexMapWait wait = new HexMapWait();
            wait.Play = Play;
            return wait;
        }

        static int Atoi(string s)
        {
            int v;
            return int.TryParse(s, out v) ? v : 0;
        }

        // ---- queries ----

        // The condition queries this host answers (ScriptCoverage; the engine answers MSG-, THISLEVEL-, the timers
        // and flags itself). was: the query list of script_register_builtin_commands (0x5f3fc0) and
        // script_register_item_query_commands (0x5c3984)
        public static readonly string[] Queries = {
            "SPEAKING", "MENUEXIT", "EPCHANGED", "CREDITSPAUSED", "CREDITSSKIP",
            "CARTINAREA-", "CARTXPASTPOSID-", "CARTYPASTPOSID-", "HSACTIVE-", "ISDEAD-", "ONMAP-", "CC-", "INAREA-", "DISTFROM-", "DAMAGED-", "INCOMBAT-", "HPLESSTHAN-",
            "DOOROPEN-", "DOORCLOSED-", "DOORSTILL-", "POS-", "ISEQUIPED-", "ISINSHOP-", "AFFORD-", "LANG-",
            "ISINVISIBLE-", "FLYING-", "OBJINAREA-", "GOTORE-",
        };

        public bool Query(string atom, out bool known)
        {
            known = true;
            string u = atom.ToUpperInvariant();
            switch (u)
            {
                case "SPEAKING":
                    return Dialogue != null && Dialogue.IsBusy();
                // MENUEXIT: CHOICE is 0 (the menu's leave line or SetChoiceToExit). was: 0x6756c0 (global 0x213f3d4)
                case "MENUEXIT":
                    return (Dialogue != null ? Dialogue.Choice : Engine.Choice) == 0;
                // EPCHANGED: the hero's experience differs from the RememberEP copy. was: misc_player_field34_changed (0x5f2ac0)
                case "EPCHANGED":
                    return Play.World.Experience != Play.World.RememberedExperience;
                case "CREDITSPAUSED":   // 0x5f1500
                    return CreditsPausedQuery();
                case "CREDITSSKIP":     // 0x5f1540
                    return CreditsSkipQuery();
            }
            int dash = atom.IndexOf('-');
            string kind = dash > 0 ? u.Substring(0, dash + 1) : u;
            string arg = dash > 0 ? atom.Substring(dash + 1) : "";
            switch (kind)
            {
                // FLYING-name: the dove is in its fly-to-target state. was: script_query_flying_handler (0x5f12b0)
                case "FLYING-":
                    return Play.Doves == null || Play.Doves.IsFlying(arg);
                case "HSACTIVE-":   // 0x5f2cb0
                    return Play.World.HexStones.IsActive(arg);
                // ISDEAD-name: no living person of that name in the level, so also true for one not placed or removed.
                // was: script_query_isdead_handler (0x5f1370) -> objmgr_person_name_not_alive (0x5f6d64)
                case "ISDEAD-":
                    return !PersonAlive(arg);
                // ONMAP-name: a person of that name is in the level. was: 0x5f1af0 objmgr_has_person_named
                case "ONMAP-":
                    return PersonOnMap(arg);
                // CC-name: its controller list is empty (the scripted task is done) or it is not alive.
                // was: script_query_cc_handler (0x5f1060)
                case "CC-":
                    return !PersonAlive(arg) || !PersonBusy(arg);
                // INAREA-name-area: the person stands in a named area of the level's area table.
                // was: script_query_inarea_handler (0x5f1140) -> npc_is_in_named_bounds_group
                case "CARTINAREA-": // 0x5f1f30 / 0x482cc8: zero-based cart number
                case "CARTXPASTPOSID-": // 0x5f2090 / 0x5f59c8: strictly greater than the named rect origin
                case "CARTYPASTPOSID-": // 0x5f21f0 / 0x5f5908
                    {
                        int split = arg.IndexOf('-');
                        if (split <= 0) return false;
                        int index = Atoi(arg.Substring(0, split));
                        if (index < 0 || index >= Play.World.MineCarts.Carts.Count) return false;
                        MineCart cart = Play.World.MineCarts.Carts[index];
                        if (cart.Pose == null) return false;
                        string name = arg.Substring(split + 1);
                        if (kind == "CARTINAREA-") return InArea(name, cart.Pose.X, cart.Pose.Y);
                        PointRecord point = Play.FindPoint(name);
                        if (point == null) return false;
                        return kind == "CARTXPASTPOSID-" ? cart.Pose.X > point.X : cart.Pose.Height > point.Y;
                    }
                case "INAREA-":
                    {
                        int d2 = arg.IndexOf('-');
                        if (d2 <= 0)
                            return false;
                        float x, y, h;
                        if (!PersonWhere(arg.Substring(0, d2), out x, out y, out h))
                            return false;
                        return InArea(arg.Substring(d2 + 1), x, y);
                    }
                // DISTFROM-a-b-n: a and b at most n map cells (n * 256 units) apart. was: 0x5f2680
                case "DISTFROM-":
                    {
                        string[] p = arg.Split('-');
                        float ax, ay, bx, by, h;
                        if (p.Length < 3 || !PersonWhere(p[0], out ax, out ay, out h) || !PersonWhere(p[1], out bx, out by, out h))
                            return false;
                        double dist = Math.Sqrt((double)(ax - bx) * (ax - bx) + (double)(ay - by) * (ay - by));
                        return dist <= Atoi(p[2]) * 256.0;
                    }
                // DAMAGED-name: hit since placed or since ClearDamaged. was: 0x5f2940 objmgr_named_object_has_flag_1
                case "DAMAGED-":
                    {
                        Soulbringer.Combat.Fighter f = FindFighter(arg);
                        return f != null && f.Damaged;
                    }
                // INCOMBAT-name: fighting (rebuild: its AI is attacking). was: 0x5f2a00
                case "INCOMBAT-":
                    {
                        Soulbringer.Combat.Fighter f = FindFighter(arg);
                        if (f == null)
                            return false;
                        if (f.IsHero)
                        {
                            foreach (Soulbringer.Combat.Fighter n in Play.Combat.Npcs)
                                if (n.Alive() && n.Ai == Soulbringer.Combat.FighterAi.Attack)
                                    return true;
                            return false;
                        }
                        return f.Alive() && f.Ai == Soulbringer.Combat.FighterAi.Attack;
                    }
                // HPLESSTHAN-name-flag: hp below the flag's value. was: 0x5f2af0
                case "HPLESSTHAN-":
                    {
                        int d2 = arg.IndexOf('-');
                        if (d2 <= 0)
                            return false;
                        string who = arg.Substring(0, d2);
                        string limitFlag = arg.Substring(d2 + 1);
                        int limit = OriginalBugFixes.SkornFleeHealth(Play.OriginalSkornEscape, limitFlag, Engine.Flags.Get(limitFlag));
                        if (string.Equals(who, "P", StringComparison.OrdinalIgnoreCase))
                            return Play.World.Hp < limit;
                        Soulbringer.Combat.Fighter f = FindFighter(who);
                        return f != null && f.Hp < limit;
                    }
                case "DOOROPEN-":   // 0x5f2500
                case "DOORCLOSED-": // 0x5f25c0
                case "DOORSTILL-":  // 0x5f1950
                    {
                        Door d = Play.Doors.Find(arg);
                        if (d == null) return false;
                        bool open = d.State == DoorState.Open || d.State == DoorState.Opening;
                        if (kind == "DOOROPEN-") return open;
                        if (kind == "DOORCLOSED-") return !open;
                        return !d.IsMoving();
                    }
                // POS-person-item: the person carries it, nested bags included; false for one not here. blands.s sends its
                // archers into melee on !POS-BLAND_EVIL_07-arrow. was: script_cb_cond_pos_actor_has_item (0x5f0d20)
                case "POS-":
                    {
                        int d2 = arg.IndexOf('-');
                        if (d2 <= 0)
                            return false;
                        if (IsHeroName(arg.Substring(0, d2)))
                            return Play.World.Player.Has(arg.Substring(d2 + 1));
                        Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(arg.Substring(0, d2)) : null;
                        return f != null && f.Has(arg.Substring(d2 + 1));
                    }
                // ISEQUIPED-P-item: in one of the 19 equipment slots (+0x180) or the drawn weapon's render slot (+0x178,
                // set while a weapon is drawn, -1 when sheathed): well.s upgrades the Messenger held in hand.
                // was: script_cb_cond_isequiped_person_has_equipped_item (0x5c34d0) -> inv_person_has_equipped_item_named (0x581ec8)
                case "ISEQUIPED-":
                    {
                        int d2 = arg.IndexOf('-');
                        if (d2 <= 0 || !IsHeroName(arg.Substring(0, d2)))
                            return false;
                        string item = arg.Substring(d2 + 1);
                        Soulbringer.Items.Item[] eq = Play.World.Player.Equip;
                        for (int i = 0; i < eq.Length; i++)
                        {
                            if (eq[i] != null && string.Equals(eq[i].Def.Name, item, StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                        Soulbringer.Items.Item drawn = Soulbringer.Combat.HeroRestore.HeldItem(Play.Combat, Play.World.Player);
                        return drawn != null && string.Equals(drawn.Def.Name, item, StringComparison.OrdinalIgnoreCase);
                    }
                // ISINSHOP-shop-item: the shop's stock holds that object. was: script_query_isinshop_handler (0x5f2dc0)
                case "ISINSHOP-":
                    {
                        int d2 = arg.IndexOf('-');
                        if (d2 <= 0)
                            return false;
                        Soulbringer.Items.Shop shop = Play.World.Shops.Find(arg.Substring(0, d2));
                        if (shop == null)
                            return false;
                        foreach (Soulbringer.Items.Item it in shop.Items)
                            if (it != null && string.Equals(it.Def.Name, arg.Substring(d2 + 1), StringComparison.OrdinalIgnoreCase))
                                return true;
                        return false;
                    }
                // AFFORD-n: the hero's purse holds at least n gold. was: script_query_afford_handler (0x5f1a10)
                case "AFFORD-":
                    return Play.World.Player.Gold >= Atoi(arg);
                // LANG-x: the current language key (English). was: lang_key_matches_current_language (0x5f2430)
                case "LANG-":
                    return string.Equals(arg, "e", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "english", StringComparison.OrdinalIgnoreCase);
                // ISINVISIBLE-P: FX_Invisible. was: 0x5c3410
                case "ISINVISIBLE-":
                    return (IsHeroName(arg) && HeroInvisible) || NamedObjectHasFlag2(arg);
                case "OBJINAREA-":
                    return ObjInArea(arg);
                case "GOTORE-":
                    return GotOre(arg);
            }
            known = false;
            return false;
        }

        // areas.dat: "all" is the whole map; a name not in the table is false.
        bool InArea(string area, float x, float y)
        {
            if (string.Equals(area, "all", StringComparison.OrdinalIgnoreCase))
                return true;
            List<AreaRecord> areas = Play.ScriptAreas();   // OB-017: well's NEAR_WELL includes the platform
            if (areas == null)
                return false;
            bool any = false;
            foreach (AreaRecord r in areas)
            {
                if (string.Equals(r.Name, area, StringComparison.OrdinalIgnoreCase))
                    any |= r.Contains((int)x, (int)y);
            }
            return any;
        }

        static bool IsHeroName(string n)
        {
            return string.Equals(n, "P", StringComparison.OrdinalIgnoreCase);
        }

        Soulbringer.Combat.Fighter FindFighter(string name)
        {
            if (Play.Combat == null)
                return null;
            if (IsHeroName(name))
                return Play.Combat.Hero;
            return Play.Combat.Find(name);
        }

        // A person of that name stands in the level (hero, the NPC slot, a placed fighter).
        public bool PersonOnMap(string name)
        {
            if (IsHeroName(name))
                return true;
            if (Play.Combat != null && Play.Combat.Find(name) != null)
                return true;
            // a person of a loaded save the rebuild does not model live (g_obj_table keeps the dead too)
            return Play.SavedPersonHere(name) != null;
        }

        // OB-015: nforest DeathOfAndrus sets ANDRUS to 1 HP and loops `WHILE !ISDEAD-ANDRUS Wait 500`, relying on
        // NF_HEX_SEEKER's combat AI for the kill; with Tamaran dead, absent or unable to strike the vignette never
        // ends (widescreen, no control). In that one loop: if the seeker is dead or missing, or the kill has not come
        // AndrusDeathTimeout game-time units after the loop began, ANDRUS dies through the normal damage/Die path.
        // Measured (MeetNFRaalTests, user-nforest-88): Tamaran's kill comes 15.1 game-time units (~10 s) after
        // SetHP ANDRUS 1 when watched, 4.3 when skipped; 45 units (30 s real, 3x) leaves normal play untouched.
        public const double AndrusDeathTimeout = 45.0;   // game clock: 1.5 x real seconds
        ScriptFrame andrusWaitFrame;
        double andrusWaitSince;

        void AndrusDeathWait(ScriptFrame f, ScriptLine line)
        {
            if (Play.OriginalAndrusDeathWait || f.Block == null || line.Words.Length != 2) return;
            if (!string.Equals(f.Block.Name, "DeathOfAndrus", StringComparison.OrdinalIgnoreCase)) return;
            if (!string.Equals(line.Words[1], "!ISDEAD-ANDRUS", StringComparison.OrdinalIgnoreCase)) return;
            if (f.Block.File == null || !System.IO.Path.GetFileName(f.Block.File).StartsWith("nforest", StringComparison.OrdinalIgnoreCase)) return;
            if (andrusWaitFrame != f)
            {
                andrusWaitFrame = f;
                andrusWaitSince = Engine.GameTime;
            }
            Soulbringer.Combat.Fighter andrus = Play.Combat != null ? Play.Combat.Find("ANDRUS") : null;
            if (andrus == null || !andrus.Alive()) return;
            Soulbringer.Combat.Fighter seeker = Play.Combat.Find("NF_HEX_SEEKER");
            if (seeker != null && seeker.Alive() && Engine.GameTime - andrusWaitSince < AndrusDeathTimeout) return;
            Engine.Note("OB-015: DeathOfAndrus " + (seeker == null || !seeker.Alive() ? "seeker gone" : "timeout") + "; ANDRUS dies");
            Play.Combat.Damage(andrus, andrus.Hp, null);
        }

        // The approved fixes of parsed script files (docs/original-bug-fixes.md).
        void ApplyScriptFixes(ScriptFile f)
        {
            WillBackBehindTheBar(f);
            // OB-028: the scene outside the Tower of Blood tests its area every half second, not every five.
            if (OriginalBugFixes.TowerSceneEveryHalfSecond(Play.OriginalTowerSceneCheck, f))
                Engine.NoteOnce("OB-028: blood EndOFTowerOfBlood tests every half second");
            if (OriginalBugFixes.SkornGetsAway(Play.OriginalSkornEscape, f))
                Engine.NoteOnce("OB-031: Skorn outlives a killing blow until he has got away (" + f.Name + ")");
            if (OriginalBugFixes.NecromicronRisesAnywhere(Play.OriginalNecromicronRises, f))
                Engine.NoteOnce("OB-032: hadesrim NecronomDead draws the statue he rises from");
            if (SkornWellHealth.AddTo(Play.OriginalSkornWellHealth, f))
                Engine.NoteOnce("NF-044: Skorn has his full health again in the well");
            if (WellGateLights.AddTo(Play.NoWellGateLights, f))
                Engine.NoteOnce("NF-043: white fire at the four gates of the well once Skorn is dead");
        }

        bool skornDown;   // OB-031: a killing blow has just landed on him; his scene starts as soon as no other one runs

        // A blow has taken Skorn's last health. Whether he outlives it (OB-031).
        internal bool SkornOutlives(Soulbringer.Combat.Fighter f)
        {
            string level = Play.Level != null ? Play.Level.Directory : null;
            if (!OriginalBugFixes.SkornOutlivesBlow(Play.OriginalSkornEscape, level, f.Name, Engine.Flags.Has)
                || Engine.FindVig(OriginalBugFixes.SkornSlipsVig) == null)
                return false;
            skornDown = true;
            return true;
        }

        void TickSkornDown()
        {
            if (!skornDown || Engine.Busy())
                return;
            // struck down before his allies came in the Dark Hex: AmbushAtPentagram runs first, and he flees
            if (string.Equals(Play.Level.Directory, "dhex2", StringComparison.OrdinalIgnoreCase) && !Engine.Flags.Has("gt_P_V_SEEKERS"))
            {
                skornDown = false;
                return;
            }
            skornDown = false;
            ScriptBlock scene = Engine.FindVig(OriginalBugFixes.SkornSlipsVig);
            Soulbringer.Combat.Fighter skorn = FindFighter(OriginalBugFixes.Skorn);
            if (scene != null && skorn != null && skorn.Hp == 1)   // more: a game loaded since the blow
                Engine.RunBlock(scene);
        }

        // OB-018: market1 SETUP's after-the-siege block leaves Will's return commented out, so PubInvasionWillDeath sets
        // f_WILL_DEAD even when he survived the cellar fight; those commented lines run as written (OriginalBugFixes).
        void WillBackBehindTheBar(ScriptFile f)
        {
            if (OriginalBugFixes.WillBackBehindTheBar(Play.OriginalWillGone, f))
                Engine.NoteOnce("OB-018: market1 SETUP puts Will back behind the bar unless f_WILL_DEAD");
        }

        bool PersonAlive(string name)
        {
            if (IsHeroName(name))
                return Play.World.Hp > 0;
            Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(name) : null;
            if (f != null)
                return f.Alive();
            Soulbringer.World.SavedPerson p = Play.SavedPersonHere(name);
            return p != null && !p.Dead;
        }

        // A scripted task or controller is running for the person (MoveC, Capture, AddControl; a fighter walking to a
        // MoveC point).
        bool PersonBusy(string name)
        {
            ScriptActor a = Actor(name);
            if (a != null && a.Busy())
                return true;
            Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(name) : null;
            return f != null && f.Ai == Soulbringer.Combat.FighterAi.Return;
        }

        bool PersonWhere(string name, out float x, out float y, out float heading)
        {
            x = y = heading = 0;
            ScriptActor a = Actor(name);
            if (a != null)
            {
                x = a.Mover.X; y = a.Mover.Y; heading = a.Mover.Heading;
                return true;
            }
            Soulbringer.Combat.Fighter f = Play.Combat != null ? Play.Combat.Find(name) : null;
            if (f == null)
                return false;
            x = f.Mover.X; y = f.Mover.Y; heading = f.Mover.Heading;
            return true;
        }
    }
}
