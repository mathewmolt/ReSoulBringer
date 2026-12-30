// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using Soulbringer.Combat;
using Soulbringer.Formats.Level;
using Soulbringer.Formats.Map;
using Soulbringer.Formats.Model;
using Soulbringer.Fx;
using Soulbringer.Formats.Text;
using Soulbringer.Items;

namespace Soulbringer.World
{
    // Approved exceptions to original behaviour: docs/original-bug-fixes.md.
    // Only runtime copies change; raw/imported assets and save state remain original.
    public static class OriginalBugFixes
    {
        // OB-005: Strength 0x405020 / Rage 0x406b00 / Haste 0x406c70 create the release emitter for
        // the target, then overwrite its owner with the caster. Keep the sparks on the target.
        public static Fighter StatReleaseOwner(int spell, Fighter caster, Fighter target)
        {
            if ((spell == 0x11f || spell == 0x105 || spell == 0x10a) && target != null) return target;
            return caster;
        }

        // OB-006: ap_bolt UV record 0x2093ad8 is never written by 0x683ed0, so its head draws nothing.
        // Its sibling records follow the arrow row's u order (0 normal, 0x30 ap, 0x60 sl, 0x90 ex, 0xc0 p).
        public static readonly ParticleDefinition ApBoltHead = new ParticleDefinition {
            Address = 0x2093ad8, Page = 88, U = 0x30, V = 0xa0, Width = 48, Height = 48,
            Frames = 1, FrameRate = 0, Oriented = true };

        public static ParticleDefinition MissileHead(MissileSpec spec)
        {
            if (spec == null) return null;
            ParticleDefinition head = spec.Head;
            if (spec.Action == 227 && head != null && head.Address == 0x2093ad8 && head.Width == 0) return ApBoltHead;
            return head;
        }

        // OB-007 (usability deviation): on the inventory figure an empty equipment region does not
        // catch the pointer, so the worn piece whose region lies under it (cloak under arms/chest, ...) is picked.
        // The original (hud_hover_stat_tooltip 0x631da0) stops at the topmost region, empty or not.
        public static bool DollSkipsEmptyRegion(bool original, object worn)
        {
            return !original && worn == null;
        }

        // OB-008: the cure loop (0x401880 / 0x401e30 / Cure 0x4083b0) decrements the queue count on every pass and so
        // empties the whole queue; fixed, it removes only the target's poison (positive amount) entries.
        public static bool CureRemovesAll(bool original) { return original; }

        // OB-010: item modifiers (0x4015c0 / 0x401720 / 0x403f60 / 0x404090 / 0x4041f0) find an existing record by tag
        // in the global list 0x35559a4 (any object's); fixed, only the drinker's own records are searched.
        public static bool ItemModifierGlobalLookup(bool original) { return original; }

        // OB-012: Magma's lava pools (0x4f6ff0) burn for the particle's +0x44, which 0x4f2490 / 0x4e6e30 never write:
        // 0 in a fresh pool slot, stale otherwise. Fixed, a constant amount; off, the fresh-slot 0.
        public static int LavaPoolDamage(bool original, int amount) { return original ? 0 : amount; }

        // OB-016: save_read_game_file (0x598190) restores the saved EMSTART big fires, then reruns TempSetup without
        // clearing the effect pool, so every AddBigFire still in TempSetup stacks a second fire (and light) on the
        // saved one, one more per save/load. Fixed, AddBigFire skips a spot where a big fire already burns.
        public static bool BigFireAlreadyBurning(bool original, ParticleSystem particles, int x, int y)
        {
            if (original || particles == null) return false;
            foreach (ParticleSystem.FireEmitter e in particles.FireEmitters)
                if (e.Permanent && Math.Abs(e.X - x) < 1 && Math.Abs(e.Y - y) < 1) return true;
            return false;
        }

        // OB-027: a character takes the shade of its floor cell, and gfx_draw_actor_model_parts (0x4f9de4)
        // skips one at shade -128, the value beyond the distance fade. Cells painted -128 inside a lit room (moon's
        // lectern ramp, 53,76 and 53,77) therefore hide whoever stands on them. Fixed, such a cell counts as
        // BlackTileShade for characters, before the fade, so beyond the fade they stay hidden.
        public const int BlackTileShade = -112;   // 1/8 of full brightness, the darkest shade common on walkable floors

        public static int CharacterCellShade(bool original, int shade)
        {
            return !original && shade == -128 ? BlackTileShade : shade;
        }

        // OB-026: the scripts ask PlayMusic for these three tracks, which lie in data/wavs instead of
        // data/wavs/music, the only folder snd_stream_voice_play_music_wav (0x5a6c28) looks in, so nine scenes stay silent.
        // Returns the audio name to play: the misplaced file only when the music folder has none of that name.
        public static readonly string[] MisplacedMusic = { "rpg25.wav", "rpg29.wav", "rpg32.wav" };

        public static string MusicFile(bool original, string track, Soulbringer.Audio.IAudio audio)
        {
            string file = track.ToLowerInvariant();
            string name = "music/" + file;
            if (original || audio.Has(name) || System.Array.IndexOf(MisplacedMusic, file) < 0)
                return name;
            return file;
        }

        // OB-025: inv_player_recalc_equipment_armour (0x46b1e0) tests the Giant Gauntlets of Strength's
        // name only among the feet pieces (type 5), but they are hands armour (type 4), so their strength +10 and combat
        // -5 never apply. Fixed, they apply for the worn hands piece. Saves keep the original's effective attributes.
        public static void GiantGauntlets(bool original, Item worn, int[] attrBonus)
        {
            if (original || worn.Def.BodySlot != 4) return;
            if (!string.Equals(worn.Def.Name, "ar_plt_hd_str", StringComparison.OrdinalIgnoreCase)) return;
            attrBonus[5] += 10;
            attrBonus[8] -= 5;
        }

        // OB-020: eriv.s ErivAllisDoor (gd_ALLIS_LOCKED_DOOR && MSG-c_o_dALLIS) says ah0005 once when
        // the hero tries Allis's locked hut door, but the original never posts "c_o_<door>" as a message: c_o_ is only
        // the world-click command string (0x367dccc) that script_zone_cmd_dispatch (0x544d28) rewrites to p_<door>, and
        // door_activate_by_name (0x48b784) posts "od_<door>". Fixed, using eriv's dallis also posts c_o_dallis.
        public const string AllisDoorLevel = "eriv";
        public const string AllisDoor = "dallis";
        public const string AllisDoorMessagePrefix = "c_o_";

        // The extra message a door use posts for the scripts, or null: c_o_dallis on eriv's Allis hut door.
        public static string AllisDoorMessage(bool original, string level, string door)
        {
            if (original || !string.Equals(level, AllisDoorLevel, StringComparison.OrdinalIgnoreCase)) return null;
            if (!string.Equals(door, AllisDoor, StringComparison.OrdinalIgnoreCase)) return null;
            return AllisDoorMessagePrefix + door;
        }

        // OB-017: level well's NEAR_WELL (areas.dat, 27 inclusive rectangles, misc_point_in_bounds_entry
        // 0x688f40) leaves out the well's whole 4x4 terrain-cell block, cells 103..106 x 21..24, so INAREA-P-NEAR_WELL
        // (0x5f1140 -> npc_is_in_named_bounds_group 0x4870c8) is false on the walkable platform ring: the flute tunes
        // (well.s FluteTune_1..4) and MeetCultists never start there. Fixed, the runtime copy of NEAR_WELL gets that block
        // as a 28th rectangle, cell-aligned in map units like the shipped ones (the inner 2x2 is the walled shaft, so only
        // the platform ring can be stood on). LevelObjects.Areas itself stays as loaded.
        public const string NearWellLevel = "well";
        public const string NearWellArea = "NEAR_WELL";
        public static readonly int[] NearWellPlatform = { 26368, 5376, 27392, 6400 };   // x1, y1, x2, y2 (inclusive)

        // The areas INAREA tests on this level: `objects.Areas` itself, or a copy whose NEAR_WELL has the OB-017
        // platform added. Only the shipped record (27 rectangles, platform left out) is patched.
        public static List<AreaRecord> ScriptAreas(LevelTerrain level, LevelObjects objects)
        {
            if (objects == null || objects.Areas == null) return null;
            List<AreaRecord> source = objects.Areas;
            if (level == null || !string.Equals(level.Directory, NearWellLevel, StringComparison.OrdinalIgnoreCase)) return source;
            int[] p = NearWellPlatform;
            for (int i = 0; i < source.Count; i++)
            {
                AreaRecord a = source[i];
                if (!string.Equals(a.Name, NearWellArea, StringComparison.OrdinalIgnoreCase)) continue;
                if (a.Rects == null || a.Rects.Length != 27) continue;
                if (a.Contains(p[0] + 128, p[1] + 128) || a.Contains((p[0] + p[2]) / 2, (p[1] + p[3]) / 2)) continue;
                AreaRecord patched = new AreaRecord();
                patched.Name = a.Name;
                patched.Rects = new int[a.Rects.Length + 1][];
                for (int k = 0; k < a.Rects.Length; k++) patched.Rects[k] = a.Rects[k];
                patched.Rects[a.Rects.Length] = new int[] { p[0], p[1], p[2], p[3] };
                List<AreaRecord> result = new List<AreaRecord>(source);
                result[i] = patched;
                return result;
            }
            return source;
        }

        // OB-018: market1.s SETUP, "AFTER RAT INVASION" (mj_BARTS_ASSAULT && mj_DEFEAT_BART &&
        // gd_INN_PLACED_RATS), does `RemoveC WILL` and puts only Emma back; the block that would put Will back behind the
        // bar is commented out (market1.s lines 89..93). VIG PubInvasionWillDeath (`mj_BARTS_ASSAULT && !f_WILL_DEAD &&
        // ISDEAD-WILL`, line 173) then sees him missing, and ISDEAD- is true for a person not on the level
        // (objmgr_person_name_not_alive 0x5f6d64), so f_WILL_DEAD is set even when he survived the cellar fight. Fixed,
        // those five comment lines run as written: the parsed SETUP block of market1.s gets them as live lines (same line
        // numbers), so `IF !f_WILL_DEAD` / PlaceC WILL pWILL_BAR / RunS WillActions / ChangeProfileToDestiny / ENDIF run
        // through the interpreter right after `RunS EmmaActions`, before any trigger is tested. Only the shipped block
        // (the whole IF gd_INN_PLACED_RATS ... ENDIF, comments included) is patched; the file itself is not changed.
        public const string WillBarScript = "market1.s";
        static readonly string[][] WillBarShipped = {
            new string[] { "IF", "gd_INN_PLACED_RATS" },
            new string[] { "RemoveC", "WILL" },
            new string[] { "RemoveC", "EMMA" },
            new string[] { "KillC", "PB_RAT_1" },
            new string[] { "KillC", "PB_RAT_2" },
            new string[] { "KillC", "PB_RAT_3" },
            new string[] { "PlaceC", "EMMA", "pEMMA_BAR" },
            new string[] { "RunS", "EmmaActions" },
            new string[] { "//IF", "!f_WILL_DEAD" },
            new string[] { "//", "PlaceC", "WILL", "pWILL_BAR" },
            new string[] { "//", "RunS", "WillActions" },
            new string[] { "//", "ChangeProfileToDestiny", "mcitizen_will" },
            new string[] { "//ENDIF" },
            new string[] { "ENDIF" },
        };
        public const int WillBarFirstComment = 8;   // index of `//IF !f_WILL_DEAD` in WillBarShipped
        public static readonly string[][] WillBarLive = {
            new string[] { "IF", "!f_WILL_DEAD" },
            new string[] { "PlaceC", "WILL", "pWILL_BAR" },
            new string[] { "RunS", "WillActions" },
            new string[] { "ChangeProfileToDestiny", "mcitizen_will" },
            new string[] { "ENDIF" },
        };

        // Makes the commented-out Will block of `file` (market1.s as shipped) live. Returns whether it was patched.
        public static bool WillBackBehindTheBar(bool original, Soulbringer.Scripting.ScriptFile file)
        {
            if (original || file == null || !string.Equals(file.Name, WillBarScript, StringComparison.OrdinalIgnoreCase)) return false;
            foreach (Soulbringer.Scripting.ScriptBlock b in file.Blocks)
            {
                if (b.Kind != Soulbringer.Scripting.ScriptBlockKind.Setup) continue;
                for (int start = 0; start + WillBarShipped.Length <= b.Lines.Count; start++)
                {
                    if (!LinesMatch(b.Lines, start, WillBarShipped)) continue;
                    for (int k = 0; k < WillBarLive.Length; k++)
                    {
                        Soulbringer.Scripting.ScriptLine old = b.Lines[start + WillBarFirstComment + k];
                        Soulbringer.Scripting.ScriptLine live = new Soulbringer.Scripting.ScriptLine();
                        live.Number = old.Number;
                        live.Words = (string[])WillBarLive[k].Clone();
                        b.Lines[start + WillBarFirstComment + k] = live;
                    }
                    return true;
                }
                return false;   // only the first SETUP block runs on level entry (script_run_map_entry_scripts 0x5f46e0)
            }
            return false;
        }

        // OB-030: a hex stone hides the hero (FX_Invisible P, gg_PLAYER_INVIS) and hexstns.s MakeVis shows
        // them again on a FIVESEC pulse after the arrival. A scene that starts first holds MakeVis back to its end, and
        // the hero plays it unseen (wsoul1.s SkornTauntsPlayer). Fixed, the hero appears as the letterbox comes up.
        public static bool ShowHeroForScene(bool original, bool heroHidden, bool waitsForMakeVis)
        {
            return !original && heroHidden && waitsForMakeVis;
        }

        // OB-029: the kraken controller's body blow on a target within 130 (ai 0x1002dcf0) has no test for
        // a dead kraken, whose controller stays installed (ai 0x1000a780 spares character type 4), and repeats on every AI
        // tick. With the fix a dead body never hits and a living one hits at most once per KrakenBodyBlowSeconds. The
        // clock is the AI clock (1.5 per real second). original: PlaySession.OriginalKrakenContact.
        public const double KrakenBodyBlowSeconds = 1.5;

        public static bool KrakenBodyBlow(bool original, bool alive, double clock, double lastBlow)
        {
            if (original)
                return true;
            return alive && clock - lastBlow >= KrakenBodyBlowSeconds;
        }

        // OB-028: blood.s EndOFTowerOfBlood (`FIVESEC && gt_BLOOD_DONE && INAREA-P-NEAR_TOWER`, line 762),
        // Chant's line and the trip to the White Moon after Lightstealer's death, tests the area outside the tower door
        // only every five seconds (0x58ac70), but a hero running straight out crosses it in 2.5 (0.65 at the console's
        // speed 4), so the scene can be missed. Fixed, its timer word is HALFSEC. Only the shipped condition is patched;
        // the file is not changed.
        public const string TowerSceneScript = "blood.s";
        public const string TowerSceneVig = "EndOFTowerOfBlood";
        static readonly string[] TowerSceneShipped = { "FIVESEC", "&&", "gt_BLOOD_DONE", "&&", "INAREA-P-NEAR_TOWER" };

        // Makes the tower scene of `file` (blood.s as shipped) test every half second. Returns whether it was patched.
        public static bool TowerSceneEveryHalfSecond(bool original, Soulbringer.Scripting.ScriptFile file)
        {
            if (original || file == null || !string.Equals(file.Name, TowerSceneScript, StringComparison.OrdinalIgnoreCase)) return false;
            foreach (Soulbringer.Scripting.ScriptBlock b in file.Blocks)
            {
                if (b.Kind != Soulbringer.Scripting.ScriptBlockKind.Vig || b.Condition == null) continue;
                if (!string.Equals(b.Name, TowerSceneVig, StringComparison.OrdinalIgnoreCase)) continue;
                if (b.Condition.Count != TowerSceneShipped.Length) return false;
                for (int i = 0; i < TowerSceneShipped.Length; i++)
                    if (!string.Equals(b.Condition[i], TowerSceneShipped[i], StringComparison.OrdinalIgnoreCase)) return false;
                List<string> condition = new List<string>(b.Condition);
                condition[0] = "HALFSEC";
                string error;
                b.Trigger = Soulbringer.Scripting.ScriptExpr.Parse(condition, 0, out error);
                b.Condition = condition;
                return true;
            }
            return false;
        }

        // OB-031 (docs/original-bug-fixes.md): Skorn has to get away alive twice, from the Dark Hex (dhex2) and from the
        // Palace of Souls (wsoul1). Nothing in the original keeps a blow from killing him first: in dhex2 the story then
        // stops (SkornLeaves tests INAREA-SKORN, so gt_PURSUE_SKORN_TO_UPPERWELL is never set), and in wsoul1 he lies dead
        // in the Well of Souls and there is no final fight.
        // In wsoul1 he also walks: SkornFlees sets his walk type to run, but the MoveC after it has no mode, which is
        // "walk" (0x5ca7f0 passes 0; ai 0x10004730 stores it in the go-to task, whose step sets it again).
        public const string Skorn = "SKORN";
        public const string SkornSlipsVig = "OB031_SkornSlipsAway";
        public const string SkornWellHealthFlag = "hp_SKORN_WELL";
        public const int SkornWellFleeHealth = 1250;   // shipped: 1000 of his 3750; he comes from the Dark Hex with under 2000
        static readonly string[] SkornFleesShipped = { "ONESEC", "&&", "gt_P_WS1_FIGHT", "&&", "HPLESSTHAN-SKORN-hp_SKORN_WELL" };
        static readonly string[] SkornWalksShipped = { "MoveC", "SKORN", "pSKORN_EXIT" };

        // The blow that would have killed him brings him to his knees; he vanishes as each level's own escape has it.
        // Unseen, he stays until the effect is over: the camera is on him, and goes back to the hero once he is removed.
        const string SkornLeavesView = "MakeInvisible SKORN\rWait 1500\rMakeVisible SKORN\rRemoveC SKORN\r";
        const string SkornSlipsFromPalace =
            "VIG " + SkornSlipsVig + " FALSE\r" +
            "Widescreen TRUE\rStopC SKORN\rLookAtTurn P SKORN\rcamcut SKORN\rCapture SKORN cM_V5_KNEEL1\rWait 2500\r" +
            "Remove gt_P_WS1_FIGHT\rRemove gt_SKORN_FLEES_WS1\rSetHP SKORN 1000\rFX_Teleport SKORN\r" + SkornLeavesView +
            "Add gt_PURSUE_SKORN_TO_WSOUL\rcamcut P\rWidescreen FALSE\rEND\r";
        const string SkornSlipsFromDarkHex =
            "VIG " + SkornSlipsVig + " FALSE\r" +
            "Widescreen TRUE\rStopC SKORN\rLookAtTurn P SKORN\rcamcut SKORN\rCapture SKORN cM_V5_KNEEL1\rWait 2500\r" +
            "SetHP SKORN 2000\rFX_BurnPerson SKORN\r" + SkornLeavesView +
            "Add gt_PURSUE_SKORN_TO_UPPERWELL\rcamcut P\rWidescreen FALSE\rEND\r";

        // Patches wsoul1.s and dhex2.s as parsed; the files are not changed. Returns whether `file` was patched.
        public static bool SkornGetsAway(bool original, Soulbringer.Scripting.ScriptFile file)
        {
            if (original || file == null || file.Find(SkornSlipsVig) != null) return false;
            bool palace = string.Equals(file.Name, "wsoul1.s", StringComparison.OrdinalIgnoreCase);
            if (!palace && !string.Equals(file.Name, "dhex2.s", StringComparison.OrdinalIgnoreCase)) return false;
            if (palace)
                SkornRunsSooner(file.Find("SkornFlees"));
            file.Blocks.AddRange(Soulbringer.Scripting.ScriptFile.Parse(palace ? SkornSlipsFromPalace : SkornSlipsFromDarkHex, file.Name).Blocks);
            return true;
        }

        // Only the shipped condition and MoveC line are patched: tested every half second, and "run" for the walk.
        static void SkornRunsSooner(Soulbringer.Scripting.ScriptBlock flees)
        {
            if (flees == null || flees.Condition == null || flees.Condition.Count != SkornFleesShipped.Length) return;
            for (int i = 0; i < SkornFleesShipped.Length; i++)
                if (!string.Equals(flees.Condition[i], SkornFleesShipped[i], StringComparison.OrdinalIgnoreCase)) return;
            List<string> condition = new List<string>(flees.Condition);
            condition[0] = "HALFSEC";
            string error;
            flees.Trigger = Soulbringer.Scripting.ScriptExpr.Parse(condition, 0, out error);
            flees.Condition = condition;
            for (int k = 0; k < flees.Lines.Count; k++)
            {
                if (!LinesMatch(flees.Lines, k, new string[][] { SkornWalksShipped })) continue;
                Soulbringer.Scripting.ScriptLine run = new Soulbringer.Scripting.ScriptLine();
                run.Number = flees.Lines[k].Number;
                run.Words = new string[] { "MoveC", "SKORN", "pSKORN_EXIT", "run" };
                flees.Lines[k] = run;
                return;
            }
        }

        // HPLESSTHAN-SKORN-hp_SKORN_WELL: the flag keeps its shipped 1000 (it is saved), the test uses 1250.
        public static int SkornFleeHealth(bool original, string flag, int limit)
        {
            if (original || !string.Equals(flag, SkornWellHealthFlag, StringComparison.OrdinalIgnoreCase)) return limit;
            return Math.Max(limit, SkornWellFleeHealth);
        }

        // Whether a killing blow leaves `name` alive on `level`: Skorn, until he has got away from there.
        public static bool SkornOutlivesBlow(bool original, string level, string name, Func<string, bool> flag)
        {
            if (original || !string.Equals(name, Skorn, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(level, "dhex2", StringComparison.OrdinalIgnoreCase)) return !flag("gt_PURSUE_SKORN_TO_UPPERWELL");
            return string.Equals(level, "wsoul1", StringComparison.OrdinalIgnoreCase)
                && flag("gt_PLACED_WSOUL1_SKORN") && !flag("gt_PURSUE_SKORN_TO_WSOUL");
        }

        // OB-033 (docs/original-bug-fixes.md): wsoul.s FinalCombat, the hero meeting Skorn in the well, sets no camera, so the
        // follow camera stays behind the hero, outside the gate they came in by, and the 830 high wall hides Skorn
        // (and at a slant the hero). Fixed, the camera rises while the letterbox is up and looks down over the wall.
        public const float WellScenePitch = 1.0471976f;   // 60 degrees; CameraSettings.DefaultPitch is 26

        public static bool WellSceneFromAbove(bool original, string level, string vig)
        {
            return !original && string.Equals(level, "wsoul", StringComparison.OrdinalIgnoreCase)
                && string.Equals(vig, "FinalCombat", StringComparison.OrdinalIgnoreCase);
        }

        // OB-032 (docs/original-bug-fixes.md): each time Necromicron falls while a statue is unburnt, hadesrim.s
        // NecronomDead brings him back exactly on the first unburnt one (pS_1 until that burns). The statue's own person
        // (BKSTAT_n, hidden and locked) stands on the same spot and blocks his steps, so he cannot get past it.
        // Fixed, the statue is drawn at random from the unburnt ones, and he comes out in front of it, inside the ring.
        public const string Necromicron = "NECRONOM";
        const int NecromicronRingX = 9713, NecromicronRingY = 36095;   // middle of the eight statues
        const float NecromicronStep = 200;
        const string NecromicronDrawn = "gt_OB032_RISEN";   // set and removed within the one pass, never saved

        // Replaces the shipped chain `IF gt_STAT_1_OK ... ENDIF` of hadesrim.s. Returns whether `file` was patched.
        public static bool NecromicronRisesAnywhere(bool original, Soulbringer.Scripting.ScriptFile file)
        {
            if (original || file == null || !string.Equals(file.Name, "hadesrim.s", StringComparison.OrdinalIgnoreCase)) return false;
            Soulbringer.Scripting.ScriptBlock dead = file.Find("NecronomDead");
            if (dead == null) return false;
            string[][] shipped = NecromicronChain();
            for (int start = 0; start + shipped.Length <= dead.Lines.Count; start++)
            {
                if (!LinesMatch(dead.Lines, start, shipped)) continue;
                int number = dead.Lines[start].Number;
                dead.Lines.RemoveRange(start, shipped.Length);
                dead.Lines.InsertRange(start, NecromicronDraw(number));
                return true;
            }
            return false;
        }

        // The shipped lines: IF gt_STAT_n_OK (n = 1..7) / his return on pS_n / ELSE, then pS_8, then seven ENDIF.
        static string[][] NecromicronChain()
        {
            List<string[]> l = new List<string[]>();
            for (int n = 1; n <= 8; n++)
            {
                if (n < 8) l.Add(new string[] { "IF", "gt_STAT_" + n + "_OK" });
                l.Add(new string[] { "RemoveC", Necromicron });
                l.Add(new string[] { "ResetStats", Necromicron });
                l.Add(new string[] { "PlaceC", Necromicron, "pS_" + n });
                l.Add(new string[] { "FX_WhiteFireGlow", "pS_" + n });
                l.Add(new string[] { "AddTo", "gt_RISE_AGAIN", "1" });
                if (n < 8) l.Add(new string[] { "ELSE" });
            }
            for (int n = 1; n < 8; n++) l.Add(new string[] { "ENDIF" });
            return l.ToArray();
        }

        // Draws a statue until an unburnt one comes up (there is one: the block's first IF tests it).
        static List<Soulbringer.Scripting.ScriptLine> NecromicronDraw(int number)
        {
            string text = "VIG X FALSE\rRemoveC NECRONOM\rResetStats NECRONOM\rRemove " + NecromicronDrawn
                + "\rWHILE !" + NecromicronDrawn + "\rSWITCH RAND-8\r";
            for (int n = 1; n <= 8; n++)
                text += "CASE " + (n - 1) + "\rIF gt_STAT_" + n + "_OK\rPlaceC NECRONOM pS_" + n + "\rFX_WhiteFireGlow pS_" + n
                    + "\rAdd " + NecromicronDrawn + "\rENDIF\r";
            text += "ENDSWITCH\rENDWHILE\rRemove " + NecromicronDrawn + "\rAddTo gt_RISE_AGAIN 1\rEND\r";
            List<Soulbringer.Scripting.ScriptLine> lines = Soulbringer.Scripting.ScriptFile.Parse(text, "hadesrim.s").Blocks[0].Lines;
            foreach (Soulbringer.Scripting.ScriptLine l in lines) l.Number = number;
            return lines;
        }

        // PlaceC NECRONOM pS_n: in front of the statue, towards the middle of the ring.
        public static void NecromicronStepsOut(bool original, string level, string person, string point, ref float x, ref float y)
        {
            if (original || !string.Equals(level, "hadesrim", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(person, Necromicron, StringComparison.OrdinalIgnoreCase)
                || !point.StartsWith("pS_", StringComparison.OrdinalIgnoreCase)) return;
            float dx = NecromicronRingX - x, dy = NecromicronRingY - y;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            if (d <= NecromicronStep) return;
            x += dx / d * NecromicronStep;
            y += dy / d * NecromicronStep;
        }

        static bool LinesMatch(List<Soulbringer.Scripting.ScriptLine> lines, int start, string[][] want)
        {
            for (int k = 0; k < want.Length; k++)
            {
                string[] w = lines[start + k].Words;
                if (w.Length != want[k].Length) return false;
                for (int j = 0; j < w.Length; j++)
                    if (!string.Equals(w[j], want[k][j], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        // OB-004: correct only the shipped Elsbeth body reaction on freshly loaded runtime profiles.
        public static void CharacterReaction(CharacterProfile profile)
        {
            if (profile.Name == "Rcitizen_ElsbethBody" && profile.DeadReaction == "DR_ELSBTH_BODY")
                profile.DeadReaction = "DR_ELSBETH_BODY";
        }

        // OB-004, second half: Elsbeth's body is a living 5000-HP actor ("a magical force keeps this body alive").
        // npc_queue_dead_reaction_string (0x5be9d4) exempts a living ELSBETH_BODY from its HP test, but the spell's
        // release (fx_spawn_dead_actor_reaction_particle 0x407450) returns for HP > 0 before calling it, so even the
        // corrected reaction never reached the scene. The rebuild lets that one person through, as the helper intends.
        public static bool LivingRecollection(string person, CharacterProfile profile)
        {
            return profile != null && profile.Name == "Rcitizen_ElsbethBody" &&
                string.Equals(person, "ELSBETH_BODY", System.StringComparison.OrdinalIgnoreCase);
        }

        // OB-014 (usability fix): Death's Recollection on a living person costs mana and plays the sparks,
        // but its release (fx_spawn_dead_actor_reaction_particle 0x407450) returns for HP > 0 before queueing any
        // reaction, so nothing else happens. Fixed, a living person is not a valid target (no cast, no mana, no sparks),
        // except the OB-004 living body. Off (original true): every living person is accepted as before.
        public static bool RecollectionTargetAllowed(bool original, Fighter target)
        {
            return original || target == null || !target.Alive() || LivingRecollection(target.Name, target.Profile);
        }

        // OB-023: the corpses PlaceC'd "mcap" in cM_V5_GET_OFF_BED1 frame 1 (chars.s SetMCap ... 1 freeze;
        // vigmcap: special\Mv5k1) lie on a bed in that frame: their lowest body point is 37.6 above the actor origin.
        // ai_body_compute_joint_positions_on_ground (ai 0x10033f40) puts the joints at the ground height plus the clip's
        // own height, so on a floor with no bier the body floats. Fixed, the listed persons' held pose goes down by
        // that lowest point, measured from the held frame. HORATH (barrowin) holds the same frame on a raised slab and
        // is left alone. Render/pose time only: nothing of it reaches the save.
        public static readonly string[] FloatingBodies = { "DEAD_ADV_1", "DEAD_ADV_2", "DEAD_ADV_3", "DEAD_ADV_4", "DEAD_ADV_5", "DEAD_CREDO" };
        public const string FloatingBodyCapture = "cM_V5_GET_OFF_BED1";
        public const int FloatingBodyFrame = 1;
        public const int FloatingBodyPoints = 29;   // body points 0..28; 29..34 are the weapon limbs

        // Whether `person` is an OB-023 body in its shipped SetMCap signature (capture, frame, freeze).
        public static bool IsFloatingBody(string person, PersonMcap m)
        {
            if (person == null || m == null || m.Run || m.Frame != FloatingBodyFrame) return false;
            if (!string.Equals(m.Capture, FloatingBodyCapture, StringComparison.OrdinalIgnoreCase)) return false;
            foreach (string name in FloatingBodies)
                if (string.Equals(person, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // How far the held pose goes down (0: unchanged): the lowest body point of the frame `anim` holds, so the body
        // rests on the floor without sinking. `anim` must already hold the SetMCap frame (CombatSystem.PoseMcap).
        public static float FloatingBodyDrop(bool original, string person, PersonMcap m, Soulbringer.Actors.HeroAnimator anim)
        {
            if (original || anim == null || anim.Player.Current == null || !anim.Library.IsHumanoid || !IsFloatingBody(person, m)) return 0;
            float[] pose = new float[Soulbringer.Actors.HeroAnimator.Points * 3];
            anim.Player.SamplePose(pose);
            float lowest = float.MaxValue;
            for (int i = 0; i < FloatingBodyPoints; i++)
                lowest = Math.Min(lowest, pose[i * 3 + 1]);
            return lowest > 0 ? lowest : 0;
        }

        // OB-011: gate1.ob's six hinge-edge triangles (all corners x = 0) map u 0..40, v 0..208 of the gate's texture page,
        // which is mostly palette index 0 (the transparent key) there, so the open gate's thin hinge edge is see-through.
        // Remap exactly those faces onto a solid wooden strip of that level's page: v runs along the edge (y 640 -> 0),
        // u across its thickness (z), one texel inside the strip so filtering stays on wood. Each level has its own
        // bins.bin, so the strip is per level (docs/original-bug-fixes.md OB-011 table). Only the listed levels' gate1.ob
        // with the shipped shape and page are changed; any other model (or a modded gate1) is left untouched.
        public class GateEdgeStrip
        {
            public string Level;
            public int Page, U0, U1, V0, V1;
            public GateEdgeStrip(string level, int page, int u0, int u1, int v0, int v1)
            {
                Level = level; Page = page; U0 = u0; U1 = u1; V0 = v0; V1 = v1;
            }
        }

        public static readonly GateEdgeStrip[] GateEdgeStrips =
        {
            new GateEdgeStrip("faith", 18, 193, 197, 41, 158),     // wooden post strip u 192..198, v 40..159
            new GateEdgeStrip("eriv", 18, 193, 197, 41, 158),      // page 18 identical to faith's
            new GateEdgeStrip("nforest", 18, 1, 5, 137, 254),      // gate's left plank u 0..6, v 136..255
            new GateEdgeStrip("southsq", 18, 1, 5, 137, 254),      // page 18 identical to nforest's
            new GateEdgeStrip("market", 29, 1, 5, 137, 254),       // market's gate1 uses page 29 (= nforest page 18)
            new GateEdgeStrip("emoors", 23, 1, 5, 137, 182),       // emoors' gate1 uses page 23; left plank u 0..6, v 136..183
        };

        public static GateEdgeStrip GateEdgeStripFor(string modelPath)
        {
            if (modelPath == null) return null;
            string p = modelPath.Replace('\\', '/');
            foreach (GateEdgeStrip s in GateEdgeStrips)
                if (string.Equals(p, "levels/" + s.Level + "/gate1.ob", StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        public static void GateHingeEdge(ObModel m)
        {
            if (m == null || m.Name == null || m.Triangles == null || m.Triangles.Length != 24 || m.Vertices == null ||
                m.Objects == null || m.Objects.Length != 1 || m.Objects[0].FirstVertex != 0) return;
            GateEdgeStrip s = GateEdgeStripFor(m.Name);
            if (s == null) return;
            int[] hinge = new int[6];
            int n = 0;
            for (int i = 0; i < m.Triangles.Length; i++)
            {
                ObFace f = m.Triangles[i];
                bool edge = f.Page == s.Page;
                for (int k = 0; k < 3 && edge; k++)
                {
                    int vi = f.Index[k];
                    edge = vi >= 0 && vi < m.Vertices.Length && m.Vertices[vi].X == 0 && f.U[k] <= 40 && f.V[k] <= 208;
                }
                if (edge) { if (n == 6) return; hinge[n++] = i; }
            }
            if (n != 6) return;
            for (int h = 0; h < 6; h++)
            {
                ObFace f = m.Triangles[hinge[h]];
                for (int k = 0; k < 3; k++)
                {
                    ObVertex p = m.Vertices[f.Index[k]];
                    // Shipped extents of the hinge plane: y 0..640, z -21..18.
                    f.U[k] = s.U0 + (int)Math.Round((Math.Min(Math.Max(p.Z, -21), 18) + 21) * (s.U1 - s.U0) / 39.0, MidpointRounding.AwayFromZero);
                    f.V[k] = s.V0 + (int)Math.Round((640 - Math.Min(Math.Max(p.Y, 0), 640)) * (s.V1 - s.V0) / 640.0, MidpointRounding.AwayFromZero);
                }
            }
        }

        // OB-003: shipped tpage89 has alpha-set copies of its RGB555 green background.
        public static void ClearCompassBackground(byte[] rgba)
        {
            for (int i = 0; i < rgba.Length; i += 4)
                if (rgba[i] == 0 && rgba[i + 1] == 115 && rgba[i + 2] == 0)
                    rgba[i + 3] = 0;
        }

        class CollisionCellPatch
        {
            public string Id, Level;
            public int X, Y;
            public byte Hcoll;
            public int Feature = -1;   // the drawn feature the cell must have; -1: a bare cell

            public CollisionCellPatch(string id, string level, int x, int y, byte hcoll)
            {
                Id = id; Level = level; X = x; Y = y; Hcoll = hcoll;
            }
        }

        static readonly CollisionCellPatch[] collisionCells =
        {
            new CollisionCellPatch("OB-001", "stemple", 43, 28, 0),
            new CollisionCellPatch("OB-001", "stemple", 43, 29, 0),
            new CollisionCellPatch("OB-001", "stemple", 43, 30, 0),
            new CollisionCellPatch("OB-001", "stemple", 43, 31, 0),
            new CollisionCellPatch("OB-001", "stemple", 43, 40, 0),
            new CollisionCellPatch("OB-001", "stemple", 43, 41, 0),
            new CollisionCellPatch("OB-001", "stemple", 43, 42, 0),
            new CollisionCellPatch("OB-001", "stemple", 43, 43, 0),
            // OB-019: Thardolin's gangway rail (drail at x 12288) crosses this bare sea cell, which hcoll.dat leaves
            // open among its blocked (whole-cell shape 0) sea neighbours; the hero walks through the rail to the sea floor.
            new CollisionCellPatch("OB-019", "thard", 48, 105, 1),
            // OB-024: the end wall (feature 334) south of the pews is flagged in hcoll.dat, which inverts to open on a
            // cell with a feature; unflagged, the feature's own shape (4, the west strip) blocks.
            new CollisionCellPatch("OB-024", "stemple", 52, 32, 0) { Feature = 334 },
        };

        public const string JettyHoleId = "OB-019";
        public const string PillarHoleId = "OB-024";

        // OB-019: a hero placed inside the closed jetty cell (a save made down on the sea floor, in the original or
        // before the fix) would stand inside its block, unable to move. Put him on the gangway cell west of it, at
        // the same y: where the original lets him walk back up. True if (x, y) was moved.
        public static bool JettyHoleArrival(LevelTerrain level, ref float x, ref float y)
        {
            if (level == null || !string.Equals(level.Directory, "thard", StringComparison.OrdinalIgnoreCase)) return false;
            if (x < 48 * 256 || x >= 49 * 256 || y < 105 * 256 || y >= 106 * 256) return false;
            x = 47 * 256 + 128;
            return true;
        }

        // OB-024: a hero placed inside the closed wall by the pillar (a save made in the hole) goes to the open floor
        // west of it, at the same y: the only side the cell can be entered from. True if (x, y) was moved.
        public static bool PillarHoleArrival(LevelTerrain level, ref float x, ref float y)
        {
            if (level == null || !string.Equals(level.Directory, "stemple", StringComparison.OrdinalIgnoreCase)) return false;
            if (x < 52 * 256 || x >= 53 * 256 || y < 32 * 256 || y >= 33 * 256) return false;
            x = 51 * 256 + 128;
            return true;
        }

        class RoofPatch
        {
            public string Level, Model;
            public int Index, X, Y, Height, CorrectedHeight;
            public float ScaleY;

            public RoofPatch(string level, int index, string model, int x, int y, int height, float scaleY, int correctedHeight)
            {
                Level = level; Index = index; Model = model; X = x; Y = y;
                Height = height; ScaleY = scaleY; CorrectedHeight = correctedHeight;
            }
        }

        // OB-002: eave on the LOWEST supporting wall top, with 1..2 units of overlap.
        // Recognize shipped indices, models, positions, heights and vertical scales; leave other placements alone.
        static readonly RoofPatch[] roofs =
        {
            new RoofPatch("emoors", 116, "hutr1", 5376, 6912, 1044, 1f, 1025),
            new RoofPatch("emoors", 151, "barnr1", 7936, 23296, 832, 1f, 814),
            new RoofPatch("jake", 0, "roof1", 17792, 16256, 960, 1f, 941),
            new RoofPatch("jake", 25, "roof1", 15752, 16280, 1006, 0.9f, 968),
            new RoofPatch("jake", 201, "roof1", 16916, 16127, 960, 1f, 925),
            new RoofPatch("market", 36, "hutr1", 18688, 14848, 384, 1.2f, 359),
            new RoofPatch("market", 46, "hutr1", 14120, 9283, 580, 0.7f, 565),
            new RoofPatch("ravcar", 69, "roruin2", 17920, 31744, 1024, 1f, 1014),
            new RoofPatch("ravcar", 75, "roruin2", 6144, 33792, 1024, 1f, 1014),
            new RoofPatch("ravcar", 76, "roruin2", 7680, 33792, 1024, 1f, 1014),
            new RoofPatch("ravcar", 77, "roruin2", 12800, 23552, 1024, 1f, 1014),
            new RoofPatch("ravcar", 78, "roruin2", 12800, 22016, 1024, 1f, 1014),
            new RoofPatch("ravcar", 147, "roruin2", 20736, 49920, 1024, 1f, 1014),
            new RoofPatch("ravcar", 148, "roruin2", 19200, 49920, 1024, 1f, 1014),
            new RoofPatch("ravcar", 149, "roruin2", 19200, 48640, 1024, 1f, 1014),
            new RoofPatch("ravcar", 167, "roruin2", 9728, 26112, 1024, 1f, 1014),
            new RoofPatch("ravcar", 168, "roruin2", 8192, 26112, 1024, 1f, 1014),
            new RoofPatch("southsq", 48, "hutr1", 6400, 15360, 384, 1f, 355),
            new RoofPatch("southsq", 88, "melisr", 4352, 7424, 329, 1.1f, 253),
        };

        // OB-021: two newshad trees float above the ground in the shipped shadowy.dat. H is absolute
        // (map_dat_load_object_placements 0x55dc34 stores it unchanged at xform +0x04; no load step snaps it), and the
        // level editor places an object at the ground height of its X/Y (map_edit_place_xform_at_cursor 0x4dbe40 ->
        // map_get_height_at_b 0x5d9678), the rule the level's other trees follow. Fixed, H becomes that ground height:
        // the pine (41) stands at the foot of a bank, 151 below its H; the bare tree (1) on flat ground, 73 below.
        // Same record as OB-002's roofs: one placement's corrected H, matched by level, index, model, X/Y, H and SY.
        static readonly RoofPatch[] floatingTrees =
        {
            new RoofPatch("newshad", 1, "tree", 15197, 27132, 1097, 0.9f, 1024),
            new RoofPatch("newshad", 41, "pine", 21828, 33522, 1184, 1.2f, 1033),
        };

        // OB-022: one placement's corrected H, matched by its whole shipped signature: level, index, model, X/Y, H,
        // angle and the three scales (the duplicated jetty rails differ only by index).
        class PropPatch
        {
            public string Level, Model;
            public int Index, X, Y, Height, CorrectedHeight;
            public float Angle, ScaleX, ScaleY, ScaleZ;

            public PropPatch(string level, int index, string model, int x, int y, int height, float angle,
                float scaleX, float scaleY, float scaleZ, int correctedHeight)
            {
                Level = level; Index = index; Model = model; X = x; Y = y; Height = height; Angle = angle;
                ScaleX = scaleX; ScaleY = scaleY; ScaleZ = scaleZ; CorrectedHeight = correctedHeight;
            }
        }

        // OB-022: two props in eriv's east.dat float above the ground they stand on. H is absolute
        // (0x55dc34 -> xform +0x04, drawn at H + y*SY by 0x67d120, jetham through the large-model pass 0x4dcf20; no
        // load step snaps it), so the original draws the same gaps.
        // The barrel (26, also rtr "c_r_empty") has its bottom ring 88 units south of its point, over a slope 320..340
        // high, 44..64 below the ring: H becomes the ground under the ring's lowest corner (the uphill side sinks <= 20).
        // The jetty rail jetham (posts, chains and lamp in one model; 46/48 and 47/49 are exact duplicates) has its
        // shore-end posts' bottoms at 297..301 over the 256 plank deck: the whole rail goes down 44, so the posts at
        // x ~18190 meet the deck and those at ~17923 sink 3..10.
        static readonly PropPatch[] floatingProps =
        {
            new PropPatch("eriv", 26, "barrel", 16553, 4026, 384, 6.264114f, 1f, 1f, 1f, 320),
            new PropPatch("eriv", 46, "jetham", 19712, 4608, 0, 0f, 1f, 1f, 1f, -44),
            new PropPatch("eriv", 47, "jetham", 19712, 4096, 0, 0f, 1f, 1f, 1f, -44),
            new PropPatch("eriv", 48, "jetham", 19712, 4608, 0, 0f, 1f, 1f, 1f, -44),
            new PropPatch("eriv", 49, "jetham", 19712, 4096, 0, 0f, 1f, 1f, 1f, -44),
        };

        public static ObjectPlacement RoofPlacement(LevelTerrain level, LevelObjects objects, int index)
        {
            return PatchedHeight(roofs, level, objects, index);
        }

        public static ObjectPlacement TreePlacement(LevelTerrain level, LevelObjects objects, int index)
        {
            return PatchedHeight(floatingTrees, level, objects, index);
        }

        public static ObjectPlacement PropPlacement(LevelTerrain level, LevelObjects objects, int index)
        {
            ObjectPlacement p = objects.Placements[index];
            foreach (PropPatch patch in floatingProps)
            {
                if (!string.Equals(level.Directory, patch.Level, StringComparison.OrdinalIgnoreCase) || index != patch.Index) continue;
                if (p.X != patch.X || p.Y != patch.Y || p.Height != patch.Height || p.Angle != patch.Angle) continue;
                if (p.ScaleX != patch.ScaleX || p.ScaleY != patch.ScaleY || p.ScaleZ != patch.ScaleZ) continue;
                if (p.ModelIndex < 0 || p.ModelIndex >= objects.Models.Count) continue;
                if (!string.Equals(objects.ModelName(p.ModelIndex), patch.Model, StringComparison.OrdinalIgnoreCase)) continue;
                return WithHeight(p, patch.CorrectedHeight);
            }
            return p;
        }

        public static ObjectPlacement StaticPlacement(LevelTerrain level, LevelObjects objects, int index, bool originalRoofs, bool originalTrees)
        {
            return StaticPlacement(level, objects, index, originalRoofs, originalTrees, false);
        }

        // The placement the static object mesh, the usable-object pick mesh and collision use: the OB-002 roof,
        // OB-021 tree or OB-022 prop height unless that fix is off, else the loaded placement itself.
        public static ObjectPlacement StaticPlacement(LevelTerrain level, LevelObjects objects, int index, bool originalRoofs,
            bool originalTrees, bool originalProps)
        {
            ObjectPlacement p = objects.Placements[index];
            if (!originalRoofs)
            {
                ObjectPlacement roof = RoofPlacement(level, objects, index);
                if (roof != p) return roof;
            }
            if (!originalTrees)
            {
                ObjectPlacement tree = TreePlacement(level, objects, index);
                if (tree != p) return tree;
            }
            if (!originalProps) return PropPlacement(level, objects, index);
            return p;
        }

        // A copy of placement `index` with the table's corrected H, or the placement itself when no entry matches.
        static ObjectPlacement PatchedHeight(RoofPatch[] table, LevelTerrain level, LevelObjects objects, int index)
        {
            ObjectPlacement p = objects.Placements[index];
            foreach (RoofPatch patch in table)
            {
                if (!string.Equals(level.Directory, patch.Level, StringComparison.OrdinalIgnoreCase) || index != patch.Index) continue;
                if (p.X != patch.X || p.Y != patch.Y || p.Height != patch.Height || p.ScaleY != patch.ScaleY) continue;
                if (p.ModelIndex < 0 || p.ModelIndex >= objects.Models.Count) continue;
                if (!string.Equals(objects.ModelName(p.ModelIndex), patch.Model, StringComparison.OrdinalIgnoreCase)) continue;
                return WithHeight(p, patch.CorrectedHeight);
            }
            return p;
        }

        // A runtime copy of `p` with only H changed; the loaded placement stays as shipped.
        static ObjectPlacement WithHeight(ObjectPlacement p, int height)
        {
            return new ObjectPlacement {
                ModelIndex = p.ModelIndex, X = p.X, Y = p.Y, Height = height,
                Angle = p.Angle, ScaleX = p.ScaleX, ScaleY = p.ScaleY, ScaleZ = p.ScaleZ,
                Region = p.Region, NoCollision = p.NoCollision
            };
        }

        public static byte[] CollisionHcoll(LevelTerrain level, LevelObjects objects)
        {
            return CollisionHcoll(level, objects, false, false);
        }

        // The runtime hcoll table with the OB-001 / OB-019 / OB-024 cell patches; originalJettyHole leaves OB-019 out
        // (PlaySession.OriginalJettyHole), originalPillarHole OB-024 (PlaySession.OriginalPillarHole).
        public static byte[] CollisionHcoll(LevelTerrain level, LevelObjects objects, bool originalJettyHole,
            bool originalPillarHole)
        {
            byte[] source = objects != null ? objects.Hcoll : null;
            byte[] result = source;
            if (source == null) return null;
            foreach (CollisionCellPatch patch in collisionCells)
            {
                if (originalJettyHole && patch.Id == JettyHoleId) continue;
                if (originalPillarHole && patch.Id == PillarHoleId) continue;
                if (!string.Equals(level.Directory, patch.Level, StringComparison.OrdinalIgnoreCase)) continue;
                if (patch.X >= level.Map.Width || patch.Y >= level.Map.Height) continue;
                int index = patch.Y * level.Map.Width + patch.X;
                if (index >= source.Length) continue;
                // Do not invert collision for a replacement asset that puts another feature (or none) here.
                MapCell cell = level.Map.Cells[index];
                if (patch.Feature < 0 ? cell.FeatureMask != 0 : cell.FeatureMask == 0 || cell.FeatureIndex != patch.Feature) continue;
                if (result == source) result = (byte[])source.Clone();
                result[index] = patch.Hcoll;
            }
            return result;
        }
    }
}
