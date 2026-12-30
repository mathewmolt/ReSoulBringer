// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Audio;
using Soulbringer.Dialogue;
using Soulbringer.Play;

namespace Soulbringer.Scripting
{
    // The epilogue / credits commands, the remaining camera modes (FreeCam, NormalCam, CamNLock), the looping and
    // attached sounds and SamplesOff/On, the mouse and teleport-name switches, the distance-fade radius overrides and
    // the water animation speed. docs/mechanics/epilogue.md, scripting-coverage.md.
    public partial class ScriptWorld
    {
        public Epilogue Epilogue = new Epilogue();
        // GameOver (0x357dbd0 = 6): once no vignette runs any more the original unloads the level and returns to the
        // front-end menu (game_run_frame 0x5edbd4 -> misc_reset_camera_fade_state 0x455eb0 -> ui_run_screen_state_loop).
        // The host does that when GameOverDue() is true and then calls GameOverDone().
        public bool GameOver;
        public bool MouseShown = true;        // HideMouse / ShowMouse (0x6b83b8, initially 1): the pointer is drawn
        public bool PhotoMode;                // PhotoOn / PhotoOff (0x2080888): the original's screenshot key switch
        public float WaterAnimSpeed = DefaultWaterAnimSpeed;   // SetWaterAnimSpeed (0x6b86e0): water tile frames per 30 ms
        public const float DefaultWaterAnimSpeed = 0.5f;       // set at every level load and game load
        public Soulbringer.Atmosphere.DistanceFade Fade;      // the viewer's distance fade; null: radius commands only record
        public float InsideRadiusRestore, OutsideRadiusRestore;   // 0x2140520 / 0x2140524

        void BindEnding(ScriptCommandTable t)
        {
            // script_handler_profile_quest_epilogue_commands (0x5e9d30)
            t.Add("EpiLoadLeft", 2, CmdEpiLoadLeft);
            t.Add("EpiLoadRight", 2, CmdEpiLoadRight);
            t.Add("EpiShowLeft", 1, w => { Epilogue.ShowLeft = true; return null; });
            t.Add("EpiHideLeft", 1, w => { Epilogue.ShowLeft = false; return null; });
            t.Add("EpiShowRight", 1, w => { Epilogue.ShowRight = true; return null; });
            t.Add("EpiHideRight", 1, w => { Epilogue.ShowRight = false; return null; });
            t.Add("EpiNextPortLeft", 1, w => { NextPort(true); return null; });
            t.Add("EpiNextPortRight", 1, w => { NextPort(false); return null; });
            t.Add("EpiResetMouseClick", 1, w => { if (Dialogue != null) Dialogue.ResetSubtitleKey(); return null; });
            t.Add("GameOver", 1, w => { GameOver = true; Soulbringer.Play.PlayEvents.Emit("ending"); return null; });
            t.Add("CreditsPause", 1, w => { LoadCredits(); Epilogue.PauseCredits(Epilogue.NowMs); return null; });
            t.Add("CreditsUnpause", 1, w => { LoadCredits(); Epilogue.UnpauseCredits(Epilogue.NowMs); return null; });
            t.Add("CreditsReset", 1, w => { LoadCredits(); Epilogue.ResetCredits(); return null; });
            t.Add("CreditsSpeed", 2, w => { LoadCredits(); Epilogue.ResetCredits(); Epilogue.CreditsSpeed = ScriptEngine.Atoi(w[1]); return null; });
            t.Add("SglCreditClear", 1, w => { Epilogue.ClearCaption(); return null; });
            t.Add("SglCredit", 4, 6, CmdSglCredit);
            t.Add("HideTeleportNames", 1, w => { Play.World.HideTeleportNames = 1; return null; });
            t.Add("ShowTeleportNames", 1, w => { Play.World.HideTeleportNames = 0; return null; });
            // script_handler_camera_commands (0x5f0990)
            t.Add("CamNLock", 2, CmdCamNLock);
            t.Add("FreeCam", 1, w => { Play.Camera.KeepAboveTerrain = false; return null; });
            t.Add("NormalCam", 1, w => { Play.Camera.KeepAboveTerrain = true; return null; });
            // script_handler_world_fx_sound_commands (0x5beb90)
            t.Add("SamplesOff", 1, w => { Play.SamplesOff = true; if (Audio != null) Audio.SamplesOff = true; return null; });
            t.Add("SamplesOn", 1, w => { Play.SamplesOff = false; if (Audio != null) Audio.SamplesOff = false; return null; });
            t.Add("AttachLoopSFXArea", 4, CmdAttachLoopSFXArea);
            t.Add("PlayLoopSFXPerson", 3, CmdPlayLoopSFXPerson);
            t.Add("PlayLoopSFXPosid", 3, CmdPlayLoopSFXPosid);
            t.Add("PlayLoopSFXArea", 3, CmdPlayLoopSFXArea);
            t.Add("StopSFX", 2, w => { Play.Sounds.Add(new SoundRequest { Name = w[1], Stop = true }); RemoveAttached(w[1]); return null; });
            t.Add("HideMouse", 1, 99, w => { MouseShown = false; return null; });
            t.Add("ShowMouse", 1, 99, w => { MouseShown = true; return null; });
            t.Add("PhotoOn", 1, w => { PhotoMode = true; return null; });
            t.Add("PhotoOff", 1, w => { PhotoMode = false; return null; });
            t.Add("SetWaterAnimSpeed", 2, w => { WaterAnimSpeed = (float)(ScriptEngine.Atoi(w[1]) * 0.01); return null; });
            t.Add("SetInsideLightRadius", 3, CmdSetInsideLightRadius);
            t.Add("SetOutsideLightRadius", 3, CmdSetOutsideLightRadius);
            t.Add("RestoreInsideLightRadius", 2, CmdRestoreInsideLightRadius);
            t.Add("RestoreOutsideLightRadius", 2, CmdRestoreOutsideLightRadius);
            // script_handler_character_dialog_door_commands (0x5eb490): "palfade RPG|BLACK" calls an empty stub
            // (0x54b094); any other argument is no match (the chain goes on and nothing handles it).
            t.Add("PalFade", 2, CmdPalFade);
        }

        // Called every script tick with real time.
        void TickEnding(float realSeconds)
        {
            Epilogue.Update(realSeconds, Soulbringer.Ui.VirtualScreen.Height);
            TickDeathScreen(realSeconds);
        }

        // The level loads (level_finish_load_and_init 0x58f810): the attached-sound table empties, the water speed resets.
        void EnterLevelEnding()
        {
            Play.AttachedSounds.Clear();
            WaterAnimSpeed = DefaultWaterAnimSpeed;
        }

        // A game load (save_read_game_file 0x598190, level_load_cam_invis_models 0x598bf0): the same.
        void ResetEnding()
        {
            Play.AttachedSounds.Clear();
            WaterAnimSpeed = DefaultWaterAnimSpeed;
            GameOver = false;
            EndDeathScreen();
        }

        // True once GameOver ran and no vignette runs any more (0x35767e4 clear).
        public bool GameOverDue()
        {
            return GameOver && !Engine.Busy();
        }

        // The return to the menu: the state goes back to 0 (ui_run_screen_state_loop 0x457830) and the epilogue
        // pieces the script did not clear are dropped with the level.
        public void GameOverDone()
        {
            GameOver = false;
            EndDeathScreen();
            if (Audio != null)
                Audio.Unload();   // level_unload_objects_and_models releases the level's sounds
            Epilogue.ShowLeft = Epilogue.ShowRight = false;
            Epilogue.ClearCaption();
            Play.AttachedSounds.Clear();
        }

        // ---- epilogue ----

        // The portrait file of a name: a person's archetype portrait (AddCharacter / chars.s), else the name.
        string PortraitFileOf(string name)
        {
            string arch = null;
            if (Dialogue != null)
                Dialogue.Speakers.Characters.TryGetValue(name, out arch);
            if (arch == null && Play.Combat != null)
                Play.Combat.Characters.TryGetValue(name, out arch);
            if (arch == null)
                return name;
            Soulbringer.Formats.Text.CharacterProfile p = Dialogue != null ? Dialogue.Speakers.FindProfile(arch) : null;
            if (p == null && Play.Combat != null)
                p = Play.Combat.FindProfile(arch);
            return p != null && p.Portrait != null ? p.Portrait : name;
        }

        // EpiLoadLeft name: texture slot 0x35. was: ui_portrait_load_for_npc (0x5f5064)
        ScriptWait CmdEpiLoadLeft(string[] w)
        {
            Epilogue.LeftPortrait = Epilogue.Stem(PortraitFileOf(w[1]));
            return null;
        }

        // EpiLoadRight name: texture slot 0x36. was: ui_portrait_load_for_npc_slot_36 (0x5f5174)
        ScriptWait CmdEpiLoadRight(string[] w)
        {
            Epilogue.RightPortrait = Epilogue.Stem(PortraitFileOf(w[1]));
            return null;
        }

        void NextPort(bool left)
        {
            if (Epilogue.PortFiles.Count == 0 && Play.Files != null)
            {
                foreach (string f in Play.Files.ListFiles("data/ports"))
                {
                    if (f.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                        Epilogue.PortFiles.Add(f);
                }
            }
            string file = Epilogue.NextPort();
            if (file == null)
                return;
            string stem = Epilogue.Stem(PortraitFileOf(file));
            if (left)
                Epilogue.LeftPortrait = stem;
            else
                Epilogue.RightPortrait = stem;
        }

        // lang/english/e_credit.dat and e_credit.uni, once (ui_rolling_credits_create 0x671e70 at game start).
        void LoadCredits()
        {
            if (Epilogue.CreditsData != null || Play.Files == null)
                return;
            Epilogue.LoadOriginalCredits(Play.Files);
        }

        // SglCredit centre|topleft|bottomleft|topright|bottomright ms id [id [id]]; an unknown position does nothing.
        ScriptWait CmdSglCredit(string[] w)
        {
            LoadCredits();
            int pos = Epilogue.CaptionPositionOf(w[1]);
            if (pos < 0)
                return null;
            Epilogue.ShowCaption(pos, ScriptEngine.Atoi(w[2]), Epilogue.NowMs,
                w[3], w.Length >= 5 ? w[4] : null, w.Length == 6 ? w[5] : null);
            return null;
        }

        // CREDITSPAUSED (0x5f1500): the roll is paused or over.
        bool CreditsPausedQuery()
        {
            return Epilogue.CreditsPaused;
        }

        // CREDITSSKIP (misc_test_force_or_flags 0x5f1540): the skip key (0x355910c), the interpreter's abort flag
        // (0x100) or the '.' run-out (0x2b92004).
        bool CreditsSkipQuery()
        {
            return Engine.Skipping || Engine.Aborted || FastSkip;
        }


        // ---- camera ----

        // CamNLock deg: the follow camera's orbit yaw to deg (scaled by the original's 0.0174514433), unless the camera
        // is in its hold-near-the-player mode (0x3575f9c; never set outside the level-entry placement in the
        // rebuild). was: script_handler_camera_commands (0x5f0990) -> gfx_camera_set_orbit_target (0x44e864)
        ScriptWait CmdCamNLock(string[] w)
        {
            float yaw = (float)(ScriptEngine.Atoi(w[1]) * 0.017451443333333334);
            Play.Camera.GoalYaw = yaw;
            return null;
        }

        // ---- sound ----

        // AttachLoopSFXArea wav volume area: the attached-sound table entry (kind 2, loop). The first keyword match in
        // the handler is ui_queue_named_message (0x61ef3c); an area name not in areas.dat adds nothing; a full table
        // (64) adds nothing.
        ScriptWait CmdAttachLoopSFXArea(string[] w)
        {
            if (Play.Objects == null || Play.Objects.Areas == null)
                return null;
            bool found = false;
            foreach (Soulbringer.Formats.Level.AreaRecord a in Play.Objects.Areas)
                found |= string.Equals(a.Name, w[3], StringComparison.OrdinalIgnoreCase);
            if (!found || Play.AttachedSounds.Count >= AttachedSound.MaxEntries)
                return null;
            AttachedSound s = new AttachedSound();
            s.Name = w[1];
            s.Area = w[3];
            s.Volume = (float)(ScriptEngine.Atoi(w[2]) * 0.01);
            Play.AttachedSounds.Add(s);
            return null;
        }

        void RemoveAttached(string name)
        {
            Play.AttachedSounds.RemoveAll(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        // PlayLoopSFXPerson wav person: a looped wav at the person, full volume. was: npc_find_by_name_gated_then_act
        ScriptWait CmdPlayLoopSFXPerson(string[] w)
        {
            ScriptActor a = Actor(w[2]);
            if (a == null || a.Mover == null)
                return null;
            Play.Sounds.Add(new SoundRequest { Name = w[1], Loop = true, X = a.Mover.X, Y = a.Mover.Y });
            return null;
        }

        // PlayLoopSFXPosid wav point. was: snd_3d_start_named_sound_at_rect_record
        ScriptWait CmdPlayLoopSFXPosid(string[] w)
        {
            float x, y, h;
            if (!Where(w[2], out x, out y, out h))
                return null;
            Play.Sounds.Add(new SoundRequest { Name = w[1], Loop = true, X = x, Y = y });
            return null;
        }

        // PlayLoopSFXArea wav area. was: snd_3d_start_named_sound_in_region
        ScriptWait CmdPlayLoopSFXArea(string[] w)
        {
            Play.Sounds.Add(new SoundRequest { Name = w[1], Loop = true, Area = w[2], X = Play.Hero.X, Y = Play.Hero.Y });
            return null;
        }

        // ---- distance fade ----

        // SetInsideLightRadius r t: remembers the inner radius now (0x2140520), then eases it to r over t (33-tick
        // units). Each Set overwrites the remembered value, so a second Set before the Restore loses the original.
        ScriptWait CmdSetInsideLightRadius(string[] w)
        {
            if (Fade == null)
                return null;
            InsideRadiusRestore = Fade.Inner.Current;
            Fade.CueInner(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]));
            return null;
        }

        ScriptWait CmdSetOutsideLightRadius(string[] w)
        {
            if (Fade == null)
                return null;
            OutsideRadiusRestore = Fade.Outer.Current;
            Fade.CueOuter(ScriptEngine.Atoi(w[1]), ScriptEngine.Atoi(w[2]));
            return null;
        }

        // RestoreInsideLightRadius t: back to the remembered radius (truncated to an integer) over t.
        ScriptWait CmdRestoreInsideLightRadius(string[] w)
        {
            if (Fade != null)
                Fade.CueInner((int)InsideRadiusRestore, ScriptEngine.Atoi(w[1]));
            return null;
        }

        ScriptWait CmdRestoreOutsideLightRadius(string[] w)
        {
            if (Fade != null)
                Fade.CueOuter((int)OutsideRadiusRestore, ScriptEngine.Atoi(w[1]));
            return null;
        }

        ScriptWait CmdPalFade(string[] w)
        {
            if (!string.Equals(w[1], "RPG", StringComparison.OrdinalIgnoreCase) && !string.Equals(w[1], "BLACK", StringComparison.OrdinalIgnoreCase))
                Engine.NoteOnce("script: not implemented: PalFade " + w[1]);
            return null;
        }
    }
}
